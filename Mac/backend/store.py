"""Store, Homebrew formula management and local, Trash-only Mac app removal.

Profile IDs map to a bundled allowlist. Only a confirmed Store selection can
run brew. The uninstaller never invokes a bundle's uninstall script or --zap.
"""
from datetime import datetime
import hashlib
import json
import os
from pathlib import Path
import platform
import plistlib
import re
import secrets
import stat
import sys
from subprocess import TimeoutExpired
from threading import Lock
from time import monotonic
from xml.parsers.expat import ExpatError

from backend import author, brew_setup
from backend.common import DATA, atomic_json, open_path, reveal, run, trash


def _catalog():
    items = json.loads(Path(__file__).with_name("catalog.json").read_text(encoding="utf-8"))
    catalog = {}
    preview = author.bundled_release()
    if preview:
        catalog["shifrus"] = {"id": "shifrus", "kind": "bundled", "group": "clickn.dev",
                               "name": preview.app, "app": preview.app + ".app", "bundle": preview.bundle,
                               "minMac": "13.0", "version": preview.version, "size": preview.size,
                               "sha256": preview.sha256}
    for item in items:
        key = item["id"]
        if (not re.fullmatch(r"[a-z0-9][a-z0-9+@.-]*", key) or key in catalog or key == "shifrus"
                or item["kind"] not in ("cask", "formula", "github")
                or (item["kind"] == "github") != (key in ("translate", "beam"))):
            raise ValueError(f"Invalid catalog ID: {key}")
        catalog[key] = item
    return catalog


def _compatible(item, version, cpu, rosetta):
    """Apply the restrictions of the *macOS* stanza, not the Linux sibling."""
    if cpu not in ("arm64", "x86_64") or version < (13, 0):
        return False
    if "minMac" in item and version < tuple(map(int, item["minMac"].split("."))):
        return False
    major = version[0]
    if "macVersions" in item and major not in item["macVersions"]:
        return False
    if cpu == "x86_64" and "armFrom" in item and major >= item["armFrom"]:
        return False
    if cpu == "arm64" and (item.get("rosetta") or major <= item.get("rosettaThrough", 0)):
        return rosetta
    return True


_CPU = author.architecture() if sys.platform == "darwin" else platform.machine()


def _catalog_for_mac(all_items):
    # Portable unit tests only exercise catalog logic. common.run independently
    # rejects platform commands outside macOS.
    if sys.platform != "darwin":
        return all_items
    version = tuple(map(int, platform.mac_ver()[0].split(".")[:2]))
    rosetta = platform.machine() != _CPU or Path("/Library/Apple/usr/libexec/oah/libRosettaRuntime").is_file()
    return {key: item for key, item in all_items.items() if _compatible(item, version, _CPU, rosetta)}


# Read once at startup so search, profile validation, batch actions and updates
# use exactly the same allowlist. Reopen after an OS or Rosetta installation.
_ALL_ITEMS = _catalog()
CATALOG = _catalog_for_mac(_ALL_ITEMS)
_WINDOWS = {i["windows"].casefold(): i["id"] for i in CATALOG.values() if "windows" in i}
_ALIASES = {name: key for name, key in (("chrome", "google-chrome"), ("edge", "microsoft-edge"),
                                        ("firefox", "firefox")) if key in CATALOG}
_BUNDLES = {i["bundle"].casefold(): i["id"] for i in CATALOG.values() if "bundle" in i}
_APP_NAMES = {(i.get("app") or i.get("pkg_app") or i["name"] + ".app").casefold(): i["id"]
              for i in CATALOG.values() if i["id"] != "firefox@esr"
              and any(field in i for field in ("app", "pkg_app", "bundle"))}
_ROOTS = (Path.home() / "Applications", Path("/Applications"))
_LIBRARY = Path.home() / "Library"
_FAVORITES = DATA / "store-favorites.json"
_IGNORED = DATA / "store-ignored.json"
_HISTORY = DATA / "store-history.json"
# The Store, profile import and updates share this lock.
_CHANGE = Lock()
_STATE = Lock()
_PROGRESS = {}
_REVIEWS = {}
_FORMULA_REVIEWS = {}
_ERRORS = (ValueError, RuntimeError, OSError, TimeoutExpired)


