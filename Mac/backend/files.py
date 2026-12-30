"""Local file index, FreeSpace reports and reviewable cleanup for macOS."""

import contextlib
import csv
import fnmatch
from functools import lru_cache
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sqlite3
import stat
import subprocess
import threading
import time
import unicodedata
import uuid

from . import common
from .common import DATA, atomic_json, open_path, reveal, run


def _fold(text):
    # APFS may return decomposed characters even if the user typed NFC.
    return unicodedata.normalize("NFC", text).casefold()


def _terms(query):
    """Keep quoted ! literal. An absolute path may contain unquoted spaces."""
    query = _fold(query.strip().replace("\\", "/"))
    if len(query) > 1024:
        raise ValueError("Query too long")
    if query.startswith("/"):
        parts = re.split(r'\s+(?=!|"|ext:)', query, maxsplit=1)
        yield False, parts[0]
        query = parts[1] if len(parts) == 2 else ""
    for token in re.findall(r'(?:[^\s"]+|"[^"]*"|"[^"]*$)+', query):
        exclude = token.startswith("!")
        value = token[int(exclude):].replace('"', "")
        if value:
            yield exclude, value


def _matches_parent(parent, pattern):
    """Match complete directory components with * and ? confined to each one."""
    parts = _fold(parent.replace("\\", "/")).split("/")
    masks = pattern.split("/")
    return any(all(fnmatch.fnmatchcase(parts[i + j], mask.replace("[", "[[]"))
                   for j, mask in enumerate(masks))
               for i in range(len(parts) - len(masks) + 1))


def _query(query):
    clauses, values = [], []
    for exclude, term in _terms(query):
        if len(clauses) >= 32:
            raise ValueError("Too many search terms")
        if term.startswith("ext:"):
            choices = ["." + ext.lstrip(".") for ext in term[4:].split(";") if ext]
            if not 1 <= len(choices) <= 64:
                raise ValueError("Invalid extension filter")
            clause = "folder = 0 AND ext IN (" + ",".join("?" * len(choices)) + ")"
            values.extend(choices)
        else:
            directory, sep, word = term.rpartition("/")
            if word.count("*") + word.count("?") > 32:
                raise ValueError("Too many wildcard characters")
            if "*" in word or "?" in word:
                clause = "folded GLOB ?"
                values.append(word.replace("[", "[[]"))
                if word.startswith("*."):
                    clause += " AND folder = 0"
            else:
                clause = "instr(folded, ?) " + ("= 1" if sep else "> 0")
                values.append(word)
            if sep:
                clause += " AND matches_parent(parent, ?)"
                values.append(directory)
        clauses.append(("NOT " if exclude else "") + "(" + clause + ")")
    return " AND ".join(clauses) or "1", values


def _linked(info):
    return stat.S_ISLNK(info.st_mode) or bool(getattr(info, 'st_file_attributes', 0) & 0x400)


def _plain_folder(path):
    path = Path(os.path.abspath(os.path.expanduser(path)))
    for component in (*reversed(path.parents), path):
        info = component.lstat()
        if _linked(info) or not stat.S_ISDIR(info.st_mode):
            raise ValueError(f"Folder unavailable or linked: {component}")
    return path


def _stamp(info):
    # Windows 3.12 exposes different ctime semantics in stat and fstat.
    changed = info.st_ctime_ns if os.name != "nt" else getattr(info, "st_birthtime_ns", 0)
    return f"{info.st_dev}:{info.st_ino}:{info.st_mtime_ns}:{changed}:{info.st_size}"


@contextlib.contextmanager
def _parent(path):
    """Pin each component without following links, including a replaced ancestor."""
    path = Path(path)
    if not path.is_absolute():
        raise ValueError("A local absolute path is required")
    if os.name == 'nt':  # Windows is used only for the portable test suite.
        _plain_folder(path.parent)
        yield None, str(path)
        return
    flags = os.O_DIRECTORY | os.O_NOFOLLOW | os.O_RDONLY
    fd = os.open(path.anchor, flags)
    try:
        for component in path.parts[1:-1]:
            next_fd = os.open(component, flags, dir_fd=fd)
            os.close(fd)
            fd = next_fd
        yield fd, path.name
    finally:
        os.close(fd)


def _verify(info, stamp):
    if (_linked(info) or not stat.S_ISREG(info.st_mode) or info.st_nlink != 1
            or _stamp(info) != stamp or not (info.st_mode & stat.S_IWUSR)
            or getattr(info, 'st_flags', 0) & 0x40000000):
        raise ValueError("File changed, linked or protected")


def _digest(path, stamp, check):
    digest = hashlib.sha256()
    with _parent(path) as (parent, name):
        _verify(os.stat(name, dir_fd=parent, follow_symlinks=False), stamp)
        flags = os.O_RDONLY | getattr(os, "O_NOFOLLOW", 0) | getattr(os, "O_NONBLOCK", 0)
        with os.fdopen(os.open(name, flags, dir_fd=parent), 'rb') as stream:
            _verify(os.fstat(stream.fileno()), stamp)
            check()
            header = os.read(stream.fileno(), len(_SQLITE))
            if header == _SQLITE:
                raise ValueError("Database")
            digest.update(header)
            while True:
                check()
                block = stream.read(1024 * 1024)
                if not block:
                    break
                digest.update(block)
            _verify(os.fstat(stream.fileno()), stamp)
    return digest.hexdigest()


_DAY = 86400
_BUNDLES = common.BUNDLES
_TRASH = {".trash", ".trashes", ".spotlight-v100", ".fseventsd"}
_PRIVATE = {"library", "desktop", "documents", "downloads", "pictures", "music", "movies"}
_SQLITE = b"SQLite format 3\0"
_DATABASE = (".sqlite", ".sqlite3", ".db", ".db3", ".storedata", "-wal", "-shm", "-journal")
_USERS = Path("/Users")
_PAGE = 100
_lock = threading.RLock()
_mutations = threading.Lock()
_active = {}
_ready = {}
_apps = {}
_apps_time = 0
_app_guard = threading.Lock()


