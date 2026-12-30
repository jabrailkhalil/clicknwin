import Foundation
import Darwin

enum Cache {
    static var root: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Caches", isDirectory: true)
    }

    static func canTrash(_ url: URL, under root: URL = root) -> Bool {
        let path = root.standardizedFileURL.path
        guard root.resolvingSymlinksInPath().path == path,
              url.deletingLastPathComponent().standardizedFileURL.path == path,
              url.resolvingSymlinksInPath().path == url.path,
              let info = try? url.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey, .isVolumeKey])
        else { return false }
        return info.isDirectory == true && info.isSymbolicLink != true && info.isVolume != true
    }

    // Only the contents that were reviewed are moved. Newly created files and the cache
    // directories themselves stay where their applications expect them.
    enum Scope: Hashable, Sendable {
        case caches, temporary, downloads, diagnostics, edgeUpdates, edgeHomebrew
        case namedCache(String)
        case web(app: String, directory: String)

        static let webApps = ["Code", "Code - Insiders", "discord", "Slack", "Obsidian", "Spotify", "Notion", "Cursor"]
        static let webFolders = ["Cache", "Code Cache", "GPUCache", "ShaderCache", "DawnCache"]

        static var standard: [Scope] {
            var list: [Scope] = [.caches, .temporary]
            for app in webApps {
                for directory in webFolders {
                    let source = Scope.web(app: app, directory: directory)
                    if let root = source.url, FileManager.default.fileExists(atPath: root.path) { list.append(source) }
                }
            }
            return list
        }

        static func profile(_ id: String) -> Scope? {
            let parts = id.components(separatedBy: "/")
            if parts.count == 2, parts[0] == "cache", recognized(parts[1]) { return .namedCache(parts[1]) }
            if parts.count == 3, parts[0] == "web", webApps.contains(parts[1]), webFolders.contains(parts[2]) {
                return .web(app: parts[1], directory: parts[2])
            }
            return nil
        }

        private static func recognized(_ name: String) -> Bool {
            let key = name.lowercased()
            return known[key] != nil || packages.contains(key)
        }

        var shallow: Bool { self == .downloads || self == .diagnostics || self == .edgeHomebrew }

        var url: URL? {
            let fm = FileManager.default
            switch self {
            case .caches: return Cache.root
            case let .namedCache(name):
                guard Self.recognized(name) else { return nil }
                return Cache.root.appendingPathComponent(name, isDirectory: true)
            case .diagnostics:
                return fm.homeDirectoryForCurrentUser.appendingPathComponent("Library/Logs/DiagnosticReports", isDirectory: true)
            case .edgeUpdates: return Cache.root.appendingPathComponent("com.microsoft.EdgeUpdater", isDirectory: true)
            case .edgeHomebrew: return Cache.root.appendingPathComponent("Homebrew/downloads", isDirectory: true)
            case .temporary:
                guard let path = try? DiskStamp.canonical(fm.temporaryDirectory),
                      path.hasPrefix("/private/var/folders/"), path.hasSuffix("/T") else { return nil }
                return URL(fileURLWithPath: path, isDirectory: true)
            case .downloads: return fm.urls(for: .downloadsDirectory, in: .userDomainMask).first
            case let .web(app, directory):
                guard Self.webApps.contains(app), Self.webFolders.contains(directory) else { return nil }
                return fm.homeDirectoryForCurrentUser
                    .appendingPathComponent("Library/Application Support", isDirectory: true)
                    .appendingPathComponent(app, isDirectory: true)
                    .appendingPathComponent(directory, isDirectory: true)
            }
        }

        func validatedURL() throws -> URL {
            guard let url, try DiskStamp.canonical(url) == url.path else { throw DiskIssue.protected }
            let values = try url.resourceValues(forKeys: [.isDirectoryKey, .isVolumeKey, .volumeIsLocalKey])
            guard values.isDirectory == true, values.isVolume != true, values.volumeIsLocal == true
            else { throw DiskIssue.protected }
            return url
        }
    }

    static var personalFolders: [String] {
        let fm = FileManager.default
        let directories: [FileManager.SearchPathDirectory] = [
            .desktopDirectory, .documentDirectory, .downloadsDirectory, .picturesDirectory,
            .moviesDirectory, .musicDirectory
        ]
        return directories.flatMap { key in
            fm.urls(for: key, in: .userDomainMask).flatMap { [$0.path, try? DiskStamp.canonical($0)].compactMap { $0 } }
        }
    }

    struct Category: Identifiable, Sendable {
        enum Kind: Sendable { case standard, package, additional, downloads, diagnostics, edge }
        let id: String
        let name: String
        let scope: Scope
        let kind: Kind
        let tokens: [String]
        var files: [DiskIndex.Entry] = []
        var bytes: Int64 = 0
        var recent: Int64 = 0
        var omitted = 0
        var busy = false
        var age: Age = .week
        var manual: Bool { kind != .standard && kind != .package }
        var available: Bool { !busy && !files.isEmpty }

        func active(_ running: Set<String>) -> Bool {
            tokens.contains { token in
                running.contains { process in
                    process == token || process.hasPrefix(token + ".") || process.hasPrefix(token + " ")
                }
            }
        }
    }

    struct Review: Sendable {
        var groups: [Category] = []
        var skipped = 0
        var partial = false
        var recent: Int64 { groups.reduce(0) { $0 + $1.recent } }
        var excluded: Int { skipped + groups.reduce(0) { $0 + $1.omitted } }
        var running: Int64 { groups.filter(\.busy).reduce(0) { $0 + $1.bytes } }
    }

    struct Receipt: Sendable {
        var moved = 0
        var bytes: Int64 = 0
        var errors = 0
        var cancelled = false
        var examples: [String] = []
    }

    private static let packages: Set<String> = ["homebrew", "pip", "yarn", "org.swift.swiftpm", "gradle", "cocoapods"]
    private static let known: [String: [String]] = [
        "google": ["com.google.chrome", "google chrome", "com.google.keystone"],
        "firefox": ["org.mozilla.firefox", "firefox"], "org.mozilla.firefox": ["org.mozilla.firefox", "firefox"],
        "com.apple.safari": ["com.apple.safari", "safari"], "microsoft edge": ["com.microsoft.edgemac", "microsoft edge"],
        "com.microsoft.edgemac": ["com.microsoft.edgemac", "microsoft edge"],
        "com.microsoft.vscode": ["com.microsoft.vscode", "code", "visual studio code"],
        "com.spotify.client": ["com.spotify.client", "spotify"], "com.tinyspeck.slackmacgap": ["slack"],
        "com.hnc.discord": ["discord"], "com.apple.metal": ["com.apple.metal"],
        "org.videolan.vlc": ["org.videolan.vlc", "vlc"], "org.telegram.telegram": ["telegram"]
    ]
    private static let protectedSuffixes: Set<String> = [
        "plist", "sqlite", "sqlite3", "db", "keychain", "keychain-db", "pem", "p12", "key", "mobileprovision",
        "pages", "numbers", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "pdf", "rtf", "psd", "prproj", "blend"
    ]

    // SQLite can keep the only committed copy of a page in the WAL. Companion
    // files also occur beside databases with no extension, e.g. Chromium History.
    private static func protectedData(_ file: DiskIndex.Entry) -> Bool {
        protectedSuffixes.contains(file.suffix) || file.folded.hasSuffix("-wal") ||
            file.folded.hasSuffix("-shm") || file.folded.hasSuffix("-journal")
    }

    private static func category(scope: Scope, name: String) -> Category {
        switch scope {
        case .caches, .namedCache:
            let key = name.lowercased()
            let kind: Category.Kind = packages.contains(key) ? .package : known[key] == nil ? .additional : .standard
            return Category(id: "cache/" + name, name: name, scope: scope, kind: kind, tokens: known[key] ?? [key])
        case .diagnostics:
            return Category(id: "diagnostics", name: tr("Отчёты о сбоях и диагностике", "Crash and diagnostic reports"),
                            scope: scope, kind: .diagnostics, tokens: [])
        case .edgeUpdates, .edgeHomebrew:
            let label = scope == .edgeUpdates ? "EdgeUpdater" : "Homebrew"
            return Category(id: "edge/" + label, name: "Microsoft Edge · " + label,
                            scope: scope, kind: .edge,
                            tokens: ["com.microsoft.edgemac", "microsoft edge", "com.microsoft.edgeupdater",
                                     "edgeupdater", "microsoft autoupdate", "com.microsoft.autoupdate2"])
        case .temporary:
            return Category(id: "tmp", name: tr("Временные файлы", "Temporary files"),
                            scope: scope, kind: .standard, tokens: [])
        case .downloads:
            return Category(id: "downloads", name: tr("Загрузки", "Downloads"),
                            scope: scope, kind: .downloads, tokens: [])
        case let .web(app, directory):
            let tokens = app == "Code" ? ["visual studio code", "code", "com.microsoft.vscode"] : [app.lowercased()]
            return Category(id: "web/" + app + "/" + directory, name: app + " · " + directory,
                            scope: scope, kind: .standard, tokens: tokens)
        }
    }

    // The Edge-specific scopes accept only complete, versioned installer filenames.
    private static func edgePackage(_ file: DiskIndex.Entry) -> Bool {
        ["dmg", "pkg"].contains(file.suffix) && file.folded.contains("microsoftedge")
    }

    private static func installer(_ file: DiskIndex.Entry, homebrew: Bool) -> Bool {
        guard edgePackage(file) else { return false }
        let prefix = homebrew ? #"^[0-9a-f]{64}--"# : "^"
        let pattern = prefix + #"MicrosoftEdge-[0-9]{1,6}(?:\.[0-9]{1,6}){3}\.(?:dmg|pkg)\z"#
        return file.name.range(of: pattern, options: [.regularExpression, .caseInsensitive]) != nil
    }

    private static func accepts(_ file: DiskIndex.Entry, in scope: Scope, root: String, name: String) -> Bool {
        switch scope {
        case .downloads: return file.parentPath == root
        case .diagnostics:
            return file.parentPath == root && ["ips", "spin", "diag", "dpsub", "crash", "hang"].contains(file.suffix)
        case .edgeUpdates:
            return installer(file, homebrew: false) && [root, root + "/Downloads", root + "/Download"].contains(file.parentPath)
        case .edgeHomebrew: return file.parentPath == root && installer(file, homebrew: true)
        case .temporary: return ["tmp", "temp"].contains(file.suffix)
        case .caches, .namedCache, .web:
            // Even unrecognized Edge packages stay out of ordinary cache selections.
            return name.lowercased() != "com.microsoft.edgeupdater" && !edgePackage(file)
        }
    }

    // This is a pure review step. It cannot authorize paths outside a fixed Scope during execution.
    static func review(_ disk: DiskIndex, scope: Scope, running: Set<String>,
                       excluding protected: [String], age: Age = .week, now: Date = Date()) throws -> Review {
        var result = Review(skipped: disk.skipped, partial: disk.limited)
        var groups: [String: Category] = [:]
        let cutoff = age.cutoff(now)
        let root = disk.root.path
        var categoryName = ""
        for file in disk.entries.dropFirst() {
            if file.id.isMultiple(of: 512) { try Task.checkCancellation() }
            if file.parent == 0 { categoryName = file.name }
            guard !file.directory else { continue }
            if scope == .caches && file.parent == 0 { result.skipped += 1; continue }
            let key: String
            if case let .namedCache(name) = scope { key = name }
            else { key = scope == .caches ? categoryName : "" }
            guard accepts(file, in: scope, root: root, name: key) else { continue }
            if groups[key] == nil {
                var group = category(scope: scope, name: key)
                group.age = age
                groups[key] = group
            }
            guard file.size > 0, file.canMove, file.path.hasPrefix(root + "/") else {
                groups[key]?.omitted += 1
                continue
            }
            if scope != .downloads {
                guard !protectedData(file), !intersects(file.path, protected) else {
                    groups[key]?.omitted += 1
                    continue
                }
                if file.stamp.modified >= cutoff {
                    groups[key]?.recent += file.size
                    continue
                }
            }
            groups[key]?.files.append(file)
            groups[key]?.bytes += file.size
        }
        result.groups = groups.values.map { group in
            var category = group
            category.busy = category.active(running)
            category.files.sort { $0.size > $1.size }
            return category
        }
        result.groups.sort { $0.bytes > $1.bytes }
        return result
    }

    private static func intersects(_ path: String, _ protected: [String]) -> Bool {
        protected.contains { path == $0 || path.hasPrefix($0 + "/") }
    }

    static func inspect(downloads: Bool, running: Set<String>, age: Age = .week,
                        diagnostics: Bool = false, edge: Bool = false, profile: Profile? = nil,
                        excluded: Set<String> = [], progress: @Sendable (String) -> Void) throws -> Review {
        var all = Review()
        let scopes: [Scope]
        if let profile {
            scopes = profile.scopes(excluding: excluded)
        } else if downloads { scopes = [.downloads] }
        else { scopes = Scope.standard + (diagnostics ? [.diagnostics] : []) + (edge ? [.edgeUpdates, .edgeHomebrew] : []) }
        guard !scopes.isEmpty else { return all }
        let protected = personalFolders
        for scope in scopes {
            try Task.checkCancellation()
            do {
                let folder = try scope.validatedURL()
                if scope != .downloads && intersects(folder.path, protected) { all.skipped += 1; continue }
                progress(folder.path)
                let disk = try DiskIndex.scan(folder, limit: 500_000, shallow: scope.shallow)
                guard disk.root.path == folder.path else { throw DiskIssue.changed }
                let review = try review(disk, scope: scope, running: running, excluding: protected, age: profile?.age ?? age)
                all.groups += review.groups
                all.skipped += review.skipped
                all.partial = all.partial || review.partial
            } catch is CancellationError { throw CancellationError() }
            catch {
                if scope == .downloads || scope == .caches { throw error }
                all.skipped += 1
            }
        }
        all.groups.sort { $0.bytes > $1.bytes }
        return all
    }

    static func validate(_ file: DiskIndex.Entry, category: Category, running: Set<String>,
                         excluding protected: [String]) throws {
        let scope = category.scope
        let root = try scope.validatedURL().path
        guard file.canMove, file.path.hasPrefix(root + "/"), !category.active(running) else { throw DiskIssue.protected }
        let name: String
        switch scope {
        case .caches:
            guard file.parentPath != root, let first = file.path.dropFirst(root.count + 1).split(separator: "/").first
            else { throw DiskIssue.protected }
            name = String(first)
        case let .namedCache(folder): name = folder
        default: name = ""
        }
        let expected = Self.category(scope: scope, name: name)
        guard expected.id == category.id, expected.kind == category.kind, !expected.active(running),
              accepts(file, in: scope, root: root, name: name) else { throw DiskIssue.protected }
        if scope != .downloads {
            guard !intersects(file.path, protected), !protectedData(file),
                  file.stamp.modified < category.age.cutoff(Date()) else { throw DiskIssue.protected }
        }
        // Verify identity and check for a conflicting advisory lock without changing the file.
        try file.withVerifiedFile { handle in
            guard flock(handle.fileDescriptor, LOCK_EX | LOCK_NB) == 0 else { throw DiskIssue.protected }
            flock(handle.fileDescriptor, LOCK_UN)
        }
    }

    static func execute(_ groups: [Category], running: @Sendable () async -> Set<String>,
                        progress: @Sendable (Int) -> Void) async -> Receipt {
        var receipt = Receipt()
        var completed = 0
        let protected = personalFolders
        for group in groups {
            var active = await running()
            for item in group.files {
                if Task.isCancelled { receipt.cancelled = true; return receipt }
                if completed.isMultiple(of: 50) { active = await running(); progress(completed) }
                do {
                    try validate(item, category: group, running: active, excluding: protected)
                    try item.moveToTrash()
                    if FileManager.default.fileExists(atPath: item.path) { throw DiskIssue.changed }
                    receipt.moved += 1
                    receipt.bytes += item.size
                } catch {
                    receipt.errors += 1
                    if receipt.examples.count < 8 { receipt.examples.append(item.path + " · " + error.localizedDescription) }
                }
                completed += 1
            }
        }
        return receipt
    }
}
