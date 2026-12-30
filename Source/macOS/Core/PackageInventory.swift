import Foundation
import Darwin

struct AppInventory {
    private static var fm: FileManager { FileManager.default }
    static var userRoot: URL { fm.homeDirectoryForCurrentUser.appendingPathComponent("Applications", isDirectory: true) }
    static let machineRoot = URL(fileURLWithPath: "/Applications", isDirectory: true)
    static var roots: [URL] { [userRoot, machineRoot] }

    static func list() -> [URL] {
        let folders = roots + [URL(fileURLWithPath: "/System/Applications", isDirectory: true)]
        return scan(folders)
    }

    static func scan(_ roots: [URL]) -> [URL] {
        let keys: [URLResourceKey] = [.isDirectoryKey, .isSymbolicLinkKey, .isPackageKey]
        var apps: [URL] = []
        func visit(_ directory: URL, level: Int) {
            guard let urls = try? fm.contentsOfDirectory(at: directory, includingPropertiesForKeys: keys,
                                                        options: .skipsHiddenFiles) else { return }
            for url in urls {
                guard let flags = try? url.resourceValues(forKeys: Set(keys)), flags.isDirectory == true,
                      flags.isSymbolicLink != true else { continue }
                if url.pathExtension.lowercased() == "app" { apps.append(url) }
                else if flags.isPackage != true, level == 0 { visit(url, level: level + 1) }
            }
        }
        for directory in roots { visit(directory, level: 0) }
        return apps.sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
    }
}

struct ApplicationInfo: Identifiable, Sendable {
    let url: URL
    let bundleID: String?
    let version: String
    let stamp: PackageStamp?
    private let infoStamp: PackageStamp?
    private let executableStamp: PackageStamp?
    let protected: Bool
    var name: String { url.deletingPathExtension().lastPathComponent }
    var id: String { url.path }

    init(_ url: URL) {
        self.url = url
        self.stamp = PackageStamp(url)
        let file = url.appendingPathComponent("Contents/Info.plist")
        self.infoStamp = PackageStamp(file)
        var metadata: [String: Any] = [:]
        if infoStamp != nil, let flags = try? file.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey, .isSymbolicLinkKey]),
           flags.isRegularFile == true, flags.isSymbolicLink != true, (flags.fileSize ?? Int.max) < 2_000_000,
           let data = try? Data(contentsOf: file) {
            metadata = (try? PropertyListSerialization.propertyList(from: data, format: nil)) as? [String: Any] ?? [:]
        }
        let identifier = metadata["CFBundleIdentifier"] as? String
        let executable = metadata["CFBundleExecutable"] as? String ?? ""
        if !executable.isEmpty, !executable.hasPrefix("."), !executable.contains("/") {
            let path = url.appendingPathComponent("Contents/MacOS").appendingPathComponent(executable)
            self.executableStamp = PackageStamp(path)
        } else {
            self.executableStamp = nil
        }
        self.bundleID = identifier
        self.version = metadata["CFBundleShortVersionString"] as? String ?? metadata["CFBundleVersion"] as? String ?? ""
        self.protected = stamp?.directory != true || infoStamp == nil || url.path.hasPrefix("/System/") ||
            executableStamp?.executable != true || executableStamp?.directory != false ||
            (metadata["CFBundlePackageType"] as? String) != "APPL" ||
            Self.protectedIdentifier(identifier) || url.pathExtension.lowercased() != "app" ||
            !AppInventory.roots.contains { root in
                let parent = url.deletingLastPathComponent()
                return parent.path == root.path || parent.deletingLastPathComponent().path == root.path
            }
    }

    static func protectedIdentifier(_ value: String?) -> Bool {
        guard let id = value?.lowercased(), !id.isEmpty else { return true }
        return id == Bundle.main.bundleIdentifier?.lowercased() || id.hasPrefix("dev.clickn.clicknwin.mac")
            || id == "com.apple" || id.hasPrefix("com.apple.")
    }

    func hasCopy(in apps: [ApplicationInfo], registered: [URL], exceptOriginal: Bool) -> Bool {
        guard let bundleID else { return true }
        if apps.contains(where: {
            (!exceptOriginal || $0.id != id) && $0.bundleID?.lowercased() == bundleID.lowercased()
        }) { return true }
        return registered.contains { url in
            (!exceptOriginal || url.path != id) && FileManager.default.fileExists(atPath: url.path)
        }
    }

    func unchanged() -> Bool {
        guard !protected, let stamp, stamp == PackageStamp(url) else { return false }
        let current = ApplicationInfo(url)
        return !current.protected && current.bundleID == bundleID && current.version == version &&
               current.infoStamp == infoStamp && current.executableStamp == executableStamp
    }

    func matches(identifier: String?, bundle: URL?, executable: URL?) -> Bool {
        if let identifier, identifier.lowercased() == bundleID?.lowercased() { return true }
        for target in [bundle, executable].compactMap({ $0 }) {
            if target.path == id || target.path.hasPrefix(id + "/") { return true }
            guard let pointer = realpath(target.path, nil) else { continue }
            let path = String(cString: pointer)
            free(pointer)
            if path == id || path.hasPrefix(id + "/") { return true }
        }
        return false
    }

    func moveToTrash() throws {
        guard unchanged() else { throw CocoaError(.fileWriteNoPermission) }
        try FileManager.default.trashItem(at: url, resultingItemURL: nil)
    }
}