def _excluded():
    try:
        paths = json.loads((DATA / "cache-exclusions.json").read_text(encoding="utf-8"))
    except FileNotFoundError:
        return []
    if not isinstance(paths, list) or not all(isinstance(p, str) for p in paths):
        raise ValueError("Check cache-exclusions.json")
    return paths


def _cache_roots(home, extra, downloads, exclusions, apps):
    def allowed(path):
        name = _fold(path.name)
        return (not name.startswith((".", "com.apple.")) and not name.endswith(_BUNDLES)
                and name not in apps and _fold(str(path)) not in exclusions)

    def folders(parent):
        # Never enumerate excluded profiles, aliases or packages to discover
        # optional caches. Even a failed probe can trigger a permission prompt.
        try:
            for child in _plain_folder(parent).iterdir():
                if allowed(child):
                    yield child
        except (ValueError, OSError):
            return

    library = home / "Library"
    yield library / "Caches"
    yield library / "Logs"
    if downloads:
        yield home / "Downloads"
    if extra:
        parent = library / "Application Support"
        if any(_fold(str(p)) in exclusions for p in (parent, library, home)):
            return
        cache_names = {"Cache", "Code Cache", "GPUCache", "DawnCache"}
        for app in folders(parent):
            for child in folders(app):
                if child.name in cache_names:
                    yield child
                elif re.fullmatch(r"Default|Profile \d+", child.name):
                    yield from (p for p in folders(child) if p.name in cache_names)


def _app_names():
    try:
        result = run(["/usr/bin/osascript", "-l", "JavaScript", "-e",
                      "ObjC.import('AppKit'); $.NSWorkspace.sharedWorkspace.runningApplications.js"
                      ".map(a=>[ObjC.unwrap(a.bundleIdentifier),ObjC.unwrap(a.localizedName)])"
                      ".map(p=>p.join('\\n')).join('\\n')"])
        names = {_fold(value) for value in result.splitlines() if value.strip()}
        if names:
            return names
    except (OSError, RuntimeError, subprocess.SubprocessError):
        pass
    # No list is very different from proof that the cached apps are closed.
    raise RuntimeError("Could not verify running apps. Try analyzing again.")


class _Cancelled(Exception):
    pass


class _Rescan(Exception):
    """A live update would block the launcher. Rebuild in a background job."""


