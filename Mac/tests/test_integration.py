import json
import os
import plistlib
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from backend import common, profiles, settings, store, tools, worker

ROOT = Path(__file__).resolve().parents[1]


class Profiles(unittest.TestCase):
    def test_windows_presets(self):
        for preset in ("basic", "work", "night", "author"):
            res = profiles.handle("read", {"preset": preset})
            self.assertTrue(res["values"] or res["ids"] or res["skipped"])
        self.assertEqual(profiles.handle("read", {"preset": "night"})["values"], {"app-theme": True})
        basic = profiles.handle("read", {"preset": "basic"})
        self.assertIn("firefox", basic["ids"])
        self.assertIn("on:hide-tips", basic["skipped"])

    def test_versions_and_unsupported_choices(self):
        for value in (["WPFInstallfirefox"], "WPFInstallfirefox", {"WPFInstall": ["WPFInstallfirefox"]},
                      {"clicknwin": 1, "programs": ["firefox"]}):
            self.assertEqual(profiles.parse(json.dumps(value).encode())["ids"], ["firefox"])
        data = {"clicknwin": 3, "choices": ["off:hidden", "app:chrome", "package:Mozilla.Firefox",
                                            "on:endtask", "remove:photos", "key:4"]}
        res = profiles.parse(json.dumps(data).encode())
        self.assertEqual(res["values"], {"hidden": False})
        self.assertEqual(res["ids"], ["google-chrome", "firefox"])
        self.assertEqual(res["skipped"], data["choices"][-3:])

    def test_roundtrip_full_catalog(self):
        values = {k: i % 2 == 0 for i, k in enumerate(settings.labels())}
        values.update({k: codes[-1] for k, codes in settings.choice_codes().items()})
        ids = [k for k, item in store.CATALOG.items() if item["kind"] != "bundled"]
        encoded = json.dumps(profiles.document(values, ids)).encode()
        self.assertEqual(profiles.parse(encoded), {"values": values, "ids": ids, "skipped": []})

    def test_choice_codes_are_checked_on_import_and_export(self):
        for key, codes in settings.choice_codes().items():
            for code in codes:
                token = "mac:" + key + "." + code
                exported = profiles.document({key: code}, [])
                self.assertEqual(exported["choices"], [token])
                self.assertEqual(profiles.parse(json.dumps(exported).encode())["values"], {key: code})
            for bad in (False, None, "arbitrary", ["blue"]):
                with self.assertRaises(ValueError):
                    profiles.apply_profile({key: bad}, [])
        self.assertEqual(profiles.parse(b'{"clicknwin":3,"choices":["mac:accent.unknown"]}')["skipped"],
                         ["mac:accent.unknown"])
        with self.assertRaises(ValueError):
            profiles.parse(b'{"clicknwin":3,"choices":["mac:accent.blue","mac:accent.red"]}')

    def test_bad_profile(self):
        for document in (b'{"clicknwin":3,"choices":[]}', b'{"clicknwin":3,"choices":["app:../../bad"]}',
                         b'{"clicknwin":3,"choices":["on:hidden","off:hidden"]}',
                         b'{"clicknwin":3,"choices":["app:firefox","app:firefox"]}',
                         b'{"clicknwin":2,"settings":[],"programs":["--cask"]}',
                         b'{"clicknwin":1,"programs":["firefox"],"cmd":"open"}',
                         b'{"clicknwin":1,"clicknwin":3,"choices":["on:hidden"]}',
                         b'{"clicknwin":3,"choices":["on:shell-theme","off:app-theme"]}',
                         b'{"clicknwin":true,"programs":["firefox"]}', b' ' * 262145):
            with self.assertRaises(ValueError):
                profiles.parse(document)
        with self.assertRaises(ValueError):
            profiles.document({"hidden": "false"}, [])
        with self.assertRaises(ValueError):
            profiles.apply_profile({}, ["unlisted"])

    def test_github_parser(self):
        for url in ("https://github.com/user/repo/blob/main/one%20file.json",
                    "https://raw.githubusercontent.com/user/repo/main/one%20file.json"):
            self.assertEqual(profiles.github_path(url), "repos/user/repo/contents/one%20file.json?ref=main")
        for value in ("http://github.com/u/r/blob/main/test.json", "https://github.com@other/u/r/blob/m/a.json",
                      "https://github.com/u/r/blob/main/%2e%2e/test.json", "https://github.com/u/r/blob/v/f.exe",
                      "https://raw.githubusercontent.com/u/r/m/file.json?q=1"):
            with self.assertRaises(ValueError):
                profiles.github_path(value)

    def test_restore_point_saved_before_changes(self):
        state = {"taskbar-small": 58, "highlight": "custom", "accent": 0}
        def update(key, value):
            self.assertTrue(profiles.ROLLBACK.exists())
            state[key] = value
        with tempfile.TemporaryDirectory() as tmp, patch.object(profiles, "ROLLBACK", Path(tmp) / "backup.json"), \
             patch.object(settings, "_read", side_effect=lambda keys: {k:state[k] for k in keys}), \
             patch.object(settings, "_write", side_effect=update), \
             patch.object(store, "handle", side_effect=RuntimeError("No Homebrew")):
            payload = profiles.apply_profile({"taskbar-small": True, "highlight": "blue", "accent": "default"},
                                             ["firefox"])
            self.assertEqual(payload["appError"], "No Homebrew")
            self.assertEqual(state["taskbar-small"], 32)
            self.assertIsNone(state["accent"])
            self.assertIn("Blue", state["highlight"])
            profiles.handle("undo", {"expected": payload["settings"]["changed"]})
            self.assertEqual(state, {"taskbar-small": 58, "highlight": "custom", "accent": 0})


