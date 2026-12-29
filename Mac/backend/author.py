"""Pinned macOS release downloads. No extraction, launch or Gatekeeper changes."""
from dataclasses import dataclass
import hashlib
import json
import os
from pathlib import Path
import platform
import plistlib
import re
import stat
import struct
import tempfile
import time
import uuid
import zipfile

from backend.common import reveal, run


@dataclass(frozen=True)
class Release:
    repo: str
    version: str
    file: str
    size: int
    sha256: str
    executable: str
    bundle: str


_TRANSLATE = dict(repo="jabrailkhalil/clickntranslate", version="1.8.3",
                  executable="ClicknTranslate", bundle="io.github.jabrailkhalil.clickntranslate")
_PINNED = {
    ("translate", "arm64"): Release(
        **_TRANSLATE, file="Click-n-Translate-1.8.3-macos-arm64.zip", size=203353108,
        sha256="3f1f88d6257377e1ff83436827f5d50f027e9da569c40c98c54b96f530f1cd79"),
    ("translate", "x86_64"): Release(
        **_TRANSLATE, file="Click-n-Translate-1.8.3-macos-x86_64.zip", size=246169883,
        sha256="7c2ad0516f2a10294a4ce57dd5ce7682c1b1a5fe4b99169d93502ff970a0aeac"),
    ("beam", "universal"): Release(
        "jabrailkhalil/Softbeam", "1.2.0", "Softbeam-macOS.zip", 1395715,
        "422d0c1e0901d1ed96b1ca8b65cc98c3371532acd3e4e6cb280a326b1cf55cf2",
        "Softbeam", "dev.clickn.softbeam"),
}
_DOWNLOADS = Path.home() / "Downloads"
_CPU = {"arm64": 0x0100000C, "x86_64": 0x01000007}
_Q = "com.apple.quarantine"


def cli():
    return next((p for p in ("/opt/homebrew/bin/gh", "/usr/local/bin/gh")
                 if Path(p).is_file() and os.access(p, os.X_OK)), None)


def architecture():
    arch = platform.machine()
    if arch == "x86_64":
        try:
            if run(["/usr/sbin/sysctl", "-n", "hw.optional.arm64"]) == "1":
                arch = "arm64"  # Intel Python running under Rosetta.
        except (RuntimeError, OSError):
            pass
    if arch not in _CPU:
        raise RuntimeError("Expected an Apple Silicon or Intel Mac")
    return arch


def _metadata(gh, spec):
    tag = "v" + spec.version
    data = json.loads(run([gh, "api", "--hostname", "github.com",
                           f"repos/{spec.repo}/releases/tags/{tag}"], timeout=45))
    if (not isinstance(data, dict) or data.get("tag_name") != tag or data.get("draft") is not False
            or data.get("prerelease") is not False or not isinstance(data.get("assets"), list)):
        raise ValueError("Invalid GitHub release")
    assets = [a for a in data["assets"] if isinstance(a, dict) and a.get("name") == spec.file]
    if (len(assets) != 1 or assets[0].get("state") != "uploaded"
            or assets[0].get("size") != spec.size or assets[0].get("digest") != "sha256:" + spec.sha256):
        raise ValueError("GitHub release asset does not match the pinned ZIP")


def _architectures(header):
    """Read only the CPU fields of thin and universal Mach-O headers."""
    magic = header[:4].hex()
    if magic in ("cffaedfe", "feedfacf") and len(header) >= 32:
        return {struct.unpack_from("<I" if magic == "cffaedfe" else ">I", header, 4)[0]}
    if magic in ("cafebabe", "cafebabf") and len(header) >= 8:
        n = struct.unpack_from(">I", header, 4)[0]
        stride = 20 if magic == "cafebabe" else 32
        if 1 <= n <= 16 and len(header) >= 8 + n * stride:
            return {struct.unpack_from(">I", header, 8 + i * stride)[0] for i in range(n)}
    raise ValueError("Invalid Mach-O header")


