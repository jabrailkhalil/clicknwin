import Foundation

/// User-installed extension bundles, not the sealed macOS kernel collection.
struct DriverBundle: Identifiable, Sendable {
    let url: URL
    let bundle: String
    let version: String
    let build: String
    let owner: URL?
    let stamp: DiskStamp
    var id: String { url.path }
    static let kinds = ["kext", "systemextension", "dext"]

    init?(_ url: URL, owner: URL? = nil) {
        let file = url.appendingPathComponent("Contents/Info.plist")
        var info = stat()
        guard Self.kinds.contains(url.pathExtension), lstat(url.path, &info) == 0,
              info.st_mode & S_IFMT == S_IFDIR,
              let flags = try? file.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey]),
              flags.isRegularFile == true, flags.isSymbolicLink == false, (flags.fileSize ?? 0) <= 2097152,
              let data = try? Data(contentsOf: file),
              let plist = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String:Any],
              let identifier = plist["CFBundleIdentifier"] as? String, !identifier.isEmpty else { return nil }
        self.url = url
        self.owner = owner
        self.stamp = DiskStamp(info)
        self.bundle = identifier
        self.build = plist["CFBundleVersion"] as? String ?? ""
        self.version = plist["CFBundleShortVersionString"] as? String ?? build
    }

    struct Scan: Sendable {
        let items: [DriverBundle]
        let skipped: [String]
    }

    static func scan(applications: [URL], library: URL = URL(fileURLWithPath: "/Library")) -> Scan {
        let fm = FileManager.default
        var results: [Self] = []
        var skipped: [String] = []
        func directories(_ folder: URL) -> [URL] {
            var info = stat()
            guard lstat(folder.path, &info) == 0 else {
                if errno != ENOENT { skipped.append(folder.path) }
                return []
            }
            guard info.st_mode & S_IFMT == S_IFDIR else { skipped.append(folder.path); return [] }
            do { return try fm.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil, options: .skipsHiddenFiles) }
            catch { skipped.append(folder.path); return [] }
        }
        func collect(_ folder: URL, owner: URL? = nil) {
            for url in directories(folder) where kinds.contains(url.pathExtension) {
                if let item = DriverBundle(url, owner: owner) { results.append(item) }
                else { skipped.append(url.path) }
            }
        }
        collect(library.appendingPathComponent("Extensions"))
        let installed = library.appendingPathComponent("SystemExtensions")
        for url in directories(installed) where UUID(uuidString: url.lastPathComponent) != nil { collect(url) }
        for app in applications where !app.path.hasPrefix("/System/") {
            for path in ["Contents/Library/SystemExtensions", "Contents/Library/Extensions"] {
                collect(app.appendingPathComponent(path), owner: app)
            }
        }
        results.sort { $0.bundle == $1.bundle ? $0.id < $1.id : $0.bundle < $1.bundle }
        return Scan(items: results, skipped: skipped)
    }

    func matches(_ text: String) -> Bool {
        text.isEmpty || [id, bundle, version, build].contains { $0.localizedCaseInsensitiveContains(text) }
    }

    private func validateExport(_ parent: URL) throws {
        guard let item = Self(url), item.stamp == stamp, item.bundle == bundle, item.build == build,
              item.version == version else { throw ToolError(tr("Файл изменился", "File changed") + " · " + url.path) }
        let path = try DiskStamp.canonical(parent)
        let root = try DiskStamp.canonical(url)
        guard path != root, !path.hasPrefix(root + "/") else { throw CocoaError(.fileWriteInvalidFileName) }
    }

    static func export(_ items: [Self], to destination: URL) async throws {
        guard !items.isEmpty else { throw CocoaError(.fileNoSuchFile) }
        let base = destination.deletingLastPathComponent()
        for item in items { try item.validateExport(base) }
        let stage = base.appendingPathComponent(".clicknwin-" + UUID().uuidString)
        let fm = FileManager.default
        try fm.createDirectory(at: stage, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? fm.removeItem(at: stage) }
        var entries: [[String:String]] = []
        for (i, item) in items.enumerated() {
            try Task.checkCancellation()
            let name = String(format: "%04d.zip", i + 1)
            try await item.export(to: stage.appendingPathComponent(name))
            entries.append(["bundleID": item.bundle, "version": item.version, "build": item.build,
                            "source": item.url.path, "archive": name])
        }
        let data = try JSONSerialization.data(withJSONObject: entries, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: stage.appendingPathComponent("manifest.json"), options: .withoutOverwriting)
        guard renamex_np(stage.path, destination.path, UInt32(RENAME_EXCL)) == 0 else {
            throw ToolError(String(cString: strerror(errno)))
        }
    }

    func older(than others: [Self]) -> Bool {
        others.contains { other in
            other.bundle == bundle && !build.isEmpty && other.build.compare(build, options: .numeric) == .orderedDescending
        }
    }

    func export(to destination: URL) async throws {
        try validateExport(destination.deletingLastPathComponent())
        let temp = destination.deletingLastPathComponent().appendingPathComponent(UUID().uuidString + ".zip")
        defer { try? FileManager.default.removeItem(at: temp) }
        _ = try await MacCommand.run("/usr/bin/ditto", ["-c", "-k", "--keepParent", url.path, temp.path], timeout: 600).checked()
        _ = try await MacCommand.run("/usr/bin/unzip", ["-tq", temp.path], timeout: 600).checked()
        try validateExport(destination.deletingLastPathComponent())
        guard renamex_np(temp.path, destination.path, UInt32(RENAME_EXCL)) == 0 else {
            throw ToolError(String(cString: strerror(errno)))
        }
    }
}