class Tools(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.src = self.root / "source.txt"
        self.src.write_text("test", encoding="utf-8")
        self.args = {"paths": [str(self.src)], "old": "source", "new": "renamed"}
        tools._undo.clear()

    def test_collisions_and_invalid_names(self):
        (self.root / "renamed.txt").touch()
        with self.assertRaises(ValueError):
            tools.plan_moves(self.args)
        for value in ("../path", "C:path", "\0", "a\\b"):
            with self.assertRaises(ValueError):
                tools.plan_moves(dict(self.args, new=value))

    def test_plan_revalidation(self):
        preview = tools.plan_moves(self.args)
        self.src.write_text("changed", encoding="utf-8")
        with self.assertRaises(ValueError):
            tools.commit_moves(preview["token"])
        self.assertTrue(self.src.exists())

    def test_extract_never_opens_packages(self):
        project = self.root / "Work.pages"
        project.mkdir()
        (project / "index.xml").touch()
        with self.assertRaises(ValueError):
            tools.plan_moves({"extract": True, "path": str(project)})

    @unittest.skipUnless(sys.platform in ("win32", "darwin"), "Native no-replace semantics")
    def test_partial_undo_can_resume(self):
        second = self.root / "source2.txt"
        second.touch()
        plan = tools.plan_moves(dict(self.args, paths=[str(self.src), str(second)]))
        tools.commit_moves(plan["token"])
        move = tools._move
        def partial(a, b):
            if b == self.src:
                raise OSError("Temporary failure")
            move(a, b)
        with patch.object(tools, "_move", side_effect=partial), self.assertRaises(OSError):
            tools.commit_moves()
        self.assertTrue(second.is_file())
        self.assertEqual(tools.commit_moves(), 1)
        self.assertTrue(self.src.is_file())

    @unittest.skipUnless(sys.platform in ("win32", "darwin"), "Native no-replace semantics")
    def test_rename_and_undo(self):
        preview = tools.plan_moves(self.args)
        tools.commit_moves(preview["token"])
        dest = self.root / "renamed.txt"
        self.assertTrue(dest.exists())
        with self.assertRaises(ValueError):
            tools.commit_moves(preview["token"])
        tools.commit_moves()
        self.assertEqual(self.src.read_text(), "test")
        self.assertFalse(dest.exists())

    def test_write_and_trash_guards(self):
        common.atomic_write(self.src, b"new")
        self.assertEqual(self.src.read_bytes(), b"new")
        with patch.object(common, "run") as call:
            self.assertTrue(common.trash_many([(self.src, (0, 0))])[0])
            self.assertTrue(common.trash_many([(Path.home(), None)])[0])
            call.assert_not_called()

    def test_formats_and_sites(self):
        with self.assertRaises(ValueError):
            tools.convert({"path": self.src, "format": "name;bad"})
        for url in ("file:///etc/hosts", "https://youtube.com@evil.example/v", "http://youtu.be/id"):
            with self.assertRaises(ValueError):
                tools.video({"url": url})

    def test_no_unknown_commands(self):
        for name in ("os.remove", "tools.__dict__", "settings.anything", "files.launch"):
            with self.assertRaises(ValueError), patch.object(worker, "atomic_json"):
                worker.dispatch(name, {})

    def test_worker_ipc(self):
        request = {"id": 134, "name": "tools.summary", "args": {}}
        reply = subprocess.run([sys.executable, "-I", "-B", "-u", str(ROOT / "backend/worker.py")],
                               capture_output=True, input=json.dumps(request).encode() + b"\n", timeout=15, check=True)
        data = json.loads(reply.stdout)
        self.assertEqual(data["id"], 134)
        self.assertGreater(data["result"]["total"], 0)

    def test_bundle_resources(self):
        with (ROOT / "native/Info.plist").open("rb") as f:
            self.assertEqual(plistlib.load(f)["CFBundleExecutable"], "cliknwin")
        web = ROOT / "web"
        html = (web / "index.html").read_text(encoding="utf-8")
        for name in re.findall(r'<script src="([^"]+)"', html):
            self.assertTrue((web / name).is_file())
        self.assertNotIn("unsafe-eval", html)

    @unittest.skipUnless(sys.platform == "darwin" and os.environ.get("GITHUB_ACTIONS") == "true",
                         "Only touches a disposable file on the hosted Mac")
    def test_native_trash(self):
        info = self.src.lstat()
        common.trash(self.src, (info.st_dev, info.st_ino))
        self.assertFalse(self.src.exists())


if __name__ == "__main__":
    unittest.main()