class _Scan:
    """A private temporary database. No names survive application exit.

    DFS gives each subtree a contiguous id range, so reports can use indexed
    ranges without rebuilding a tree or comparing absolute paths on every hit.
    """

    def __init__(self, mode, root, args):
        self.mode = mode
        self.channel = "quick" if mode == "search" and args.get("quick") else mode
        self.root = root
        self.background = args.get("background") is True and mode == "space"
        self.include_private = args.get("includePrivate") is True and not self.background
        self.home = Path.home()
        self.protect = (mode != "clean" and not self.include_private
                        and root in (self.home, Path("/"), _USERS))
        self.token = uuid.uuid4().hex
        self.cancel = threading.Event()
        self.phase = "scan"
        self.error = ""
        self.checked = self.skipped = self.hashed = self.recent = self.busy = 0
        self.samples = []
        self.started = time.time()
        self.cutoff = self.started - max(7, min(3650, int(args.get("days", 7)))) * _DAY
        self.extra = args.get("extra") is True
        self.downloads = args.get("downloads") is True
        self.db = None
        self.available = False
        self.last = 0
        self.deadline = 0
        self.finished = 0
        self.guard = threading.RLock()
        self.links = set()
        self.apps = set()
        self.exclusions = set()

    def check(self):
        if self.cancel.is_set():
            raise _Cancelled()
        if self.deadline and time.monotonic() > self.deadline:
            raise _Rescan()

    def status(self):
        return dict(token=self.token, root=str(self.root), phase=self.phase,
                    error=self.error, checked=self.checked, hashed=self.hashed,
                    skipped=self.skipped, samples=list(self.samples), recent=self.recent,
                    busy=self.busy, started=self.started, finished=self.finished,
                    available=self.available)

    def skip(self, path, why):
        self.skipped += 1
        if len(self.samples) < 40:
            self.samples.append([str(path), why])

    def private_entry(self, parent, folded):
        # Check names before stat or opening a directory. A specific folder
        # selected by the user is still accessible without a broad opt-in.
        if not self.protect:
            return False
        if parent == self.home:
            return folded in _PRIVATE or folded.startswith(".")
        if parent == _USERS:
            return self.home.parent != _USERS or folded != _fold(self.home.name)
        return False

    def private_path(self, path):
        # FSEvents may report paths deep inside an excluded subtree.
        while self.protect and path != self.root and path.parent != path:
            if self.private_entry(path.parent, _fold(path.name)):
                return True
            path = path.parent
        return False

    @contextlib.contextmanager
    def _entries(self, path, parent, info):
        if os.name == 'nt':
            with os.scandir(path) as entries:
                yield entries, None
            return
        flags = os.O_DIRECTORY | os.O_NOFOLLOW | os.O_RDONLY
        if parent is None:
            with _parent(path) as (base, name):
                fd = os.open(name or path.anchor, flags, dir_fd=base)
        else:
            fd = os.open(path.name, flags, dir_fd=parent)
        try:
            if not os.path.samestat(info, os.fstat(fd)):
                raise OSError("Directory changed while scanning")
            with os.scandir(fd) as entries:
                yield entries, fd
        finally:
            os.close(fd)

    def walk(self, path, info, container=0, parent=None, depth=0):
        self.check()
        self.last += 1
        here = self.last
        with self.guard:
            self.db.execute("INSERT INTO dirs VALUES (?, ?)", (here, str(path)))
            if self.mode == "search" and _fold(path.name).endswith(_BUNDLES):
                # Finder packages are a single launchable search result. Only
                # FreeSpace needs to count the directory tree inside each one.
                self.db.execute(_INSERT, (here, container, path.name, _fold(path.name),
                                          "", 1, 0, 0, 0, info.st_mtime, _stamp(info), here, 0))
                return 0, 0, 0
        before = self.skipped
        size = disk = count = 0
        batch = []
        try:
            if depth > 200:
                raise OSError("Directory tree too deep")
            with self._entries(path, parent, info) as (entries, fd):
                for entry in entries:
                    self.check()
                    self.checked += 1
                    name = entry.name
                    fold = _fold(name)
                    if self.private_entry(path, fold):
                        self.skip(path / name, "private")
                        continue
                    if self.mode == "clean":
                        if fold.startswith((".", "com.apple.")) or _fold(str(path / name)) in self.exclusions:
                            self.skip(path / name, "excluded")
                            continue
                        if depth == 0 and path.name in ("Caches", "Logs") and fold in self.apps:
                            self.busy += 1
                            self.skip(path / name, "running")
                            continue
                    try:
                        name.encode("utf-8")
                        # Windows DirEntry.stat reports zeroes for nlink and ino.
                        item = (os.lstat(entry.path) if os.name == "nt"
                                else entry.stat(follow_symlinks=False))
                    except (UnicodeError, OSError):
                        self.skip(path, "unreadable")
                        continue
                    if _linked(item) or fold in _TRASH:
                        self.skip(path / name, "link" if _linked(item) else "system")
                        continue
                    if getattr(item, 'st_flags', 0) & 0x40000000:  # SF_DATALESS
                        self.skip(path / name, "cloud")
                        continue
                    if stat.S_ISDIR(item.st_mode):
                        # The boot disk presents the writable Data volume through
                        # firmlinks in /Users etc. Don't count those trees twice.
                        if self.root == Path("/") and (
                                (path == self.root and name in ("dev", "Volumes")) or
                                (path == Path("/System") and name == "Volumes")):
                            self.skip(path / name, "mount")
                            continue
                        if fold.endswith(_BUNDLES) and self.mode in ("duplicates", "clean"):
                            self.skip(path / name, "package")
                            continue
                        sub = self.walk(path / name, item, here, fd, depth + 1)
                        size += sub[0]
                        disk += sub[1]
                        count += sub[2]
                        continue
                    if not stat.S_ISREG(item.st_mode):
                        self.skip(path / name, "special")
                        continue
                    if self.mode in ("duplicates", "clean") and fold.endswith(_DATABASE):
                        self.skip(path / name, "database")
                        continue
                    if self.mode == "clean":
                        if item.st_mtime > self.cutoff and self.root / "Downloads" not in (path, *path.parents):
                            self.recent += 1
                            continue
                        if item.st_nlink != 1 or not (item.st_mode & stat.S_IWUSR):
                            self.skip(path / name, "protected")
                            continue
                    blocks = getattr(item, "st_blocks", None)
                    allocated = item.st_size if blocks is None else blocks * 512
                    if item.st_nlink > 1:
                        identity = (item.st_dev, item.st_ino)
                        if identity in self.links:
                            allocated = 0
                        self.links.add(identity)
                    self.last += 1
                    size += item.st_size
                    disk += allocated
                    count += 1
                    batch.append((self.last, here, name, fold, os.path.splitext(fold)[1],
                                  0, item.st_size, allocated, 1, item.st_mtime,
                                  _stamp(item) if item.st_nlink == 1 or self.mode == "search" else "",
                                  self.last, 0))
                    if len(batch) >= 512:
                        with self.guard:
                            self.db.executemany(_INSERT, batch)
                        batch.clear()
        except OSError as error:
            self.skip(path, str(error))
        with self.guard:
            self.db.executemany(_INSERT, batch)
            self.db.execute(_INSERT, (here, container, path.name or str(path),
                                      _fold(path.name), "", 1, size, disk, count, info.st_mtime,
                                      _stamp(info), self.last, self.skipped - before))
        return size, disk, count

    def find_copies(self):
        self.phase = "hash"
        self.db.execute("CREATE INDEX sizes ON entries(size) WHERE folder=0 AND size>0")
        # Skip singleton sizes before reading any file contents. Keep the oldest
        # file in each group, consistently breaking ties by path.
        rows = self.db.execute("""
            SELECT id,parent,name,stamp,e.size FROM entries e JOIN dirs ON container=dir_id
            WHERE folder=0 AND e.size>0 AND stamp!='' AND e.size IN (
                SELECT size FROM entries WHERE folder=0 AND size>0 AND stamp!=''
                GROUP BY size HAVING COUNT(*)>1)
            ORDER BY e.size DESC, modified, parent, name""")
        seen, previous = {}, None
        for row in rows:
            self.check()
            path = _path(row)
            if row["size"] != previous:
                seen.clear()
                previous = row["size"]
            try:
                digest = _digest(path, row["stamp"], self.check)
            except (OSError, ValueError) as error:
                self.skip(path, str(error))
                continue
            self.hashed += 1
            if digest in seen:
                self.db.execute("INSERT INTO copies VALUES (?, ?, ?)",
                                (row["id"], seen[digest], digest))
            else:
                seen[digest] = row["id"]

    def build(self):
        db = self.db = sqlite3.connect("", check_same_thread=False)
        db.row_factory = sqlite3.Row
        # A directory pattern is shared by every sibling in a result set.
        # Bind the caches to this temporary connection so they expire with it.
        db.create_function("matches_parent", 2, lru_cache(maxsize=2048)(_matches_parent))
        db.create_function("fold", 1, lru_cache(maxsize=2048)(_fold))
        db.executescript("""
            PRAGMA journal_mode=OFF;
            PRAGMA synchronous=OFF;
            PRAGMA cache_size=-16384;
            CREATE TABLE dirs(dir_id INTEGER PRIMARY KEY,parent TEXT);
            CREATE TABLE entries(id INTEGER PRIMARY KEY,container INTEGER,name TEXT,
                folded TEXT,ext TEXT,folder INTEGER,size INTEGER,disk INTEGER,
                count INTEGER,modified REAL,stamp TEXT,last INTEGER,skipped INTEGER);
            CREATE TABLE copies(copy_id INTEGER PRIMARY KEY,original INTEGER,digest TEXT);
        """)
        # Publish only complete batches to the launcher. FreeSpace and cleanup
        # need final subtree sizes and must wait for the full traversal.
        self.available = self.mode == "search"
        if self.mode == "clean":
            self.apps = _app_names()
            self.exclusions = {_fold(p) for p in _excluded()}
            for folder in _cache_roots(self.root, self.extra, self.downloads, self.exclusions, self.apps):
                if any(_fold(str(p)) in self.exclusions for p in (folder, *folder.parents)):
                    self.skip(folder, "excluded")
                    continue
                try:
                    _plain_folder(folder)
                    self.walk(folder, folder.lstat())
                except FileNotFoundError:
                    continue
                except (ValueError, OSError) as exc:
                    self.skip(folder, str(exc))
        else:
            self.walk(self.root, self.root.lstat())
        self.links.clear()
        self.check()
        with self.guard:
            db.execute("CREATE INDEX children ON entries(container)")
            if self.mode == "search":
                db.execute("CREATE UNIQUE INDEX path_lookup ON dirs(parent)")
                db.execute("CREATE INDEX extension_lookup ON entries(ext) WHERE folder=0")
        if self.mode == "duplicates":
            self.find_copies()
        with self.guard:
            db.commit()
            if self.mode == "search":
                db.execute("PRAGMA journal_mode=MEMORY").fetchone()
        self.check()

    def worker(self):
        try:
            self.build()
            with _lock:
                self.check()
                _ready[self.channel] = self
                self.finished = time.time()
                self.phase = "ready"
        except _Cancelled:
            self.phase = "cancelled"
        except Exception as exc:
            self.error = str(exc)
            self.phase = "error"
        finally:
            if self.phase != "ready" and self.db is not None:
                with self.guard:
                    self.available = False
                    self.db.close()


