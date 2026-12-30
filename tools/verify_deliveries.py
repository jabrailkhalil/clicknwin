"""Verify downloaded desktop, extension and standalone utility archives offline.

Run python tools/verify_deliveries.py PATH with the original assets and checksum
files in PATH/{clicknwin,shifrus,clicknsearch,clicknclean}. Add --docs SHIFRUS_REPO
to verify both projects' local documentation. No downloads or file changes.
"""
import argparse
import hashlib
import io
import json
from pathlib import Path, PureWindowsPath
import plistlib
import re
from zipfile import ZipFile


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as stream:
        h = hashlib.sha256()
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def checksums(directory, expected, manifest="SHA256SUMS.txt"):
    seen = set()
    for line in (directory / manifest).read_text(encoding="utf-8-sig").splitlines():
        match = re.fullmatch(r"([0-9a-fA-F]{64})\s+\*?([^/\\]+)", line)
        require(match is not None, f"Malformed checksum in {directory / manifest}")
        checksum, name = match.groups()
        require(name in expected and name not in seen, f"Unexpected or repeated name {name}")
        require(digest(directory / name) == checksum.lower(), f"Checksum mismatch for {name}")
        seen.add(name)
    require(seen == expected, f"Missing checksums in {directory / manifest}: {expected - seen}")


def checked_names(archive):
    names = archive.namelist()
    require(len(names) == len(set(names)), f"Repeated ZIP entry in {archive.filename}")
    for name in names:
        path = PureWindowsPath(name)
        require(not path.anchor and ".." not in path.parts, f"Invalid ZIP entry {name}")
    require(archive.testzip() is None, f"ZIP integrity error in {archive.filename}")
    return set(names)


def companion_contents(path):
    with ZipFile(path) as archive:
        names = checked_names(archive)
        return {name: archive.read(name) for name in names if not name.endswith("/")}


def verify_docs(root, shield_repo, version, nested_hashes):
    app_repo = Path(__file__).resolve().parents[1]
    pages = list(app_repo.glob("README*.md")) + list(shield_repo.glob("README*.md"))
    pages += [app_repo / "docs" / page for page in
              ("macOS-build.md", "macOS.md", "macOS.ru.md", "platforms.ru.md", "desktop-builds.md")]
    pages.append(shield_repo / "docs/desktop.md")
    for page in pages:
        content = page.read_text(encoding="utf-8")
        for link in re.findall(r'(?:\]\(|(?:src|srcset|href)=")([^\s")]+)', content):
            target = link.split("#")[0]
            if target and "://" not in target and not target.startswith("mailto:"):
                require((page.parent / target).exists(), f"Broken link in {page.name}: {target}")
        if page.parent == app_repo:
            require(f"releases/tag/v{version}" in content, f"Missing version link in {page.name}")
    mac = (app_repo / "docs/macOS-build.md").read_text(encoding="utf-8").lower()
    win = (app_repo / "docs/desktop-builds.md").read_text(encoding="utf-8").lower()
    shield = (shield_repo / "docs/desktop.md").read_text(encoding="utf-8").lower()
    for path in (root / "clicknwin").iterdir():
        if path.suffix in {".zip", ".exe", ".msi"}:
            require(digest(path) in (mac if "macOS" in path.name else win), f"Undocumented hash for {path.name}")
    for path in (root / "shifrus").glob("*.zip"):
        if "Windows" in path.name or "macos" in path.name:
            require(digest(path) in shield, f"Undocumented hash for {path.name}")
    require(all(h in mac for h in nested_hashes), "Missing bundled Shifrus digest")
    print(f"Verified links and checksums in {len(pages)} documents")


def verify(root, docs=None):
    app, shield = root / "clicknwin", root / "shifrus"
    standalone = "Shifrus-macos-universal.zip"
    companion = companion_contents(shield / standalone)
    version = plistlib.loads(companion["Shifrus.app/Contents/Info.plist"])["CFBundleShortVersionString"]
    require(re.fullmatch(r"\d+\.\d+\.\d+", version), "Invalid Shifrus version")
    variants = {name: f"Shifrus-{version}-{name}.zip" for name in ("Windows", "Chrome", "Firefox")}
    checksums(shield, {standalone, *variants.values()})
    for platform, name in variants.items():
        with ZipFile(shield / name) as archive:
            names = checked_names(archive)
            if platform == "Windows":
                require(names == {"Shifrus.exe", "version.txt"}, "Wrong Shifrus Windows contents")
                require(archive.read("version.txt").decode().strip() == version, "Shifrus version mismatch")
            else:
                require("manifest.json" in names, f"Missing extension manifest in {name}")
                require(json.loads(archive.read("manifest.json"))["version"] == version,
                        f"Extension version mismatch in {name}")

    macs = {f"cliknwin-macOS-{arch}.zip" for arch in ("arm64", "x86_64")}
    checksums(app, macs | {"cliknwin-portable.zip", "cliknwin.Search.exe", "cliknwin-setup.msi"})
    with ZipFile(app / "cliknwin-portable.zip") as portable:
        require({"cliknwin.exe", "cliknwin.Search.exe", "portable.txt"} <= checked_names(portable),
                "Incomplete portable package")
        require(portable.read("cliknwin.Search.exe") == (app / "cliknwin.Search.exe").read_bytes(),
                "Portable search differs from the standalone file")

    base = "cliknwin.app/Contents/"
    info_path = Path(__file__).resolve().parents[1] / "Mac/native/Info.plist"
    wanted = plistlib.loads(info_path.read_bytes())["CFBundleShortVersionString"]
    nested_hashes = set()
    for name in sorted(macs):
        with ZipFile(app / name) as archive:
            checked_names(archive)
            info = plistlib.loads(archive.read(base + "Info.plist"))
            require(info["CFBundleShortVersionString"] == wanted, f"Wrong version in {name}")
            require((archive.getinfo(base + "MacOS/cliknwin").external_attr >> 16) & 0o111,
                    f"Missing executable bit in {name}")
            nested = base + "Resources/Extras/" + standalone
            data = archive.read(nested)
            checksum = hashlib.sha256(data).hexdigest()
            nested_hashes.add(checksum)
            require(checksum == archive.read(nested + ".sha256").decode().split()[0],
                    f"Embedded checksum mismatch in {name}")
            require(companion_contents(io.BytesIO(data)) == companion, f"Shifrus files differ in {name}")

    for repo, name, exe in (("clicknsearch", "ClickNSearch", "ClickNSearch.exe"),
                            ("clicknclean", "ClickNClean", "clicknclean.exe")):
        package = name + "-windows-x64.zip"
        checksums(root / repo, {package}, package + ".sha256")
        with ZipFile(root / repo / package) as archive:
            require(checked_names(archive) == {exe}, f"Unexpected contents in {package}")
    if docs is not None:
        verify_docs(root, docs, wanted, nested_hashes)
    print(f"Verified cliknwin {wanted}, both bundled copies of Shifrus {version}, extensions and utilities")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--docs", type=Path, metavar="SHIFRUS_REPO")
    args = parser.parse_args()
    verify(args.directory, args.docs)
