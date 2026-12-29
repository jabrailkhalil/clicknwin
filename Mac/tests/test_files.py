"""Exercise the actual index with temporary files. Never invoke Finder or Trash."""

import contextlib
import csv
import json
import os
from pathlib import Path
import tempfile
import threading
import time
import unittest
from unittest import mock

from backend import files


class FileTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        # /var is a symlink on macOS, so use the real temporary directory.
        self.home = Path(temp.name).resolve()
        self.root = self.home / "My Files"
        self.root.mkdir()
        self.data = self.home / "data"
        self.data.mkdir()
        self.patch(Path, "home", return_value=self.home)
        self.patch(files, "DATA", self.data)
        self.patch(files, "_active", {})
        self.patch(files, "_ready", {})
        self.patch(files, "_app_names", return_value=set())
        self.trash = self.patch(files.common, "trash_many", side_effect=lambda batch: [""] * len(batch))
        self.launch = self.patch(files, "open_path")
        self.addCleanup(self.close_indexes)

    def patch(self, obj, name, *args, **kwargs):
        patch = mock.patch.object(obj, name, *args, **kwargs)
        self.addCleanup(patch.stop)
        return patch.start()

    def close_indexes(self):
        for scan in files._ready.values():
            scan.db.close()

    def create(self, name, data=b"abc", age=0, root=None):
        path = (root or self.root) / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        stamp = time.time() - age * 86400
        os.utime(path, (stamp, stamp))
        return path

    def start(self, mode="space", **options):
        opts = dict(path=str(self.root), mode=mode)
        opts.update(options)
        status = files.handle("start", opts)
        request = dict(mode=mode, token=status["token"], quick=bool(opts.get("quick")))
        deadline = time.monotonic() + 10
        while status["phase"] in ("scan", "hash"):
            self.assertLess(time.monotonic(), deadline)
            time.sleep(.005)
            status = files.handle("status", request)
        self.assertEqual(status["phase"], "ready", status)
        json.dumps(status, allow_nan=False)
        self.status = status
        self.request = request
        return request

    def call(self, action, **args):
        return files.handle(action, {**self.request, **args})

    def items(self, view="tree", **args):
        return self.call("list", view=view, **args)["items"]

    def test_wide_scans_skip_private_names_before_stat_even_on_refresh(self):
        names = {"Library", "Desktop", "DOCUMENTS", "Downloads", "Pictures", "Music", "Movies"}
        for name in names:
            self.create(name + "/nested/private.txt", root=self.home)
        self.create("Documents/public.txt")
        original = files._Scan._entries

        class NoMetadata:
            def __init__(self, name):
                self.name = name

            def __getattr__(self, key):
                raise AssertionError(f"Accessed {self.name}.{key}")

        @contextlib.contextmanager
        def guarded(scan, path, *args):
            with original(scan, path, *args) as (entries, fd):
                yield (NoMetadata(e.name) if path == self.home and e.name in names else e
                       for e in entries), fd

        self.patch(files._Scan, "_entries", guarded)
        for mode in ("space", "duplicates", "search"):
            self.start(mode, path=str(self.home))
            self.assertEqual({i["name"] for i in self.items("files")}, {"public.txt"})
            skipped = {Path(p).name for p, why in self.status["samples"] if why == "private"}
            self.assertEqual(skipped, names)
        private = self.home / "Library/nested"
        with mock.patch.object(files, "_sync_directory", side_effect=AssertionError("private event")):
            self.assertEqual(self.call("poll", paths=[str(private)]), {"changed":False,"rescan":False})
        self.create("new.txt", root=self.home)
        self.assertTrue(self.call("poll", paths=[str(self.home)])["changed"])
        self.assertEqual({i["name"] for i in self.items("files")}, {"public.txt", "new.txt"})

    def test_user_homes_and_explicit_private_scope(self):
        users = self.home / "Users"
        own = users / "me"
        self.patch(files, "_USERS", users)
        self.patch(Path, "home", return_value=own)
        self.create("me/Documents/private.txt", root=users)
        self.create("me/ordinary.txt", root=users)
        self.create("other/other.txt", root=users)
        self.start("search", path=str(users))
        self.assertEqual([i["name"] for i in self.items("files")], ["ordinary.txt"])
        scope = files._Scan("space", Path("/"), {})
        self.assertTrue(scope.private_path(users / "other/deep"))
        self.assertTrue(scope.private_path(own / "Documents/nested"))
        self.assertFalse(scope.private_path(own / "ordinary.txt"))
        for mode in ("space", "duplicates", "search"):
            self.start(mode, path=str(own / "Documents"))
            self.assertEqual([i["name"] for i in self.items("files")], ["private.txt"])
        self.start("space", path=str(users), includePrivate=True)
        self.assertEqual(len(self.items("files")), 3)

    def test_quick_reuse_requires_the_same_scope_and_strict_opt_in(self):
        self.create("Downloads/private.txt", root=self.home)
        opts = dict(path=str(self.home), quick=True, reuse=True)
        wide = self.start("search", **opts, includePrivate=True)
        self.assertEqual(len(self.items("files")), 1)
        narrow = self.start("search", **opts, includePrivate=1)
        self.assertNotEqual(wide["token"], narrow["token"])
        self.assertEqual(self.items("files"), [])
        self.assertEqual(self.start("search", **opts)["token"], narrow["token"])
        self.assertEqual(self.start("search", **opts, includePrivate="true")["token"], narrow["token"])
        self.start("search", **opts, includePrivate=True)
        self.assertEqual(len(self.items("files")), 1)

    def test_finder_document_packages_remain_intact(self):
        for ext in (".pages", ".numbers", ".key", ".rtfd", ".band", ".fcpbundle", ".xcodeproj", ".xcworkspace"):
            self.create("Project" + ext + "/data.bin")
        self.start("duplicates")
        self.assertEqual(self.items("duplicates"), [])
        self.start("space")
        items = self.items("files")
        self.assertEqual(len(items), 8)
        self.assertFalse(any(i["removable"] for i in items))

    def test_search_masks_path_phrases_and_normalization(self):
        for name in ("Folder-🚀/photo-🚀.jpg", "Folder-🚀/photo-ab.jpg", "final.TXT",
                     "!draft copy.txt", "раз/КАФЕ.PDF", "re\u0301sume\u0301.png", "note[1].jpg"):
            self.create(name)
        self.start("search")
        checks = [
            ("photo-?.jpg", ["photo-🚀.jpg"]),
            ("photo-??.jpg", ["photo-ab.jpg"]),
            ("Folder-?/photo-?.jpg", ["photo-🚀.jpg"]),
            ("*.txt !\"draft copy\"", ["final.TXT"]),
            ("\"!draft copy.txt\"", ["!draft copy.txt"]),
            ("ext:pdf;txt !draft", ["final.TXT", "КАФЕ.PDF"]),
            ("раз/каф", ["КАФЕ.PDF"]),
            ("RÉSUMÉ", ["re\u0301sume\u0301.png"]),
            ("note[1]*", ["note[1].jpg"]),
            ('"' + str(self.root / "final.TXT") + '"', ["final.TXT"]),
            ("' OR 1 = 1", []),
        ]
        for query, names in checks:
            with self.subTest(query=query):
                result = self.items("search", kind="file", query=query, sort="rank")
                self.assertCountEqual([row["name"] for row in result], names)
        self.assertEqual(len(self.items("search", kind="folder")), 2)
        with self.assertRaises(ValueError):
            self.items("search", query="foo " * 40)

    def test_rank_pagination_and_scope(self):
        self.create("exact")
        for i in range(104):
            self.create(f"group/exact-{i:03}.txt")
        self.create("elsewhere/x-exact")
        self.start("search")
        first = self.call("list", view="search", query="exact", sort="rank")
        second = self.call("list", view="search", query="exact", sort="rank", offset=100)
        self.assertEqual(first["total"], 106)
        self.assertEqual(first["items"][0]["name"], "exact")
        self.assertEqual(len(second["items"]), 6)
        self.assertEqual(len({i["id"] for i in first["items"] + second["items"]}), 106)
        group = next(row for row in self.items() if row["name"] == "group")
        self.assertEqual(self.call("list", folder=group["id"], view="search")["total"], 104)
        self.assertFalse(any(row["removable"] for row in first["items"]))

    def test_space_tree_filters_and_totals(self):
        self.create("one/flat.txt", b"0123456789")
        self.create("one/another.TXT", b"xyz", age=40)
        self.create("two/document.pdf", b"pdf")
        self.create("one/deeper/hello", b"abcde")
        (self.root / "empty").mkdir()
        self.start()
        root = self.call("list")
        self.assertEqual((root["count"], root["size"], root["volume"]), (4, 21, 21))
        one = root["items"][0]
        self.assertEqual((one["name"], one["count"], one["size"]), ("one", 3, 18))
        self.assertEqual(self.call("list", folder=one["id"])["parent"], 1)
        self.assertEqual(self.items("empty")[0]["name"], "empty")
        self.assertEqual(self.items("types")[0]["count"], 2)
        self.assertEqual(self.items("files", extension=".txt", older=30)[0]["name"], "another.TXT")
        self.assertEqual(len(self.items("files", minimum=5)), 2)
        self.assertEqual(len(self.items("files", query="DEEPER")), 1)
        self.assertEqual(self.call("list", view="types", disk=True)["volume"],
                         self.call("list", disk=True)["volume"])

    def test_hardlinks_are_not_duplicates_or_removable(self):
        first = self.create("a")
        try:
            os.link(first, self.root / "b")
        except OSError as exc:
            self.skipTest(f"Cannot create hard links on this filesystem: {exc}")
        self.create("c")
        self.start("duplicates")
        self.assertEqual(self.items("duplicates"), [])
        self.start()
        linked = [i for i in self.items("files") if i["name"] != "c"]
        self.assertEqual(len(linked), 2)
        self.assertTrue(all(not i["removable"] for i in linked))
        self.assertEqual(min(i["disk"] for i in linked), 0)

    def test_symbolic_links_and_replaced_ancestor(self):
        outside = self.create("outside/missing.txt", root=self.home)
        inside = self.create("inside/missing.txt")
        alias = self.root / "alias"

        def link(to):
            if os.name == "nt":
                # Directory reparse points can be created without admin rights.
                import _winapi
                _winapi.CreateJunction(str(outside.parent), str(to))
            else:
                to.symlink_to(outside.parent, target_is_directory=True)

        link(alias)
        self.start()
        self.assertEqual(self.status["skipped"], 1)
        with self.assertRaises(ValueError):
            self.start(path=str(alias))
        item = self.items("files")[0]
        inside.parent.rename(self.root / "renamed")
        link(inside.parent)
        errors = self.call("trash", ids=[item["id"]], confirmed=True)["errors"]
        self.assertEqual(len(errors), 1)
        self.trash.assert_not_called()
        with self.assertRaises((ValueError, OSError)):
            self.call("open", id=item["id"])
        self.launch.assert_not_called()

    def test_duplicate_groups_exclude_original_and_recheck_both(self):
        original = self.create("first", b"12345", age=40)
        copy = self.create("second", b"12345", age=30)
        self.create("not-same", b"xxxxx")
        self.create("empty", b"")
        self.create("also-empty", b"")
        self.create("tiny", b"a")
        self.start("duplicates")
        self.assertEqual(self.status["hashed"], 3)
        self.assertEqual(len(self.items("duplicates")), 1)
        row = self.items("duplicates")[0]
        self.assertEqual((row["path"], row["original"]), (str(copy), str(original)))
        first = next(i for i in self.items() if i["name"] == "first")
        self.assertTrue(self.call("trash", ids=[first["id"]], confirmed=True)["errors"])
        original.write_bytes(b"54321")
        self.assertTrue(self.call("trash", ids=[row["id"]], confirmed=True)["errors"])
        self.trash.assert_not_called()
        self.assertTrue(copy.exists())

    def test_duplicates_rechecked_after_slow_batch(self):
        source = self.create("original", age=10)
        self.create("copy-one")
        self.create("copy-two")
        self.start("duplicates")
        ids = [row["id"] for row in self.items("duplicates")]
        self.assertEqual(len(ids), 2)
        candidate = files._candidate

        def delayed(*args):
            entry = candidate(*args)
            if args[1]["id"] == ids[-1]:
                source.write_bytes(b"edited")
            return entry

        self.patch(files, "_candidate", delayed)
        result = self.call("trash", ids=ids, confirmed=True)
        self.assertEqual(len(result["errors"]), 2)
        self.trash.assert_not_called()

    def test_trash_confirmed_only_by_id_with_identity_and_freshness(self):
        target = self.create("a.pdf")
        self.create("b.pdf")
        self.start()
        items = {i["name"]: i for i in self.items()}
        key = items["a.pdf"]["id"]
        with self.assertRaises(ValueError):
            self.call("trash", ids=[key])
        with self.assertRaises(ValueError):
            self.call("trash", ids=[-3], confirmed=True)
        with self.assertRaises(ValueError):
            self.call("trash", ids=[str(target)], confirmed=True)
        self.trash.assert_not_called()
        info = target.lstat()
        result = self.call("trash", ids=[key, key], confirmed=True)
        self.assertEqual(result["moved"], [str(target)])
        self.trash.assert_called_once_with([(target, (info.st_dev, info.st_ino))])
        target.write_bytes(b"updated")
        self.assertTrue(self.call("trash", ids=[key], confirmed=True)["errors"])
        self.trash.assert_called_once()

    def test_clean_age_exclusions_downloads_and_extra_cache(self):
        self.create("Library/Caches/Example/recent", root=self.home)
        self.create("Library/Caches/Example/old", age=40, root=self.home)
        self.create("Library/Caches/.hidden", age=40, root=self.home)
        self.create("Library/Logs/app.log", age=8, root=self.home)
        self.create("Library/Application Support/Example/GPUCache/old", age=40, root=self.home)
        self.create("Library/Application Support/Browser/Profile 2/Cache/old", age=40, root=self.home)
        self.create("Library/Application Support/Browser/Profile 2/History", age=40, root=self.home)
        self.create("Library/Application Support/Example/Preferences/config", age=40, root=self.home)
        self.create("Downloads/new.doc", root=self.home)
        self.start("clean")
        roots = self.call("roots")
        self.assertEqual(sum(r["count"] for r in roots if not r.get("child")), 2)
        self.assertEqual([Path(r["path"]).name for r in roots if r.get("child")], ["Example"])
        self.assertEqual(self.status["recent"], 1)
        row = self.items("files")[0]
        self.assertEqual(row["name"], "old")
        excluded = str(self.home / "Library/Caches/Example")
        self.assertEqual(self.call("exclusions", add=excluded), [excluded])
        self.assertTrue(self.call("trash", ids=[row["id"]], confirmed=True)["errors"])
        self.trash.assert_not_called()
        self.start("clean", days=30, downloads=True, extra=True)
        roots = self.call("roots")
        self.assertCountEqual([Path(r["path"]).name for r in roots], ["GPUCache", "Cache", "Downloads"])
        self.assertEqual(self.call("exclusions", remove=excluded), [])

    def test_bulk_cleanup_across_pages_uses_only_reviewed_cache_ids(self):
        for i in range(207):
            self.create(f"Library/Caches/Example/{i}", age=40, root=self.home)
        self.create("Library/Caches/Example/recent", root=self.home)
        self.create("Library/Caches/Example/.hidden", age=40, root=self.home)
        self.create("Library/Caches/Busy/old", age=40, root=self.home)
        self.create("Library/Logs/message.log", age=40, root=self.home)
        self.create("Downloads/Cache/old", age=40, root=self.home)
        self.create("Library/Application Support/Browser/Profile 2/Cache/other", age=40, root=self.home)
        self.start("clean", extra=True, downloads=True)
        files._app_names.return_value = {"busy"}
        preview = self.call("cleanPreview")
        self.assertEqual(preview["count"], 208)
        self.assertEqual(preview["size"], 208 * 3)
        self.assertEqual(preview["groups"], {"Library/Caches": 207 * 3, "Library/Application Support": 3})
        with self.assertRaises(ValueError):
            self.call("cleanTrash", ticket=preview["ticket"])
        with self.assertRaises(ValueError):
            self.call("cleanTrash", confirmed=True, ticket="invented")
        self.trash.assert_not_called()
        self.create("Library/Caches/Example/4", data=b"changed", root=self.home)
        self.create("Library/Caches/Example/new", age=40, root=self.home)
        files._app_names.return_value = {"browser"}
        result = self.call("cleanTrash", confirmed=True, ticket=preview["ticket"])
        self.assertEqual((result["moved"],result["failed"]), (206, 2))
        paths = {path for call in self.trash.call_args_list for path, _ in call.args[0]}
        self.assertEqual(paths, {self.home / "Library/Caches/Example" / str(i) for i in range(207) if i != 4})
        with self.assertRaises(ValueError):
            self.call("cleanTrash", confirmed=True, ticket=preview["ticket"])

    def test_bulk_preview_replaced_and_exclusions_checked_again(self):
        path = self.create("Library/Caches/Test/old", age=20, root=self.home)
        self.start("clean")
        old = self.call("cleanPreview")
        new = self.call("cleanPreview")
        with self.assertRaises(ValueError):
            self.call("cleanTrash", confirmed=True, ticket=old["ticket"])
        self.call("exclusions", add=str(path.parent))
        self.assertEqual(self.call("cleanTrash", confirmed=True, ticket=new["ticket"])["failed"], 1)
        self.trash.assert_not_called()
        self.start("space")
        with self.assertRaises(ValueError):
            self.call("cleanPreview")

    def test_cache_running_apps_and_protected_packages(self):
        for file in ("Library/Caches/Busy/part", "Library/Caches/com.example.Test/old",
                     "Library/Caches/Example.app/Contents/Info.plist", "Library/secret"):
            self.create(file, age=50, root=self.home)
        files._app_names.return_value = {"busy"}
        self.start("clean")
        self.assertEqual(self.status["busy"], 1)
        rows = self.items("files")
        self.assertEqual([r["name"] for r in rows], ["old"])
        files._app_names.return_value = {"com.example.test"}
        self.assertTrue(self.call("trash", confirmed=True, ids=[rows[0]["id"]])["errors"])
        self.trash.assert_not_called()
        self.start(path=str(self.home))
        self.assertFalse(any(row["removable"] for row in self.items("files")))

    def test_export_is_exclusive_quotes_formula_and_compares_snapshots(self):
        self.create("=sum(A1).txt")
        self.create("folder/a.pdf", b"01")
        self.start()
        report = self.home / "report.csv"
        snapshot = self.home / "snapshot.json"
        self.call("export", path=str(report))
        with report.open(encoding="utf-8-sig", newline="") as stream:
            rows = list(csv.reader(stream))
        self.assertTrue(any(row[1] == "'=sum(A1).txt" for row in rows))
        with self.assertRaises(FileExistsError):
            self.call("export", path=str(report))
        self.call("export", path=str(snapshot))
        self.assertEqual(self.call("compare", path=str(snapshot)), [])
        self.create("folder/b.pdf", b"12345")
        self.start()
        changes = dict(self.call("compare", path=str(snapshot)))
        self.assertEqual(changes[str(self.root / "folder")], 5)
        self.start(path=str(self.root / "folder"))
        with self.assertRaises(ValueError):
            self.call("compare", path=str(snapshot))

    def test_cancelled_scan_does_not_replace_ready_index(self):
        self.create("same.txt")
        self.start()
        ready = self.request
        entered = threading.Event()
        release = threading.Event()
        original = files._Scan.walk

        def delayed(*args):
            entered.set()
            release.wait(5)
            return original(*args)

        self.patch(files._Scan, "walk", delayed)
        scan = files.handle("start", dict(mode="space", path=str(self.root)))
        request = dict(mode="space", token=scan["token"])
        try:
            self.assertTrue(entered.wait(2))
            files.handle("cancel", request)
        finally:
            release.set()
        for _ in range(100):
            if files.handle("status", request)["phase"] == "cancelled":
                break
            time.sleep(.01)
        self.assertEqual(files.handle("status", request)["phase"], "cancelled")
        self.assertEqual(files.handle("list", ready)["total"], 1)

    def test_quick_and_main_search_are_independent(self):
        self.create("something/hello.py")
        main = self.start("search")
        quick = self.start("search", path=str(self.root / "something"), quick=True)
        self.assertEqual(files.handle("list", main)["items"][0]["name"], "something")
        self.assertEqual(files.handle("list", quick)["items"][0]["name"], "hello.py")
        self.create("another.txt")
        self.start("search")
        self.assertEqual(len(self.items()), 2)
        with self.assertRaises(ValueError):
            files.handle("list", main)

    def test_partial_search_while_root_scan_is_in_flight(self):
        self.create("docs/new.txt")
        entered, release = threading.Event(), threading.Event()
        walk = files._Scan.walk

        def delayed(scan, path, *args):
            totals = walk(scan, path, *args)
            if path.name == "docs":
                entered.set()
                release.wait(5)
            return totals

        self.patch(files._Scan, "walk", delayed)
        status = files.handle("start", dict(path=str(self.root), mode="search"))
        request = dict(mode="search", token=status["token"])
        try:
            self.assertTrue(entered.wait(2))
            self.assertTrue(files.handle("status", request)["available"])
            data = files.handle("list", {**request, "view": "search", "query": "*.txt"})
            self.assertEqual(data["items"][0]["name"], "new.txt")
            with self.assertRaises(ValueError):
                files.handle("trash", {**request, "confirmed": True, "ids": [data["items"][0]["id"]]})
        finally:
            release.set()
        for _ in range(100):
            if files.handle("status", request)["phase"] == "ready":
                break
            time.sleep(.01)
        self.assertEqual(files.handle("status", request)["phase"], "ready")

    def test_apps_must_be_known_and_unchanged(self):
        app = self.home / "Applications" / "Example.app"
        app.mkdir(parents=True)
        info = app.lstat()
        self.patch(files, "_installed_apps", return_value={str(app): (info.st_dev, info.st_ino)})
        self.assertEqual(files.handle("search", {"query": "EXA"})[0]["name"], "Example")
        self.assertEqual(files.handle("search", {"query": "!exa"}), [])
        files.handle("open", {"app": str(app)})
        self.launch.assert_called_once_with(app)
        with self.assertRaises(ValueError):
            files.handle("open", {"app": str(self.home)})
        app.rename(app.with_name("Original.app"))
        app.mkdir()
        with self.assertRaises(ValueError):
            files.handle("open", {"app": str(app)})
        self.launch.assert_called_once()


if __name__ == "__main__":
    unittest.main()
