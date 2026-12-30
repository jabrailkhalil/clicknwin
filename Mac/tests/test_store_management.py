"""Homebrew transactions, using a local fake Cellar. No package is executed."""
from pathlib import Path
import json
import plistlib
import tempfile
import unittest
from unittest.mock import patch

from backend import store


class Compatibility(unittest.TestCase):
    def test_device_policy(self):
        cases = [
            ("firefox", (12, 6), "arm64", False, False),
            ("firefox", (15, 0), "i386", False, False),
            ("translate", (13, 3), "x86_64", False, False),
            ("translate", (13, 4), "x86_64", False, True),
            ("rectangle", (13, 5), "arm64", True, False),
            ("rectangle", (14, 0), "x86_64", False, True),
            ("raycast", (15, 7), "x86_64", False, True),
            ("raycast", (26, 1), "x86_64", False, False),
            ("parallels", (15, 0), "x86_64", False, False),
            ("podman", (15, 0), "x86_64", False, False),
            ("podman", (15, 0), "arm64", False, True),
            ("minecraft", (14, 1), "arm64", False, False),
            ("minecraft", (14, 1), "arm64", True, True),
            ("minecraft", (14, 1), "x86_64", False, True),
            ("jellyfin-media-player", (13, 6), "arm64", False, False),
            ("jellyfin-media-player", (14, 0), "arm64", False, True),
            ("onyx", (99, 0), "arm64", True, False),
        ]
        for key, os_version, cpu, rosetta, result in cases:
            with self.subTest(key=key, mac=os_version, cpu=cpu, rosetta=rosetta):
                self.assertEqual(store._compatible(store._ALL_ITEMS[key], os_version, cpu, rosetta), result)

    def test_unknown_profile_and_batch_install_cannot_bypass_device_policy(self):
        with patch.object(store.sys, "platform", "darwin"), patch.object(store, "_CPU", "x86_64"), \
                patch.object(store.platform, "mac_ver", return_value=("13.2.1", (), "")):
            filtered = store._catalog_for_mac(store._ALL_ITEMS)
        with patch.object(store, "CATALOG", filtered), patch.object(store, "run") as run:
            for key in ("translate", "podman", "rectangle", "parallels", "appcleaner"):
                self.assertNotIn(key, filtered)
                self.assertIsNone(store.resolve("brew:" + key))
                self.assertRaises(ValueError, store.handle, "install", {"ids":["tree", key]})
            self.assertIsNone(store.resolve("app:translate"))
            run.assert_not_called()


