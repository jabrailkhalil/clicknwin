"""Mounted volumes and per-application resident memory for the Mac dashboard."""

import json
import os
from pathlib import Path, PurePosixPath
import plistlib
import re
import secrets
import shutil
import subprocess
import threading
import time

from .common import run


_DISKUTIL = "/usr/sbin/diskutil"
_OSASCRIPT = ["/usr/bin/osascript", "-l", "JavaScript", "-e"]
_MONITOR = "/System/Applications/Utilities/Activity Monitor.app"
_lock = threading.Lock()
_checking = threading.Lock()
_choices = {"verify": {}, "quit": {}}
_FAILURES = (OSError, ValueError, RuntimeError, subprocess.SubprocessError)


def _publish(action, rows):
    """Only hand opaque, expiring references to the web view, never commands."""
    expires = time.monotonic() + 300
    available = {}
    for row, identity in rows:
        if identity:
            row["key"] = secrets.token_hex(16)
            available[row["key"]] = (expires, identity)
    with _lock:
        _choices[action] = available
    return [row for row, _ in rows]


def _consume(action, args):
    if (set(args) != {"key", "confirmed"} or args["confirmed"] is not True
            or not isinstance(args["key"], str)):
        raise ValueError("Confirm one item from the current list")
    with _lock:
        entry = _choices[action].pop(args["key"], None)
    if not entry or time.monotonic() > entry[0]:
        raise ValueError("Selection expired. Refresh and select again.")
    return entry[1]


def _mounts():
    yield Path("/")
    try:
        for path in sorted(Path("/Volumes").iterdir()):
            if not path.name.startswith(".") and not path.is_symlink() and path.is_mount():
                yield path
    except OSError:
        return


def _info(path):
    reply = run([_DISKUTIL, "info", "-plist", str(path)], timeout=15)
    result = plistlib.loads(reply.encode("utf-8"))
    if not isinstance(result, dict) or result.get("MountPoint") != str(path):
        raise ValueError("Volume is no longer mounted here")
    return result


def _volume_id(path, info):
    device = info.get("DeviceIdentifier", "")
    volume = info.get("VolumeUUID") or info.get("APFSVolumeUUID") or info.get("DiskUUID")
    if not volume or not isinstance(device, str) or not re.fullmatch(r"disk[0-9]+(?:s[0-9]+)*", device):
        return None
    return (path, device, volume, path.stat().st_dev)


def volumes():
    rows = []
    for path in _mounts():
        try:
            usage = shutil.disk_usage(path)
        except OSError:
            continue
        try:
            info = _info(path)
            identity = _volume_id(path, info)
        except _FAILURES:
            # A network share can have capacity without a diskutil device.
            info, identity = {}, None
        row = dict(name=info.get("VolumeName") or path.name or "/", path=str(path),
                   total=usage.total, free=usage.free, used=usage.used,
                   device=info.get("DeviceIdentifier", ""),
                   format=info.get("FilesystemName") or info.get("FilesystemType", ""),
                   internal=info.get("Internal"), encrypted=bool(info.get("FileVault") or info.get("Encrypted")),
                   readOnly=bool(info.get("ReadOnlyVolume") or info.get("VolumeReadOnly")),
                   smart=info.get("SMARTStatus", ""))
        rows.append((row, identity))
    return _publish("verify", rows)


def verify(args):
    if not _checking.acquire(blocking=False):
        raise ValueError("A volume check is already running")
    try:
        identity = _consume("verify", args)
        path, device, _, _ = identity
        if (path.is_symlink() or not path.is_mount() or
                _volume_id(path, _info(path)) != identity):
            raise ValueError("Volume changed. Refresh the list.")
        return run([_DISKUTIL, "verifyVolume", device], timeout=3600)[-32000:]
    finally:
        _checking.release()