_INSERT = "INSERT INTO entries VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?)"
_FROM = " FROM entries e JOIN dirs ON container=dir_id "


def _path(row):
    return Path(row["parent"]) / row["name"]


def _row(scan, entry):
    row = scan.db.execute("SELECT e.*,parent" + _FROM + "WHERE id=?", (int(entry),)).fetchone()
    if not row:
        raise ValueError("Item unavailable. Refresh the index.")
    return row


def _drop_subtree(scan, item):
    """Delete index rows only, preserving the IDs of all other search hits."""
    if item["folder"]:
        rows = scan.db.execute("""
            WITH RECURSIVE tree(id,folder) AS (
                SELECT ?,1 UNION ALL SELECT e.id,e.folder FROM entries e
                JOIN tree t ON t.id=e.container WHERE t.folder=1)
            SELECT id,folder FROM tree LIMIT 5001""", (item["id"],)).fetchall()
        if len(rows) > 5000:
            raise _Rescan()
        scan.db.executemany("DELETE FROM dirs WHERE dir_id=?",
                            ((r["id"],) for r in rows if r["folder"]))
        scan.db.executemany("DELETE FROM entries WHERE id=?", ((r["id"],) for r in rows))
    else:
        scan.db.execute("DELETE FROM entries WHERE id=?", (item["id"],))


def _sync_directory(scan, path):
    """Apply one FSEvents directory notification to a completed search index."""
    if scan.private_path(path):
        return False
    db = scan.db
    directory = db.execute("""
        SELECT e.* FROM entries e JOIN dirs ON e.id=dir_id WHERE parent=?
    """, (str(path),)).fetchone()
    if not directory or _fold(path.name).endswith(_BUNDLES):
        return False
    here = directory["id"]
    info = path.lstat()
    if (_linked(info) or not stat.S_ISDIR(info.st_mode) or
            _stamp(info).split(":")[:2] != directory["stamp"].split(":")[:2]):
        raise _Rescan()
    old = {r["name"]: r for r in db.execute(
        "SELECT * FROM entries WHERE container=? LIMIT 10001", (here,))}
    if len(old) > 10000:
        raise _Rescan()
    changed = False
    depth = len(path.parts) - len(scan.root.parts)
    with scan._entries(path, None, info) as (entries, parent):
        for entry in entries:
            scan.check()
            name, folded = entry.name, _fold(entry.name)
            if scan.private_entry(path, folded):
                continue
            name.encode("utf-8")
            item = os.lstat(entry.path) if os.name == "nt" else entry.stat(follow_symlinks=False)
            if (_linked(item) or folded in _TRASH or getattr(item, "st_flags", 0) & 0x40000000
                    or not (stat.S_ISDIR(item.st_mode) or stat.S_ISREG(item.st_mode))):
                continue
            if scan.root == Path("/") and (
                    (path == scan.root and name in ("dev", "Volumes")) or
                    (path == Path("/System") and name == "Volumes")):
                continue
            previous = old.pop(name, None)
            stamp = _stamp(item)
            folder = stat.S_ISDIR(item.st_mode)
            if previous:
                if previous["folder"] == folder and (
                        stamp == previous["stamp"] or
                        (folder and stamp.split(":")[:2] == previous["stamp"].split(":")[:2])):
                    continue
                _drop_subtree(scan, previous)
            changed = True
            if folder:
                scan.walk(path / name, item, here, parent, depth + 1)
            else:
                scan.last += 1
                blocks = getattr(item, "st_blocks", None)
                disk = item.st_size if blocks is None else blocks * 512
                db.execute(_INSERT, (scan.last, here, name, folded, os.path.splitext(folded)[1],
                                     0, item.st_size, disk, 1, item.st_mtime, stamp, scan.last, 0))
    for previous in old.values():
        scan.check()
        _drop_subtree(scan, previous)
        changed = True
    if changed:
        totals = db.execute("""
            SELECT coalesce(sum(size),0),coalesce(sum(disk),0),coalesce(sum(count),0)
            FROM entries WHERE container=?""", (here,)).fetchone()
        db.execute("""
            WITH RECURSIVE ancestors(id) AS (
                SELECT ? UNION ALL SELECT e.container FROM entries e JOIN ancestors a
                ON e.id=a.id WHERE e.container>0)
            UPDATE entries SET size=size+?,disk=disk+?,count=count+?,last=?
            WHERE id IN (SELECT id FROM ancestors)
            """, (here, totals[0] - directory["size"], totals[1] - directory["disk"],
                  totals[2] - directory["count"], scan.last))
        db.execute("UPDATE entries SET modified=?,stamp=? WHERE id=?",
                   (info.st_mtime, _stamp(info), here))
    return changed


