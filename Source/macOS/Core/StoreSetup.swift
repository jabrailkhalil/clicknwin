import Foundation

enum ShifrusArchive {
    static let filename = "Shifrus-macos-universal.zip"
    static let releases = URL(string: "https://github.com/jabrailkhalil/shifrus/releases")!
    static let modules = [(key: "easy", name: "EasyList"), (key: "ru", name: "RU AdList"),
                          (key: "privacy", name: "EasyPrivacy"), (key: "away", name: "AdAway")]

    static func safariFilters(in metadata: [String: Any]) -> [String] {
        modules.compactMap { metadata["ShifrusSafari_" + $0.key] as? Bool == true ? $0.name : nil }
    }

    static var bundled: URL? {
        Bundle.main.url(forResource: filename, withExtension: nil, subdirectory: "Extras")
    }

    // Export only. Finder handles copying or replacing the app after the
    // user has reviewed it. Never touch an installed bundle or its profile.
    static func export(_ archive: URL, to destination: URL) async throws {
        try Task.checkCancellation()
        let data = try await Task.detached { try verified(archive) }.value
        try await MacReleaseDownload.publish(data, source: releases, to: destination)
    }

    static func verified(_ archive: URL) throws -> Data {
        let file = try ToolFile(archive)
        let hash = try ToolFile(archive.appendingPathExtension("sha256"))
        guard file.size > 0, file.size <= MacRelease.maxArchiveBytes, hash.size == 65 else {
            throw MacReleaseDownload.Problem.size
        }
        let data = try Data(contentsOf: file.url)
        let expected = try Data(contentsOf: hash.url)
        try file.verify()
        try hash.verify()
        guard Data((MacReleaseDownload.hash(data) + "\n").utf8) == expected else {
            throw MacReleaseDownload.Problem.checksum
        }
        return data
    }
}

struct BrewInstaller: Sendable {
    let version: String
    let bytes: Int64
    let digest: String
    var source: URL { URL(string: "https://github.com/Homebrew/brew/releases/download/\(version)/Homebrew.pkg")! }

    static var toolsInstalled: Bool {
        FileManager.default.isExecutableFile(atPath: "/Library/Developer/CommandLineTools/usr/bin/git")
    }

    static func package(for host: MacHost) -> Self {
        host.arm && host.major >= 15 ? ClassicCatalog.modern : ClassicCatalog.compat
    }

    static func signedByHomebrew(_ report: String) -> Bool {
        report.split(whereSeparator: \.isNewline).contains {
            $0.trimmingCharacters(in: .whitespaces).hasPrefix("1. Developer ID Installer:") && $0.contains("(927JGANW46)")
        }
    }

    func verifyContents(_ file: URL) throws {
        let observed = try ToolFile(file)
        guard observed.size == bytes else { throw MacReleaseDownload.Problem.size }
        let data = try Data(contentsOf: file, options: .mappedIfSafe)
        guard MacReleaseDownload.hash(data) == digest else { throw MacReleaseDownload.Problem.checksum }
        try observed.verify()
    }

    // Called only after a user confirmation. Never invoke sudo, run a script or handle credentials.
    func openInstaller() async throws {
        guard Homebrew.executable == nil, Self.toolsInstalled else { throw CocoaError(.fileReadUnknown) }
        let fm = FileManager.default
        let folder = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
        try fm.createDirectory(at: folder, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        let file = folder.appendingPathComponent("Homebrew.pkg")
        var opened = false
        defer { if !opened { try? fm.removeItem(at: folder) } }
        _ = try await MacCommand.run("/usr/bin/curl", [
            "--disable", "--silent", "--show-error", "--fail", "--location", "--max-redirs", "4",
            "--proto", "=https", "--proto-redir", "=https", "--connect-timeout", "15", "--max-time", "600",
            "--max-filesize", String(bytes), "--output", file.path, source.absoluteString
        ], timeout: 610).checked()
        try verifyContents(file)
        try MacReleaseDownload.quarantine(file, source: source)
        let verified = try ToolFile(file)
        let report = try await MacCommand.run("/usr/sbin/pkgutil", ["--check-signature", file.path]).checked()
        guard Self.signedByHomebrew(report) else { throw MacReleaseArchive.Problem.signature }
        _ = try await MacCommand.run("/usr/sbin/spctl", ["--assess", "--type", "install", file.path], timeout: 75).checked()
        try verified.verify()
        guard Homebrew.executable == nil else { return }
        _ = try await MacCommand.run("/usr/bin/open", ["-b", "com.apple.installer", file.path]).checked()
        // Installer reads asynchronously. macOS owns the private temporary directory.
        opened = true
    }
}
