"""The local Shifrus ZIP can be saved only by an explicit Store action."""
import hashlib
import json
from pathlib import Path
import plistlib
import struct
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from backend import author, profiles, store


def universal():
    cpus = (0x01000007, 0x0100000C)
    header = struct.pack(">II", 0xCAFEBABE, 2)
    table = b"".join(struct.pack(">IIIII", cpu, 0, 4096 * i, 32, 12) for i, cpu in enumerate(cpus, 1))
    result = header + table
    for i, cpu in enumerate(cpus, 1):
        result = result.ljust(4096 * i, b"\0") + struct.pack("<IIII", 0xFEEDFACF, cpu, 0, 2) + bytes(16)
    return result


class ShifrusPreview(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.downloads, self.extras = self.root / "Downloads", self.root / "Extras"
        self.downloads.mkdir()
        self.extras.mkdir()
        self.archive = self.extras / "Shifrus-macos-universal.zip"
        self.checksum = self.archive.with_suffix(".zip.sha256")
        for module, name, value in ((author, "_DOWNLOADS", self.downloads), (author, "_EXTRAS", self.extras),
                                    (store, "_HISTORY", self.root / "history.json")):
            p = patch.object(module, name, value)
            p.start()
            self.addCleanup(p.stop)
        self.mock(author.platform, "mac_ver", return_value=("13.0", (), ""))
        self.mock(author, "cli", side_effect=AssertionError("Unexpected GitHub CLI lookup"))
        self.mock(author, "run", side_effect=AssertionError("Unexpected command"))
        self.mock(store, "_brew", side_effect=AssertionError("Unexpected Homebrew lookup"))
        self.mock(store, "run", side_effect=AssertionError("Unexpected command"))
        self.quarantine = self.mock(author, "_quarantine")
        self.reveal = self.mock(author, "reveal")

    def mock(self, module, name, **options):
        p = patch.object(module, name, **options)
        self.addCleanup(p.stop)
        return p.start()

    def fixture(self, binary=None, extra="", **options):
        props = {"CFBundleName": "Shifrus", "CFBundlePackageType": "APPL",
                 "CFBundleIdentifier": "dev.clickn.shifrus", "CFBundleExecutable": "shifrus",
                 "CFBundleShortVersionString": "1.4.8", **options}
        base = "Shifrus.app/Contents/"
        with zipfile.ZipFile(self.archive, "w", compression=zipfile.ZIP_DEFLATED) as z:
            z.writestr(base + "Info.plist", plistlib.dumps(props))
            z.writestr(base + "MacOS/shifrus", universal() if binary is None else binary)
            z.writestr("__MACOSX/._Shifrus.app", b"resource metadata")
            if extra:
                z.writestr(extra, b"extra")
        self.checksum.write_text(hashlib.sha256(self.archive.read_bytes()).hexdigest() + "\n", encoding="ascii")
        return store._catalog()

    def test_absence_or_invalid_checksum_hides_preview(self):
        self.assertNotIn("shifrus", store._catalog())
        self.fixture()
        self.checksum.unlink()
        self.assertNotIn("shifrus", store._catalog())
        for text in ("", "f" * 63, "Z" * 64, "f" * 64 + "  archive.zip", "a" * 67):
            self.checksum.write_text(text)
            self.assertNotIn("shifrus", store._catalog())

    def test_download_is_local_confirmed_and_does_not_replace_an_existing_copy(self):
        catalog = self.fixture()
        self.assertEqual(next(iter(catalog)), "shifrus")
        self.assertEqual(catalog["shifrus"]["app"], "Shifrus.app")
        self.assertFalse(store._compatible(catalog["shifrus"], (12, 9), "arm64", False))
        self.assertTrue(store._compatible(catalog["shifrus"], (13, 0), "x86_64", False))
        old = self.downloads / self.archive.name
        old.write_bytes(b"keep")
        with patch.object(store, "CATALOG", catalog):
            result = store.handle("download", {"ids": ["shifrus"], "confirmed": True})
        row, = result["results"]
        self.assertEqual(row["status"], "downloaded", row["detail"])
        target = Path(row["detail"])
        self.assertEqual(target.name, "Shifrus-macos-universal (2).zip")
        self.assertEqual(target.read_bytes(), self.archive.read_bytes())
        self.assertEqual(old.read_bytes(), b"keep")
        self.quarantine.assert_called_once()
        self.reveal.assert_called_once_with(target)
        self.assertEqual(json.loads(store._HISTORY.read_text())[0]["id"], "shifrus")

    def test_block_bulk_and_profile_operations_before_processing_other_items(self):
        catalog = self.fixture()
        with patch.object(store, "CATALOG", catalog):
            for action in ("install", "upgrade", "fetch", "reinstall", "download"):
                with self.assertRaises(ValueError):
                    store.handle(action, {"ids": ["shifrus"]})
                with self.assertRaises(ValueError):
                    store.handle(action, {"ids": ["beam", "shifrus"], "confirmed": True})
            for action in ("install", "upgrade", "fetch", "reinstall"):
                with self.assertRaises(ValueError):
                    store.handle(action, {"ids": ["shifrus"], "confirmed": True})
            with self.assertRaises(ValueError):
                store.handle("ignore", {"id": "shifrus", "enabled": True})
            choices = ["app:shifrus", "brew:shifrus", "winutil:shifrus"]
            payload = profiles.parse(json.dumps({"clicknwin": 3, "choices": choices}).encode())
            self.assertEqual(payload, {"ids": [], "values": {}, "skipped": choices})
            with self.assertRaises(ValueError):
                profiles.apply_profile({}, ["shifrus"])
        self.quarantine.assert_not_called()
        self.assertEqual(list(self.downloads.iterdir()), [])

    def test_reject_tampering_and_missing_quarantine(self):
        catalog = self.fixture()
        request = {"ids": ["shifrus"], "confirmed": True}
        with patch.object(store, "CATALOG", catalog):
            original = self.archive.read_bytes()
            self.archive.write_bytes(b"X" + original[1:])
            self.assertEqual(store.handle("download", request)["results"][0]["status"], "failed")
            self.checksum.write_text(hashlib.sha256(self.archive.read_bytes()).hexdigest())
            self.assertEqual(store.handle("download", request)["results"][0]["status"], "failed")
            self.archive.write_bytes(original)
            self.checksum.write_text(hashlib.sha256(original).hexdigest())
            with patch.object(author.platform, "mac_ver", return_value=("12.7", (), "")):
                self.assertEqual(store.handle("download", request)["results"][0]["status"], "failed")
            self.quarantine.assert_not_called()
            self.quarantine.side_effect = RuntimeError("no xattr")
            self.assertEqual(store.handle("download", request)["results"][0]["status"], "failed")
        self.reveal.assert_not_called()
        self.assertEqual(list(self.downloads.iterdir()), [])

    def test_reject_wrong_bundle_and_macho_even_with_matching_hash(self):
        for options in ({"CFBundleName": "Other"}, {"CFBundleExecutable": "Shifrus"},
                        {"CFBundleIdentifier": "dev.other"}, {"CFBundleShortVersionString": "1.4.7"},
                        {"CFBundlePackageType": "BNDL"}, {"binary": universal()[-32:]},
                        {"binary": universal()[:-32] + bytes(32)}, {"binary": universal()[:48]},
                        {"extra": "Shifrus.app/../x"}, {"extra": "Other.app/Contents/Info.plist"},
                        {"extra": "Shifrus.app/Contents/INFO.PLIST"}):
            with self.subTest(key=next(iter(options))), patch.object(store, "CATALOG", self.fixture(**options)):
                row, = store.handle("download", {"ids": ["shifrus"], "confirmed": True})["results"]
                self.assertEqual(row["status"], "failed")
        self.quarantine.assert_not_called()
        self.assertEqual(list(self.downloads.iterdir()), [])