def _poll(scan, paths):
    if scan.mode != "search" or scan.phase != "ready" or not isinstance(paths, list):
        raise ValueError("A completed search index is required")
    if len(paths) > 500:
        return dict(rescan=True)
    affected = set()
    for raw in paths:
        path = Path(raw)
        if ".." in path.parts or path != scan.root and scan.root not in path.parents:
            raise ValueError("The notification is outside this search root")
        if scan.private_path(path):
            continue
        # A rename may notify us about a vanished or not-yet-indexed child.
        # Start from its nearest known, still accessible parent in that case.
        while path != scan.root:
            exists = scan.db.execute("SELECT 1 FROM dirs WHERE parent=?", (str(path),)).fetchone()
            if exists and not path.is_symlink() and path.is_dir():
                break
            path = path.parent
        affected.add(path)
    previous = scan.last, scan.checked, scan.skipped, list(scan.samples)
    changed = False
    scan.deadline = time.monotonic() + 0.4
    try:
        # Keep the old snapshot intact on races, event storms or large imports.
        # New rows get monotonically increasing IDs even for same-name changes.
        with scan.db:
            for path in sorted(affected, key=lambda p: len(p.parts)):
                scan.check()
                if _sync_directory(scan, path):
                    changed = True
            scan.check()
        return dict(rescan=False, changed=changed)
    except (_Rescan, OSError, UnicodeError, sqlite3.Error):
        scan.last, scan.checked, scan.skipped, scan.samples = previous
        return dict(rescan=True)
    finally:
        scan.deadline = 0
        scan.links.clear()


def _roots(scan):
    result = []
    for row in scan.db.execute("""
            SELECT e.*, parent AS path FROM entries e JOIN dirs ON id=dir_id
            WHERE container=0 AND count>0 ORDER BY size DESC"""):
        path = Path(row["path"])
        personal = path == scan.root / "Downloads"
        result.append(dict(id=row["id"], path=row["path"], size=row["size"],
                           count=row["count"], personal=personal))
        if scan.mode == "clean" and path in (scan.root / "Library/Caches", scan.root / "Library/Logs"):
            for app in scan.db.execute("""
                    SELECT id,parent AS path,size,count FROM entries JOIN dirs ON id=dir_id
                    WHERE container=? AND count>0 ORDER BY size DESC""", (row["id"],)):
                result.append({**dict(app), "child": True, "personal": False})
    return result


def _list(scan, args):
    scope = int(args.get("folder", 1))
    folder = scan.db.execute("""
        SELECT e.*,parent AS path FROM entries e JOIN dirs ON id=dir_id WHERE id=?
        """, (scope,)).fetchone()
    if not folder and scan.mode == "search" and scope == 1 and scan.available:
        folder = dict(container=0, path=str(scan.root), count=scan.checked,
                      last=scan.last, size=0, disk=0)
    if not folder:
        raise ValueError("Folder unavailable")
    measure = "disk" if args.get("disk") is True else "size"
    view = args.get("view", "tree")
    clauses, values = ["id>? AND id<=?"], [scope, folder["last"]]
    if scan.mode == "search" and scope != 1:
        # Live updates append new descendants beyond their original DFS range.
        clauses = ["""container IN (WITH RECURSIVE below(id) AS (
            SELECT ? UNION ALL SELECT e.id FROM entries e JOIN below b
            ON e.container=b.id WHERE e.folder=1) SELECT id FROM below)"""]
        values = [scope]
    source = _FROM
    fields = "e.*,parent"
    if view == "tree":
        clauses.append("container=?")
        values.append(scope)
    elif view == "search":
        where, params = _query(str(args.get("query", "")))
        clauses.append(where)
        values.extend(params)
        kind = args.get("kind")
        if kind in ("file", "folder"):
            clauses.append("folder=?")
            values.append(int(kind == "folder"))
        elif kind == "app":
            clauses.append("folder=1 AND folded GLOB '*.app'")
    elif view == "empty":
        clauses.append("folder=1 AND id=last AND skipped=0")
    elif view in ("files", "types"):
        clauses.append("folder=0")
    elif view == "duplicates" and scan.mode == "duplicates":
        source += " JOIN copies ON e.id=copy_id "
        fields += ",original"
    else:
        raise ValueError("Unsupported report")
    minimum = max(0, int(args.get("minimum", 0)))
    if minimum:
        clauses.append(measure + ">=?")
        values.append(minimum)
    days = max(0, int(args.get("older", 0)))
    if days:
        clauses.append("modified<?")
        values.append(time.time() - days * _DAY)
    if args.get("extension") is not None:
        clauses.append("ext=?")
        values.append(_fold(args["extension"]))
    if args.get("query") and view != "search":
        term = _fold(args["query"])
        clauses.append("(instr(folded,?) OR instr(fold(parent),?))")
        values.extend([term, term])
    source += "WHERE " + " AND ".join(clauses)
    order = {"size": measure + " DESC", "name": "folded", "date": "modified DESC",
             "count": "count DESC"}.get(args.get("sort"), measure + " DESC")
    if view == "types":
        source = (" FROM (SELECT ext,ext AS folded,count(*) AS count,sum(size) AS size,"
                  "sum(disk) AS disk,max(modified) AS modified" + source + " GROUP BY ext)")
        fields = "*"
    total, volume = scan.db.execute(f"SELECT count(*),sum({measure})" + source, values).fetchone()
    if view == "search" and args.get("sort") == "rank":
        target = _fold(args.get("query", "").strip('" '))
        order = "(folded=?) DESC,(instr(folded,?)=1) DESC,folded"
        values.extend([target, target])
    offset = max(0, int(args.get("offset", 0)))
    rows = scan.db.execute("SELECT " + fields + source + " ORDER BY " + order +
                           " LIMIT ? OFFSET ?", (*values, _PAGE, offset))
    items = []
    for row in rows:
        item = {key: row[key] for key in ("size", "disk", "count", "modified")}
        if view == "types":
            item.update(name=row["ext"])
        else:
            path = _path(row)
            item.update(id=row["id"], path=str(path), name=row["name"], folder=row["folder"],
                        skipped=row["skipped"], removable=_movable(scan, row, path))
            if view == "duplicates":
                item.update(original=str(_path(_row(scan, row["original"]))))
        items.append(item)
    return dict(items=items, total=total, offset=offset, page=_PAGE, volume=volume or 0,
                folder=scope, parent=folder["container"], path=folder["path"],
                size=folder[measure], count=folder["count"])