def resolve(token):
    """Match exact identifiers; partial names and arbitrary taps never resolve."""
    if not isinstance(token, str):
        return None
    low = token.casefold()
    if low.startswith(("package:", "catalog:")):
        return _WINDOWS.get(low.split(":", 1)[1])
    if low.startswith("app:"):
        name = low[4:]
        return name if name in ("translate", "beam") and name in CATALOG else _ALIASES.get(name)
    if low.startswith("wpfinstall"):
        return _ALIASES.get(low[len("wpfinstall"):])
    if low.startswith("brew:"):
        low = low[5:]
        return low if low in CATALOG and CATALOG[low]["kind"] != "bundled" else None
    return low if low in CATALOG else _WINDOWS.get(low, _ALIASES.get(low))


def _read(path, *, strict=False):
    try:
        info = path.lstat()
        if stat.S_ISREG(info.st_mode) and info.st_size <= 131072:
            data = json.loads(path.read_text(encoding="utf-8"))
            if isinstance(data, list):
                return data
        raise ValueError("Invalid Store data")
    except FileNotFoundError:
        return []
    except (OSError, ValueError, RecursionError) as exc:
        # A damaged optional log must not prevent browsing or installation.
        # Unreadable update exclusions, however, must never mean "ignore none".
        if strict:
            raise ValueError("Cannot read ignored packages") from exc
        return []


def _favorites():
    return sorted({x for x in _read(_FAVORITES) if isinstance(x, str) and x in CATALOG})


def _favorite(key, enabled):
    if not isinstance(key, str) or key not in CATALOG or type(enabled) is not bool:
        raise ValueError("Invalid favorite")
    with _STATE:
        current = set(_favorites())
        (current.add if enabled else current.discard)(key)
        atomic_json(_FAVORITES, sorted(current))
        return sorted(current)


def _ignored():
    keys = _read(_IGNORED, strict=True)
    if not all(isinstance(key, str) for key in keys):
        raise ValueError("Invalid ignored packages")
    return {key for key in keys if key in CATALOG and CATALOG[key]["kind"] in ("cask", "formula")}


def _ignore(key, enabled):
    if (not isinstance(key, str) or key not in CATALOG or CATALOG[key]["kind"] not in ("cask", "formula")
            or type(enabled) is not bool):
        raise ValueError("Invalid update preference")
    with _STATE:
        values = _ignored()
        (values.add if enabled else values.discard)(key)
        atomic_json(_IGNORED, sorted(values))
        return sorted(values)


def _brew():
    if sys.platform != "darwin":
        return None
    # Don't accidentally use a legacy Intel prefix on Apple Silicon.
    if _CPU != platform.machine():
        return None  # Translated host. Avoid cross-architecture installs.
    path = "/opt/homebrew/bin/brew" if _CPU == "arm64" else "/usr/local/bin/brew"
    return path if Path(path).is_file() and os.access(path, os.X_OK) else None


def _short_id(value, kind):
    if isinstance(value, str):
        prefix = "homebrew/cask/" if kind == "cask" else "homebrew/core/"
        key = value.removeprefix(prefix)
        if key in CATALOG and CATALOG[key]["kind"] == kind:
            return key
    return None


def _brew_run(argv, timeout):
    # Scope these flags to the child process. Inventory reads should not
    # refresh Homebrew, and a reviewed upgrade should use that same metadata.
    flags = ["HOMEBREW_NO_ANALYTICS=1"]
    if argv[1] in ("list", "uses", "upgrade", "uninstall"):
        flags.append("HOMEBREW_NO_AUTO_UPDATE=1")
    if argv[1] in ("install", "upgrade", "uninstall", "reinstall"):
        flags += ["HOMEBREW_NO_AUTOREMOVE=1", "HOMEBREW_NO_INSTALL_CLEANUP=1"]
    return run(["/usr/bin/env", *flags, *argv], timeout=timeout)


