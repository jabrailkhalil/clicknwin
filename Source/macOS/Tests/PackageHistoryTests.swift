import Foundation

@main
struct PackageHistoryTests {
    private static let id = "org.example.ClickHistory"
    private static var fm: FileManager { FileManager.default }

    static func main() throws {
        let temp = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: temp, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: temp) }
        let root = URL(fileURLWithPath: try DiskStamp.canonical(temp), isDirectory: true)
        try journal(root)
        try snapshots(root)
        try copies(root)
        try receipts(root)
    }

    private static func journal(_ root: URL) throws {
        let store = ActivityStore(root: root.appendingPathComponent("journal"))
        let item = BrewPackage(token: "firefox", formula: false)!
        let formula = BrewPackage(token: "ffmpeg", formula: true)!
        let v1 = [formula: "1.0"]
        precondition(PackageEvent.component("ffmpeg", name: "FFmpeg", before: [:], after: v1)?.action == .install)
        precondition(PackageEvent.component("ffmpeg", name: "FFmpeg", before: v1, after: [formula: "2.0"])?.action == .upgrade)
        precondition(PackageEvent.component("ffmpeg", name: "FFmpeg", before: v1, after: v1) == nil)
        precondition(PackageEvent.component("ffmpeg", name: "FFmpeg", before: v1, after: [:]) == nil)
        let added = PackageEvent(.install, name: "Example", package: item, bundleID: id, previous: nil, version: "1.2")
        let updated = PackageEvent(.upgrade, name: "Example", package: item, bundleID: id, previous: "1.2", version: "2.0")
        let removed = PackageEvent(.uninstall, name: "Example", package: item, bundleID: id, previous: "2.0", version: nil)
        let plain = ActivityRecord("Plain text")
        let record = ActivityRecord("Removed", package: removed)
        let entries = [record, ActivityRecord("Updated", package: updated), ActivityRecord("Installed", package: added), plain]
        try store.write(entries + [record])
        var read = store.read()
        precondition(read.count == 4 && read.first?.package?.bundleID == id)
        precondition(read[1].package?.version == "2.0" && read[1].package?.previous == "1.2")
        precondition(read[2].package?.packageID == item.id && read[3].package == nil)
        precondition(PackageEvent.latestRemoval(record.id, in: read) == nil)
        let encoded = try Data(contentsOf: store.file)
        precondition(!String(decoding: encoded, as: UTF8.self).contains(root.path))
        var json = try JSONSerialization.jsonObject(with: encoded) as! [[String: Any]]
        var forged = json[0]["package"] as! [String: Any]
        forged["evidence"] = ["app": "/Applications/Victim.app", "marks": ["/Users/Shared": "foo"]]
        json[0]["package"] = forged
        try JSONSerialization.data(withJSONObject: json).write(to: store.file)
        let replay = store.read()
        precondition(replay.first?.package?.bundleID == id && replay.first?.package?.evidence == nil)
        precondition(PackageEvent.latestRemoval(record.id, in: replay) == nil)
        for bad in ["../../../private", "com.apple.Finder", "Dev.clickn.ClicknWin.Mac.search", "org.example/escape", "org..example"] {
            forged["bundleID"] = bad
            json[0]["package"] = forged
            try JSONSerialization.data(withJSONObject: json).write(to: store.file)
            let invalid = store.read()
            precondition(invalid.first?.package == nil && invalid.count == 4)
        }
        try store.write((0...150).map { ActivityRecord("Change \($0)", package: added) })
        precondition(store.read().count == ActivityStore.maximum)
        read.removeAll { $0.package != nil }
        try store.write(read)
        precondition(store.read().map(\.id) == [plain.id])
        try store.write([])
        precondition(store.read().isEmpty)
        let target = root.appendingPathComponent("untouched.json")
        try fm.moveItem(at: store.file, to: target)
        try fm.createSymbolicLink(at: store.file, withDestinationURL: target)
        precondition(store.read().isEmpty && (try? store.write(entries)) == nil)
        let untouched = try Data(contentsOf: target)
        precondition(untouched == Data("[]".utf8))
        print("PASS activity compatibility, bounded app records, clear, forged metadata and read-only replay")
    }

    private static func snapshots(_ home: URL) throws {
        let cache = home.appendingPathComponent("Library/Caches/" + id)
        let folder = cache.appendingPathComponent("inside")
        let file = folder.appendingPathComponent("notes.txt")
        try fm.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("before".utf8).write(to: file)
        let initial = PackageTrace.review(id, home: home)
        guard initial.count == 1, let trace = initial.first, let mark = trace.fingerprint() else {
            fatalError("Missing evidence")
        }
        precondition(mark == trace.fingerprint())
        try Data("after".utf8).write(to: file)
        precondition(trace.unchanged() && trace.fingerprint() != mark)
        let link = folder.appendingPathComponent("alias")
        try fm.createSymbolicLink(at: link, withDestinationURL: file)
        precondition(trace.fingerprint() == nil)
        try fm.removeItem(at: link)
        try fm.linkItem(at: file, to: link)
        precondition(trace.fingerprint() == nil)
        try fm.removeItem(at: link)
        try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: file.path)
        precondition(trace.fingerprint() == nil)
        try fm.moveItem(at: cache, to: home.appendingPathComponent("saved-cache"))
        precondition(!trace.unchanged() && PackageStamp.missing(cache))
        try fm.createSymbolicLink(atPath: cache.path, withDestinationPath: "/nonexistent")
        precondition(!PackageStamp.missing(cache) && PackageTrace.review(id, home: home).isEmpty)
        print("PASS changed nested files, symlinks, dangling targets, hard links and executable contents")
    }

    private static func copies(_ root: URL) throws {
        precondition(ApplicationInfo.protectedIdentifier("COM.Apple.Terminal"))
        precondition(ApplicationInfo.protectedIdentifier("dev.clickn.clicknwin.mac.search"))
        precondition(ApplicationInfo.protectedIdentifier(nil))
        precondition(!ApplicationInfo.protectedIdentifier(id))
        let app = root.appendingPathComponent("Example.app")
        let contents = app.appendingPathComponent("Contents")
        try fm.createDirectory(at: contents, withIntermediateDirectories: true)
        let info = try PropertyListSerialization.data(fromPropertyList: ["CFBundleIdentifier": id, "CFBundlePackageType": "APPL"],
                                                      format: .xml, options: 0)
        try info.write(to: contents.appendingPathComponent("Info.plist"))
        let example = ApplicationInfo(app)
        precondition(example.protected && !example.verifiedIdentifier())
        precondition(PackageEvidence(app: example, item: nil, traces: []) == nil)
        let duplicate = root.appendingPathComponent("Duplicate.app")
        try fm.copyItem(at: app, to: duplicate)
        let second = ApplicationInfo(duplicate)
        precondition(!example.hasCopy(in: [example], registered: [app], exceptOriginal: true))
        precondition(example.hasCopy(in: [second], registered: [], exceptOriginal: true))
        precondition(example.hasCopy(in: [], registered: [duplicate], exceptOriginal: true))
        precondition(example.hasCopy(in: [example], registered: [], exceptOriginal: false))
        precondition(example.matches(identifier: id.uppercased(), bundle: nil, executable: nil))
        precondition(example.matches(identifier: nil, bundle: nil, executable: contents.appendingPathComponent("Helpers/App")))
        print("PASS protected IDs, unsigned app, installed duplicate, Launch Services duplicate, reinstall and running helper")
    }

    private static func receipts(_ prefix: URL) throws {
        let item = BrewPackage(token: "firefox", formula: false)!
        let folder = BrewReceipt.directory(item, prefix: prefix)
        let version = folder.appendingPathComponent("1.0")
        let metadata = folder.appendingPathComponent(".metadata/INSTALL_RECEIPT.json")
        try fm.createDirectory(at: version, withIntermediateDirectories: true)
        precondition(!Homebrew.uninstalled(item, prefix: prefix))
        try fm.createDirectory(at: metadata.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(#"{"source":{"tap":"homebrew/cask","version":"1.0"}}"#.utf8).write(to: metadata)
        try fm.createSymbolicLink(at: version.appendingPathComponent("Firefox.app"),
                                  withDestinationURL: prefix.appendingPathComponent("Example.app"))
        guard let receipt = BrewReceipt.read(item, prefix: prefix) else { fatalError("Missing fixture") }
        precondition(receipt.unsafeLinks)
        precondition((try? Homebrew.validate(.uninstall, item, expected: receipt, prefix: prefix)) == nil)
        try fm.removeItem(at: metadata)
        precondition(!Homebrew.uninstalled(item, prefix: prefix))
        try fm.moveItem(at: folder, to: prefix.appendingPathComponent("old-version"))
        precondition(Homebrew.uninstalled(item, prefix: prefix))
        try fm.createSymbolicLink(at: folder, withDestinationURL: prefix.appendingPathComponent("old-version"))
        precondition(!Homebrew.uninstalled(item, prefix: prefix))
        print("PASS Homebrew postconditions, unknown links and missing metadata")
    }
}