def _movable(scan, row, path):
    if row["folder"] or not row["stamp"] or scan.mode == "search":
        return False
    if _fold(path.name).endswith(_DATABASE):
        return False
    if any(p.startswith(".") or _fold(p).endswith(_BUNDLES) for p in path.parts[1:]):
        return False
    if scan.mode == "clean":
        return True
    # FreeSpace is useful at / even though removing system files is disallowed.
    home = Path.home()
    return ((home in path.parents and _fold(path.parts[len(home.parts)]) != "library")
            or path.parts[1:2] == ("Volumes",))


def _check_path(scan, row):
    path = _path(row)
    _plain_folder(path.parent)
    info = path.lstat()
    if _linked(info) or not (stat.S_ISDIR(info.st_mode) if row["folder"] else stat.S_ISREG(info.st_mode)):
        raise ValueError("The item has been replaced")
    if row["stamp"] and _stamp(info).split(":")[:2] != row["stamp"].split(":")[:2]:
        raise ValueError("The item has changed")
    return path


def _candidate(scan, row, excluded, apps):
    path = _path(row)
    if not _movable(scan, row, path):
        raise ValueError("Protected item")
    if scan.mode == "clean":
        if any(_fold(str(p)) in excluded for p in (path, *path.parents)):
            raise ValueError("Excluded from cleanup")
        if any(_fold(p) in apps for p in path.relative_to(scan.root).parts[:-1]):
            raise ValueError("Application running")
    original = None
    if scan.mode == "duplicates":
        pair = scan.db.execute("SELECT original,digest FROM copies WHERE copy_id=?",
                               (row["id"],)).fetchone()
        if not pair:
            raise ValueError("Originals are protected")
        original = _row(scan, pair["original"])
        for item in (row, original):
            if _digest(_path(item), item["stamp"], scan.check) != pair["digest"]:
                raise ValueError("Duplicate changed")
    return row, original


def _identity(row):
    path = _path(row)
    with _parent(path) as (parent, name):
        info = os.stat(name, dir_fd=parent, follow_symlinks=False)
        _verify(info, row["stamp"])
        if hasattr(os, "getuid") and info.st_uid != os.getuid():
            raise ValueError("File belongs to another user")
        # SQLite files can have arbitrary names. Inspect only the signature
        # of selected candidates, never open a profile through sqlite3.
        if info.st_size >= len(_SQLITE):
            flags = os.O_RDONLY | getattr(os, "O_NOFOLLOW", 0) | getattr(os, "O_NONBLOCK", 0)
            fd = os.open(name, flags, dir_fd=parent)
            try:
                _verify(os.fstat(fd), row["stamp"])
                header = os.read(fd, len(_SQLITE))
                _verify(os.fstat(fd), row["stamp"])
                if len(header) != len(_SQLITE) or header == _SQLITE:
                    raise ValueError("Protected database")
            finally:
                os.close(fd)
    return path, (info.st_dev, info.st_ino)


def _clean_preview(scan):
    """Freeze a reviewable selection across every page of eligible caches."""
    scan.clean_selection = None
    excluded = {_fold(p) for p in _excluded()}
    apps = _app_names()
    ids, groups = [], {}
    size = 0
    for row in scan.db.execute("SELECT e.*,parent" + _FROM + "WHERE folder=0 AND stamp!=''"):
        path = _path(row)
        parts = path.relative_to(scan.root).parts
        if parts[:2] == ("Library", "Caches"):
            group = "Library/Caches"
        elif scan.extra and parts[:2] == ("Library", "Application Support") and any(
                name in ("Cache", "Code Cache", "GPUCache", "DawnCache") for name in parts[3:-1]):
            group = "Library/Application Support"
        else:
            continue  # Logs and Downloads always require a separate selection.
        try:
            _candidate(scan, row, excluded, apps)
            _identity(row)
        except (ValueError, OSError):
            continue
        ids.append(row["id"])
        size += row["size"]
        groups[group] = groups.get(group, 0) + row["size"]
    ticket = uuid.uuid4().hex
    scan.clean_selection = (ticket, ids)
    return dict(ticket=ticket, count=len(ids), size=size, groups=groups)


def _clean_trash(scan, args):
    selection = getattr(scan, "clean_selection", None)
    if not selection or args.get("ticket") != selection[0] or args.get("confirmed") is not True:
        raise ValueError("Review and confirm cache selection first")
    scan.clean_selection = None
    ids = selection[1]
    moved = failed = 0
    errors = []
    for start in range(0, len(ids), _PAGE):
        # Keep all per-file identity, exclusion and running-app checks.
        result = _trash(scan, dict(ids=ids[start:start + _PAGE], confirmed=True))
        moved += len(result["moved"])
        failed += len(result["errors"])
        errors.extend(result["errors"][:20-len(errors)])
    return dict(moved=moved, failed=failed, errors=errors)