def _receipts(brew, kinds=("cask", "formula"), all_versions=False):
    managed = {}
    for kind in kinds:
        # brew rejects combining --versions with --full-name. The short
        # version listing alone could misidentify another tap's package.
        lines = _brew_run([brew, "list", "--" + kind, "--versions"], timeout=90)
        if not lines:
            continue
        names = _brew_run([brew, "list", "--" + kind, "--full-name"], timeout=90)
        official = {_short_id(name, kind) for name in names.split()}
        for line in lines.splitlines():
            parts = line.split()
            if len(parts) >= 2:
                key = _short_id(parts[0], kind)
                if key and key in official:
                    managed[key] = parts[1:] if all_versions else parts[-1][:96]
    return managed


def _outdated(brew):
    result = {}
    data = json.loads(_brew_run([brew, "outdated", "--json=v2"], timeout=300))
    for kind in ("formula", "cask"):
        for package in data["casks" if kind == "cask" else "formulae"]:
            key = _short_id(package.get("full_name") or package.get("name") or package.get("token"), kind)
            if key and not package.get("pinned"):
                result[key] = str(package.get("current_version") or "?")[:96]
    return result


def _identity(p):
    """Reject symlinks, including symlinked ancestors and Windows test junctions."""
    if not p.is_absolute() or ".." in p.parts:
        raise ValueError("Expected an absolute local path")
    lineage = []
    for part in (*reversed(p.parents), p):
        s = part.lstat()
        if stat.S_ISLNK(s.st_mode) or getattr(s, "st_file_attributes", 0) & 0x400:
            raise ValueError("Linked paths are excluded")
        lineage.append((s.st_dev, s.st_ino))
    if not (stat.S_ISDIR(s.st_mode) or stat.S_ISREG(s.st_mode)):
        raise ValueError("Not a regular file or folder")
    return tuple(lineage), s.st_ctime_ns, s.st_mtime_ns, s.st_size


def _bundle(path):
    # A token includes file identities, so replacing an .app invalidates even
    # a previously issued launch, Finder or review request.
    stamp = _identity(path)
    info = path / "Contents" / "Info.plist"
    metadata = _identity(info)
    if not info.is_file() or metadata[-1] > 4 * 1024 * 1024:
        raise ValueError("Invalid bundle metadata")
    with info.open("rb") as stream:
        props = plistlib.loads(stream.read(4 * 1024 * 1024))
    bundle = props.get("CFBundleIdentifier") if isinstance(props, dict) else None
    if (not isinstance(bundle, str) or len(bundle) > 200
            or not re.fullmatch(r"[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)+", bundle)
            or props.get("CFBundlePackageType", "APPL") != "APPL"):
        raise ValueError("Invalid application bundle")
    version = props.get("CFBundleShortVersionString") or props.get("CFBundleVersion") or ""
    if stamp != _identity(path) or metadata != _identity(info):
        raise ValueError("App changed during inspection")
    protected = (bundle.lower().startswith("com.apple.") or any(s in bundle.lower() for s in ("cliknwin", "clicknwin"))
                 or re.sub(r"\W", "", path.stem.lower()) in ("cliknwin", "clicknwin"))
    # A quit target in a cask can be shared by multiple releases or apps.
    # In particular, both Codex.app and ChatGPT.app use com.openai.codex.
    by_id = _BUNDLES.get(bundle.casefold())
    by_name = _APP_NAMES.get(path.name.casefold())
    key = by_name
    if protected or (by_id and by_id != by_name) or (by_name and "bundle" in CATALOG[by_name] and by_name != by_id):
        key = None
    executable = None
    if key == "shifrus":
        binary = path / "Contents/MacOS/shifrus"
        try:
            executable = _identity(binary)
            if (props.get("CFBundleExecutable") != "shifrus" or props.get("CFBundlePackageType") != "APPL"
                    or not binary.is_file() or executable[-1] <= 0):
                key = None
        except (ValueError, OSError):
            key = None
    token = hashlib.sha256(repr((path, stamp, metadata, bundle, executable)).encode()).hexdigest()
    conflicts = [] if key else [k for k in (by_id, by_name) if k]
    return {"id": token, "path": str(path), "name": path.stem, "bundle": bundle,
            "version": str(version)[:96], "catalog": key, "protected": protected, "conflicts": conflicts}


