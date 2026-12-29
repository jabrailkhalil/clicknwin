"""User-initiated Finder, media, clipboard and energy utilities."""
import ctypes
import os
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import unicodedata
from pathlib import Path
from urllib.parse import urlsplit

from backend.common import BUNDLES, atomic_write, existing, reveal, run
from backend.profiles import gh_api

_lock = threading.RLock()
_pending = {}
_undo = []
_awake = None
_power = None
_deadlines = {}
_status = {"message": ""}
POWER = {"sleep": "sleep", "restart": "restart", "shutdown": "shut down"}


def _stop(key):
    global _power, _awake
    _deadlines.pop(key, None)
    if key == "power" and _power is not None:
        _power.cancel()
        _power = None
    if key == "awake" and _awake is not None:
        if _awake.poll() is None:
            _awake.terminate()
        _awake = None


def stop():
    with _lock:
        _stop("power")
        _stop("awake")


def _fire(action):
    with _lock:
        if _power is not threading.current_thread():
            return
        _deadlines.pop("power", None)
        try:
            run(["/usr/bin/osascript", "-e", 'tell application "System Events" to ' + POWER[action]])
            _status["message"] = ""
        except Exception as exc:
            _status["message"] = str(exc)


def timer(args):
    global _power, _awake
    key, minutes = args["key"], args["minutes"]
    if sys.platform != "darwin" or key not in ("awake", "power") or type(minutes) is not int or not 0 <= minutes <= 1440:
        raise ValueError("Choose 1–1440 minutes, or 0 to cancel")
    with _lock:
        _stop(key)
        _status["message"] = ""
        if minutes:
            seconds = minutes * 60
            if key == "awake":
                _awake = subprocess.Popen(["/usr/bin/caffeinate", "-di", "-w", str(os.getpid()), "-t", str(seconds)],
                                          stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            else:
                if args["mode"] not in POWER:
                    raise ValueError("Unknown timer")
                _status["mode"] = args["mode"]
                _power = threading.Timer(seconds, _fire, args=(args["mode"],))
                _power.daemon = True
                _power.start()
            _deadlines[key] = time.time() + seconds
        return {**_status, **_deadlines}


def _move(source, dest):
    """Same-volume rename which atomically fails if dest already exists."""
    if sys.platform == "darwin":
        libc = ctypes.CDLL(None, use_errno=True)
        rename = libc.renamex_np
        rename.argtypes = [ctypes.c_char_p, ctypes.c_char_p, ctypes.c_uint]
        if rename(os.fsencode(source), os.fsencode(dest), 0x4):  # RENAME_EXCL
            err = ctypes.get_errno()
            raise OSError(err, os.strerror(err), dest)
    elif sys.platform == "win32":  # Windows refuses to replace an existing target.
        source.rename(dest)
    else:
        raise OSError("Requires macOS")


def _identity(p):
    stat = p.lstat()
    return (stat.st_dev, stat.st_ino, stat.st_mtime_ns, stat.st_size)


def _verify(entries):
    seen = set()
    for src, dst, identity in entries:
        key = unicodedata.normalize("NFC", str(dst)).casefold()
        if (key in seen or dst.exists() or dst.is_symlink() or src.is_symlink()
                or _identity(src) != identity or not dst.parent.is_dir()):
            raise ValueError(f"Changed file or name conflict: {dst.name}")
        seen.add(key)


def plan_moves(args):
    import secrets
    moves = []
    if args.get("extract"):
        folder = existing(args["path"])
        if (folder.is_symlink() or not folder.is_dir() or folder.resolve() in (Path.home(), Path("/"))
                or any(name.casefold().endswith(BUNDLES) for name in folder.resolve().parts)):
            raise ValueError("Choose a subfolder")
        sources = list(folder.iterdir())
    else:
        sources = [existing(x) for x in args["paths"]]
        old, new = args["old"], args["new"]
        if not old or any(ch in old + new for ch in "/\\:\0"):
            raise ValueError("Invalid replacement")
    if len(sources) > 1000 or len(set(sources)) != len(sources):
        raise ValueError("Choose up to 1000 different items")
    for src in sources:
        if (src.is_symlink() or any(p.name.casefold().endswith(BUNDLES) for p in src.resolve().parents)
                or not (src.is_file() or (args.get("extract") and src.is_dir()))):
            raise ValueError(f"Cannot move: {src}")
        if args.get("extract"):
            dst = src.parent.parent / src.name
        else:
            name = src.name.replace(old, new)
            if name == src.name:
                continue
            if name in ("", ".", "..") or len(name.encode("utf-8")) > 255:
                raise ValueError("Invalid target name")
            dst = src.with_name(name)
        moves.append((src, dst, _identity(src)))
    _verify(moves)
    token = secrets.token_hex(16)
    with _lock:
        if len(_pending) >= 12:
            del _pending[next(iter(_pending))]
        _pending[token] = moves
    return {"token": token, "changes": [[str(a), str(b)] for a, b, _ in moves]}


def commit_moves(token=None):
    with _lock:
        moves = _undo[:] if token is None else _pending.pop(token, [])
        if not moves:
            raise ValueError("No current preview")
        _verify(moves)
        if token is not None:
            _undo.clear()
        for src, dst, ident in moves:
            if _identity(src) != ident:
                raise ValueError(f"Changed file: {src}")
            _move(src, dst)
            if token is None:
                _undo.pop(0)
            else:
                _undo.insert(0, (dst, src, _identity(dst)))
        return len(moves)


def executable(name):
    for base in ("/opt/homebrew/bin", "/usr/local/bin"):
        path = Path(base) / name
        if path.is_file() and os.access(path, os.X_OK):
            return str(path)
    raise RuntimeError(f"Install {name} via Store")


def _generate(folder, name, writer):
    dst = folder / name
    if dst.exists() or dst.is_symlink():
        raise FileExistsError(str(dst))
    with tempfile.TemporaryDirectory(dir=folder, prefix=".clicknwin-") as work:
        result = Path(work) / ("output" + dst.suffix)
        writer(result)
        if result.is_symlink() or not result.is_file() or result.stat().st_size == 0:
            raise ValueError("No output file")
        _move(result, dst)
    return str(dst)


def convert(args):
    src = existing(args["path"])
    fmt = args["format"]
    size = int(args.get("size", 0))
    if src.is_symlink() or not 0 <= size <= 16384:
        raise ValueError("Invalid size or path")
    if fmt == "zip":
        command = ["/usr/bin/ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", src]
    elif not src.is_file():
        raise ValueError("Choose a file")
    elif fmt in ("jpg", "png", "heic", "tiff"):
        command = ["/usr/bin/sips", "-s", "format", "jpeg" if fmt == "jpg" else fmt]
        if size:
            command += ["-Z", str(size)]
        command += [src, "--out"]
    else:
        options = {"mp3": ["-vn", "-c:a", "libmp3lame", "-q:a", "2"],
                   "m4a": ["-vn", "-c:a", "aac"], "gif": ["-vf", "fps=12,scale=640:-1"],
                   "frame": ["-frames:v", "1"], "mp4": ["-c:v", "libx264", "-c:a", "aac", "-pix_fmt", "yuv420p"],
                   "mkv": ["-c", "copy"], "ico": ["-vf", "scale=256:256:force_original_aspect_ratio=decrease,pad=256:256:(ow-iw)/2:(oh-ih)/2", "-frames:v", "1"]}
        if fmt not in options:
            raise ValueError("Unknown format")
        command = [executable("ffmpeg"), "-nostdin", "-v", "error", "-n", "-protocol_whitelist",
                   "file,pipe", "-i", src, *options[fmt]]
        if fmt == "mp4" and size:
            command += ["-vf", f"scale={size // 2 * 2}:-2"]
    ext = "jpg" if fmt == "frame" else fmt
    name = src.name + ".zip" if fmt == "zip" else src.stem + ("-frame." if fmt == "frame" else "-export.") + ext
    return _generate(src.parent, name, lambda output: run([*command, output], timeout=3600))


def video(args):
    url = args["url"].strip()
    parsed = urlsplit(url)
    if (parsed.scheme != "https" or parsed.netloc not in
            {"youtube.com", "www.youtube.com", "m.youtube.com", "youtu.be", "music.youtube.com"}):
        raise ValueError("Expected an HTTPS YouTube URL")
    folder = existing(args["folder"])
    if folder.is_symlink() or not folder.is_dir():
        raise ValueError("Choose an output folder")
    name = "Video-" + time.strftime("%Y%m%d-%H%M%S") + ".mp4"
    def download(output):
        run([executable("yt-dlp"), "--ignore-config", "--no-playlist", "--no-overwrites",
             "--ffmpeg-location", executable("ffmpeg"), "--no-progress", "--playlist-end", "1",
             "-f", "bv*[ext=mp4]+ba[ext=m4a]/b[ext=mp4]", "--merge-output-format", "mp4",
             "-o", str(output).replace("%", "%%"), "--", url], timeout=7200)
    return _generate(folder, name, download)


def music(args):
    player = args["player"]
    commands = {"play": "playpause", "previous": "previous track", "next": "next track",
                "status": "", "volume": ""}
    if player not in ("Music", "Spotify") or args["command"] not in commands:
        raise ValueError("Unknown player or command")
    command = commands[args["command"]]
    if args["command"] == "volume":
        volume = int(args["volume"])
        if not 0 <= volume <= 100:
            raise ValueError("Invalid volume")
        command = f"set sound volume to {volume}"
    # A status poll must never launch a player.
    if not command and run(["/usr/bin/osascript", "-e", f'application "{player}" is running']) != "true":
        return ""
    return run(["/usr/bin/osascript", "-e", f'''tell application "{player}"
        {command}
        if player state is stopped then return ""
        return (name of current track) & "  ·  " & (artist of current track) & "  (" & (player state as text) & ")"
        end tell'''], timeout=12)


def check_update():
    import json
    releases = json.loads(gh_api("repos/jabrailkhalil/clicknwin/releases?per_page=50"))
    tags = [r["tag_name"] for r in releases if not r.get("draft") and not r.get("prerelease")
            and re.fullmatch(r"macos-v\d+\.\d+\.\d+", r.get("tag_name", ""))]
    return max(tags, key=lambda x: tuple(map(int, x[7:].split("."))), default="")


def handle(action, args):
    if action == "summary":
        disk = shutil.disk_usage(Path.home())
        return {"platform": platform.mac_ver()[0], "chip": platform.machine(), "total": disk.total,
                "free": disk.free, "undo": bool(_undo), "home": str(Path.home())}
    if action == "saveText":
        path = Path(args["path"])
        if path.suffix.lower() != ".txt":
            raise ValueError("Save as .txt")
        atomic_write(path, args["text"].encode("utf-8"))
        return True
    if action == "plan":
        return plan_moves(args)
    if action == "move":
        if not args.get("token"):
            raise ValueError("Use a preview first")
        return commit_moves(args["token"])
    if action == "undo":
        return commit_moves()
    if action == "convert":
        return convert(args)
    if action == "download":
        return video(args)
    if action == "player":
        return music(args)
    if action == "checkUpdate":
        return check_update()
    if action == "reveal":
        reveal(args["path"])
        return True
    if action == "terminal":
        path = existing(args["path"])
        if not path.is_dir():
            raise ValueError("Choose a folder")
        run(["/usr/bin/open", "-b", "com.apple.Terminal", path])
        return True
    if action == "locks":
        path = existing(args["path"])
        if not path.is_file():
            raise ValueError("Choose a file")
        try:
            return run(["/usr/sbin/lsof", "-nP", "--", path])[:30000]
        except RuntimeError as err:
            if str(err) == "lsof exited with 1":
                return ""
            raise
    if action == "timer":
        return timer(args)
    if action == "status":
        with _lock:
            if _awake is not None and _awake.poll() is not None:
                _stop("awake")
            return {**_status, **_deadlines}
    raise ValueError("Unknown tool")
