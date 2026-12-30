"""Pinned GitHub releases and a bundled Mac preview. ZIP export only."""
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
import subprocess
import tempfile
import time
import uuid
import zipfile
from xml.parsers.expat import ExpatError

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
    app: str = ""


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
_EXTRAS = Path(__file__).resolve().parents[1] / "Extras"
_SHIFRUS = "Shifrus-macos-universal.zip"
_ZIP_LIMIT = 96 * 1024 * 1024


class DownloadsDenied(PermissionError):
    """The selected archive cannot be saved in the user's Downloads folder."""


def _regular_size(path, limit):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or not 0 < info.st_size <= limit:
        raise ValueError("Invalid bundled archive or checksum")
    return info.st_size


def bundled_release():
    """Absence is normal for source checkouts and builds without Extras."""
    try:
        if not stat.S_ISDIR(_EXTRAS.lstat().st_mode):
            return None
        path, checksum = _EXTRAS / _SHIFRUS, _EXTRAS / (_SHIFRUS + ".sha256")
        size = _regular_size(path, _ZIP_LIMIT)
        _regular_size(checksum, 66)
        with checksum.open("rb") as stream:
            match = re.fullmatch(rb"([0-9a-f]{64})(?:\r?\n)?", stream.read(67))
        if match:
            return Release("", "1.4.8", _SHIFRUS, size, match[1].decode("ascii"),
                           "shifrus", "dev.clickn.shifrus", "Shifrus")
    except (OSError, ValueError):
        pass
    return None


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


def _verify_universal(binary, header, size):
    # Check both actual 64-bit executable slices, not just the fat CPU table.
    if (_architectures(header) != set(_CPU.values()) or size > 256 * 1024 * 1024
            or struct.unpack_from(">I", header, 4)[0] != 2):
        raise ValueError("Expected a universal Intel and Apple Silicon application")
    wide = header[:4].hex() == "cafebabf"
    stride = 32 if wide else 20
    ranges = []
    for offset in (8, 8 + stride):
        cpu, _, start, length = struct.unpack_from(">IIQQ" if wide else ">IIII", header, offset)
        ranges.append((start, length, cpu))
    end = 8 + 2 * stride
    for start, length, cpu in sorted(ranges):
        if start < end or length < 32 or start + length > size:
            raise ValueError("Invalid Mach-O slice range")
        binary.seek(start)
        thin = binary.read(32)
        if (len(thin) != 32 or thin[:4].hex() != "cffaedfe" or _architectures(thin) != {cpu}
                or struct.unpack_from("<I", thin, 12)[0] != 2):
            raise ValueError("Invalid universal executable")
        end = start + length


def _check_members(archive, app):
    names = set()
    for entry in archive.infolist():
        name = entry.filename.rstrip("/")
        if (not name or any(part in ("", ".", "..") for part in name.split("/"))
                or "\\" in name or name.casefold() in names
                or name.split("/", 1)[0] not in (app + ".app", "__MACOSX")
                or stat.S_ISLNK(entry.external_attr >> 16)):
            raise ValueError("Unexpected ZIP entry")
        names.add(name.casefold())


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
                base = (spec.app or spec.executable) + ".app/Contents/"
                if spec.app:
                    _check_members(z, spec.app)
                info = z.getinfo(base + "Info.plist")
                if info.file_size > 1024 * 1024:
                    raise ValueError("Invalid app metadata")
                props = plistlib.loads(z.read(info))
                if (not isinstance(props, dict) or props.get("CFBundleIdentifier") != spec.bundle
                        or props.get("CFBundleShortVersionString") != spec.version
                        or (spec.app and (props.get("CFBundleName") != spec.app
                                         or props.get("CFBundlePackageType") != "APPL"))
                        or props.get("CFBundleExecutable") != spec.executable):
                    raise ValueError("Unexpected application in ZIP")
                exe = z.getinfo(base + "MacOS/" + spec.executable)
                with z.open(exe) as binary:
                    header = binary.read(1024)
                    if spec.app:
                        _verify_universal(binary, header, exe.file_size)
                    elif _CPU[arch] not in _architectures(header):
                        raise ValueError("Application does not support this Mac")
        except (zipfile.BadZipFile, KeyError, plistlib.InvalidFileException, ExpatError,
                struct.error, OverflowError, RecursionError) as exc:
            raise ValueError("Invalid macOS archive") from exc
    return s.st_dev, s.st_ino


def _quarantine(path):
    # gh does not always add a download marker. Never strip existing attributes.
    tool = "/usr/bin/xattr"
    if _Q not in run([tool, path]).splitlines():
        value = f"0081;{int(time.time()):08x};cliknwin;{uuid.uuid4()}"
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
    def fetch(path):
        # Check the destination before asking GitHub for release metadata.
        _metadata(gh, spec)
        run([gh, "release", "download", "v" + spec.version, "--repo", "github.com/" + spec.repo,
             "--pattern", spec.file, "--output", path], timeout=1800)

    return _publish(spec, arch, fetch)


def export_shifrus(expected_size, expected_sha256):
    spec = bundled_release()
    if not spec or (spec.size, spec.sha256) != (expected_size, expected_sha256):
        raise ValueError("The bundled Shifrus ZIP has changed or is unavailable.")
    version = platform.mac_ver()[0]
    if not version or int(version.split(".")[0]) < 13:
        raise RuntimeError("Shifrus preview requires macOS 13 or later")

    def copy(path):
        with (_EXTRAS / spec.file).open("rb") as src, path.open("xb") as dst:
            remaining = spec.size
            while remaining:
                data = src.read(min(remaining, 1024 * 1024))
                if not data:
                    raise ValueError("Incomplete Shifrus ZIP")
                dst.write(data)
                remaining -= len(data)
            if src.read(1):
                raise ValueError("Shifrus ZIP size changed")

    return _publish(spec, "universal", copy)


def _publish(spec, arch, acquire):
    try:
        folder = _folder()
        temporary = tempfile.TemporaryDirectory(prefix=".cliknwin-", dir=_DOWNLOADS)
    except PermissionError as exc:
        raise DownloadsDenied("Cannot write to Downloads") from exc
    with temporary as tmp:
        path = Path(tmp) / "download.zip"
        acquire(path)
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
            except PermissionError as exc:
                raise DownloadsDenied("Cannot publish ZIP in Downloads") from exc
        else:
            raise FileExistsError("Too many copies in Downloads")
        s = target.lstat()
        if (s.st_dev, s.st_ino) != identity:
            raise ValueError("File changed during download")
    try:
        reveal(target)
    except (RuntimeError, OSError, subprocess.SubprocessError):
        pass  # The ZIP still exists if Finder could not reveal it.
    return str(target)