def _apps():
    apps = []
    for root in _ROOTS:
        try:
            _identity(root)
            for path in root.iterdir():
                if path.suffix.casefold() == ".app" and not path.name.startswith("."):
                    try:
                        apps.append(_bundle(path))
                    except (OSError, ValueError, TypeError, plistlib.InvalidFileException,
                            OverflowError, ExpatError, RecursionError):
                        continue
        except (ValueError, OSError):
            continue
    return sorted(apps, key=lambda a: a["name"].casefold())


def _find(apps, token):
    app = next((a for a in apps if a["id"] == token), None)
    if not app:
        raise ValueError("App changed or disappeared. Refresh the list.")
    return app


def _inventory(brew, strict=False):
    installed, launchers, managed, issue = {}, {}, {}, ""
    conflicts = set()
    for app in _apps():
        conflicts.update(app["conflicts"])
        key = app["catalog"]
        if key:
            if key in launchers:
                conflicts.add(key)
            installed.setdefault(key, app["version"])
            launchers.setdefault(key, app["id"])
    if brew:
        try:
            managed = _receipts(brew)
        except _ERRORS as exc:
            if strict:
                raise
            issue = str(exc)
    # Regular and ESR releases share an app name and bundle identifier.
    if "firefox@esr" in managed and "firefox" not in managed and "firefox" in installed:
        installed["firefox@esr"] = installed.pop("firefox")
        launchers["firefox@esr"] = launchers.pop("firefox")
    if "firefox" in conflicts:
        conflicts.add("firefox@esr")
    for key in conflicts:
        launchers.pop(key, None)
        managed.pop(key, None)
    # Moving an app to Trash does not remove its Caskroom receipt. For an
    # explicit .app artifact, report the discrepancy rather than marking
    # it installed. Formulae, packages and CLI-only casks use receipts.
    missing = {key: ver for key, ver in managed.items() if key not in launchers
               and ("app" in CATALOG[key] or "pkg_app" in CATALOG[key])}
    for key in missing:
        del managed[key]
    installed.update(managed)
    return {"installed": installed, "managed": managed, "launchers": launchers,
            "brew": bool(brew), "issue": issue, "missing": missing, "conflicts": sorted(conflicts)}


def _record(action, key, status, before="", after=""):
    # No paths, subprocess output, package URLs, or user profile contents.
    try:
        with _STATE:
            data = _read(_HISTORY)
            row = {"time": datetime.now().astimezone().isoformat(timespec="seconds"),
                   "id": key, "action": action, "status": status}
            for label, version in (("before", before), ("after", after)):
                if isinstance(version, str) and re.fullmatch(r"[0-9a-zA-Z][0-9a-zA-Z_.+(),@~-]{0,95}", version):
                    row[label] = version
            data.append(row)
            atomic_json(_HISTORY, data[-200:])
    except (ValueError, OSError):
        pass  # A log write failure must not trigger a retry of the installation.


