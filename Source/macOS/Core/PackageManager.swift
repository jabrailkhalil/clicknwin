import Foundation
import Darwin

struct BrewPackage: Identifiable, Hashable, Sendable {
    let token: String
    let formula: Bool
    var source: String { formula ? "formula" : "cask" }
    var id: String { source + ":" + token }
    var product: Product? { Product.indexed[id] }
    var name: String { product?.name ?? token }

    init(_ product: Product) {
        token = product.token
        formula = product.formula
    }

    init?(token: String, formula: Bool) {
        // Only local, unqualified package names. Never pass an option, path or tap to brew.
        guard (1...128).contains(token.utf8.count),
              let first = token.utf8.first, Self.alphanumeric(first),
              token.utf8.allSatisfy({ Self.alphanumeric($0) || "+@-_.".utf8.contains($0) }),
              !token.contains("..") else { return nil }
        self.token = token
        self.formula = formula
    }

    private static func alphanumeric(_ c: UInt8) -> Bool {
        (97...122).contains(c) || (48...57).contains(c)
    }
}

struct BrewUpdate: Identifiable, Equatable, Sendable {
    let package: BrewPackage
    let installed: String
    let latest: String
    var id: String { package.id }

    private struct Result: Decodable {
        let casks: [Row]
        let formulae: [Row]
    }

    private struct Row: Decodable {
        let name: String
        let installed_versions: [String]
        let current_version: String
        let pinned: Bool?
    }

    static func parse(_ data: Data, local: Set<BrewPackage>) throws -> [BrewUpdate] {
        let response = try JSONDecoder().decode(Result.self, from: data)
        var seen = Set<BrewPackage>()
        var updates: [BrewUpdate] = []
        for (formula, rows) in [(false, response.casks), (true, response.formulae)] {
            for row in rows {
                guard let package = BrewPackage(token: row.name, formula: formula),
                      local.contains(package), row.pinned != true, !row.installed_versions.isEmpty,
                      !row.current_version.isEmpty, seen.insert(package).inserted else { continue }
                updates.append(BrewUpdate(package: package, installed: row.installed_versions.joined(separator: ", "),
                                          latest: row.current_version))
            }
        }
        return updates.sorted { $0.package.name.localizedStandardCompare($1.package.name) == .orderedAscending }
    }
}

enum BrewAction: String, Codable, Sendable {
    case install, upgrade, uninstall

    var title: String {
        switch self {
        case .install: tr("Установить", "Install")
        case .upgrade: tr("Обновить", "Update")
        case .uninstall: tr("Удалить", "Uninstall")
        }
    }

    func arguments(_ package: BrewPackage) -> [String] {
        var args = [rawValue, "--" + package.source]
        if self == .upgrade && !package.formula { args.append("--greedy-auto-updates") }
        args.append(package.token)
        return args
    }
}

enum Homebrew {
    static var executable: URL? {
        #if arch(arm64)
        let candidates = ["/opt/homebrew/bin/brew", "/usr/local/bin/brew"]
        #else
        let candidates = ["/usr/local/bin/brew"]
        #endif
        return candidates.first(where: FileManager.default.isExecutableFile).map { URL(fileURLWithPath: $0) }
    }

    static var prefix: URL? { executable?.deletingLastPathComponent().deletingLastPathComponent() }

    static func arguments(_ ids: Set<String>) -> [String] {
        ["install", "--cask"] + Product.selected(ids).filter { !$0.formula }.map(\.token)
    }

    // Local receipt lookup is offline and does not run Homebrew during app launch.
    static func receipts(under prefix: URL? = prefix) -> [BrewPackage: String] {
        inventory(under: prefix).mapValues(\.version)
    }

    static func inventory(under prefix: URL? = prefix) -> [BrewPackage: BrewReceipt] {
        guard let prefix else { return [:] }
        let fm = FileManager.default
        var results: [BrewPackage: BrewReceipt] = [:]
        for (folder, isFormula) in [("Cellar", true), ("Caskroom", false)] {
            let root = prefix.appendingPathComponent(folder)
            guard let tokens = try? fm.contentsOfDirectory(atPath: root.path) else { continue }
            for token in tokens {
                guard let item = BrewPackage(token: token, formula: isFormula),
                      let receipt = BrewReceipt.read(item, prefix: prefix) else { continue }
                results[item] = receipt
            }
        }
        return results
    }

    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    static func updates(refresh: Bool = true) throws -> [BrewUpdate] {
        guard let executable else { throw CocoaError(.fileNoSuchFile) }
        let (_, output) = try PackageProcess.run(executable, ["outdated", "--json=v2", "--greedy-auto-updates"],
                                                 json: true, refresh: refresh)
        return try BrewUpdate.parse(output, local: Set(receipts().keys))
    }