def _trash(scan, args):
    ids = args.get("ids")
    if (args.get("confirmed") is not True or not isinstance(ids, list)
            or not 1 <= len(ids) <= _PAGE or not all(type(i) is int for i in ids)):
        raise ValueError("Select files and confirm this page")
    rows = [_row(scan, i) for i in dict.fromkeys(ids)]
    errors = []
    moved = []
    with _mutations:
        excluded = {_fold(p) for p in _excluded()} if scan.mode == "clean" else set()
        for i in range(0, len(rows), 50):
            try:
                apps = _app_names() if scan.mode == "clean" else set()
            except RuntimeError as exc:
                errors.extend(f"{_path(row)} — {exc}" for row in rows[i:])
                break
            verified = []
            for row in rows[i:i + 50]:
                try:
                    verified.append(_candidate(scan, row, excluded, apps))
                except (ValueError, OSError) as exc:
                    errors.append(f"{_path(row)} — {exc}")
            # Hashing the other files may take minutes. Verify that every
            # retained original and every selected file still has its stamp.
            batch = []
            for row, original in verified:
                try:
                    if original:
                        _identity(original)
                    batch.append(_identity(row))
                except (ValueError, OSError) as exc:
                    errors.append(f"{_path(row)} — {exc}")
            if batch:
                results = common.trash_many(batch)
                for (path, _), error in zip(batch, results):
                    if error:
                        errors.append(f"{path} — {error}")
                    else:
                        moved.append(str(path))
    return dict(moved=moved, errors=errors)


def _quote(name):
    if name and (name[0] in "=+-@\t\r\n " or name.lstrip()[:1] in ("=", "+", "-", "@")):
        return "'" + name
    return name


def _export(scan, args):
    path = Path(args["path"])
    if not path.is_absolute() or path.suffix.lower() not in (".csv", ".json"):
        raise ValueError("Choose .csv or .json")
    _plain_folder(path.parent)
    scope = int(args.get("folder", 0))
    bounds = scan.db.execute("SELECT id,last FROM entries WHERE folder=1 AND id=?",
                             (scope,)).fetchone() if scope else (0, scan.last)
    if not bounds:
        raise ValueError("Folder unavailable")
    with _parent(path) as (parent, name):
        fd = os.open(name, os.O_CREAT | os.O_EXCL | os.O_WRONLY | getattr(os, "O_NOFOLLOW", 0),
                     0o600, dir_fd=parent)
        with os.fdopen(fd, "w", newline="", encoding="utf-8-sig") as file:
            if path.suffix.lower() == ".json":
                json.dump(dict(root=str(scan.root), folders=dict(_folders(scan))), file, ensure_ascii=False)
            else:
                out = csv.writer(file, quoting=csv.QUOTE_ALL)
                out.writerow(["Directory", "Name", "Kind", "Bytes", "Allocated", "Files",
                              "Modified (Unix)", "Skipped", "Original"])
                source = "JOIN copies ON copy_id=id " if scan.mode == "duplicates" else "LEFT JOIN copies ON copy_id=id "
                rows = scan.db.execute("SELECT e.*,parent,original" + _FROM + source +
                                       "WHERE id>? AND id<=? ORDER BY id", tuple(bounds))
                for row in rows:
                    original = _path(_row(scan, row["original"])) if row["original"] else ""
                    out.writerow([_quote(row["parent"]), _quote(row["name"]),
                                  "folder" if row["folder"] else "file", row["size"], row["disk"],
                                  row["count"], row["modified"], row["skipped"], str(original)])
    return str(path)


def _folders(scan):
    return scan.db.execute("SELECT parent,size FROM entries JOIN dirs ON id=dir_id")


def _compare(scan, args):
    path = Path(args["path"])
    if (not path.is_absolute() or path.suffix.lower() != ".json" or path.is_symlink()
            or not path.is_file() or path.stat().st_size > 64 * 1024 * 1024):
        raise ValueError("Choose a JSON snapshot up to 64 MiB")
    saved = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(saved, dict) or saved.get("root") != str(scan.root):
        raise ValueError("Select a snapshot from this folder")
    previous = saved.get("folders")
    if not isinstance(previous, dict) or any(type(size) is not int or size < 0 for size in previous.values()):
        raise ValueError("Invalid snapshot")
    new = dict(_folders(scan))
    changes = [(key, new.get(key, 0) - previous.get(key, 0))
               for key in new.keys() | previous.keys() if new.get(key) != previous.get(key)]
    changes.sort(key=lambda pair: -abs(pair[1]))
    return changes[:500]


def _locations(volumes=False):
    home = Path.home()
    roots = [home, *[home / p for p in ("Documents", "Downloads", "Desktop")],
             Path("/Applications"), Path("/")]
    # Even disk_usage on a removable or network volume can request access.
    # A specific path from the folder picker never needs to probe its peers.
    if volumes:
        try:
            roots.extend(p for p in Path("/Volumes").iterdir() if not p.is_symlink() and p.is_mount())
        except OSError:
            pass
    locations = []
    for folder in dict.fromkeys(roots):
        if folder.parent == home and _fold(folder.name) in _PRIVATE:
            locations.append(dict(path=str(folder)))
            continue
        try:
            usage = shutil.disk_usage(folder)
            locations.append(dict(path=str(folder), total=usage.total, free=usage.free))
        except OSError:
            pass
    return locations