def _formula_context(key):
    """Snapshot a single official formula, never a package selected by path."""
    if not isinstance(key, str) or CATALOG.get(key, {}).get("kind") != "formula":
        raise ValueError("Choose a catalog formula")
    brew = _brew()
    if not brew:
        raise RuntimeError("Homebrew is required")
    versions = _receipts(brew, ("formula",), all_versions=True).get(key)
    if not versions:
        raise ValueError("No matching Homebrew Core receipt. Refresh the list.")
    # Standard Homebrew prefixes only. Reject symlinks or foreign receipts
    # instead of deciding ownership by the basename alone.
    rack = Path(brew).parent.parent / "Cellar" / key
    stamps = [_identity(rack)]
    dependency = False
    for version in versions:
        if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9_+.,@~-]{0,127}", version):
            raise ValueError("Invalid Homebrew version")
        path = rack / version / "INSTALL_RECEIPT.json"
        stamp = _identity(path)
        if not path.is_file() or stamp[-1] > 4 * 1024 * 1024:
            raise ValueError("Invalid Homebrew receipt")
        receipt = json.loads(path.read_text(encoding="utf-8"))
        if (not isinstance(receipt, dict) or not isinstance(receipt.get("source"), dict)
                or receipt["source"].get("tap") != "homebrew/core" or stamp != _identity(path)):
            raise ValueError("Unverified Homebrew Core receipt")
        dependency |= receipt.get("installed_on_request") is False
        stamps.append(stamp)
    pinned = key in {x.split("/")[-1] for x in _brew_run([brew, "list", "--formula", "--pinned"], timeout=90).split()}
    dependents = sorted(set(_brew_run([brew, "uses", "--installed", "homebrew/core/" + key], timeout=120).split()))
    commands = run(["/bin/ps", "-axww", "-o", "comm="]).splitlines()
    active = (rack in Path(sys.executable).resolve().parents or
              any(c.strip().casefold().startswith(str(rack).casefold() + os.sep) for c in commands))
    return {"id": key, "version": versions[-1], "versions": versions, "location": str(rack),
            "dependents": dependents, "dependency": dependency, "pinned": pinned, "active": active}, (brew, stamps)


def _formula_review(key):
    data, identity = _formula_context(key)
    ticket = None
    if not (data["active"] or data["pinned"] or data["dependents"] or len(data["versions"]) != 1):
        ticket = secrets.token_urlsafe(24)
        with _STATE:
            while len(_FORMULA_REVIEWS) >= 16:
                _FORMULA_REVIEWS.pop(next(iter(_FORMULA_REVIEWS)))
            _FORMULA_REVIEWS[ticket] = (monotonic(), data.copy(), identity)
    return dict(data, review=ticket)


def _formula_change(action, token, confirmed):
    if confirmed is not True:
        raise ValueError("Review and confirm the formula first")
    with _STATE:
        entry = _FORMULA_REVIEWS.pop(token, None)
    if not entry or monotonic() - entry[0] > 600:
        raise ValueError("Formula review expired")
    _, previous, identity = entry
    key = previous["id"]
    if not _CHANGE.acquire(blocking=False):
        raise RuntimeError("Another Store operation is in progress")
    status, after = "failed", ""
    try:
        # Repeat dependency, pin, version, location and receipt checks after
        # confirmation. Homebrew also checks dependencies during removal.
        data, current = _formula_context(key)
        if data != previous or identity != current:
            raise ValueError("Formula or its dependents changed. Review again.")
        brew = current[0]
        command = "uninstall" if action == "formula_remove" else "reinstall"
        _brew_run([brew, command, "--formula", "homebrew/core/" + key], timeout=3600)
        after = _receipts(brew, ("formula",)).get(key, "")
        if command == "uninstall":
            if after or (Path(data["location"]) / data["version"]).exists():
                raise RuntimeError("Removal was not confirmed. Refresh the installed list.")
        elif not after:
            raise RuntimeError("Homebrew did not confirm reinstallation")
        status = "ok"
        return {"id": key, "status": status, "detail": after or data["version"]}
    finally:
        _CHANGE.release()
        _record(action, key, status, previous["version"], after)



def _verified_receipt(brew, key, expected=None):
    item = CATALOG[key]
    kind = item["kind"]
    versions = _receipts(brew, (kind,), all_versions=True).get(key, [])
    if not versions:
        raise RuntimeError("Homebrew did not confirm installation")
    if expected is not None and expected not in versions:
        raise RuntimeError(f"Expected {expected}, found {', '.join(versions)}. Refresh updates.")
    if "app" in item or "pkg_app" in item:
        # A Caskroom receipt may outlive the application. Never report a
        # missing or unrelated .app as a successful install or upgrade.
        actual = "firefox" if key == "firefox@esr" else key
        apps = _apps()
        if (sum(a["catalog"] == actual for a in apps) != 1
                or any(actual in a["conflicts"] for a in apps)):
            raise RuntimeError("Homebrew registered the package, but its app was not verified in Applications.")
    return expected or versions[-1]