// Capture file-system identity without following any links. The review sheet is a snapshot.
struct PackageStamp: Equatable, Sendable {
    let device: dev_t
    let inode: ino_t
    let mtime: Int
    let nanoseconds: Int
    let ctime: Int
    let ctimeNanoseconds: Int
    let bytes: off_t
    let user: uid_t
    let directory: Bool
    let executable: Bool

    static func missing(_ url: URL) -> Bool {
        let parent = url.deletingLastPathComponent()
        guard url.isFileURL, let path = realpath(parent.path, nil) else { return false }
        defer { free(path) }
        var metadata = stat()
        guard String(cString: path) == parent.path, lstat(parent.path, &metadata) == 0,
              metadata.st_mode & S_IFMT == S_IFDIR else { return false }
        return lstat(url.path, &metadata) != 0 && errno == ENOENT
    }

    init?(_ url: URL) {
        var info = stat()
        guard url.isFileURL, let resolved = realpath(url.path, nil) else { return nil }
        defer { free(resolved) }
        guard String(cString: resolved) == url.path, lstat(url.path, &info) == 0,
              (info.st_mode & S_IFMT == S_IFREG && info.st_nlink == 1) || info.st_mode & S_IFMT == S_IFDIR else { return nil }
        var parent = stat()
        guard lstat(url.deletingLastPathComponent().path, &parent) == 0, parent.st_dev == info.st_dev else { return nil }
        device = info.st_dev
        inode = info.st_ino
        mtime = info.st_mtimespec.tv_sec
        nanoseconds = info.st_mtimespec.tv_nsec
        ctime = info.st_ctimespec.tv_sec
        ctimeNanoseconds = info.st_ctimespec.tv_nsec
        bytes = info.st_size
        user = info.st_uid
        directory = info.st_mode & S_IFMT == S_IFDIR
        executable = info.st_mode & 0o111 != 0
    }
}

struct PackageTrace: Identifiable, Sendable {
    let url: URL
    private let stamp: PackageStamp
    var id: String { url.path }

    private init?(_ url: URL) {
        guard let stamp = PackageStamp(url) else { return nil }
        self.url = url
        self.stamp = stamp
    }

    // Only candidates with an exact bundle ID, never the application or vendor name.
    static func accepts(_ bundleID: String) -> Bool {
        let parts = bundleID.split(separator: ".", omittingEmptySubsequences: false)
        guard parts.count >= 3, bundleID.utf8.count <= 190, !ApplicationInfo.protectedIdentifier(bundleID),
              !parts.contains(where: \.isEmpty), bundleID.utf8.allSatisfy({
                (48...57).contains($0) || (65...90).contains($0) || (97...122).contains($0) || [45, 46, 95].contains($0)
              }) else { return false }
        return true
    }

    static func review(_ bundleID: String, home: URL = FileManager.default.homeDirectoryForCurrentUser) -> [PackageTrace] {
        guard accepts(bundleID) else { return [] }
        let library = home.appendingPathComponent("Library")
        let templates = [("Caches", ""), ("Preferences", ".plist"), ("Saved Application State", ".savedState"),
                         ("HTTPStorages", ""), ("WebKit", ""), ("Logs", ""), ("Application Support", "")]
        return templates.compactMap { folder, suffix in
            PackageTrace(library.appendingPathComponent(folder).appendingPathComponent(bundleID + suffix))
        }
    }

    func unchanged() -> Bool { PackageStamp(url) == stamp }

    func moveToTrash(for evidence: PackageEvidence, stillAllowed: () -> Bool) throws {
        guard let bundleID = evidence.app.bundleID, evidence.matches(self),
              Self.review(bundleID).contains(where: { $0.url.path == id && $0.stamp == stamp }),
              evidence.removed, stillAllowed(), unchanged() else {
            throw CocoaError(.fileWriteNoPermission)
        }
        try FileManager.default.trashItem(at: url, resultingItemURL: nil)
    }
}