# NSRunningApplication represents a specific application instance. Obtain it
# again inside the final script and compare its launch time, bundle, resolved
# paths and process ID before requesting an ordinary, cancellable quit.
_APPLICATIONS = r"""
ObjC.import('AppKit')
function run(argv) {
    const target = argv.length ? JSON.parse(argv[0]) : null
    const rows = []
    const apps = $.NSWorkspace.sharedWorkspace.runningApplications.js
    for (let i=0; i<apps.length; i++) {
        const app = apps[i]
        if (Number(app.activationPolicy) !== 0 || app.isTerminated) continue
        let row
        try {
            row = {
                pid: Number(app.processIdentifier),
                name: ObjC.unwrap(app.localizedName),
                bundle: ObjC.unwrap(app.bundleIdentifier) || "",
                path: ObjC.unwrap(app.bundleURL.path.stringByResolvingSymlinksInPath),
                exe: ObjC.unwrap(app.executableURL.path.stringByResolvingSymlinksInPath),
                started: Number(app.launchDate.timeIntervalSince1970)
            }
        } catch (e) { continue }
        if (!target) { rows.push(row); continue }
        if (row.pid !== target.pid || row.started !== target.started ||
            row.bundle !== target.bundle || row.path !== target.path ||
            row.exe !== target.exe || row.name !== target.name) continue
        if (!row.started || !row.bundle || /^com\.apple\./i.test(row.bundle) ||
            /clic?knwin/i.test(row.bundle) || app.isTerminated) break
        return JSON.stringify({requested: Boolean(app.terminate)})
    }
    if (target) throw new Error("Application changed. Refresh the list.")
    return JSON.stringify(rows)
}
"""


def _running():
    rows = json.loads(run([*_OSASCRIPT, _APPLICATIONS]))
    if not isinstance(rows, list):
        raise ValueError("Cannot read running applications")
    return rows


def _resident():
    """macOS ps gives RSS in KiB. Only use the current user's main processes."""
    uid = os.getuid()
    result = {}
    for line in run(["/bin/ps", "-ax", "-o", "pid=,uid=,rss="]).splitlines():
        columns = line.split()
        if len(columns) == 3 and all(c.isdigit() for c in columns):
            pid, owner, rss = map(int, columns)
            if owner == uid and pid > 1:
                result[pid] = rss * 1024
    return result


def _ours(record):
    return (record.get("pid") in (os.getpid(), os.getppid()) or
            any(key in str(record.get("bundle")).casefold() for key in ("cliknwin", "clicknwin")) or
            PurePosixPath(record.get("path") or "").name.casefold() in ("cliknwin.app", "clicknwin.app"))


def _closable(record):
    if (_ours(record) or not record.get("started") or not record.get("bundle")
            or record["bundle"].casefold().startswith("com.apple.")):
        return False
    bundle = PurePosixPath(record["path"])
    executable = PurePosixPath(record.get("exe") or "")
    roots = (PurePosixPath("/Applications"), PurePosixPath(str(Path.home())) / "Applications")
    return (bundle.suffix.casefold() == ".app" and ".." not in bundle.parts
            and any(root in bundle.parents for root in roots)
            and executable.parent == bundle / "Contents" / "MacOS")


def memory():
    rows, warning, physical = [], "", 0
    try:
        physical = int(run(["/usr/sbin/sysctl", "-n", "hw.memsize"]))
        resident = _resident()
        for record in _running():
            if (not record.get("path") or not record.get("name") or _ours(record)
                    or record.get("pid") not in resident):
                continue
            row = dict(name=record["name"], path=record["path"], pid=record["pid"],
                       bytes=resident[record["pid"]])
            rows.append((row, record if _closable(record) else None))
    except _FAILURES as error:
        warning = str(error)
    rows.sort(key=lambda pair: -pair[0]["bytes"])
    return dict(physical=physical, apps=_publish("quit", rows), warning=warning)


def request_quit(args):
    target = _consume("quit", args)
    if not _closable(target) or target["pid"] not in _resident() or target not in _running():
        raise ValueError("Application changed. Refresh the list.")
    result = json.loads(run([*_OSASCRIPT, _APPLICATIONS, json.dumps(target)]))
    return bool(isinstance(result, dict) and result.get("requested") is True)


def handle(action, args):
    if action == "list":
        return volumes()
    if action == "verify":
        return verify(args)
    if action == "memory":
        return memory()
    if action == "quit":
        return request_quit(args)
    if action == "monitor":
        return run(["/usr/bin/open", _MONITOR])
    raise ValueError("Unknown storage operation")