def _packages(action, ids, expected=None, operation=None):
    if operation is not None and (not isinstance(operation, str) or not re.fullmatch("[0-9-]{1,48}", operation)):
        raise ValueError("Invalid Store operation")
    if (not isinstance(ids, list) or not 1 <= len(ids) <= len(CATALOG)
            or any(not isinstance(key, str) or key not in CATALOG for key in ids)
            or len(set(ids)) != len(ids)):
        raise ValueError("Choose distinct catalog packages")
    archives = {key for key in ids if CATALOG[key]["kind"] in ("github", "bundled")}
    if "shifrus" in ids and (action != "download" or len(ids) != 1):
        raise ValueError("Save the Shifrus preview separately in Store.")
    if (archives and action not in ("download", "install")) or (action == "download" and len(archives) != len(ids)):
        raise ValueError("Choose ZIP archives for this operation")
    if expected is not None and (action != "upgrade" or not isinstance(expected, dict) or set(expected) != set(ids)):
        raise ValueError("Select the reviewed updates")
    brew = _brew() if len(archives) != len(ids) else None
    if not brew and not archives:
        raise RuntimeError("Homebrew is required at /opt/homebrew/bin/brew or /usr/local/bin/brew")
    if not _CHANGE.acquire(blocking=False):
        raise RuntimeError("Another Store operation is in progress")
    results = []
    try:
        with _STATE:
            _PROGRESS.update(action=action, current="", total=len(ids), completed=0, stop=False)
            if operation is not None:
                _PROGRESS["operation"] = operation
        inventory = _inventory(brew, strict=not archives) if action not in ("fetch", "download") else {}
        with _STATE:
            if _PROGRESS["stop"]:
                return {"results": [], "stopped": True}
        if action == "upgrade":
            _ignored()  # Fail before a network check if exclusions are unreadable.
        available = _outdated(brew) if action == "upgrade" else {}
        for key in ids:
            with _STATE:
                if _PROGRESS["stop"]:
                    break
                _PROGRESS.update(current=key, completed=len(results))
            item = CATALOG[key]
            status, detail, reason = "ok", "", ""
            before = inventory.get("installed", {}).get(key, "")
            if key in archives:
                if action == "install" and key in inventory["installed"]:
                    status, detail = "skipped", inventory["installed"][key]
                else:
                    try:
                        detail = (author.export_shifrus(item["size"], item["sha256"])
                                  if item["kind"] == "bundled" else author.download(key))
                        status = "downloaded"
                    except author.DownloadsDenied as exc:
                        status, detail, reason = "failed", str(exc), "downloadsDenied"
                    except _ERRORS as exc:
                        status, detail = "failed", str(exc)[-1600:]
            elif not brew or inventory.get("issue"):
                status, detail = "failed", inventory.get("issue") or "Homebrew is required"
            elif action != "fetch" and key in inventory["conflicts"]:
                status, detail = "skipped", "Ambiguous application identity"
            elif action == "install" and key in inventory["missing"]:
                status, detail = "skipped", "Homebrew receipt without an app. Review in Store."
            elif action == "reinstall" and key not in inventory["missing"]:
                status = "skipped"
            elif action == "install" and key in inventory["installed"]:
                status, detail = "skipped", inventory["installed"][key]
            elif action == "upgrade" and (key not in inventory["managed"] or key not in available
                                          or key in _ignored() or
                                          (expected is not None and expected[key] !=
                                           {"current": before, "latest": available[key]})):
                status, detail = "skipped", "Update changed or was ignored. Refresh updates."
            else:
                kind = item["kind"]
                source = "homebrew/cask/" if kind == "cask" else "homebrew/core/"
                try:
                    flags = ["--deps"] if action == "fetch" and kind == "formula" else []
                    # A previous operation in this batch can also upgrade
                    # dependencies. Only apply the user's reviewed transition.
                    if (action == "upgrade" and results and
                            _receipts(brew, (kind,)).get(key) != before):
                        status, detail = "skipped", "Installed version changed. Refresh updates."
                    else:
                        _brew_run([brew, action, "--" + kind, *flags, source + key], timeout=3600)
                        if action != "fetch":
                            detail = _verified_receipt(brew, key, available.get(key))
                except _ERRORS as exc:
                    status, detail = "failed", str(exc)[-1600:]
            results.append({"id": key, "status": status, "detail": detail})
            if reason:
                results[-1]["reason"] = reason
            after = detail if status == "ok" else ""
            _record("download" if key in archives else action, key, status, before, after)
        return {"results": results, "stopped": len(results) != len(ids)}
    finally:
        with _STATE:
            _PROGRESS.clear()
        _CHANGE.release()


