"""Homebrew catalog and local, Trash-only Mac app removal.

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
from subprocess import TimeoutExpired
from threading import Lock
from time import monotonic
from xml.parsers.expat import ExpatError

from backend import author
from backend.common import DATA, atomic_json, open_path, reveal, run, trash


def _catalog():
    items = json.loads(Path(__file__).with_name("catalog.json").read_text(encoding="utf-8"))
    catalog = {}
    for item in items:
        key = item["id"]
        if (not re.fullmatch(r"[a-z0-9][a-z0-9+@.-]*", key) or key in catalog
                or item["kind"] not in ("cask", "formula", "github")
                or (item["kind"] == "github") != (key in ("translate", "beam"))):
            raise ValueError(f"Invalid catalog ID: {key}")
        catalog[key] = item
    return catalog


CATALOG = _catalog()
_WINDOWS = {i["windows"].casefold(): i["id"] for i in CATALOG.values() if "windows" in i}
_ALIASES = {"chrome": "google-chrome", "edge": "microsoft-edge", "firefox": "firefox"}
_BUNDLES = {i["bundle"].casefold(): i["id"] for i in CATALOG.values() if "bundle" in i}
_APP_NAMES = {(i.get("app") or i.get("pkg_app") or i["name"] + ".app").casefold(): i["id"]
              for i in CATALOG.values() if i["id"] != "firefox@esr"
              and any(field in i for field in ("app", "pkg_app", "bundle"))}
_ROOTS = (Path.home() / "Applications", Path("/Applications"))
_LIBRARY = Path.home() / "Library"
_FAVORITES = DATA / "store-favorites.json"
_HISTORY = DATA / "store-history.json"
# The Store, profile import and updates share this lock.
_CHANGE = Lock()
_STATE = Lock()
_PROGRESS = {}
_REVIEWS = {}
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
        return name if name in ("translate", "beam") else _ALIASES.get(name)
    if low.startswith("wpfinstall"):
        return _ALIASES.get(low[len("wpfinstall"):])
    if low.startswith("brew:"):
        low = low[5:]
        return low if low in CATALOG else None
    return low if low in CATALOG else _WINDOWS.get(low, _ALIASES.get(low))


def _read(path):
    if path.is_file() and not path.is_symlink() and path.stat().st_size <= 131072:
        data = json.loads(path.read_text(encoding="utf-8"))
        if isinstance(data, list):
            return data
        raise ValueError("Invalid Store data")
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


def _brew():
    choices = ("/opt/homebrew/bin/brew", "/usr/local/bin/brew")
    if platform.machine() == "x86_64":
        choices = choices[::-1]
    return next((p for p in choices if Path(p).is_file() and os.access(p, os.X_OK)), None)


def _short_id(value, kind):
    if isinstance(value, str):
        prefix = "homebrew/cask/" if kind == "cask" else "homebrew/core/"
        key = value.removeprefix(prefix)
        if key in CATALOG and CATALOG[key]["kind"] == kind:
            return key
    return None


def _receipts(brew, kinds=("cask", "formula")):
    managed = {}
    for kind in kinds:
        # brew rejects combining --versions with --full-name. The short
        # version listing alone could misidentify another tap's package.
        lines = run([brew, "list", "--" + kind, "--versions"], timeout=90)
        if not lines:
            continue
        names = run([brew, "list", "--" + kind, "--full-name"], timeout=90)
        official = {_short_id(name, kind) for name in names.split()}
        for line in lines.splitlines():
            parts = line.split()
            if len(parts) >= 2:
                key = _short_id(parts[0], kind)
                if key and key in official:
                    managed[key] = parts[-1][:96]
    return managed


def _outdated(brew):
    result = {}
    data = json.loads(run([brew, "outdated", "--json=v2"], timeout=300))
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
    token = hashlib.sha256(repr((path, stamp, metadata, bundle)).encode()).hexdigest()
    protected = (bundle.lower().startswith("com.apple.") or "clicknwin" in bundle.lower()
                 or re.sub(r"\W", "", path.stem.lower()) == "clicknwin")
    # A quit target in a cask can be shared by multiple releases or apps.
    # In particular, both Codex.app and ChatGPT.app use com.openai.codex.
    by_id = _BUNDLES.get(bundle.casefold())
    by_name = _APP_NAMES.get(path.name.casefold())
    key = by_name
    if protected or (by_id and by_id != by_name) or (by_name and "bundle" in CATALOG[by_name] and by_name != by_id):
        key = None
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


def _record(action, key, status):
    # No paths, subprocess output, package URLs, or user profile contents.
    with _STATE:
        data = _read(_HISTORY)
        data.append({"time": datetime.now().astimezone().isoformat(timespec="seconds"),
                     "id": key, "action": action, "status": status})
        atomic_json(_HISTORY, data[-200:])


def _packages(action, ids):
    if (not isinstance(ids, list) or not 1 <= len(ids) <= len(CATALOG)
            or any(not isinstance(key, str) or key not in CATALOG for key in ids)
            or len(set(ids)) != len(ids)):
        raise ValueError("Choose distinct catalog packages")
    github = {key for key in ids if CATALOG[key]["kind"] == "github"}
    if (github and action not in ("download", "install")) or (action == "download" and len(github) != len(ids)):
        raise ValueError("Select official GitHub releases for ZIP downloads")
    brew = _brew() if len(github) != len(ids) else None
    if not brew and not github:
        raise RuntimeError("Homebrew is required at /opt/homebrew/bin/brew or /usr/local/bin/brew")
    if not _CHANGE.acquire(blocking=False):
        raise RuntimeError("Another Store operation is in progress")
    results = []
    try:
        with _STATE:
            _PROGRESS.update(action=action, current="", total=len(ids), completed=0, stop=False)
        inventory = _inventory(brew, strict=not github) if action != "fetch" else {}
        available = _outdated(brew) if action == "upgrade" else {}
        for key in ids:
            with _STATE:
                if _PROGRESS["stop"]:
                    break
                _PROGRESS.update(current=key, completed=len(results))
            item = CATALOG[key]
            status, detail = "ok", ""
            if key in github:
                if action == "install" and key in inventory["installed"]:
                    status, detail = "skipped", inventory["installed"][key]
                else:
                    try:
                        status, detail = "downloaded", author.download(key)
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
            elif action == "upgrade" and (key not in inventory["managed"] or key not in available):
                status = "skipped"
            else:
                kind = item["kind"]
                source = "homebrew/cask/" if kind == "cask" else "homebrew/core/"
                try:
                    flags = ["--deps"] if action == "fetch" and kind == "formula" else []
                    run([brew, action, "--" + kind, *flags, source + key], timeout=3600)
                    if action != "fetch":
                        receipt = _receipts(brew, (kind,)).get(key)
                        if not receipt:
                            raise RuntimeError("Homebrew did not confirm installation")
                        detail = receipt
                except _ERRORS as exc:
                    status, detail = "failed", str(exc)[-1600:]
            results.append({"id": key, "status": status, "detail": detail})
            try:
                _record("download" if key in github else action, key, status)
            except (ValueError, OSError):
                pass  # Avoid repeating an installer after a log write failure.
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
        return {"moved": 1 + len(selected) - len(errors), "errors": errors}
    finally:
        _CHANGE.release()


def handle(action, args):
    if action == "list":
        inventory = _inventory(_brew())
        history = [row for row in _read(_HISTORY) if isinstance(row, dict)
                   and isinstance(row.get("id"), str) and row["id"] in CATALOG
                   and row.get("status") in ("ok", "failed", "skipped", "downloaded")
                   and row.get("action") in ("install", "upgrade", "fetch", "reinstall", "download")
                   and isinstance(row.get("time"), str)]
        return dict(inventory, catalog=list(CATALOG.values()), github=bool(author.cli()), favorites=_favorites(),
                    history=history[::-1])
    if action == "favorite":
        return _favorite(args["id"], args["enabled"])
    if action == "updates":
        brew = _brew()
        if not brew:
            raise RuntimeError("Homebrew is required")
        installed = _inventory(brew, strict=True)["managed"]
        return {key: {"current": installed[key], "latest": latest}
                for key, latest in _outdated(brew).items() if key in installed}
    if action in ("install", "upgrade", "fetch"):
        return _packages(action, args["ids"])
    if action == "download" and args.get("confirmed") is True:
        return _packages(action, args["ids"])
    if action == "reinstall" and args.get("confirmed") is True and len(args["ids"]) == 1:
        return _packages(action, args["ids"])
    if action in ("progress", "stop"):
        with _STATE:
            if action == "stop" and _PROGRESS:
                _PROGRESS["stop"] = True
            return dict(_PROGRESS)
    if action == "apps":
        return _apps()
    if action in ("open", "reveal"):
        target = _find(_apps(), args["id"])
        (open_path if action == "open" else reveal)(Path(target["path"]))
        return True
    if action == "inspect":
        return _inspect(args["id"])
    if action == "remove":
        return _remove(args.get("review"), args.get("selected"), args.get("confirmed"))
    raise ValueError("Unknown Store action")