/// macOS Installer packages must be flat regular files. macOS Installer performs the
/// actual installation and any further authorization and compatibility checks.
struct InstallerPackage: Identifiable, Sendable {
    let url: URL
    private let stamp: DiskStamp
    let size: Int64
    var id: String { url.path }

    init?(_ url: URL) {
        var info = stat()
        guard url.isFileURL, ["pkg", "mpkg"].contains(url.pathExtension.lowercased()),
              lstat(url.path, &info) == 0, info.st_mode & S_IFMT == S_IFREG, info.st_size > 0 else { return nil }
        self.url = url
        self.stamp = DiskStamp(info)
        self.size = info.st_size
    }

    var unchanged: Bool {
        guard let current = Self(url) else { return false }
        return current.stamp == stamp && current.size == size
    }

    func inspect() async throws -> ToolOutput {
        guard unchanged else { throw CocoaError(.fileReadNoSuchFile) }
        let result = try await MacCommand.run("/usr/sbin/pkgutil", ["--check-signature", url.path], timeout: 180)
        guard unchanged else { throw ToolError(tr("Файл изменился", "File changed") + " · " + url.path) }
        return result
    }

    static func find(in root: URL) throws -> (items: [Self], limited: Bool) {
        let keys: Set<URLResourceKey> = [.isDirectoryKey, .isSymbolicLinkKey, .isPackageKey]
        var items: [Self] = []
        var limited = false
        guard let listing = FileManager.default.enumerator(at: root, includingPropertiesForKeys: Array(keys),
            options: [.skipsHiddenFiles, .skipsPackageDescendants], errorHandler: { _, _ in limited = true; return true })
            else { throw CocoaError(.fileReadNoPermission) }
        var visited = 0
        for case let file as URL in listing {
            try Task.checkCancellation()
            visited += 1
            if visited > 25000 || items.count >= 200 { limited = true; break }
            let values = try? file.resourceValues(forKeys: keys)
            if values?.isSymbolicLink == true { listing.skipDescendants(); continue }
            if values?.isDirectory == true {
                if listing.level >= 6 { listing.skipDescendants(); limited = true }
            } else if let package = Self(file) { items.append(package) }
        }
        items.sort { $0.id.localizedStandardCompare($1.id) == .orderedAscending }
        return (items, limited)
    }
}