def _leftovers(bundle):
    # Exact per-user bundle IDs only. Never infer by app name, prefix, vendor
    # or suffix. Never include group containers, a whole vendor or login data.
    for folder, suffix in (("Preferences", ".plist"), ("Caches", ""),
                           ("Saved Application State", ".savedState"), ("HTTPStorages", ""),
                           ("WebKit", ""), ("Application Support", "")):
        path = _LIBRARY / folder / (bundle + suffix)
        try:
            stamp = _identity(path)
            if path.is_file() != (folder == "Preferences"):
                continue
            if path.is_file() and path.lstat().st_nlink != 1:
                continue
            yield path, stamp
        except (ValueError, OSError):
            continue


def _related(apps, app):
    bundle = app["bundle"].casefold()
    return (bundle == "com.openai.codex" or bool(app["conflicts"]) or
            any(a["id"] != app["id"] and a["bundle"].casefold() == bundle for a in apps))


def _inspect(token):
    apps = _apps()
    app = _find(apps, token)
    if app["protected"]:
        raise ValueError("This application is protected")
    path = Path(app["path"])
    shared = _related(apps, app)
    leftovers = [] if shared else list(_leftovers(app["bundle"]))
    ticket = secrets.token_urlsafe(24)
    with _STATE:
        while len(_REVIEWS) >= 16:
            _REVIEWS.pop(next(iter(_REVIEWS)))
        _REVIEWS[ticket] = (monotonic(), app, _identity(path), leftovers)
    return {"review": ticket, "app": app, "shared": shared,
            "leftovers": [str(p) for p, _ in leftovers]}


def _move(path, stamp):
    if _identity(path) != stamp:
        raise ValueError(f"Item changed: {path}")
    trash(path, stamp[0][-1])


def _remove(review, selected, confirmed):
    if confirmed is not True:
        raise ValueError("Review and confirm removal first")
    with _STATE:
        entry = _REVIEWS.pop(review, None)
    if not entry or monotonic() - entry[0] > 600:
        raise ValueError("Removal preview expired")
    _, app, stamp, leftovers = entry
    if (not isinstance(selected, list)
            or any(type(i) is not int or not 0 <= i < len(leftovers) for i in selected)
            or len(set(selected)) != len(selected)):
        raise ValueError("Invalid selection")
    path = Path(app["path"])
    if not _CHANGE.acquire(blocking=False):
        raise RuntimeError("Another Store operation is in progress")
    status = "failed"
    try:
        # Never kill a process. A running app could recreate or overwrite its data.
        commands = run(["/bin/ps", "-axww", "-o", "comm="]).splitlines()
        if any(c.strip().casefold().startswith(str(path).casefold() + "/") for c in commands):
            raise RuntimeError("Quit the app and its helpers before moving it to Trash.")
        apps = _apps()
        current = _find(apps, app["id"])
        if current["protected"] or (selected and _related(apps, current)):
            raise ValueError("Application or shared data is protected")
        for i in selected:
            candidate, original = leftovers[i]
            if _identity(candidate) != original:
                raise ValueError("Data changed since preview. Refresh and review again.")
        _move(path, stamp)
        errors = []
        for i in selected:
            try:
                _move(*leftovers[i])
            except _ERRORS as exc:
                errors.append(str(exc))
        status = "partial" if errors else "ok"
        return {"moved": 1 + len(selected) - len(errors), "errors": errors}
    finally:
        _CHANGE.release()
        _record("remove", app["catalog"] or "local-app", status, app["version"])


