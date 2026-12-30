import Foundation

@main
struct Tests {
    static func main() async throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.resolvingSymlinksInPath().appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }

        let all = Set(Product.all.map(\.id))
        precondition(all.count >= 8)
        let url = root.appendingPathComponent("profile.json")
        try Profile.export(all).write(to: url)
        let saved = try Profile.read(url)
        precondition(saved.supported == all && saved.skipped == 0)
        let windows = Data(#"{"clicknwin":1,"programs":["chrome","find","chrome","catalog:Valve.Steam","--force"]}"#.utf8)
        let imported = try Profile.parse(windows)
        precondition(imported.skipped == 2 && imported.supported.count == 2)
        precondition(Product.selected(imported.supported).map(\.token).sorted() == ["google-chrome", "steam"])
        for bad in ["{}", "[]", "not JSON", #"{"clicknwin":2,"programs":["chrome"]}"#,
                    #"{"clicknwin":1,"programs":["--force"]}"#, #"{"clicknwin":1,"programs":[]}"#] {
            precondition((try? Profile.parse(Data(bad.utf8))) == nil)
        }
        try Data(repeating: 32, count: 65537).write(to: url)
        precondition((try? Profile.read(url)) == nil)
        try fm.removeItem(at: url)
        print("PASS profiles, size cap and cask allowlist")

        let a = root.appendingPathComponent("A")
        let nested = a.appendingPathComponent("nested")
        let b = root.appendingPathComponent("B")
        try fm.createDirectory(at: nested, withIntermediateDirectories: true)
        try fm.createDirectory(at: b, withIntermediateDirectories: false)
        try Data(count: 12).write(to: nested.appendingPathComponent("Тест.PDF"))
        try Data(count: 10).write(to: a.appendingPathComponent("readme.txt"))
        try Data(count: 4).write(to: b.appendingPathComponent(".private-test"))
        let link = root.appendingPathComponent("loop")
        try fm.createSymbolicLink(at: link, withDestinationURL: root)
        let disk = try DiskIndex.scan(root)
        precondition(disk.entries.count == 7 && disk.entries[0].size == 26 && disk.skipped == 1)
        precondition(disk.children(0).map(\.size) == [22, 4])
        for query in ["*.pdf", "те?т.*", "ЕСТ", "*т*т*"] {
            let found = try disk.search(query)
            precondition(found.count == 1 && found.first?.size == 12)
        }
        let noMatches = try disk.search("readme?")
        let capped = try disk.search("*", limit: 3)
        let partial = try DiskIndex.scan(root, limit: 2)
        precondition(noMatches.isEmpty && capped.count == 3 && partial.limited && partial.entries.count == 3)
        let task = Task {
            withUnsafeCurrentTask { $0?.cancel() }
            return try DiskIndex.scan(root)
        }
        do { _ = try await task.value; fatalError("scan did not cancel") } catch is CancellationError {}
        print("PASS tree sizes, hidden files, masks, symlink cycle, limits and cancellation")

        precondition(Cache.canTrash(a, under: root))
        precondition(!Cache.canTrash(root, under: root))
        precondition(!Cache.canTrash(nested, under: root))
        precondition(!Cache.canTrash(link, under: root))
        precondition(!Cache.canTrash(a.appendingPathComponent("readme.txt"), under: a))
        precondition(!Cache.canTrash(a))
        print("PASS cache boundaries (no Trash operations)")
    }
}
