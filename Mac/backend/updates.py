"""Opt-in notices for the app itself. Only public release metadata is fetched."""
import json
import plistlib
import re
import subprocess
import threading
import time
from functools import lru_cache
from pathlib import Path

from backend.author import architecture
from backend.common import DATA, atomic_json, run

_REPO = "jabrailkhalil/clicknwin"
_PREFS = DATA / "release-check.json"
_DAY = 86400
_LOCK = threading.Lock()
_checking = False
_VERSION = r"(?:0|[1-9][0-9]{0,8})"
_TAG = re.compile(r"(?:macos-)?v(" + r"\.".join([_VERSION] * 3) + ")")
_RESOURCES = Path(__file__).resolve().parents[1]
_INFO = (_RESOURCES.parent / "Info.plist" if _RESOURCES.name == "Resources"
         else _RESOURCES / "native/Info.plist")


def version(tag):
    match = _TAG.fullmatch(tag) if isinstance(tag, str) else None
    return match[1] if match else ""


def numbers(value):
    return tuple(map(int, value.split(".")))


@lru_cache(maxsize=1)
def installed():
    with _INFO.open("rb") as stream:
        value = plistlib.load(stream)["CFBundleShortVersionString"]
    if not version("v" + value):
        raise ValueError("Invalid bundle version")
    return value, architecture()


def select_release(rows, arch):
    """Only uploaded archives for this Mac qualify, including on shared vX.Y.Z tags."""
    expected = f"cliknwin-macOS-{arch}.zip"
    best = ""
    for row in rows:
        if not isinstance(row, dict) or row.get("draft") is not False or row.get("prerelease") is not False:
            continue
        tag = row.get("tag_name")
        value = version(tag)
        assets = row.get("assets")
        if not value or not isinstance(assets, list):
            continue
        if not any(isinstance(asset, dict) and asset.get("name") == expected and
                   asset.get("state") == "uploaded" and type(asset.get("size")) is int and asset["size"] > 0
                   for asset in assets):
            continue
        if not best or numbers(value) > numbers(version(best)):
            best = tag
    return best


def _read():
    try:
        if not _PREFS.is_symlink() and _PREFS.is_file() and _PREFS.stat().st_size <= 4096:
            data = json.loads(_PREFS.read_text(encoding="utf-8"))
            if isinstance(data, dict):
                return data
    except (OSError, ValueError, RecursionError):
        pass
    return {}  # Missing or damaged settings never imply consent.


def _fetch(arch, automatic):
    # Do not use /latest. A newer Windows-only release may hide the Mac release.
    # Never follow a Link header, redirect, or asset URL. Avoid user curl configs.
    best = ""
    deadline = time.monotonic() + 14
    for page in range(1, 11):
        if automatic and _read().get("automatic") is not True:
            raise RuntimeError("Update check disabled")
        remaining = int(deadline - time.monotonic())
        if remaining <= 0:
            raise TimeoutError()
        limit = min(7, remaining)
        response = run(["/usr/bin/curl", "--disable", "--silent", "--fail", "--proto", "=https",
                        "--connect-timeout", "4", "--max-time", str(limit), "--max-filesize", "16777216",
                        "--user-agent", "cliknwin", "--header", "Accept: application/vnd.github+json",
                        "--write-out", "%{http_code}",
                        f"https://api.github.com/repos/{_REPO}/releases?per_page=100&page={page}"],
                       timeout=limit + 1)
        if not response.endswith("200") or len(response) > 16777219:
            raise ValueError("Unexpected release response")
        rows = json.loads(response[:-3])
        if not isinstance(rows, list) or len(rows) > 100 or not all(isinstance(row, dict) for row in rows):
            raise ValueError("Unexpected release list")
        tag = select_release(rows, arch)
        if tag and (not best or numbers(version(tag)) > numbers(version(best))):
            best = tag
        if len(rows) < 100:
            return best
    raise ValueError("Incomplete release list")


def _state(prefs):
    current, arch = installed()
    now = int(time.time())
    last, until = prefs.get("last"), prefs.get("until")
    last = last if type(last) is int and 0 < last <= now + _DAY else 0
    later = type(until) is int and now < until <= now + _DAY
    automatic = prefs.get("automatic") is True
    tag = prefs.get("tag") if prefs.get("arch") == arch else None
    value = version(tag)
    if value:
        status = "available" if numbers(value) > numbers(current) else "current"
    elif tag == "":
        status = "empty"
    else:
        status = "error" if last else "idle"
    # A failed check is still an error. Keep a previously verified newer
    # release accessible, but do not notify or treat it as freshly checked.
    cached = 0
    if status == "error" and prefs.get("arch") == arch:
        known, timestamp = prefs.get("known"), prefs.get("verified")
        previous = version(known)
        if (previous and numbers(previous) > numbers(current)
                and type(timestamp) is int and 0 < timestamp <= last):
            cached, tag, value = timestamp, known, previous
    return {"current": current, "arch": arch, "automatic": automatic, "last": last, "cached": cached,
            "due": automatic and not later and (not last or now - last >= _DAY),
            "status": status, "version": value, "tag": tag if value else "",
            "later": later, "skipped": bool(value and prefs.get("skip") == value)}


def _check(automatic):
    global _checking
    with _LOCK:
        prefs = _read()
        state = _state(prefs)
        if _checking or (automatic and not state["due"]):
            return state
        # Reserve the interval before I/O, including offline attempts and app restarts.
        if state["status"] == "available":
            prefs.update(known=state["tag"], verified=state["last"])
        elif not state["cached"]:
            prefs.pop("known", None)
            prefs.pop("verified", None)
        prefs.update(last=int(time.time()), tag=None, arch=state["arch"])
        atomic_json(_PREFS, prefs)
        _checking = True
    try:
        try:
            tag = _fetch(state["arch"], automatic)
        except (OSError, RuntimeError, ValueError, RecursionError, subprocess.SubprocessError):
            tag = None  # Do not expose command output, response data or proxy details.
        with _LOCK:
            # Re-read in case the user withdrew consent while the check was running.
            prefs = _read()
            prefs["tag"] = tag
            if tag is not None:
                prefs.pop("known", None)
                prefs.pop("verified", None)
            atomic_json(_PREFS, prefs)
            result = _state(prefs)
            result["notify"] = (automatic and result["automatic"] and result["status"] == "available"
                                and not result["later"] and not result["skipped"])
            return result
    finally:
        with _LOCK:
            _checking = False


def handle(action, args):
    if action == "startup":
        return _check(True)
    if action == "check" and args.get("confirmed") is True:
        return _check(False)
    with _LOCK:
        prefs = _read()
        state = _state(prefs)
        if action == "status":
            return state
        if action == "automatic" and type(args.get("enabled")) is bool:
            prefs["automatic"] = args["enabled"]
        elif (action in {"skip", "later", "restore", "open"} and args.get("tag") == state["tag"]
              and (state["status"] == "available" or (action == "open" and state["cached"]))):
            if action == "open":
                # The page is constructed from a validated tag. No remote URL enters open(1).
                run(["/usr/bin/open", f"https://github.com/{_REPO}/releases/tag/" + state["tag"]])
                return True
            prefs["skip"] = state["version"] if action == "skip" else ""
            prefs["until"] = int(time.time()) + _DAY if action == "later" else 0
        else:
            raise ValueError("Invalid update action or release")
        atomic_json(_PREFS, prefs)
        return _state(prefs)