def handle(action, args):
    if action == "ready":
        return bool(_brew())
    if action in ("setup", "tools"):
        return brew_setup.start(action, args, _CPU, _brew)
    if action in ("list", "catalog"):
        brew = _brew()
        inventory = _inventory(brew) if action == "list" else {"brew": bool(brew)}
        try:
            ignored = sorted(_ignored())
        except ValueError:
            ignored = None
        history = [row for row in _read(_HISTORY) if isinstance(row, dict)
                   and isinstance(row.get("id"), str) and (row["id"] in CATALOG or row["id"] == "local-app")
                   and row.get("status") in ("ok", "failed", "skipped", "downloaded", "partial")
                   and row.get("action") in ("install", "upgrade", "fetch", "reinstall", "download",
                                             "formula_remove", "formula_reinstall", "remove")
                   and isinstance(row.get("time"), str)]
        return dict(inventory, catalog=list(CATALOG.values()), github=bool(author.cli()), favorites=_favorites(),
                    architecture=_CPU, macOS=platform.mac_ver()[0], setup=brew_setup.step(_CPU) if not brew else "ready",
                    history=history[::-1], ignored=ignored or [], ignoredIssue=ignored is None)
    if action == "snapshot":
        return _inventory(_brew())
    if action == "ignore":
        return _ignore(args["id"], args["enabled"])
    if action == "reset_ignored" and args.get("confirmed") is True:
        with _STATE:
            try:
                _ignored()
            except ValueError:
                atomic_json(_IGNORED, [])
                return True
            raise ValueError("Update exclusions have changed. Refresh first.")
    if action == "clear_history" and args.get("confirmed") is True:
        with _STATE:
            atomic_json(_HISTORY, [])
        return True
    if action == "favorite":
        return _favorite(args["id"], args["enabled"])
    if action == "updates":
        brew = _brew()
        if not brew:
            raise RuntimeError("Homebrew is required")
        ignored = _ignored()
        installed = _inventory(brew, strict=True)["managed"]
        return {key: {"current": installed[key], "latest": latest}
                for key, latest in _outdated(brew).items() if key in installed and key not in ignored}
    if action in ("install", "upgrade", "fetch"):
        return _packages(action, args["ids"], args.get("expected"), args.get("operation"))
    if action == "download" and args.get("confirmed") is True:
        return _packages(action, args["ids"], operation=args.get("operation"))
    if action == "reinstall" and args.get("confirmed") is True and len(args["ids"]) == 1:
        return _packages(action, args["ids"])
    if action in ("progress", "stop"):
        with _STATE:
            # A late stop or poll from a previous view must not target a new
            # Store queue or an import started through Profiles.
            if args.get("operation") != _PROGRESS.get("operation"):
                return {}
            if action == "stop" and _PROGRESS:
                _PROGRESS["stop"] = True
            return dict(_PROGRESS)
    if action == "apps":
        return _apps()
    if action == "formula_review":
        return _formula_review(args["id"])
    if action in ("formula_remove", "formula_reinstall"):
        return _formula_change(action, args.get("review"), args.get("confirmed"))
    if action in ("open", "reveal"):
        apps = _apps()
        target = _find(apps, args["id"])
        if action == "open" and (target["catalog"] == "shifrus" or "shifrus" in target["conflicts"]):
            if target["catalog"] != "shifrus" or _related(apps, target) or any(
                    "shifrus" in item["conflicts"] for item in apps):
                raise ValueError("Ambiguous Shifrus installation. Refresh the list.")
        (open_path if action == "open" else reveal)(Path(target["path"]))
        return True
    if action == "inspect":
        return _inspect(args["id"])
    if action == "remove":
        return _remove(args.get("review"), args.get("selected"), args.get("confirmed"))
    raise ValueError("Unknown Store action")
