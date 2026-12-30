import Foundation
import Darwin

struct PackageCacheFile: Identifiable, Equatable, Sendable {
    let url: URL
    let stamp: PackageStamp
    var id: String { url.path }
    // Homebrew uses a URL hash as the prefix. This is not a content digest.
    var exportName: String { String(url.lastPathComponent.prefix(64)) + ".cache" }

    fileprivate init?(_ path: String, downloads: URL) {
        let prefix = downloads.path + "/"
        guard path.hasPrefix(prefix) else { return nil }
        let name = String(path.dropFirst(prefix.count))
        guard name.utf8.count > 66, name.utf8.count <= 255,
              name.utf8.prefix(64).allSatisfy({ (48...57).contains($0) || (97...102).contains($0) }),
              name.dropFirst(64).hasPrefix("--"),
              !name.contains("/"), !name.contains("\\"),
              name.rangeOfCharacter(from: .controlCharacters) == nil,
              ![".incomplete", ".part", ".lock"].contains(where: name.lowercased().hasSuffix) else { return nil }
        let url = downloads.appendingPathComponent(name, isDirectory: false)
        var metadata = stat()
        guard url.path == path, let stamp = PackageStamp(url), !stamp.directory,
              lstat(url.path, &metadata) == 0, metadata.st_flags & UInt32(SF_DATALESS) == 0,
              stamp.user == geteuid(), stamp.bytes > 0 else { return nil }
        self.url = url
        self.stamp = stamp
    }

    var unchanged: Bool { PackageStamp(url) == stamp }
}

struct PackageCacheResult: Sendable {
    let package: BrewPackage
    let primary: PackageCacheFile
    let additional: [PackageCacheFile]
    var files: [PackageCacheFile] { [primary] + additional }
}

enum PackageCache {
    typealias Runner = @Sendable ([String]) async throws -> String

    static var invalid: Homebrew.Failure {
        Homebrew.Failure(message: tr("Не удалось подтвердить файл в кэше Homebrew. Повтори загрузку.",
                                     "Could not verify the file in the Homebrew cache. Retry the download."))
    }

    static func arguments(_ package: BrewPackage) throws -> [String] {
        guard package.product != nil,
              BrewPackage(token: package.token, formula: package.formula) == package else { throw invalid }
        // Homebrew explicitly rejects --deps together with --cask.
        return ["fetch", "--verbose"] + (package.formula ? ["--deps", "--formula"] : ["--cask"]) + [package.token]
    }

    private static func run(_ arguments: [String]) async throws -> String {
        guard let executable = Homebrew.executable else { throw CocoaError(.fileNoSuchFile) }
        return try await command(executable, arguments)
    }

    static func command(_ executable: URL, _ arguments: [String]) async throws -> String {
        try Task.checkCancellation()
        let process = Process()
        let task = Task.detached(priority: .utility) {
            let (_, output) = try PackageProcess.run(executable, arguments, json: true, cacheProcess: process)
            return String(decoding: output, as: UTF8.self)
        }
        return try await withTaskCancellationHandler {
            do {
                let output = try await task.value
                try Task.checkCancellation()
                return output
            } catch {
                try Task.checkCancellation()
                throw error
            }
        } onCancel: {
            task.cancel()
            if process.isRunning { process.interrupt() }
            DispatchQueue.global(qos: .utility).asyncAfter(deadline: .now() + 5) {
                if process.isRunning { process.terminate() }
            }
        }
    }

    private static func path(_ response: String) throws -> String {
        let lines = response.split(whereSeparator: \.isNewline)
        guard lines.count == 1, let line = lines.first, line.hasPrefix("/"),
              line.rangeOfCharacter(from: .controlCharacters) == nil else { throw invalid }
        return String(line)
    }

    private static func ownedDirectory(_ url: URL) -> Bool {
        guard let stamp = PackageStamp(url) else { return false }
        return stamp.directory && stamp.user == geteuid()
    }

    static func fetch(_ package: BrewPackage, using runner: Runner = run) async throws -> PackageCacheResult {
        let options = try arguments(package)
        try Task.checkCancellation()
        let rootPath = try path(await runner(["--cache"]))
        let root = URL(fileURLWithPath: rootPath, isDirectory: true)
        let downloads = root.appendingPathComponent("downloads", isDirectory: true)
        // A new installation may not have a downloads directory yet. Never
        // submit a fetch into an existing redirected or foreign cache.
        guard root.path == rootPath, !rootPath.contains("/../"), !rootPath.contains("/./"),
              (ownedDirectory(root) && (ownedDirectory(downloads) || PackageStamp.missing(downloads)))
                || (PackageStamp.missing(root) && ownedDirectory(root.deletingLastPathComponent())) else { throw invalid }
        try Task.checkCancellation()
        let output = try await runner(options)
        try Task.checkCancellation()
        // Resolve the principal artifact independently of human-readable progress output.
        let expected = try path(await runner(["--cache", "--" + package.source, package.token]))
        try Task.checkCancellation()
        guard ownedDirectory(root), ownedDirectory(downloads),
              let primary = PackageCacheFile(expected, downloads: downloads) else { throw invalid }

        // Restrict optional dependency discovery to real, explicitly listed files.
        // Never enumerate the cache. Older brew versions may not print this section.
        var additional: [PackageCacheFile] = []
        if package.formula {
            var listing = false
            var includesPrimary = false
            var seen = Set([primary.id])
            for line in output.split(whereSeparator: \.isNewline) {
                if line == "==> Download locations" { listing = true; continue }
                if !line.hasPrefix("/") { listing = false }
                if listing && line == primary.id { includesPrimary = true }
                guard listing, let file = PackageCacheFile(String(line), downloads: downloads),
                      seen.insert(file.id).inserted else { continue }
                additional.append(file)
            }
            if !includesPrimary { additional.removeAll() }
        }
        return PackageCacheResult(package: package, primary: primary, additional: additional)
    }

    static func files(_ results: [PackageCacheResult]) throws -> [PackageCacheFile] {
        var unique: [String: PackageCacheFile] = [:]
        for file in results.flatMap(\.files) {
            if let other = unique[file.exportName], other != file { throw invalid }
            unique[file.exportName] = file
        }
        return unique.values.sorted { $0.exportName < $1.exportName }
    }
}