def _verify(path, spec, arch):
    s = path.lstat()
    if not stat.S_ISREG(s.st_mode) or s.st_nlink != 1 or s.st_size != spec.size:
        raise ValueError("Unexpected ZIP file or size")
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
        if digest.hexdigest() != spec.sha256:
            raise ValueError("SHA-256 mismatch")
        try:
            with zipfile.ZipFile(stream) as z:
                base = spec.executable + ".app/Contents/"
                info = z.getinfo(base + "Info.plist")
                if info.file_size > 1024 * 1024:
                    raise ValueError("Invalid app metadata")
                props = plistlib.loads(z.read(info))
                if (props.get("CFBundleIdentifier") != spec.bundle
                        or props.get("CFBundleShortVersionString") != spec.version
                        or props.get("CFBundleExecutable") != spec.executable):
                    raise ValueError("Unexpected application in ZIP")
                with z.open(base + "MacOS/" + spec.executable) as binary:
                    if _CPU[arch] not in _architectures(binary.read(1024)):
                        raise ValueError("Application does not support this Mac")
        except (zipfile.BadZipFile, KeyError, plistlib.InvalidFileException) as exc:
            raise ValueError("Invalid macOS archive") from exc
    return s.st_dev, s.st_ino


def _quarantine(path):
    # gh does not always add a download marker. Never strip existing attributes.
    tool = "/usr/bin/xattr"
    if _Q not in run([tool, path]).splitlines():
        value = f"0081;{int(time.time()):08x};ClickNWin;{uuid.uuid4()}"
        run([tool, "-w", _Q, value, path])
    flags = run([tool, "-p", _Q, path]).partition(";")[0]
    if not re.fullmatch(r"[a-fA-F0-9]{4,8}", flags) or int(flags, 16) & 0x41 != 1:
        raise RuntimeError("Cannot confirm macOS download quarantine")


def _folder():
    for part in (*reversed(_DOWNLOADS.parents), _DOWNLOADS):
        if not stat.S_ISDIR(part.lstat().st_mode):
            raise ValueError("Downloads must be a local folder, not a link")
    s = _DOWNLOADS.lstat()
    return s.st_dev, s.st_ino


def download(key):
    gh = cli()
    if not gh:
        raise RuntimeError("GitHub CLI (gh) is required. Install gh and run gh auth login.")
    arch = architecture()
    spec = _PINNED.get((key, "universal" if key == "beam" else arch))
    if not spec:
        raise ValueError("Unknown release")
    os_version = platform.mac_ver()[0]
    if key == "translate" and os_version and tuple(map(int, os_version.split(".")[:2])) < (13, 4):
        raise RuntimeError("Click’n’Translate requires macOS 13.4 or newer")
    folder = _folder()
    _metadata(gh, spec)
    with tempfile.TemporaryDirectory(prefix=".clicknwin-", dir=_DOWNLOADS) as tmp:
        path = Path(tmp) / "download.zip"
        run([gh, "release", "download", "v" + spec.version, "--repo", "github.com/" + spec.repo,
             "--pattern", spec.file, "--output", path], timeout=1800)
        identity = _verify(path, spec, arch)
        _quarantine(path)
        # Hard-link the verified, quarantined inode on the same volume. This
        # publishes the whole file atomically and never replaces an existing item.
        for n in range(1, 101):
            target = _DOWNLOADS / (spec.file if n == 1 else spec.file[:-4] + f" ({n}).zip")
            if _folder() != folder:
                raise ValueError("Downloads folder changed")
            try:
                os.link(path, target, follow_symlinks=False)
                break
            except FileExistsError:
                continue
        else:
            raise FileExistsError("Too many copies in Downloads")
        s = target.lstat()
        if (s.st_dev, s.st_ino) != identity:
            raise ValueError("File changed during download")
    try:
        reveal(target)
    except (RuntimeError, OSError):
        pass  # The ZIP still exists if Finder could not reveal it.
    return str(target)