    static func validate(_ action: BrewAction, _ item: BrewPackage, expected: BrewReceipt?, prefix: URL) throws {
        if action != .uninstall, let requirement = item.product?.restriction {
            throw Failure(message: "\(item.name) · \(requirement)")
        }
        let receipt = BrewReceipt.read(item, prefix: prefix)
        // An existing directory without a valid receipt can belong to another tap.
        // Do not let an install silently adopt it or follow a dangling link.
        var metadata = stat()
        let folder = BrewReceipt.directory(item, prefix: prefix)
        let root = folder.deletingLastPathComponent()
        let validRoot = PackageStamp(root) != nil || (lstat(root.path, &metadata) != 0 && errno == ENOENT && PackageStamp(prefix) != nil)
        let missing = lstat(folder.path, &metadata) != 0 && errno == ENOENT
        guard validRoot, receipt == expected, receipt?.unsafeLinks != true,
              action == .install ? (missing && item.product != nil) : receipt != nil else {
            throw Failure(message: tr("Состав программ изменился. Обнови список.", "Installed packages changed. Refresh first."))
        }
    }

    // Missing metadata is not proof of removal. A replaced, unreadable or still
    // populated Caskroom/Cellar folder disqualifies a successful uninstall.
    static func uninstalled(_ item: BrewPackage, prefix: URL? = prefix) -> Bool {
        guard let prefix else { return false }
        let folder = BrewReceipt.directory(item, prefix: prefix)
        if PackageStamp.missing(folder) { return true }
        guard PackageStamp(folder)?.directory == true else { return false }
        return (try? FileManager.default.contentsOfDirectory(atPath: folder.path).isEmpty) == true
    }

    static func perform(_ action: BrewAction, _ item: BrewPackage, expected: BrewReceipt?) throws -> (Int32, String) {
        guard let executable else { throw CocoaError(.fileNoSuchFile) }
        try validate(action, item, expected: expected, prefix: executable.deletingLastPathComponent().deletingLastPathComponent())
        let (status, data) = try PackageProcess.run(executable, action.arguments(item), json: false)
        return (status, String(decoding: data, as: UTF8.self))
    }
}

enum PackageProcess {
    private static func scratchFile() throws -> FileHandle {
        let path = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString).path
        let fd = open(path, O_RDWR | O_CREAT | O_EXCL, 0o600)
        guard fd >= 0 else { throw CocoaError(.fileWriteUnknown) }
        unlink(path)
        return FileHandle(fileDescriptor: fd, closeOnDealloc: true)
    }

    private static func tail(_ handle: FileHandle, limit: Int) throws -> Data {
        let length = try handle.seekToEnd()
        try handle.seek(toOffset: length > limit ? length - UInt64(limit) : 0)
        return try handle.read(upToCount: limit) ?? Data()
    }

    // Run and wait on the same thread. A GUI installer can inherit open streams,
    // so waiting for EOF on a pipe could stall the queue after brew exits.
    static func run(_ brew: URL, _ arguments: [String], json: Bool, refresh: Bool = false,
                    cacheProcess: Process? = nil) throws -> (Int32, Data) {
        let process = cacheProcess ?? Process()
        process.executableURL = brew
        process.arguments = arguments
        process.currentDirectoryURL = FileManager.default.homeDirectoryForCurrentUser
        var environment = ProcessInfo.processInfo.environment
        environment["PATH"] = brew.deletingLastPathComponent().path + ":/usr/bin:/bin:/usr/sbin:/sbin"
        environment["HOMEBREW_NO_INSTALL_CLEANUP"] = "1"
        environment["HOMEBREW_NO_INSTALL_UPGRADE"] = "1"
        environment["HOMEBREW_NO_AUTOREMOVE"] = "1"
        environment["HOMEBREW_NO_ANALYTICS"] = "1"
        environment["HOMEBREW_NO_ENV_HINTS"] = "1"
        environment["HOMEBREW_NO_COLOR"] = "1"
        environment["HOMEBREW_NO_AUTO_UPDATE"] = json && refresh ? nil : "1"
        process.environment = environment
        let output = try scratchFile()
        defer { try? output.close() }
        let errors = json ? try scratchFile() : nil
        defer { try? errors?.close() }
        process.standardOutput = output
        process.standardError = errors ?? output
        process.standardInput = FileHandle.nullDevice
        if cacheProcess != nil { try Task.checkCancellation() }
        try process.run()
        // Close the cancellation race between creating the task and spawning brew.
        if cacheProcess != nil && Task.isCancelled && process.isRunning { process.interrupt() }
        if json {
            // Metadata and Store downloads only. Never interrupt an installer.
            let downloading = cacheProcess != nil && arguments.first == "fetch"
            let deadline = DispatchTime.now() + (downloading ? 7200 : 120)
            let timer = DispatchSource.makeTimerSource(queue: .global(qos: .utility))
            timer.schedule(deadline: deadline)
            timer.setEventHandler {
                if process.isRunning { process.terminate() }
            }
            timer.resume()
            process.waitUntilExit()
            timer.cancel()
            if DispatchTime.now() >= deadline {
                throw Homebrew.Failure(message: tr("Превышено время ожидания", "Command timed out"))
            }
        } else {
            process.waitUntilExit()
        }
        if process.terminationStatus != 0, let errors {
            let text = try tail(errors, limit: 4096)
            throw Homebrew.Failure(message: "Homebrew (\(process.terminationStatus)) · " + String(decoding: text, as: UTF8.self))
        }
        return (process.terminationStatus, try tail(output, limit: json ? 8 * 1024 * 1024 : 32768))
    }
}