class Management(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.brew = self.root / "bin/brew"
        self.apps = self.root / "Applications"
        self.apps.mkdir()
        self.rack = self.root / "Cellar/tree"
        self.version = "2.1.0"
        self.target = "2.3.0"
        self.receipt = self.rack / self.version / "INSTALL_RECEIPT.json"
        self.receipt.parent.mkdir(parents=True)
        self.receipt.write_text('{"source":{"tap":"homebrew/core"},"installed_on_request":true}')
        self.pinned = self.running = self.uses = self.other = ""
        self.managed = True
        self.change = True
        self.commands = []
        self.shim = patch.multiple(store, _ROOTS=(self.apps,), _HISTORY=self.root / "journal.json",
                                   _FAVORITES=self.root / "favorites.json", _IGNORED=self.root / "ignored.json",
                                   _FORMULA_REVIEWS={}, _REVIEWS={}, _brew=lambda: str(self.brew),
                                   run=self.run_cli)
        self.shim.start()
        self.addCleanup(self.shim.stop)

    def run_cli(self, argv, timeout=30):
        if argv[0] == "/bin/ps":
            return self.running
        if argv[0] == "/usr/bin/env":
            self.assertIn("HOMEBREW_NO_ANALYTICS=1", argv)
            command = argv[argv.index(str(self.brew)) + 1]
            if command in ("list", "uses", "upgrade", "uninstall"):
                self.assertIn("HOMEBREW_NO_AUTO_UPDATE=1", argv)
            if command in ("install", "upgrade", "reinstall", "uninstall"):
                self.assertIn("HOMEBREW_NO_AUTOREMOVE=1", argv)
                self.assertIn("HOMEBREW_NO_INSTALL_CLEANUP=1", argv)
            argv = argv[argv.index(str(self.brew)):]
        else:
            self.fail("Homebrew must use child-only environment flags")
        self.assertEqual(argv[0], str(self.brew))
        if argv[1] == "list":
            if "--pinned" in argv:
                return self.pinned
            self.assertNotEqual("--versions" in argv, "--full-name" in argv)
            if "--cask" in argv or not self.managed:
                return ""
            return "tree" if "--full-name" in argv else f"tree {self.version} {self.other}".strip()
        if argv[1] == "uses":
            self.assertEqual(argv[2:], ["--installed", "homebrew/core/tree"])
            return self.uses
        if argv[1] == "outdated":
            return json.dumps({"formulae": [{"name": "tree", "current_version": self.target}], "casks": []})
        self.assertIn(argv[1], ("uninstall", "reinstall", "upgrade"))
        self.assertEqual(argv[2:], ["--formula", "homebrew/core/tree"])
        self.commands.append(argv[1])
        if self.change:
            if argv[1] == "uninstall":
                self.receipt.parent.rename(self.root / "old")
                self.managed = False
            else:
                self.version = self.target
        return ""

    def ticket(self):
        return store.handle("formula_review", {"id":"tree"})["review"]

    def commit(self, token, action="formula_remove"):
        return store.handle(action, {"review":token, "confirmed":True})

    def test_scoped_removal_rechecks_and_records(self):
        token = self.ticket()
        self.assertRaises(ValueError, store.handle, "formula_remove", {"review":token})
        self.assertEqual(self.commit(token)["status"], "ok")
        self.assertRaises(ValueError, self.commit, token)
        self.assertEqual(self.commands, ["uninstall"])
        snapshot = store.handle("list", {})
        self.assertNotIn("tree", snapshot["installed"])
        log = snapshot["history"]
        self.assertEqual((log[0]["id"], log[0]["action"], log[0]["before"]),
                         ("tree", "formula_remove", "2.1.0"))
        self.assertNotIn(str(self.root), json.dumps(log))
        self.assertRaises(ValueError, store.handle, "clear_history", {})
        store.handle("clear_history", {"confirmed":True})
        self.assertEqual(store.handle("list", {})["history"], [])

    def test_reinstall_is_distinct_and_versioned(self):
        result = self.commit(self.ticket(), "formula_reinstall")
        self.assertEqual(result["detail"], "2.3.0")
        self.assertEqual(self.commands, ["reinstall"])
        entry = store.handle("list", {})["history"][0]
        self.assertEqual((entry["before"], entry["after"]), ("2.1.0", "2.3.0"))

    def test_block_dependents_pins_running_version_collision(self):
        for name, value in (("pinned", "tree"), ("uses", "another\ntool"),
                            ("running", str(self.rack / "2.1.0/bin/tree"))):
            token = self.ticket()
            setattr(self, name, value)
            self.assertIsNone(self.ticket())
            self.assertRaises(ValueError, self.commit, token)
            setattr(self, name, "")
        self.other = "2.2.0"
        alternate = self.rack / self.other / self.receipt.name
        alternate.parent.mkdir()
        alternate.write_bytes(self.receipt.read_bytes())
        self.assertIsNone(self.ticket())
        self.assertEqual(self.commands, [])

    def test_replaced_foreign_expired_and_forged_receipts(self):
        for key in ("firefox", "beam", "homebrew/core/tree", "--force", "../tree", None):
            self.assertRaises(ValueError, store.handle, "formula_review", {"id":key})
        with patch.object(store, "monotonic", return_value=-1000):
            old = self.ticket()
        self.assertRaises(ValueError, self.commit, old)
        token = self.ticket()
        self.receipt.rename(self.root / "original")
        self.receipt.write_bytes((self.root / "original").read_bytes())
        self.assertRaises(ValueError, self.commit, token)
        self.receipt.write_text('{"source":{"tap":"other/tools"}}')
        self.assertRaises(ValueError, self.ticket)
        self.assertEqual(self.commands, [])

    def test_removal_postcondition_and_failure_journal(self):
        self.change = False
        self.assertRaises(RuntimeError, self.commit, self.ticket())
        self.assertEqual(store.handle("list", {})["history"][0]["status"], "failed")

    def test_upgrade_exact_transition_and_ignored_ids(self):
        expected = store.handle("updates", {})
        payload = {"ids":["tree"], "expected":expected}
        self.assertRaises(ValueError, store.handle, "ignore", {"id":"beam", "enabled":True})
        self.assertEqual(store.handle("ignore", {"id":"tree","enabled":True}), ["tree"])
        self.assertEqual(store.handle("updates", {}), {})
        self.assertEqual(store.handle("upgrade", payload)["results"][0]["status"], "skipped")
        store.handle("ignore", {"id":"tree", "enabled":False})
        self.target = "2.4.0"
        self.assertEqual(store.handle("upgrade", payload)["results"][0]["status"], "skipped")
        self.assertEqual(self.commands, [])
        payload["expected"] = store.handle("updates", {})
        self.change = False
        self.assertEqual(store.handle("upgrade", payload)["results"][0]["status"], "failed")
        self.change = True
        updated = store.handle("upgrade", payload)["results"][0]
        self.assertEqual((updated["status"], updated["detail"]), ("ok", "2.4.0"))

    def test_static_catalog_is_available_before_brew_finishes(self):
        with patch.object(store, "run", side_effect=AssertionError("unexpected command")):
            catalog = store.handle("catalog", {})
        self.assertIn("tree", {item["id"] for item in catalog["catalog"]})
        self.assertNotIn("installed", catalog)
        self.assertEqual(store.handle("snapshot", {})["installed"], {"tree":"2.1.0"})

    def test_bad_store_data_never_blocks_catalog_or_silently_disables_exclusions(self):
        for path in (store._HISTORY, store._FAVORITES, store._IGNORED):
            path.write_bytes(b'["broken"')
        with patch.object(store, "run", side_effect=AssertionError("unexpected command")):
            data = store.handle("catalog", {})
            self.assertTrue(data["catalog"])
            self.assertEqual((data["history"], data["favorites"]), ([], []))
            self.assertTrue(data["ignoredIssue"])
            self.assertRaises(ValueError, store.handle, "updates", {})
            self.assertRaises(ValueError, store.handle, "reset_ignored", {"confirmed":1})
            self.assertEqual(store._IGNORED.read_bytes(), b'["broken"')
            self.assertTrue(store.handle("reset_ignored", {"confirmed":True}))
            self.assertFalse(store.handle("catalog", {})["ignoredIssue"])
            store.handle("ignore", {"id":"tree", "enabled":True})
            self.assertRaises(ValueError, store.handle, "reset_ignored", {"confirmed":True})
            self.assertEqual(store.handle("catalog", {})["ignored"], ["tree"])
        for data in (b'[null]', b'x' * 131073, b'{}'):
            store._IGNORED.write_bytes(data)
            self.assertRaises(ValueError, store.handle, "upgrade", {"ids":["tree"]})
        self.assertEqual(self.commands, [])

    def test_missing_and_conflicting_cask_are_not_reported_as_success(self):
        with patch.object(store, "_receipts", return_value={"firefox":["17"]}):
            self.assertRaises(RuntimeError, store._verified_receipt, self.brew, "firefox")
            info = self.apps / "Firefox.app/Contents/Info.plist"
            info.parent.mkdir(parents=True)
            info.write_bytes(plistlib.dumps({"CFBundleIdentifier":"org.wrong.Firefox"}))
            self.assertRaises(RuntimeError, store._verified_receipt, self.brew, "firefox")
            info.write_bytes(plistlib.dumps({"CFBundleIdentifier":"org.mozilla.firefox"}))
            self.assertEqual(store._verified_receipt(self.brew, "firefox", "17"), "17")
            self.assertRaises(RuntimeError, store._verified_receipt, self.brew, "firefox", "1")
