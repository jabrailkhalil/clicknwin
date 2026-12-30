import Foundation
import Darwin

@main
struct DiskTests {
    @MainActor static func main() async throws {
        let fm = FileManager.default
        let box = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        let root = box.appendingPathComponent("Disk Tests", isDirectory: true)
        let docs = root.appendingPathComponent("Мои файлы", isDirectory: true)
        let nested = docs.appendingPathComponent("sub", isDirectory: true)
        let empty = root.appendingPathComponent("empty", isDirectory: true)
        try fm.createDirectory(at: nested, withIntermediateDirectories: true)
        try fm.createDirectory(at: empty, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: box) }
        let original = docs.appendingPathComponent("My Report.pdf")
        let copied = nested.appendingPathComponent("отчёт.PDF")
        let different = docs.appendingPathComponent("draft report.docx")
        let text = docs.appendingPathComponent("comma,\".txt")
        let hidden = docs.appendingPathComponent(".hidden")
        let linked = docs.appendingPathComponent("hardlink")
        try Data("abcdef".utf8).write(to: original)
        try Data("abcdef".utf8).write(to: copied)
        try Data("123456".utf8).write(to: different)
        try Data("csv".utf8).write(to: text)
        try Data("hidden".utf8).write(to: hidden)
        try fm.linkItem(at: text, to: linked)
        try fm.createSymbolicLink(at: root.appendingPathComponent("cycle"), withDestinationURL: root)
        try fm.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -90 * 86400)], ofItemAtPath: original.path)
        let disk = try DiskIndex.scan(root)
        precondition(disk.root.files == 6 && disk.root.folders == 3 && disk.root.size == 30)
        precondition(disk.reasons[.link] == 1 && disk.root.skipped == 1)
        precondition(disk.entries.filter(\.additionalLink).count == 1)
        precondition(disk.entries.first(where: \.additionalLink)?.allocated == 0)
        precondition(disk.children(0).map(\.size) == [30, 0])
        for (term, expected) in [
            ("*.pdf", 2), ("ext:pdf;docx !draft", 2), ("\"my report\"", 1), ("!\"my report\" ext:docx;pdf", 2),
            ("\"Мои файлы\"/sub/*.PDF", 1), ("Мои*/sub/отч?т.*", 1), ("*/sub/* !ext:pdf", 0),
            (disk.root.path + "/ ext:pdf", 2), ("*Мои*", 1), ("*.txt", 1), ("MY *.pdf", 1)
        ] {
            let hits = try disk.matches(DiskQuery(term))
            precondition(hits.total == expected, "Query \(term) yielded \(hits.total), expected \(expected)")
        }
        let bundle = URL(fileURLWithPath: "/Applications/Safari.app", isDirectory: true)
        precondition(DiskQuery("Safari.app").matchesApplication(bundle))
        precondition(DiskQuery("safari").matchesApplication(bundle))
        precondition(DiskQuery("ext:app").matchesApplication(bundle))
        precondition(!DiskQuery("Safari !ext:app").matchesApplication(bundle))
        verifySpotlightPredicates(in: root)
        try verifySearchScope(in: box, app: bundle)
        let folders = try disk.matches(DiskQuery("*", kind: .folders), limit: 1)
        precondition(folders.total == 3 && folders.hits.count == 1)
        let limited = try DiskIndex.scan(root, limit: 3)
        precondition(limited.limited && limited.entries.count == 4)
        print("PASS indexed terms, quoted paths, exclusions, links and subtree accounting")

        let filtered = try disk.fileReport(disk.root, filter: DiskFilter(suffix: "pdf", age: 30), onDisk: false)
        let empties = try disk.fileReport(disk.root, filter: DiskFilter(empty: true), onDisk: false)
        let types = try disk.typeReport(disk.root, onDisk: false)
        let largest = try disk.fileReport(disk.root, filter: DiskFilter(minimum: 5), onDisk: false, limit: 2)
        precondition(filtered.items.map(\.name) == ["My Report.pdf"])
        precondition(empties.items.map(\.name) == ["empty"])
        precondition(types.types.first?.id == "pdf" && types.types.first?.bytes == 12)
        precondition(largest.count == 4 && largest.items.count == 2 && largest.bytes == 24)

        let csv = box.appendingPathComponent("export.csv")
        try disk.exportCSV(disk.root, to: csv)
        let body = try String(contentsOf: csv, encoding: .utf8)
        precondition(body.contains("AllocatedBytes") && body.contains("comma,\"\".txt") && body.contains("Directory,30,"))
        let snap = try DiskSnapshot(disk)
        let file = box.appendingPathComponent("report.cnwspace")
        try snap.save(to: file)
        let loaded = try DiskSnapshot(reading: file, root: disk.root.path)
        precondition(snap.sizes == loaded.sizes)
        precondition((try? DiskSnapshot(reading: file, root: "/mismatch")) == nil)
        let corrupted = try Data(contentsOf: file).dropLast()
        try corrupted.write(to: file)
        precondition((try? DiskSnapshot(reading: file, root: disk.root.path)) == nil)
        print("PASS age/size/type/empty filters, CSV escaping and snapshot validation")

        let duplicates = try disk.duplicates(disk.root)
        precondition(duplicates.items.count == 1 && duplicates.bytes == 6)
        let extra = duplicates.items[0]
        let pair = duplicates.copies[extra.id]!
        try extra.validateMove(copy: pair)
        try Data("changed".utf8).write(to: pair.kept.url)
        precondition((try? extra.validateMove(copy: pair)) == nil)
        let updated = try DiskIndex.scan(root)
        let difference = try loaded.compare(to: updated)
        precondition(difference.total == 1 && difference.count >= 1)
        let pause = DiskPause()
        pause.setPaused(true)
        let work = Task.detached { try DiskIndex.scan(root, pause: pause) }
        pause.stop()
        do { _ = try await work.value; fatalError("A stopped scan completed.") } catch is CancellationError {}
        print("PASS duplicate SHA-256, stale pair rejection, folder deltas and paused cancellation")
        try await verifyCleanupSafety(in: box)

        let fake = box.appendingPathComponent("Caches", isDirectory: true)
        let chrome = fake.appendingPathComponent("Google", isDirectory: true)
        let package = fake.appendingPathComponent("Homebrew", isDirectory: true)
        let app = fake.appendingPathComponent("extra.com", isDirectory: true)
        let personal = app.appendingPathComponent("Documents", isDirectory: true)
        for directory in [chrome, package, personal] { try fm.createDirectory(at: directory, withIntermediateDirectories: true) }
        for item in [chrome.appendingPathComponent("main.tmp"), package.appendingPathComponent("old-download"),
                     app.appendingPathComponent("extra-cache"), app.appendingPathComponent("manual.pdf"),
                     personal.appendingPathComponent("secret"), fake.appendingPathComponent("loose")] {
            try Data(count: 12).write(to: item)
            try fm.setAttributes([.modificationDate: Date(timeIntervalSinceNow: -90 * 86400)], ofItemAtPath: item.path)
        }
        try Data(count: 19).write(to: app.appendingPathComponent("recent"))
        let scan = try DiskIndex.scan(fake)
        let review = try Cache.review(scan, scope: .caches, running: ["com.google.chrome"],
                                      excluding: [try DiskStamp.canonical(personal)])
        precondition(review.groups.count == 3 && review.running == 12 && review.recent == 19)
        let more = review.groups.first { $0.kind == .additional }!
        precondition(more.files.map(\.name) == ["extra-cache"] && more.bytes == 12 && more.omitted == 2)
        precondition(review.groups.first { $0.kind == .package }?.name == "Homebrew")
        precondition(review.groups.first { $0.kind == .standard }?.available == false)
        // A review constructed under a fixture root is never a grant to remove those files.
        precondition((try? Cache.validate(more.files[0], category: more, running: [], excluding: [])) == nil)
        let shallow = try DiskIndex.scan(fake, shallow: true)
        let downloads = try Cache.review(shallow, scope: .downloads, running: [], excluding: [])
        precondition(shallow.root.files == 1 && downloads.groups[0].files.map(\.name) == ["loose"])
        let temporary = try Cache.review(scan, scope: .temporary, running: [], excluding: [])
        precondition(temporary.groups[0].files.map(\.name) == ["main.tmp"])
        precondition(Cache.Scope.web(app: "../other", directory: "Cache").url == nil)
        precondition(Cache.Scope.web(app: "Code", directory: "../../").url == nil)
        print("PASS cache age, personal folders, package/manual groups, running apps, scope binding and shallow Downloads")
    }

    private static func verifyCleanupSafety(in box: URL) async throws {
        let fm = FileManager.default
        let root = box.appendingPathComponent("Safety")
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        let a = root.appendingPathComponent("a")
        let b = root.appendingPathComponent("b")
        let c = root.appendingPathComponent("c")
        let d = root.appendingPathComponent("d")
        let date = Date(timeIntervalSince1970: 1_700_000_000)
        for url in [a, b, c, d] { try Data("data".utf8).write(to: url) }
        try fm.setAttributes([.modificationDate: date], ofItemAtPath: d.path)
        func fork(_ url: URL, last: UInt8) throws {
            var data = Data(repeating: 65, count: 600_000)
            data.append(last)
            try data.withUnsafeBytes { bytes in
                guard setxattr(url.path, "com.apple.ResourceFork", bytes.baseAddress, bytes.count, 0, 0) == 0 else {
                    throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
                }
            }
        }
        try fork(a, last: 1)
        try fork(b, last: 2)
        try fork(c, last: 1)
        let disk = try DiskIndex.scan(root)
        let report = try disk.duplicates(disk.root)
        precondition(report.count == 1 && report.unavailable == 0)
        let extra = report.items[0], pair = report.copies[extra.id]!
        precondition(Set([extra.name, pair.kept.name]) == ["a", "c"])
        try extra.validateMove(copy: pair)
        let old = disk.entries.first { $0.name == "d" }!
        try old.validateMove()
        try await Task.sleep(for: .milliseconds(20))
        let handle = try FileHandle(forWritingTo: d)
        try handle.write(contentsOf: Data("edit".utf8))
        try handle.close()
        try fm.setAttributes([.modificationDate: date], ofItemAtPath: d.path)
        precondition((try? old.validateMove()) == nil)
        let preserved = try Data(contentsOf: d)
        precondition(preserved == Data("edit".utf8))
        print("PASS duplicate resource forks, same-size stale edit and unchanged user files")
    }

    private static func verifySearchScope(in box: URL, app: URL) throws {
        let root = box.appendingPathComponent("Search cases")
        let nested = root.appendingPathComponent("Folder-🚀")
        let long = (0..<3).reduce(root) { path, i in
            path.appendingPathComponent(String(i) + String(repeating: "a", count: 170))
        }
        let file = long.appendingPathComponent("Notes !🚀.pdf")
        let fm = FileManager.default
        let bundle = nested.appendingPathComponent("Поиск.APP", isDirectory: true)
        let ordinary = nested.appendingPathComponent("directory.txt", isDirectory: true)
        for directory in [nested, long, bundle, ordinary] {
            try fm.createDirectory(at: directory, withIntermediateDirectories: true)
        }
        for item in [file, nested.appendingPathComponent("photo-🚀.jpg"), nested.appendingPathComponent("photo-ab.jpg"),
                     root.appendingPathComponent("!draft copy.txt"), root.appendingPathComponent("final.txt")] {
            try Data(count: 1).write(to: item)
        }
        let disk = try DiskIndex.scan(root)
        for (text, expected) in [
            ("photo-?.jpg", 1), ("photo-??.jpg", 1), ("photo-*??*.jpg", 1), ("*?o-?*.jpg", 2),
            ("Folder-?/photo-?.jpg", 1), ("\"!draft copy.txt\"", 1), ("*.txt !\"draft copy\"", 1),
            (disk.root.path + "/*.txt !\"!draft copy\"", 1), ("Notes*?.pdf", 1),
            ("*.app", 1), ("ext:APP", 1), ("ext:txt;app", 3), ("Folder-?/*.app", 1),
            ("*.app !Поиск", 0), ("ext:app;jpg !ext:app", 2), ("ext:app;jpg ext:txt;app", 1),
            ("ext:app;jpg !ext:app;jpg", 0), ("ext:txt;pdf !*.app", 3),
            ("\"" + (try DiskStamp.canonical(file)) + "\"", 1)
        ] {
            let query = DiskQuery(text)
            let hits = try disk.matches(query)
            precondition(hits.total == expected, "Search edge \(text) matched \(hits.total)")
            let direct = disk.entries.dropFirst().filter {
                query.matches(name: $0.folded, directory: $0.directory, parent: $0.parentPath)
            }
            precondition(Set(hits.hits.map(\.id)) == Set(direct.map(\.id)))
        }
        let inFiles = try disk.matches(DiskQuery("*.app", kind: .files))
        precondition(inFiles.total == 0)
        let inAll = try disk.matches(DiskQuery("*.app"))
        precondition(inAll.hits.first?.url.path == (try? DiskStamp.canonical(bundle)))
        precondition(inAll.hits.first?.directory == true)
        let scanning = DiskSearchScope(all: false, folder: root, scanning: true, indexed: false)
        let cancelled = DiskSearchScope(all: false, folder: root, scanning: false, indexed: false)
        let completed = DiskSearchScope(all: false, folder: root, scanning: false, indexed: true)
        let all = DiskSearchScope(all: true, folder: root, scanning: true, indexed: false)
        precondition(all == .all && all.usesSpotlight && all.previewFolder == nil)
        precondition(scanning.usesSpotlight && scanning.previewFolder == root)
        precondition(cancelled == .stopped(root) && !cancelled.usesSpotlight && !completed.usesSpotlight)
        precondition(!DiskQuery("Safari").includesApplications(in: completed))
        precondition(DiskQuery("*.app").includesApplications(in: all))
        precondition(DiskQuery("S*ri.app").matchesApplication(app))
        precondition(DiskQuery("ext:app;pkg").includesApplications(in: all))
        for scope in [completed, cancelled, scanning] {
            precondition(!DiskQuery("*.app").includesApplications(in: scope))
            precondition(!DiskQuery("ext:app;pkg").includesApplications(in: scope))
        }
        precondition(!DiskQuery("*.txt").includesApplications(in: all))
        precondition(!DiskQuery("*.app", kind: .files).includesApplications(in: all))
        precondition(DiskQuery("Safari.app").includesApplications(in: all))
        let apps = DiskQuery("", kind: .apps)
        precondition(apps.includesApplications(in: completed) && apps.matchesApplication(app))
        print("PASS scoped preview, cancellation, app bundles, extension unions, Unicode masks, quoted ! and paths over 512 characters")
    }

    @MainActor private static func verifySpotlightPredicates(in folder: URL) {
        func check(_ predicate: NSPredicate) {
            guard let compound = predicate as? NSCompoundPredicate else { return }
            let parts = compound.subpredicates.compactMap { $0 as? NSPredicate }
            if compound.compoundPredicateType == .not { precondition(parts.count == 1) }
            else { precondition(parts.count >= 2) }
            parts.forEach(check)
        }
        var validated = 0
        for raw in ["Safari.app", "*.app", "ext:app;pkg", "*.app !Поиск", "report", "*", "?", "*.pdf", "Мои файлы", "🗂.txt", "!draft", "!*.tmp",
                    "sub/*.pdf", "/Users/Example Name/", "/a/b/c.ext", "ext:pdf", "ext:pdf;docx;txt",
                    "ext:pdf !draft", "foo !ext:zip;tmp", "!a?b*", "\"Мои файлы\"/sub/*.PDF", "ext:", "", "\"",
                    "!", ";;", "!(%K)", "?.?*??", "/**/", "[", "\"' OR 1 == 1", "ext:;..;"] {
            for kind in [DiskQuery.Kind.all, .files, .folders] {
                let predicate = DiskQuery(raw, kind: kind).spotlightPredicate
                check(predicate)
                let query = NSMetadataQuery()
                query.searchScopes = validated.isMultiple(of: 2) ? [folder] : [folder.path]
                query.predicate = predicate
                // Sandboxes may decline actual indexing. The start call still validates
                // Apple's predicate grammar and must never raise an Objective-C exception.
                if query.start() { query.stop() }
                validated += 1
            }
        }
        print("PASS Spotlight predicate runtime validation across \(validated) query/filter combinations")
    }
}
