"""Homebrew setup with a disposable package and no system commands."""
import hashlib
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from backend import brew_setup as setup, store


class BrewSetupTests(unittest.TestCase):
    payload = b"fixture package"
    signer = "1. Developer ID Installer: Homebrew (927JGANW46)"

    def stub(self, obj, name, *args, **kwargs):
        stub = patch.object(obj, name, *args, **kwargs)
        self.addCleanup(stub.stop)
        return stub.start()

    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.stub(tempfile, "tempdir", str(self.root))
        self.stub(setup, "_CLT", self.root / "git")
        self.cpu = self.stub(setup.platform, "machine", return_value="arm64")
        self.mac = self.stub(setup.platform, "mac_ver", return_value=("15.0", (), ""))
        self.stub(store, "_CPU", "arm64")
        self.brew = self.stub(store, "_brew", return_value=None)
        self.quarantine = self.stub(setup, "_quarantine")
        self.run = self.stub(setup, "run", side_effect=self.command)
        self.spec = ("1.2.3", len(self.payload), hashlib.sha256(self.payload).hexdigest())

    def command(self, argv, **kwargs):
        if argv[0] == "/usr/bin/curl":
            self.assertEqual(argv[-1], "https://github.com/Homebrew/brew/releases/download/1.2.3/Homebrew.pkg")
            for flag in ("--proto", "--proto-redir"):
                self.assertEqual(argv[argv.index(flag) + 1], "=https")
            self.assertEqual(argv[argv.index("--max-filesize") + 1], str(len(self.payload)))
            argv[argv.index("--output") + 1].write_bytes(self.payload)
        elif argv[0] == "/usr/sbin/pkgutil":
            self.quarantine.assert_called_once_with(argv[-1])
            self.assertEqual(argv[1], "--check-signature")
            return self.signer
        elif argv[0] == "/usr/sbin/spctl":
            self.assertEqual(argv[1:-1], ["--assess", "--type", "install"])
        elif argv[0] == "/usr/bin/open":
            self.assertEqual(argv[1:-1], ["-b", "com.apple.installer"])
        else:
            self.assertEqual(argv, ["/usr/bin/xcode-select", "--install"])
        return ""

    def prepare(self):
        setup._CLT.touch()
        self.stub(setup, "_MODERN", self.spec)

    def start(self, action="setup"):
        return store.handle(action, {"confirmed": True})

    def commands(self):
        return [call.args[0][0] for call in self.run.call_args_list]

    def test_platform_and_stage(self):
        for version, cpu, spec in [
                ("", "arm64", None), ("13.6", "arm64", None), ("14.0", "arm64", setup._COMPAT),
                ("15.1", "arm64", setup._MODERN), ("15.1", "x86_64", setup._COMPAT),
                ("15.1", "unknown", None)]:
            with self.subTest(version=version, cpu=cpu):
                self.mac.return_value = (version, (), "")
                self.cpu.return_value = cpu
                self.assertEqual(setup.package(cpu), spec)
                self.assertEqual(setup.step(cpu), "tools" if spec else "unsupported")
        self.cpu.return_value = "x86_64"
        self.assertEqual(setup.step("arm64"), "unsupported")
        with self.assertRaises(RuntimeError):
            self.start("tools")
        self.run.assert_not_called()

    def test_explicit_consent_for_each_stage(self):
        for action in ("tools", "setup"):
            for args in ({}, {"confirmed": False}, {"confirmed": 1}, {"confirmed": True, "url": "other"}):
                with self.assertRaises(ValueError):
                    store.handle(action, args)
        with self.assertRaises(RuntimeError):
            self.start()
        self.run.assert_not_called()
        self.assertIs(self.start("tools"), True)
        setup._CLT.touch()
        self.assertEqual(setup.step("arm64"), "installer")
        with self.assertRaises(RuntimeError):
            self.start("tools")
        self.brew.return_value = "/opt/homebrew/bin/brew"
        self.assertTrue(store.handle("ready", {}))
        with self.assertRaises(RuntimeError):
            self.start()
        self.assertEqual(self.commands(), ["/usr/bin/xcode-select"])

    def test_reject_invalid_file_before_any_command(self):
        path = self.root / "Homebrew.pkg"
        for payload in (b"", self.payload + b"x", self.payload.upper()):
            path.write_bytes(payload)
            with self.assertRaises(ValueError):
                setup.verify(path, self.spec)
        path.write_bytes(self.payload)
        os.link(path, self.root / "alias.pkg")
        with self.assertRaises(ValueError):
            setup.verify(path, self.spec)
        self.quarantine.assert_not_called()
        self.run.assert_not_called()

    def test_wrong_signer(self):
        self.prepare()
        for signer in ("Developer ID Installer: Example (1234567890)", "Developer ID Application: Example (927JGANW46)"):
            self.signer = signer
            self.run.reset_mock()
            self.quarantine.reset_mock()
            with self.assertRaises(ValueError):
                self.start()
            self.assertEqual(self.commands(), ["/usr/bin/curl", "/usr/sbin/pkgutil"])
            self.assertFalse(list(self.root.rglob("*.pkg")))

    def test_gatekeeper_denial(self):
        self.prepare()

        def denied(argv, **kwargs):
            if argv[0] == "/usr/sbin/spctl":
                raise RuntimeError("rejected")
            return self.command(argv, **kwargs)

        self.run.side_effect = denied
        with self.assertRaisesRegex(RuntimeError, "rejected"):
            self.start()
        self.assertNotIn("/usr/bin/open", self.commands())
        self.assertFalse(list(self.root.rglob("*.pkg")))

    def test_brew_appears_during_download(self):
        self.prepare()
        self.brew.side_effect = [None, "/opt/homebrew/bin/brew"]
        with self.assertRaises(RuntimeError):
            self.start()
        self.assertNotIn("/usr/bin/open", self.commands())
        self.assertFalse(list(self.root.rglob("*.pkg")))

    def test_verified_package_survives_installer_handoff(self):
        self.prepare()
        self.assertIs(self.start(), True)
        self.assertEqual(self.commands(), ["/usr/bin/curl", "/usr/sbin/pkgutil", "/usr/sbin/spctl", "/usr/bin/open"])
        package = self.run.call_args.args[0][-1]
        self.assertEqual(package.read_bytes(), self.payload)
        self.assertEqual(list(self.root.rglob("*.pkg")), [package])
        self.assertFalse(store.handle("ready", {}))
