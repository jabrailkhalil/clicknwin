"""Opt-in Store integration test for an ephemeral GitHub-hosted Mac.

Uses the installed app's isolated Python and backend. Never runs GUI apps,
executes a downloaded ZIP, removes previous installations or uses sudo.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import plistlib
import subprocess
import sys
import time
import zipfile
from unittest.mock import patch

RESOURCES = Path("/Applications/cliknwin.app/Contents/Resources")
FORMULAE = ("tree", "duf", "hyperfine")
CASKS = ("keepingyouawake", "maccy", "rectangle")


def require(ok, message):
    if not ok:
        raise RuntimeError(message)


def guard(author):
    required = {"GITHUB_ACTIONS": "true", "RUNNER_ENVIRONMENT": "github-hosted",
                "GITHUB_REF": "refs/heads/macos"}
    require(sys.platform == "darwin" and all(os.getenv(k) == v for k, v in required.items())
            and os.getenv("GITHUB_REPOSITORY", "").lower() == "jabrailkhalil/clicknwin",
            "Live checks are restricted to the macos branch on a GitHub-hosted Mac.")
    require(sys.flags.isolated and sys.flags.dont_write_bytecode and
            Path(sys.executable).resolve().parent == RESOURCES / "python/bin",
            "Use the installed cliknwin.app Python with -I -B.")
    require(platform.machine() in ("arm64", "x86_64"), "Unexpected Mac architecture")
    require(bool(os.getenv("GH_TOKEN")) == author, "Only the author check should receive GH_TOKEN")


def emit(event, **details):
    print(json.dumps(dict(event=event, **details), ensure_ascii=False), flush=True)


def cli(*args):
    return subprocess.check_output(args, text=True, timeout=60, stdin=subprocess.DEVNULL).strip()


def batch(store, action, ids, expected):
    started = time.monotonic()
    result = store.handle(action, {"ids":ids, "confirmed":True})
    rows = result["results"]
    require(not result["stopped"] and [r["id"] for r in rows] == ids, f"Incomplete {action} queue")
    for row in rows:
        emit(action, package=row["id"], status=row["status"], elapsed=round(time.monotonic() - started, 2))
        require(row["status"] == expected, f"{action} {row['id']} returned {row['status']}: {row['detail']}")
    return rows


def releases(store, author, token):
    # Keep the archives for the lifetime of this fresh runner. They are
    # inspected as data, and never extracted, installed or executed.
    (Path.home() / "Downloads").mkdir(exist_ok=True)
    arch = author.architecture()
    require("GH_TOKEN" not in os.environ, "GitHub credentials must be scoped to gh only")
    run = subprocess.run
    gh = author.cli()
    require(gh, "Missing GitHub CLI")
    for key in ("shifrus", "beam", "translate"):
        local = key == "shifrus"
        spec = author.bundled_release() if local else author._PINNED[key, "universal" if key == "beam" else arch]
        require(spec and key in store.CATALOG, f"Missing {key} release")

        def scoped_run(argv, *args, **kwargs):
            # Run the packaged backend unchanged. Neither xattr, Finder,
            # nor the local archive export should inherit a GitHub token.
            env = dict(kwargs.get("env") or os.environ)
            require("GH_TOKEN" not in env, "Unexpected token inheritance")
            if os.fspath(argv[0]) == gh:
                require(not local, "Bundled preview unexpectedly invoked gh")
                env["GH_TOKEN"] = token
            return run(argv, *args, **dict(kwargs, env=env))

        with patch.object(subprocess, "run", scoped_run):
            row, = batch(store, "download", [key], "downloaded")
        path = Path(row["detail"])
        require(path.parent == Path.home() / "Downloads" and path.name == spec.file and
                not path.is_symlink() and path.stat().st_size == spec.size, "Wrong release path or size")
        with path.open("rb") as stream:
            checksum = hashlib.file_digest(stream, "sha256").hexdigest()
        require(checksum == spec.sha256, "Final ZIP checksum mismatch")
        if local:
            require(path.name == "Shifrus-macos-universal.zip" and spec.version == "1.4.8",
                    "Wrong bundled preview")
            base = "Shifrus.app/Contents/"
            with zipfile.ZipFile(path) as archive:
                info = plistlib.loads(archive.read(base + "Info.plist"))
                require(info.get("CFBundleName") == "Shifrus" and info.get("CFBundleIdentifier") == "dev.clickn.shifrus"
                        and info.get("CFBundleExecutable") == "shifrus"
                        and info.get("CFBundleShortVersionString") == spec.version, "Wrong preview identity")
                with archive.open(base + "MacOS/shifrus") as binary:
                    require(author._architectures(binary.read(1024)) == {0x0100000C, 0x01000007},
                            "Missing universal Mach-O slices")
        marker = cli("/usr/bin/xattr", "-p", "com.apple.quarantine", path)
        require(int(marker.partition(";")[0], 16) & 0x41 == 1, "Missing quarantine")
        emit("verified-archive", package=key, archive=path.name, bytes=spec.size, sha256=checksum,
             quarantine=True, cpu="universal" if local else arch, source="cliknwin" if local else "gh")


def candidates(store, prefix):
    inventory = store.handle("list", {})
    require(inventory["brew"] and not inventory["issue"], "Homebrew inventory failed: " + inventory["issue"])
    used = set(inventory["installed"]) | set(inventory["missing"]) | set(inventory["conflicts"])
    for key in FORMULAE:
        if key in store.CATALOG and key not in used and not any(
                os.path.lexists(prefix / folder / key) for folder in ("Cellar", "bin", "opt")):
            formula = key
            break
    else:
        raise RuntimeError("No unused test formula")
    for key in CASKS:
        if key not in store.CATALOG:
            continue
        item = store.CATALOG[key]
        targets = [prefix / "Caskroom" / key, Path("/Applications") / item["app"],
                   Path.home() / "Applications" / item["app"]]
        if key not in used and not any(os.path.lexists(p) for p in targets):
            return formula, key
    raise RuntimeError("No unused test cask")


def check_arch(path):
    cpus = cli("/usr/bin/lipo", "-archs", path).split()
    require(platform.machine() in cpus, f"Wrong architecture in {path.name}: {cpus}")
    return cpus


def check_formula(store, prefix, key, action):
    review = store.handle("formula_review", {"id":key})
    base = prefix / "Cellar" / key
    require(review["review"] and Path(review["location"]) == base, f"Blocked formula review for {key}")
    executable = prefix / "bin" / key
    require(executable.is_file() and base in executable.resolve().parents, "Unverified formula executable")
    cpus = check_arch(executable)
    emit("formula-reviewed", package=key, version=review["version"], cpu=cpus)
    response = store.handle(action, {"review":review["review"], "confirmed":True})
    require(response["id"] == key and response["status"] == "ok", action + " failed")
    if action == "formula_remove":
        require(not os.path.lexists(executable) and not (base / review["version"]).exists(),
                "Formula is still linked or present")
    emit(action, package=key, status=response["status"])


def check_app(store, key):
    item = store.CATALOG[key]
    path = Path("/Applications") / item["app"]
    apps = [a for a in store.handle("apps", {}) if a["catalog"] == key]
    require(len(apps) == 1 and apps[0]["path"] == str(path) and apps[0]["bundle"] == item["bundle"],
            f"Missing or ambiguous {key} bundle")
    with (path / "Contents/Info.plist").open("rb") as stream:
        props = plistlib.load(stream)
    executable = path / "Contents/MacOS" / props["CFBundleExecutable"]
    require(path in executable.resolve().parents, "Bundle executable escaped its app")
    cpus = check_arch(executable)
    cli("/usr/bin/codesign", "--verify", "--strict", path)
    emit("app-verified", package=key, bundle=apps[0]["bundle"], version=apps[0]["version"],
         cpu=cpus, signature="verified")
    return apps[0]


def check_trash(store, app):
    preview = store.handle("inspect", {"id":app["id"]})
    require(preview["app"] == app, "Bundle changed since the test installed it")
    moved = store.handle("remove", {"review":preview["review"], "selected":[], "confirmed":True})
    require(moved == {"moved":1, "errors":[]} and not os.path.lexists(app["path"]),
            "Could not move the single test app to Trash")
    snapshot = store.handle("snapshot", {})
    key = app["catalog"]
    require(key in snapshot["missing"] and key not in snapshot["installed"],
            "A remaining Caskroom receipt was mistaken for a working app")
    emit("app-moved-to-trash", package=key, moved=moved["moved"], receipt_only=True)


def packages(store, profiles):
    os.environ.update(HOMEBREW_NO_AUTO_UPDATE="1", HOMEBREW_NO_INSTALL_CLEANUP="1",
                      HOMEBREW_NO_AUTOREMOVE="1", HOMEBREW_NO_ANALYTICS="1")
    brew = store._brew()
    require(brew in ("/opt/homebrew/bin/brew", "/usr/local/bin/brew"), "Standard Homebrew prefix required")
    prefix = Path(brew).parent.parent
    formula, cask = candidates(store, prefix)
    ids = [formula, cask]
    emit("fresh-selection", formula=formula, cask=cask)
    batch(store, "install", ids, "ok")
    first = store.handle("list", {})
    for key in ids:
        require(key in first["installed"] and key in first["managed"], f"Missing receipt for {key}")
    app = check_app(store, cask)
    require(first["launchers"].get(cask) == app["id"], "App identity changed")
    batch(store, "install", ids, "skipped")
    profile = profiles.document({}, ids)
    require(profiles.parse(json.dumps(profile).encode())["ids"] == ids, "Profile round trip failed")
    check_formula(store, prefix, formula, "formula_reinstall")
    check_formula(store, prefix, formula, "formula_remove")
    check_trash(store, app)
    batch(store, "reinstall", [cask], "ok")
    check_trash(store, check_app(store, cask))
    final = store.handle("list", {})
    require(not (set(ids) & set(final["installed"])), "Test application still listed as installed")
    actual = {(row["id"], row["action"]) for row in final["history"] if row["status"] == "ok"}
    expected = {(formula, "install"), (formula, "formula_remove"), (formula, "formula_reinstall"),
                (cask, "install"), (cask, "remove"), (cask, "reinstall")}
    require(expected.issubset(actual), "Incomplete Store history")
    emit("history-verified", operations=len(expected), formula_removed=True, cask_in_trash=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--author", action="store_true")
    args = parser.parse_args()
    guard(args.author)
    token = os.environ.pop("GH_TOKEN", None)
    sys.path.insert(0, str(RESOURCES))
    from backend import author, profiles, store
    require(Path(store.__file__).resolve().parent == RESOURCES / "backend", "Wrong backend")
    emit("packaged-backend", macOS=platform.mac_ver()[0], cpu=platform.machine())
    if args.author:
        releases(store, author, token)
    else:
        packages(store, profiles)


if __name__ == "__main__":
    main()
