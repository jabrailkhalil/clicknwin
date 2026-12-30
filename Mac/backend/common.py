"""Small OS adapters. Paths never become shell or script source."""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

# These are directories to POSIX tools but single documents to Finder.
BUNDLES = (".app", ".framework", ".bundle", ".photoslibrary", ".backupbundle",
           ".sparsebundle", ".plugin", ".kext", ".mailbundle", ".logicx",
           ".pages", ".numbers", ".key", ".rtfd", ".band", ".fcpbundle",
           ".xcodeproj", ".xcworkspace", ".playground", ".playgroundbook",
           ".musiclibrary", ".tvlibrary", ".logic", ".fcpevent", ".fcpproject",
           ".xcarchive", ".xcframework", ".xctest", ".swiftpm", ".dsym",
           ".prefpane", ".saver", ".xpc", ".mbox",
           ".imovielibrary", ".photolibrary", ".aplibrary", ".vmwarevm", ".pvm",
           ".utm", ".appex", ".qlgenerator", ".pkg", ".wdgt", ".scptd", ".workflow")

_support = Path.home() / "Library/Application Support"
# Keep prior profiles, undo snapshots and package history in place.
DATA = ((_support / "ClickNWin" if (_support / "ClickNWin").is_dir() else _support / "cliknwin")
        if sys.platform == "darwin" else Path(tempfile.gettempdir()) / "cliknwin-test")
if DATA.is_symlink():
    raise RuntimeError("Unsafe application data directory")
DATA.mkdir(mode=0o700, parents=True, exist_ok=True)


def run(argv, timeout=30):
    if sys.platform != "darwin":
        raise RuntimeError("This operation requires macOS")
    proc = subprocess.run([os.fspath(a) for a in argv], stdin=subprocess.DEVNULL,
                          capture_output=True, encoding="utf-8", errors="replace", timeout=timeout)
    if proc.returncode:
        raise RuntimeError((proc.stderr or proc.stdout).strip()[-2000:] or
                           f"{Path(argv[0]).name} exited with {proc.returncode}")
    return proc.stdout.strip()


def atomic_write(path, data):
    dest = Path(path)
    if not dest.is_absolute() or dest.is_symlink() or (dest.exists() and not dest.is_file()):
        raise ValueError(f"Invalid output file: {dest}")
    fd, temp = tempfile.mkstemp(prefix=".cnw-", dir=dest.parent)
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(temp, dest)
    finally:
        Path(temp).unlink(missing_ok=True)


def atomic_json(path, value):
    atomic_write(path, json.dumps(value, indent=2, ensure_ascii=False).encode("utf-8"))


def existing(path):
    item = Path(path)
    if not item.is_absolute() or not item.exists():
        raise FileNotFoundError(str(item))
    return item


def reveal(path):
    run(["/usr/bin/open", "-R", existing(path)])


def open_path(path):
    run(["/usr/bin/open", existing(path)])


# NSFileManager chooses the appropriate volume's Trash. It refuses to delete
# when the volume does not support trashing. No fallback to permanent removal.
_TRASH = """
ObjC.import('Foundation')
function run(argv) {
    const fm = $.NSFileManager.defaultManager
    const checked = new Set()
    return JSON.stringify(JSON.parse(argv[0]).map(function (row) {
        try {
            const ref = $.NSURL.fileURLWithPath(row[0]).fileReferenceURL
            const path = ref.filePathURL.path
            const attrs = fm.attributesOfItemAtPathError(path, null)
            if (!attrs || ObjC.unwrap(path) !== row[0] ||
                ObjC.unwrap(attrs.objectForKey($.NSFileSystemNumber).stringValue) !== row[1] ||
                ObjC.unwrap(attrs.objectForKey($.NSFileSystemFileNumber).stringValue) !== row[2]) {
                return "File changed"
            }
            const error = Ref()
            let parent = ref.filePathURL.URLByDeletingLastPathComponent
            while (ObjC.unwrap(parent.path) !== "/" && !checked.has(ObjC.unwrap(parent.path))) {
                const isPackage = Ref()
                if (!parent.getResourceValueForKeyError(isPackage, $.NSURLIsPackageKey, error)
                    || ObjC.unwrap(isPackage[0])) return "Inside a Finder package or unreadable folder"
                checked.add(ObjC.unwrap(parent.path))
                parent = parent.URLByDeletingLastPathComponent
            }
            if (!fm.trashItemAtURLResultingItemURLError(ref, null, error)) {
                return ObjC.unwrap(error[0].localizedDescription) || "Trash unavailable"
            }
            return ""
        } catch (e) { return String(e) }
    }))
}
"""


def _trash_entry(path, expected):
    item = existing(path)
    home = Path.home().resolve()
    target = item.resolve(strict=True)
    if (item.is_symlink() or item.is_mount() or target == home or target in home.parents or
            any(p.name.casefold().endswith(BUNDLES) for p in target.parents) or
            target in {Path("/Applications"), Path("/Users"), Path("/Library"), home / "Library"} or
            target.parts[1:2] in {("System",), ("bin",), ("sbin",), ("usr",)}):
        raise ValueError(f"Protected path: {item}")
    stat = item.lstat()
    if expected is not None and (stat.st_dev, stat.st_ino) != tuple(expected):
        raise ValueError(f"File changed: {item}")
    return [str(target), str(stat.st_dev), str(stat.st_ino)]


def trash_many(paths):
    results = [""] * len(paths)
    offset = 0
    while offset < len(paths):
        indices, entries = [], []
        size = 0
        while offset < len(paths) and size < 48000 and len(indices) < 100:
            i = offset
            offset += 1
            try:
                entry = _trash_entry(*paths[i])
                size += len(json.dumps(entry))
                entries.append(entry)
                indices.append(i)
            except (OSError, ValueError, RuntimeError) as exc:
                results[i] = str(exc)
        if not indices:
            continue
        try:
            errors = json.loads(run(["/usr/bin/osascript", "-l", "JavaScript", "-e", _TRASH,
                                     json.dumps(entries)], timeout=120))
            if not isinstance(errors, list) or len(errors) != len(indices):
                raise ValueError("Unexpected response from Trash")
        except (ValueError, RuntimeError, subprocess.SubprocessError, OSError) as exc:
            errors = [str(exc)] * len(indices)
        for i, error in zip(indices, errors):
            results[i] = error
    return results


def trash(path, expected=None):
    error = trash_many([(path, expected)])[0]
    if error:
        raise RuntimeError(error)
