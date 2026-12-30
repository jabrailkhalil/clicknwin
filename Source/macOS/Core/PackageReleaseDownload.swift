import Foundation
import CoreServices
import CryptoKit
import Darwin

struct MacReleaseDownload: Sendable {
    enum Problem: LocalizedError {
        case checksum, size, destination
        var errorDescription: String? {
            switch self {
            case .checksum: tr("Нет корректной контрольной суммы или SHA-256 не совпадает.",
                               "The checksum is missing, invalid or does not match the SHA-256 digest.")
            case .size: tr("Размер файла не совпадает с данными выпуска.", "The file size does not match the release.")
            case .destination: tr("Выбери новое имя ZIP в папке, поддерживающей карантин macOS.",
                                  "Choose a new ZIP filename in a folder that supports macOS quarantine.")
            }
        }
    }

    private let data: Data
    private let source: URL
    let digest: String
    let signature: MacReleaseArchive.Signature

    private init(data: Data, release: MacRelease, checksum: Data) throws {
        guard let manifest = release.checksum, checksum.count == manifest.bytes, data.count == release.bytes,
              data.count <= MacRelease.maxArchiveBytes else { throw Problem.size }
        let value = try Self.parse(checksum, filename: release.filename)
        guard manifest.digest.map({ Self.hash(checksum) == $0 }) ?? true,
              release.digest.map({ $0 == value }) ?? true, Self.hash(data) == value else { throw Problem.checksum }
        self.data = data
        source = release.download
        digest = value
        signature = try MacReleaseArchive.verify(data, version: release.version, target: release.target)
    }

    static func verify(_ data: Data, release: MacRelease, checksum: Data) throws -> Self {
        try Self(data: data, release: release, checksum: checksum)
    }

    static func hash(_ data: Data) -> String {
        SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
    }

    // One exact line produced by shasum -a 256 ClicknWin-macOS-<version>.zip.
    static func parse(_ data: Data, filename: String) throws -> String {
        guard data.count <= 1024, var line = String(data: data, encoding: .ascii) else { throw Problem.checksum }
        if line.hasSuffix("\r\n") || line.hasSuffix("\n") { line.removeLast() }
        guard String(line.dropFirst(64)) == "  " + filename,
              let value = MacRelease.sha256("sha256:" + String(line.prefix(64))) else { throw Problem.checksum }
        return value
    }

    static func redirectedAsset(_ url: URL) -> Bool {
        guard url.scheme == "https", url.user == nil, url.password == nil, url.port == nil,
              url.fragment == nil, let host = url.host, ["release-assets.githubusercontent.com", "objects.githubusercontent.com"].contains(host)
        else { return false }
        return url.path.hasPrefix("/github-production-release-asset/")
    }

    private final class Redirect: NSObject, URLSessionTaskDelegate {
        func urlSession(_ session: URLSession, task: URLSessionTask,
                        willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                        completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
            guard let url = request.url, MacReleaseDownload.redirectedAsset(url) else {
                completionHandler(nil)
                return
            }
            completionHandler(request)
        }
    }

    private static func fetch(_ url: URL, size: Int64, progress: @Sendable (Double) async -> Void) async throws -> Data {
        guard (1...MacRelease.maxArchiveBytes).contains(size) else { throw Problem.size }
        let config = URLSessionConfiguration.ephemeral
        config.httpShouldSetCookies = false
        config.urlCredentialStorage = nil
        config.timeoutIntervalForRequest = 25
        config.timeoutIntervalForResource = 180
        let session = URLSession(configuration: config, delegate: Redirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        var request = URLRequest(url: url)
        request.setValue("ClicknWin-macOS", forHTTPHeaderField: "User-Agent")
        request.setValue("application/octet-stream", forHTTPHeaderField: "Accept")
        request.setValue("identity", forHTTPHeaderField: "Accept-Encoding")
        let (bytes, response) = try await session.bytes(for: request)
        guard let http = response as? HTTPURLResponse, let final = http.url,
              final == url || redirectedAsset(final) else { throw MacRelease.Problem.malformed }
        guard http.statusCode == 200 else { throw MacRelease.Problem.http(http.statusCode) }
        guard http.expectedContentLength < 0 || http.expectedContentLength == size else { throw Problem.size }
        var output = Data(capacity: Int(size))
        for try await byte in bytes {
            guard output.count < size else { throw Problem.size }
            output.append(byte)
            if output.count.isMultiple(of: 256 * 1024) {
                try Task.checkCancellation()
                await progress(Double(output.count) / Double(size))
            }
        }
        try Task.checkCancellation()
        guard output.count == size else { throw Problem.size }
        return output
    }

    static func load(_ release: MacRelease, progress: @Sendable (Double) async -> Void) async throws -> Self {
        guard let manifest = release.checksum else { throw Problem.checksum }
        let checksum = try await fetch(manifest.url, size: manifest.bytes) { _ in }
        let digest = try parse(checksum, filename: release.filename)
        guard release.digest.map({ $0 == digest }) ?? true,
              manifest.digest.map({ hash(checksum) == $0 }) ?? true else { throw Problem.checksum }
        let bytes = try await fetch(release.download, size: release.bytes, progress: progress)
        await progress(1)
        return try Self.verify(bytes, release: release, checksum: checksum)
    }

    /// Keep a user-chosen archive, never launch or replace an app. Set quarantine before
    /// publishing the ZIP at the chosen path, and never overwrite an existing destination.
    func save(to destination: URL) async throws {
        try await Self.publish(data, source: source, to: destination)
    }

    static func publish(_ data: Data, source: URL, to destination: URL) async throws {
        try Task.checkCancellation()
        guard destination.isFileURL, destination.pathExtension.lowercased() == "zip" else { throw Problem.destination }
        let temp = destination.deletingLastPathComponent().appendingPathComponent(".clicknwin-" + UUID().uuidString + ".part")
        try data.write(to: temp, options: .withoutOverwriting)
        var saved = false
        defer { if !saved { try? FileManager.default.removeItem(at: temp) } }
        try Task.checkCancellation()
        try quarantine(temp, source: source)
        try Task.checkCancellation()
        guard renamex_np(temp.path, destination.path, UInt32(RENAME_EXCL)) == 0 else { throw Problem.destination }
        saved = true
    }

    static func quarantine(_ file: URL, source: URL) throws {
        var temp = file
        var attributes = URLResourceValues()
        attributes.quarantineProperties = [
            kLSQuarantineTypeKey as String: kLSQuarantineTypeWebDownload as String,
            kLSQuarantineAgentNameKey as String: "cliknwin",
            kLSQuarantineDataURLKey as String: source
        ]
        try temp.setResourceValues(attributes)
        temp.removeAllCachedResourceValues()
        guard try temp.resourceValues(forKeys: [.quarantinePropertiesKey]).quarantineProperties != nil else {
            throw Problem.destination
        }
    }
}