def _installed_apps():
    """Keep bundled applications available while the file index is building."""
    global _apps_time, _apps
    with _app_guard:
        if _apps_time and time.monotonic() - _apps_time < 90:
            return _apps
        found = {}
        pending = [(path, 0) for path in (Path("/Applications"), Path("/System/Applications"),
                                         Path.home() / "Applications")]
        while pending:
            directory, depth = pending.pop()
            try:
                for path in _plain_folder(directory).iterdir():
                    if path.is_symlink() or not path.is_dir() or path.name.startswith("."):
                        continue
                    if _fold(path.suffix) == ".app":
                        info = path.lstat()
                        found[str(path)] = (info.st_dev, info.st_ino)
                    elif depth < 2:
                        pending.append((path, depth + 1))
            except (OSError, ValueError):
                continue
        _apps, _apps_time = found, time.monotonic()
        return found


def _search_apps(query):
    terms = list(_terms(query))
    if len(terms) > 32:
        raise ValueError("Too many search terms")
    items = []
    for path in _installed_apps():
        name = Path(path).stem
        key = _fold(name)
        for negative, term in terms:
            if "*" in term or "?" in term:
                match = fnmatch.fnmatchcase(key + ".app", term.replace("[", "[[]"))
            else:
                match = term in key + ".app"
            if match == negative:
                break
        else:
            items.append(dict(name=name, path=path, app=True, folder=1))
    target = _fold(query.strip())
    items.sort(key=lambda i: (_fold(i["name"]) != target, not _fold(i["name"]).startswith(target),
                              _fold(i["name"])))
    return items


def handle(action, args):
    if action == "prepare":
        # Only the unprotected portion of the current home directory. No
        # path, external volume or opt-in flag is accepted from a launch call.
        if args.get("enabled") is True:
            return handle("start", {"mode": "space", "background": True, "reuse": True})
        with _lock:
            scan = _active.get("space")
            if scan and scan.background and scan.phase == "scan":
                scan.cancel.set()
        return True
    if action == "prepared":
        with _lock:
            scan = _active.get("space")
            if (scan and scan.background and scan.root == Path.home() and not scan.cancel.is_set()
                    and (scan.phase == "scan" or
                         (scan.phase == "ready" and time.time() - scan.finished < 300))):
                return scan.status()
        return None
    if action == "locations":
        return _locations(args.get("volumes") is True)
    if action == "search":
        return _search_apps(args.get("query", ""))
    if action in ("reveal", "open", "copy") and "shortcut" in args:
        if args["shortcut"] not in ("Desktop", "Documents", "Downloads", "Pictures"):
            raise ValueError("Invalid shortcut")
        return _perform(action, _plain_folder(Path.home() / args["shortcut"]))
    if action in ("reveal", "open", "copy") and "app" in args:
        path = Path(args["app"])
        expected = _installed_apps().get(str(path))
        if not expected:
            raise ValueError("Application unavailable")
        _plain_folder(path)
        info = path.lstat()
        if (info.st_dev, info.st_ino) != expected:
            raise ValueError("Application changed")
        return _perform(action, path)
    if action == "exclusions":
        with _mutations:
            paths = _excluded()
            if args.get("add"):
                path = _plain_folder(args["add"])
                if path != Path.home() and Path.home() not in path.parents:
                    raise ValueError("Select a folder inside your home directory")
                if str(path) not in paths:
                    paths.append(str(path))
                    atomic_json(DATA / "cache-exclusions.json", paths)
            if args.get("remove") in paths:
                paths.remove(args["remove"])
                atomic_json(DATA / "cache-exclusions.json", paths)
            return paths
    mode = args.get("mode")
    if mode not in ("search", "space", "clean", "duplicates"):
        raise ValueError("Unknown scanner")
    channel = "quick" if mode == "search" and args.get("quick") else mode
    if action == "start":
        root = Path.home() if mode == "clean" else _plain_folder(args.get("path") or Path.home())
        if mode == "duplicates" and any(_fold(p).endswith(_BUNDLES) for p in root.parts):
            raise ValueError("Choose a folder outside a Finder package")
        def reusable(scan):
            return (mode != "clean" and args.get("reuse") and scan.root == root
                    and scan.include_private == (args.get("includePrivate") is True))

        with _lock:
            current = _active.get(channel)
            if current and current.phase in ("scan", "hash"):
                if args.get("background") and not current.background:
                    return current.status()
                if reusable(current):
                    return current.status()
                current.cancel.set()
            if channel in _ready and reusable(_ready[channel]):
                return _ready[channel].status()
            scan = _Scan(mode, root, args)
            _active[channel] = scan
            threading.Thread(target=scan.worker, name=f"files-{mode}", daemon=True).start()
            return scan.status()
    with _lock:
        if action in ("status", "cancel"):
            scan = _active.get(channel)
            if not scan or args.get("token") != scan.token:
                raise ValueError("Scan superseded")
            if action == "cancel" and scan.phase in ("scan", "hash"):
                scan.cancel.set()
            return scan.status()
        scan = _ready.get(channel)
        current = _active.get(channel)
        if mode == "clean" and current is not scan:
            # A new analysis invalidates the previous review even if it is
            # cancelled or cannot verify the running application list.
            raise ValueError("Refresh the index")
        if (mode == "search" and current and args.get("token") == current.token
                and current.available and action in ("list", "reveal", "open", "copy")):
            scan = current
        if not scan or args.get("token") != scan.token:
            raise ValueError("Refresh the index")
    with scan.guard:
        if scan.phase != "ready" and not scan.available:
            raise ValueError("Refresh the index")
        if action == "list":
            return _list(scan, args)
        if action == "poll":
            return _poll(scan, args.get("paths"))
        if action == "roots":
            return _roots(scan)
        if action == "cleanPreview" and scan.mode == "clean":
            return _clean_preview(scan)
        if action == "cleanTrash" and scan.mode == "clean":
            return _clean_trash(scan, args)
        if action in ("reveal", "open", "copy"):
            path = _check_path(scan, _row(scan, args["id"]))
            return _perform(action, path)
        if action == "trash":
            return _trash(scan, args)
        if action == "export":
            return _export(scan, args)
        if action == "compare":
            return _compare(scan, args)
    raise ValueError("Unknown file operation")


def _perform(action, path):
    if action == "copy":
        return str(path)
    return (reveal if action == "reveal" else open_path)(path)
