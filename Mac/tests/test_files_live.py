"""Use real temporary directories. The native tests run only on a Mac."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from backend import files


class LiveIndex(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.docs = self.root / "documents"
        self.docs.mkdir()
        self.file = self.docs / "a.txt"
        self.file.write_bytes(b"old")
        for name in ("_active", "_ready"):
            state = patch.object(files, name, {})
            state.start()
            self.addCleanup(state.stop)
        self.scan = files._Scan("search", self.root, {})
        self.scan.worker()
        self.assertEqual(self.scan.phase, "ready", self.scan.error)
        self.addCleanup(self.scan.db.close)

    def call(self, action, **args):
        return files.handle(action, dict(mode="search", token=self.scan.token, **args))

    def update(self, *paths):
        result = self.call("poll", paths=list(map(str, paths)))
        self.assertEqual(result, {"changed": True, "rescan": False})

    def test_move_create_update_and_remove_are_live(self):
        old = self.call("list", view="search", query="*.txt")["items"][0]
        self.file.rename(self.root / "b.txt")
        self.update(self.docs, self.root)
        self.assertEqual(self.call("list", view="search", query="a.txt")["total"], 0)
        with self.assertRaises(ValueError):
            self.call("copy", id=old["id"])
        self.file.write_bytes(b"rewritten")
        self.update(self.docs)
        folder = self.call("list", view="search", query="documents")["items"][0]
        result = self.call("list", view="search", query="*.txt", folder=folder["id"])
        self.assertEqual(result["total"], 1)
        self.assertNotEqual(result["items"][0]["id"], old["id"])
        self.assertEqual(result["volume"], 9)
        self.assertEqual(self.call("list")["size"], 12)
        self.file.unlink()
        self.update(self.docs)
        self.assertEqual(self.call("list")["size"], 3)

    def test_directory_rename_and_bundle_boundaries(self):
        new = self.root / "reports"
        self.docs.rename(new)
        bundle = self.root / "Demo.app"
        bundle.mkdir()
        (bundle / "secret.txt").write_bytes(b"internal")
        self.update(self.docs, new, bundle)
        self.assertEqual(self.call("list", view="search", query="reports/a")["total"], 1)
        self.assertEqual(self.call("list", view="search", query="secret")["total"], 0)
        self.assertEqual(self.call("list", view="search", query="demo", kind="app")["total"], 1)
        with self.assertRaises(ValueError):
            files.handle("start", dict(mode="duplicates", path=str(bundle)))
        with self.assertRaises(ValueError):
            self.call("poll", paths=[str(self.root.parent)])

    def test_overflow_and_failed_batches_leave_snapshot_intact(self):
        self.assertTrue(self.call("poll", paths=[str(self.root)] * 501)["rescan"])
        (self.root / "new.txt").write_bytes(b"pending")
        sync = files._sync_directory

        def partial(scan, path):
            sync(scan, path)
            raise files._Rescan()

        with patch.object(files, "_sync_directory", partial):
            self.assertTrue(self.call("poll", paths=[str(self.root)])["rescan"])
        self.assertEqual(self.call("list", view="search", query="new.txt")["total"], 0)
        self.update(self.root)


@unittest.skipUnless(sys.platform == "darwin", "Native macOS integration")
class NativeFiles(unittest.TestCase):
    def test_real_fsevents_and_bounded_queue(self):
        watch = Path(__file__).resolve().parents[1] / "native/Watch.swift"
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp).resolve()
            sample = root / "events"
            sample.mkdir()
            main = root / "main.swift"
            main.write_text("""
import Foundation
import CoreServices
let monitor = FileWatch()
let path = CommandLine.arguments[1]
precondition(monitor.start(path))
try Data("test".utf8).write(to: URL(fileURLWithPath: path + "/sample.txt"))
let until = Date().addingTimeInterval(10)
var changed = false
while !changed && Date() < until {
    RunLoop.main.run(until: Date().addingTimeInterval(0.1))
    let update = monitor.take(path)
    changed = (update["rescan"] as? Bool == true) || !(update["paths"] as! [String]).isEmpty
}
precondition(changed)
monitor.record(path, 0)
precondition(monitor.start(path))
precondition(monitor.take(path)["paths"] as! [String] == [path])
for n in 0...500 { monitor.record(path + "/" + String(n), 0) }
precondition(monitor.take(path)["rescan"] as? Bool == true)
monitor.record(path, FSEventStreamEventFlags(kFSEventStreamEventFlagKernelDropped))
precondition(monitor.take(path)["rescan"] as? Bool == true)
monitor.stop()
""", encoding="utf-8")
            output = root / "watch"
            subprocess.run(["xcrun", "swiftc", "-swift-version", "5", "-framework", "CoreServices",
                            str(watch), str(main), "-o", str(output)], check=True, timeout=100)
            subprocess.run([str(output), str(sample)], check=True, timeout=20)

    @unittest.skipUnless(os.environ.get("GITHUB_ACTIONS") == "true", "Disposable runner files only")
    def test_trash_only_disposable_copy(self):
        with tempfile.TemporaryDirectory(dir=os.environ["RUNNER_TEMP"]) as tmp:
            folder = Path(tmp).resolve()
            if Path.home() not in folder.parents:
                self.skipTest("Runner temp folder is outside user data")
            original = folder / "first.txt"
            original.write_bytes(b"ClickNWin test")
            os.utime(original, (time.time()-30, time.time()-30))
            copy = folder / "second.txt"
            shutil.copyfile(original, copy)
            scan = files._Scan("duplicates", folder, {})
            scan.build()
            self.addCleanup(scan.db.close)
            rows = files._list(scan, {"view": "duplicates"})["items"]
            self.assertEqual([r["path"] for r in rows], [str(copy)])
            result = files._trash(scan, dict(ids=[rows[0]["id"]], confirmed=True))
            self.assertFalse(result["errors"])
            self.assertTrue(original.is_file())
            self.assertFalse(copy.exists())


if __name__ == "__main__":
    unittest.main()
