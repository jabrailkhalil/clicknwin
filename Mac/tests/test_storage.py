import json
import os
from pathlib import Path
import plistlib
import sys
import tempfile
import unittest
from unittest.mock import patch

from backend import storage


class StorageTests(unittest.TestCase):
    def setUp(self):
        state = patch.object(storage, "_choices", {"quit": {}, "verify": {}})
        state.start()
        self.addCleanup(state.stop)
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name).resolve()
        self.info = dict(DeviceIdentifier="disk11s3", MountPoint=str(self.folder),
                         VolumeUUID="volume-1", FilesystemName="APFS", VolumeName="Work")
        self.app = dict(name="Editor", bundle="org.example.editor", pid=990001, started=456.5,
                        path="/Applications/Editor.app", exe="/Applications/Editor.app/Contents/MacOS/editor")

    def fake_disk(self, command, timeout):
        if command[1] == "info":
            self.assertEqual(command[2:], ["-plist", str(self.folder)])
            return plistlib.dumps(self.info).decode()
        self.assertEqual(command, ["/usr/sbin/diskutil", "verifyVolume", "disk11s3"])
        return "Verification complete"

    def test_volume_verification_only_after_confirmation_once(self):
        with patch.object(storage, "_mounts", return_value=[self.folder]), \
                patch.object(Path, "is_mount", return_value=True), \
                patch.object(storage, "run", side_effect=self.fake_disk) as commands:
            row = storage.handle("list", {})[0]
            self.assertGreater(row["total"], 0)
            self.assertEqual(row["format"], "APFS")
            request = dict(key=row["key"], confirmed=True)
            for invalid in (dict(key=row["key"]), dict(request, device="disk0"), dict(request, confirmed=1)):
                with self.assertRaises(ValueError):
                    storage.handle("verify", invalid)
            self.assertEqual(commands.call_count, 1)
            self.assertEqual(storage.handle("verify", request), "Verification complete")
            self.assertEqual(commands.call_count, 3)
            with self.assertRaises(ValueError):
                storage.handle("verify", request)

    def test_replaced_volume_and_missing_identifier(self):
        with patch.object(storage, "_mounts", return_value=[self.folder]), \
                patch.object(Path, "is_mount", return_value=True), \
                patch.object(storage, "run", side_effect=self.fake_disk) as commands:
            item = storage.handle("list", {})[0]
            self.info["VolumeUUID"] = "another-volume"
            with self.assertRaises(ValueError):
                storage.handle("verify", dict(key=item["key"], confirmed=True))
            self.info["DeviceIdentifier"] = "disk0 -extra"
            self.assertNotIn("key", storage.handle("list", {})[0])
            self.assertTrue(all(call.args[0][1] == "info" for call in commands.call_args_list))

    def test_memory_is_current_user_only_and_excludes_clicknwin(self):
        apple = dict(self.app, pid=990002, bundle="com.apple.Safari")
        own = dict(self.app, pid=990003, bundle="dev.clickn.clicknwin")
        system = dict(self.app, pid=990004, path="/System/Applications/Utility.app")
        other_user = dict(self.app, pid=990005)
        process_table = "990001 501 50\n990002 501 40\n990003 501 30\n990004 501 20\n990005 502 9000"
        with patch.object(os, "getuid", create=True, return_value=501), \
                patch.object(storage, "run", side_effect=["8000000000", process_table,
                                                          json.dumps([own, other_user, apple, system, self.app])]):
            data = storage.handle("memory", {})
        self.assertEqual(data["physical"], 8000000000)
        self.assertEqual([x["bytes"] for x in data["apps"]], [50*1024, 40*1024, 20*1024])
        self.assertEqual(["key" in row for row in data["apps"]], [True, False, False])

    def test_refuse_recycled_pid_or_client_supplied_pid(self):
        with patch.object(storage, "_resident", return_value={self.app["pid"]: 1024}), \
                patch.object(storage, "_running", side_effect=[[self.app], [dict(self.app, started=457.0)]]), \
                patch.object(storage, "run", return_value="12000") as command:
            key = storage.handle("memory", {})["apps"][0]["key"]
            with self.assertRaises(ValueError):
                storage.handle("quit", dict(key=key, confirmed=True, pid=42))
            with self.assertRaises(ValueError):
                storage.handle("quit", dict(key=key, confirmed=True))
            command.assert_called_once_with(["/usr/sbin/sysctl", "-n", "hw.memsize"])

    def test_application_may_decline(self):
        with patch.object(storage, "_resident", return_value={self.app["pid"]: 1024}), \
                patch.object(storage, "_running", return_value=[self.app]), \
                patch.object(storage, "run", side_effect=["12000", '{"requested":false}']) as command:
            key = storage.handle("memory", {})["apps"][0]["key"]
            self.assertFalse(storage.handle("quit", dict(key=key, confirmed=True)))
            self.assertEqual(json.loads(command.call_args.args[0][-1]), self.app)
            self.assertIn("app.terminate", command.call_args.args[0][-2])
            with self.assertRaises(ValueError):
                storage.handle("quit", dict(key=key, confirmed=True))
            self.assertEqual(command.call_count, 2)

    def test_activity_monitor_fallback(self):
        with patch.object(storage, "run", side_effect=[RuntimeError("unavailable"), ""]) as command:
            data = storage.handle("memory", {})
            self.assertEqual(data["apps"], [])
            self.assertTrue(data["warning"])
            storage.handle("monitor", {})
            command.assert_called_with(["/usr/bin/open", "/System/Applications/Utilities/Activity Monitor.app"])

    @unittest.skipUnless(sys.platform == "darwin", "Read-only integration with macOS diskutil")
    def test_mounted_startup_disk(self):
        rows = storage.handle("list", {})
        root = next(row for row in rows if row["path"] == "/")
        self.assertGreater(root["total"], 0)
        self.assertRegex(root["device"], r"^disk[0-9]+(?:s[0-9]+)*$")
        json.dumps(rows, allow_nan=False)


if __name__ == "__main__":
    unittest.main()
