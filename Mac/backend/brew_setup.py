"""Explicit, verified Homebrew bootstrap. Never handle passwords or run a shell."""
import hashlib
import os
from pathlib import Path
import platform
import stat
import tempfile
from threading import Lock

from backend.author import _quarantine
from backend.common import run

# Releases are pinned. The newer package is Apple silicon only, macOS 15+.
_MODERN = ("7.0.24", 166854170, "db76c6a829d564b5cb6bcb3e75d0692f7d5c45080f508526be39ecf43c7a259c")
_COMPAT = ("6.0.22", 147108167, "9d15f67a9478019754efd9c62ef206a6b802caad8be321db553baabd3394454d")
_CLT = Path("/Library/Developer/CommandLineTools/usr/bin/git")
_LOCK = Lock()


def package(cpu):
    version = platform.mac_ver()[0].split(".")[0]
    if (not version.isdigit() or int(version) < 14 or cpu not in {"arm64", "x86_64"}
            or cpu != platform.machine()):
        return None
    return _MODERN if cpu == "arm64" and int(version) >= 15 else _COMPAT


def step(cpu):
    if not package(cpu):
        return "unsupported"
    return "installer" if _CLT.is_file() else "tools"


def verify(path, spec):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size != spec[1]:
        raise ValueError("Invalid Homebrew package size or path")
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    if digest.hexdigest() != spec[2]:
        raise ValueError("Homebrew checksum mismatch")
    _quarantine(path)
    signature = run(["/usr/sbin/pkgutil", "--check-signature", path], timeout=60)
    if "Developer ID Installer:" not in signature or "(927JGANW46)" not in signature:
        raise ValueError("Unexpected Homebrew signer")
    run(["/usr/sbin/spctl", "--assess", "--type", "install", path], timeout=75)


def start(action, args, cpu, installed):
    if args.get("confirmed") is not True or set(args) != {"confirmed"}:
        raise ValueError("Explicit confirmation required")
    if not _LOCK.acquire(blocking=False):
        raise RuntimeError("Installer is already being prepared")
    try:
        if installed():
            raise RuntimeError("Homebrew is already installed")
        stage = step(cpu)
        if stage == "tools" and action == "tools":
            run(["/usr/bin/xcode-select", "--install"])
            return True
        if stage != "installer" or action != "setup":
            raise RuntimeError("Refresh the Store to check requirements")
        spec = package(cpu)
        url = f"https://github.com/Homebrew/brew/releases/download/{spec[0]}/Homebrew.pkg"
        with tempfile.TemporaryDirectory(prefix="cliknwin-brew-") as directory:
            path = Path(directory) / "Homebrew.pkg"
            run(["/usr/bin/curl", "--disable", "--silent", "--show-error", "--fail", "--location",
                 "--max-redirs", "4", "--proto", "=https", "--proto-redir", "=https",
                 "--connect-timeout", "15", "--max-time", "600", "--max-filesize", str(spec[1]),
                 "--output", path, url], timeout=610)
            verify(path, spec)
            if installed():
                raise RuntimeError("Homebrew is already installed")
            # open returns before Installer reads its document. Keep only the verified
            # package in a private OS temporary directory until the system cleans it.
            target = Path(tempfile.mkdtemp(prefix="cliknwin-installer-"))
            pkg = target / path.name
            try:
                os.replace(path, pkg)
                run(["/usr/bin/open", "-b", "com.apple.installer", pkg])
            except Exception:
                pkg.unlink(missing_ok=True)
                target.rmdir()
                raise
            return True
    finally:
        _LOCK.release()
