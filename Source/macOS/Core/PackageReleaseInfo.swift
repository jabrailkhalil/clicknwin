import Foundation

struct MacVersion: Comparable, CustomStringConvertible, Sendable {
    private let parts: [Int]

    init?(_ value: String) {
        let pieces = value.split(separator: ".", omittingEmptySubsequences: false)
        guard pieces.count == 3,
              pieces.allSatisfy({ (1...6).contains($0.utf8.count) && $0.utf8.allSatisfy { (48...57).contains($0) } })
        else { return nil }
        parts = pieces.compactMap { Int($0) }
        if description != value { return nil }
    }

    var description: String { parts.map(String.init).joined(separator: ".") }
    static func < (lhs: Self, rhs: Self) -> Bool { lhs.parts.lexicographicallyPrecedes(rhs.parts) }
}

enum MacReleaseTarget: String, Sendable, CaseIterable {
    case main, search, portable

    static var current: Self {
        if AppData.portable { return .portable }
        return AppData.identifier.hasSuffix(".search") ? .search : .main
    }
    private var suffix: String { self == .main ? "" : " " + rawValue.capitalized }
    var title: String { "cliknwin" + suffix }
    var bundle: String { "ClicknWin" + suffix + ".app" }
    var executable: String { "ClicknWin" + suffix.replacingOccurrences(of: " ", with: "") }
    var identifier: String { "dev.clickn.clicknwin.mac" + (self == .main ? "" : "." + rawValue) }

    func filename(_ version: MacVersion) -> String {
        let name = "ClicknWin" + suffix.replacingOccurrences(of: " ", with: "-")
        return "\(name)-macOS-\(version).zip"
    }
}

struct MacRelease: Sendable {
    static let releases = URL(string: "https://github.com/jabrailkhalil/clicknwin/releases")!
    private static let endpoint = URL(string: "https://api.github.com/repos/jabrailkhalil/clicknwin/releases?per_page=30")!
    private static let limit = 2 * 1024 * 1024
    let target: MacReleaseTarget
    let version: MacVersion
    let tag: String
    let filename: String
    let bytes: Int64
    let download: URL
    let digest: String?
    let checksum: Checksum?
    static let maxArchiveBytes: Int64 = 64 * 1024 * 1024

    struct Checksum: Sendable {
        let url: URL
        let bytes: Int64
        let digest: String?
    }

    static let installed = MacVersion(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "")
        ?? MacVersion("0.2.0")!
    static let interval: TimeInterval = 6 * 60 * 60
    var page: URL { Self.releases.appendingPathComponent("tag").appendingPathComponent(tag) }

    private struct Release: Decodable {
        let tag_name: String
        let draft: Bool
        let prerelease: Bool
        let assets: [Asset]
    }

    private struct Asset: Decodable {
        let name: String
        let browser_download_url: String
        let state: String
        let size: Int64
        let digest: String?
    }

    enum Problem: LocalizedError {
        case malformed, http(Int)
        var errorDescription: String? {
            switch self {
            case .malformed: tr("Не удалось проверить ответ GitHub.", "Could not validate the GitHub response.")
            case .http(let code): "GitHub · HTTP \(code)"
            }
        }
    }

    // Treat only the ZIP produced by this Mac target as a release.
    // A newer Windows-only tag must never trigger a Mac upgrade prompt.
    static func latest(in data: Data, target: MacReleaseTarget = .current) throws -> Self? {
        guard data.count <= limit, let releases = try? JSONDecoder().decode([Release].self, from: data) else {
            throw Problem.malformed
        }
        var result: Self?
        for release in releases where !release.draft && !release.prerelease {
            let tag = release.tag_name
            guard let prefix = ["macos-v", "macOS-v", "v"].first(where: { tag.hasPrefix($0) }),
                  let version = MacVersion(String(tag.dropFirst(prefix.count))) else { continue }
            let filename = target.filename(version)
            let expected = Self.releases.appendingPathComponent("download").appendingPathComponent(tag)
                .appendingPathComponent(filename)
            let matching = release.assets.filter { $0.name == filename }
            guard matching.count == 1, let asset = matching.first, asset.state == "uploaded",
                  (1...maxArchiveBytes).contains(asset.size), asset.browser_download_url == expected.absoluteString,
                  asset.digest == nil || sha256(asset.digest) != nil else { continue }
            if let result, result.version >= version { continue }
            let sums = release.assets.filter { $0.name == filename + ".sha256" }
            let checksumURL = expected.appendingPathExtension("sha256")
            var checksum: Checksum?
            if sums.count == 1, let sum = sums.first, sum.state == "uploaded", (1...1024).contains(sum.size),
               sum.browser_download_url == checksumURL.absoluteString, sum.digest == nil || sha256(sum.digest) != nil {
                checksum = Checksum(url: checksumURL, bytes: sum.size, digest: sha256(sum.digest))
            }
            result = Self(target: target, version: version, tag: tag, filename: filename, bytes: asset.size, download: expected,
                          digest: sha256(asset.digest), checksum: checksum)
        }
        return result
    }

    static func sha256(_ digest: String?) -> String? {
        guard let digest, digest.hasPrefix("sha256:") else { return nil }
        let hex = String(digest.dropFirst(7)).lowercased()
        guard hex.utf8.count == 64, hex.utf8.allSatisfy({ (48...57).contains($0) || (97...102).contains($0) }) else { return nil }
        return hex
    }

    private final class NoRedirect: NSObject, URLSessionTaskDelegate {
        func urlSession(_ session: URLSession, task: URLSessionTask,
                        willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                        completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
            completionHandler(nil)
        }
    }

    static func check() async throws -> Self? {
        let config = URLSessionConfiguration.ephemeral
        config.httpShouldSetCookies = false
        config.urlCredentialStorage = nil
        config.timeoutIntervalForRequest = 15
        config.timeoutIntervalForResource = 25
        let session = URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        var request = URLRequest(url: endpoint)
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        request.setValue("ClicknWin-macOS", forHTTPHeaderField: "User-Agent")
        try Task.checkCancellation()
        let (bytes, response) = try await session.bytes(for: request)
        guard let http = response as? HTTPURLResponse, http.url == endpoint else { throw Problem.malformed }
        guard http.statusCode == 200 else { throw Problem.http(http.statusCode) }
        guard http.expectedContentLength <= limit else { throw Problem.malformed }
        var data = Data()
        for try await byte in bytes {
            if data.count.isMultiple(of: 16_384) { try Task.checkCancellation() }
            guard data.count < limit else { throw Problem.malformed }
            data.append(byte)
        }
        return try latest(in: data)
    }
}
