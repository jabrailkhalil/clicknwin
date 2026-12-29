"""Run with python -m unittest discover -s tests -p test_store.py.

All command, plist, history and Trash fixtures are local and disposable.
"""
import json
from pathlib import Path
import plistlib
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from backend import store


class StoreTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.apps = self.root / "Applications"
        self.lib = self.root / "Library"
        self.apps.mkdir()
        self.lib.mkdir()
        stubs = patch.multiple(store, _ROOTS=(self.apps,), _LIBRARY=self.lib,
                               _HISTORY=self.root / "history.json", _REVIEWS={},
                               _FAVORITES=self.root / "stars.json")
        stubs.start()
        self.addCleanup(stubs.stop)
        self.brew = self.stub("_brew", return_value="/opt/homebrew/bin/brew")
        self.run = self.stub("run", return_value="")
        self.trash = self.stub("trash")

    def stub(self, name, **options):
        stub = patch.object(store, name, **options)
        self.addCleanup(stub.stop)
        return stub.start()

    def bundle(self, name="Test", identifier="org.example.mac"):
        app = self.apps / (name + ".app")
        info = app / "Contents" / "Info.plist"
        info.parent.mkdir(parents=True)
        record = {"CFBundleIdentifier": identifier, "CFBundleShortVersionString": "1.5"}
        info.write_bytes(plistlib.dumps(record, fmt=plistlib.FMT_BINARY))
        return app, info

    def inspect(self):
        return store.handle("inspect", {"id": store.handle("apps", {})[0]["id"]})

    def remove(self, preview, *indices):
        return store.handle("remove", dict(review=preview["review"],
                                            selected=list(indices), confirmed=True))

    def test_profile_identity(self):
        for token in ("chrome", "app:chrome", "package:Google.Chrome", "catalog:Google.Chrome",
                      "WPFInstallchrome", "brew:google-chrome"):
            self.assertEqual(store.resolve(token), "google-chrome")
        self.assertEqual(store.resolve("msstore:9NKSQGP7F2NH"), "whatsapp")
        self.assertEqual(store.resolve("package:GitHub.cli"), "gh")
        for token in ("app:cent", "app:beam", "app:translate", "app:rgb", "package:node",
                      "brew:app:chrome", "wrong/github", "--help", "", "GitHub.Desktop", None):
            self.assertIsNone(store.resolve(token))
        winget = Path(store.__file__).resolve().parents[2] / "Source/Libraries/WinUtilApps.tsv"
        if winget.is_file():
            known = {l.split("\t")[0] for l in winget.read_text(encoding="utf-8-sig").splitlines()}
            for item in store.CATALOG.values():
                if "windows" in item:
                    self.assertIn(item["windows"], known)
                    self.assertEqual(store.resolve(item["windows"]), item["id"])

    def test_all_or_nothing_validation(self):
        for ids in (["firefox", "--help"], ["gh", "gh"], ["other/tap/firefox"],
                    ["chrome"], [], "gh", [None], [["gh"]]):
            with self.assertRaises(ValueError):
                store.handle("install", {"ids": ids})
        self.run.assert_not_called()

    def test_no_brew_still_finds_bundles(self):
        self.brew.return_value = None
        self.bundle("Firefox", "org.mozilla.firefox")
        self.bundle("Google Chrome", "org.example.other")
        inventory = store.handle("list", {})
        self.assertFalse(inventory["brew"])
        self.assertEqual(inventory["installed"], {"firefox": "1.5"})
        self.assertIn("google-chrome", inventory["conflicts"])
        with self.assertRaises(RuntimeError):
            store.handle("install", dict(ids=["gh"]))
        self.run.assert_not_called()

    def test_two_selective_installs_and_history(self):
        self.bundle("Firefox", "org.mozilla.firefox")
        commands = []

        def brew(args, timeout):
            if args[1] == "list":
                self.assertNotEqual("--versions" in args, "--full-name" in args)
                if "--full-name" in args:
                    return "gh\nother/tap/ffmpeg" if "--formula" in args else "firefox"
                return "gh 2.0\nother/tap/ffmpeg 3" if "--formula" in args else "homebrew/cask/firefox 18"
            commands.append(args[1:])
            if args[-1].endswith("obs"):
                raise RuntimeError("/private/secret/example")

        self.run.side_effect = brew
        result = store.handle("install", {"ids": ["firefox", "obs", "ffmpeg"]})
        self.assertEqual([x["status"] for x in result["results"]], ["skipped", "failed", "failed"])
        self.assertEqual(commands, [["install", "--cask", "homebrew/cask/obs"],
                                    ["install", "--formula", "homebrew/core/ffmpeg"]])
        self.assertNotIn("secret", store._HISTORY.read_text())
        self.assertIn("failed", store._HISTORY.read_text())

    def test_preload_and_cooperative_stop(self):
        def stop(args, timeout):
            self.assertEqual(args[1:], ["fetch", "--formula", "--deps", "homebrew/core/gh"])
            self.assertEqual(store.handle("progress", {})["current"], "gh")
            with self.assertRaises(RuntimeError):
                store.handle("install", {"ids": ["gh"]})
            store.handle("stop", {})

        self.run.side_effect = stop
        result = store.handle("fetch", {"ids": ["gh", "node"]})
        self.assertTrue(result["stopped"])
        self.assertEqual(store.handle("progress", {}), {})
        self.assertEqual(self.run.call_count, 1)

    def test_upgrade_exact_catalog_and_kind(self):
        self.bundle("Firefox", "org.mozilla.firefox")
        commands = []

        def brew(args, timeout):
            if args[1] == "list":
                return "gh 1\ngit 2" if "--formula" in args else "firefox 36"
            if args[1] == "outdated":
                return json.dumps({"formulae": [{"name": "gh", "current_version": "3"},
                                               {"name": "git", "pinned": True},
                                               {"name": "other/tap/node"}],
                                   "casks": [{"token": "firefox", "current_version": "37"},
                                             {"name": "gh"}]})
            commands.append(args[1:])

        self.run.side_effect = brew
        self.assertEqual(store.handle("updates", {}), {
            "gh": {"current": "1", "latest": "3"}, "firefox": {"current": "36", "latest": "37"}})
        store.handle("upgrade", {"ids": ["git", "gh", "node"]})
        self.assertEqual(commands, [["upgrade", "--formula", "homebrew/core/gh"]])

    def test_receipt_without_app_requires_explicit_reinstall(self):
        commands = []

        def brew(args, timeout):
            if args[1] == "list":
                return "firefox 36" if "--cask" in args else ""
            commands.append(args[1:])
            self.bundle("Firefox", "org.mozilla.firefox")

        self.run.side_effect = brew
        state = store.handle("list", {})
        self.assertNotIn("firefox", state["installed"])
        self.assertEqual(state["missing"], {"firefox": "36"})
        self.assertEqual(store.handle("install", {"ids": ["firefox"]})["results"][0]["status"], "skipped")
        self.assertRaises(ValueError, store.handle, "reinstall", {"ids":["firefox"]})
        self.assertFalse(commands)
        store.handle("reinstall", {"ids":["firefox"], "confirmed":True})
        self.assertEqual(commands, [["reinstall", "--cask", "homebrew/cask/firefox"]])
        self.assertEqual(store.handle("list", {})["missing"], {})

    def test_cask_app_filename_and_foreign_tap(self):
        self.bundle("PPSSPPSDL", "org.ppsspp.ppsspp")
        self.bundle("Etcher", "io.balena.etcher.app")
        self.run.side_effect = lambda args, timeout: (
            "" if "--cask" in args else "git 11" if "--versions" in args else "other/tools/git")
        self.assertEqual(set(store.handle("list", {})["installed"]), {"ppsspp-emulator", "etcher"})

    def test_chatgpt_and_retired_codex_share_id_but_never_leftovers(self):
        self.bundle("Codex", "com.openai.codex")
        (self.lib / "Caches/com.openai.codex").mkdir(parents=True)
        self.run.side_effect = lambda args, timeout: (
            json.dumps({"formulae": [], "casks": [{"name": "chatgpt", "current_version": "2"}]})
            if args[1] == "outdated" else "chatgpt 1" if "--cask" in args else "")
        self.assertEqual(store.handle("updates", {}), {})
        self.assertEqual(self.inspect()["leftovers"], [])
        state = store.handle("list", {})
        self.assertNotIn("chatgpt", state["installed"])
        self.assertNotIn("chatgpt", state["missing"])
        self.assertIn("chatgpt", state["conflicts"])
        self.bundle("ChatGPT", "com.openai.codex")
        self.assertEqual(store.handle("updates", {}), {})
        self.assertEqual(store.handle("list", {})["launchers"], {})
        self.assertEqual(self.inspect()["leftovers"], [])

    def test_confirmed_chatgpt_and_telegram_match_only_their_own_apps(self):
        self.bundle("ChatGPT", "com.openai.codex")
        self.bundle("Telegram Desktop", "com.tdesktop.Telegram")
        self.bundle("Audio MIDI Setup", "com.apple.audio.AudioMIDISetup")
        state = store.handle("list", {})
        self.assertEqual(set(state["installed"]), {"chatgpt", "telegram-desktop"})

    def test_stars_are_local_and_filtered(self):
        store._FAVORITES.write_text('["ghost", "gh", "gh"]')
        self.assertEqual(store.handle("favorite", {"id": "git", "enabled": True}), ["gh", "git"])
        self.assertEqual(store.handle("favorite", {"id": "gh", "enabled": False}), ["git"])
        with self.assertRaises(ValueError):
            store.handle("favorite", {"id": "ghost", "enabled": True})

    def test_review_with_selection_and_identity(self):
        app, _ = self.bundle()
        cache = self.lib / "Caches" / "org.example.mac"
        cache.mkdir(parents=True)
        (cache.parent / "org.example.mac.other").mkdir()
        (self.lib / "Preferences").mkdir()
        (self.lib / "Preferences/org.example.mac.plist").touch()
        preview = self.inspect()
        self.assertEqual(len(preview["leftovers"]), 2)
        self.assertRaises(ValueError, store.handle, "remove", dict(review=preview["review"]))
        self.trash.assert_not_called()
        result = self.remove(preview, preview["leftovers"].index(str(cache)))
        self.assertEqual(result, {"moved": 2, "errors": []})
        self.assertEqual([call.args for call in self.trash.call_args_list],
                         [(p, (p.stat().st_dev, p.stat().st_ino)) for p in (app, cache)])
        self.assertRaises(ValueError, self.remove, preview)

    def test_stale_review_and_running_app(self):
        app, info = self.bundle()
        preview = self.inspect()
        self.run.return_value = f"{app}/Contents/MacOS/Test"
        self.assertRaises(RuntimeError, self.remove, preview)
        self.run.return_value = ""
        preview = self.inspect()
        info.write_bytes(plistlib.dumps({"CFBundleIdentifier": "org.changed.bundle"}))
        self.assertRaises(ValueError, self.remove, preview)
        self.trash.assert_not_called()

    def test_shared_id_no_leftovers_and_no_forged_indices(self):
        self.bundle()
        self.bundle("Copy")
        (self.lib / "Caches/org.example.mac").mkdir(parents=True)
        preview = self.inspect()
        self.assertTrue(preview["shared"])
        self.assertEqual(preview["leftovers"], [])
        self.assertRaises(ValueError, self.remove, preview, -1)
        self.trash.assert_not_called()

    def test_protected_and_malformed(self):
        self.bundle("System", "com.apple.system")
        self.bundle("Bad", "../../tmp")
        self.assertEqual(len(store.handle("apps", {})), 1)
        self.assertRaises(ValueError, self.inspect)
        self.trash.assert_not_called()

    def test_replaced_leftover_is_not_moved(self):
        self.bundle()
        p = self.lib / "Caches/org.example.mac"
        p.mkdir(parents=True)
        review = self.inspect()
        p.rename(p.parent / "old")
        p.mkdir()
        self.assertRaises(ValueError, self.remove, review, 0)
        self.trash.assert_not_called()

    def test_symlinked_ancestor_excluded(self):
        self.bundle()
        other = self.lib / "Elsewhere"
        (other / "org.example.mac").mkdir(parents=True)
        try:
            (self.lib / "Caches").symlink_to(other, target_is_directory=True)
        except OSError:
            # Unprivileged Windows cannot create symlinks. Model the junction
            # attribute in the same lstat call, retaining real files on disk.
            cache = self.lib / "Caches"
            (cache / "org.example.mac").mkdir(parents=True)
            real = Path.lstat
            def attr(p):
                result = real(p)
                if p == cache:
                    return SimpleNamespace(st_mode=result.st_mode, st_file_attributes=0x400)
                return result
            with patch.object(Path, "lstat", attr):
                self.assertEqual(self.inspect()["leftovers"], [])
            return
        self.assertEqual(self.inspect()["leftovers"], [])
