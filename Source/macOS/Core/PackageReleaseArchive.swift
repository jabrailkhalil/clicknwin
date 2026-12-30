import Foundation
import Security
import Compression
import zlib

/// The macOS target ships one small self-contained .app, with no symlinks, helpers or frameworks.
/// Accept exactly this ZIP layout. Names from the archive never go to an external extractor.
struct MacReleaseArchive {
    enum Signature: Equatable, Sendable {
        case adHoc
        case signed(team: String?)
    }

    enum Problem: LocalizedError {
        case archive, signature
        var errorDescription: String? {
            switch self {
            case .archive: tr("Не удалось проверить структуру архива или версию приложения.",
                              "The archive layout or app version could not be verified.")
            case .signature: tr("Подпись или целостность приложения не подтверждена.",
                                "The app signature or integrity could not be verified.")
            }
        }
    }

    private let target: MacReleaseTarget
    private var app: String { target.bundle }
    private var contents: String { app + "/Contents/" }
    private var binary: String { contents + "MacOS/" + target.executable }
    private var plist: String { contents + "Info.plist" }
    private var signature: String { contents + "_CodeSignature/CodeResources" }
    private var identifier: String { target.identifier }

    private func validPath(_ name: String, directory: Bool) -> Bool {
        guard name.utf8.count <= 320, name.utf8.allSatisfy({
            (65...90).contains($0) || (97...122).contains($0) || (48...57).contains($0) || "_+-./@ ".utf8.contains($0)
        }) else { return false }
        let path = directory ? String(name.dropLast()) : name
        let parts = path.split(separator: "/", omittingEmptySubsequences: false)
        guard parts.count <= 6, parts.allSatisfy({ !$0.isEmpty && !$0.hasPrefix(".") && !$0.hasSuffix(" ") }) else { return false }
        let extras = contents + "Resources/Extras/"
        if name.hasPrefix(extras) {
            guard target != .search else { return false }
            if directory { return name == extras }
            let companion = extras + ShifrusArchive.filename
            return name == companion || name == companion + ".sha256"
        }
        if directory {
            return [app + "/", contents, contents + "MacOS/", contents + "_CodeSignature/", contents + "Resources/"].contains(name)
                || (name.hasPrefix(contents + "Resources/") && name.hasSuffix(".lproj/"))
        }
        if [plist, binary, signature, contents + "Resources/README.md", contents + "Resources/PARITY.ru.md"].contains(name) { return true }
        return name.hasPrefix(contents + "Resources/") &&
            ["png", "json", "txt", "tsv", "strings", "icns"].contains((path as NSString).pathExtension.lowercased())
    }

    // Only the timestamp and uid/gid extras used by ditto and zip are needed.
    // In particular, do not accept alternative filenames in extra fields.
    private func validateExtras(_ data: Data, _ range: Range<Int>) throws {
        var offset = range.lowerBound
        while offset < range.upperBound {
            guard offset + 4 <= range.upperBound, [0x5855, 0x5455, 0x7875, 0x7855].contains(data.u16(offset)) else {
                throw Problem.archive
            }
            offset += 4 + data.u16(offset + 2)
        }
        guard offset == range.upperBound else { throw Problem.archive }
    }

    static func verify(_ data: Data, version: MacVersion, target: MacReleaseTarget = .current) throws -> Signature {
        try Self(target: target).read(data, version: version)
    }

    private func read(_ data: Data, version: MacVersion) throws -> Signature {
        guard data.startIndex == 0, (22...Int(MacRelease.maxArchiveBytes)).contains(data.count) else { throw Problem.archive }
        let end = data.count - 22
        let count = data.u16(end + 10)
        var central = data.u32(end + 16)
        guard data.u32(end) == 0x06054b50, data.u32(end + 4) == 0, data.u16(end + 20) == 0,
              (3...4096).contains(count), data.u16(end + 8) == count,
              central + data.u32(end + 12) == end else { throw Problem.archive }
        let start = central
        let fm = FileManager.default
        let folder = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
        try fm.createDirectory(at: folder, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? fm.removeItem(at: folder) }
        var seen = Set<String>()
        var local = 0, total = 0
        for _ in 0..<count {
            try Task.checkCancellation()
            guard central + 46 <= end, data.u32(central) == 0x02014b50, data.u32(central + 42) == local,
                  local + 30 <= start, data.u32(local) == 0x04034b50,
                  data.u16(central + 32) == 0, data.u16(central + 34) == 0 else { throw Problem.archive }
            let flags = data.u16(central + 8), method = data.u16(central + 10)
            let crc = data.u32(central + 16), size = data.u32(central + 20), expanded = data.u32(central + 24)
            let length = data.u16(central + 28)
            let nameStart = central + 46
            let payload = local + 30 + length + data.u16(local + 28)
            central = nameStart + length + data.u16(central + 30)
            total += expanded
            guard flags & ~0x080e == 0, method == 0 || method == 8,
                  data.u16(local + 6) == flags, data.u16(local + 8) == method,
                  data.u16(local + 26) == length, length > 0, central <= end, payload + size <= start,
                  total <= 160 * 1024 * 1024, expanded <= 96 * 1024 * 1024 else { throw Problem.archive }
            let bytes = data[nameStart..<(nameStart + length)]
            guard bytes == data[(local + 30)..<(local + 30 + length)], let name = String(data: bytes, encoding: .ascii),
                  seen.insert(name.lowercased()).inserted else { throw Problem.archive }
            try validateExtras(data, (nameStart + length)..<central)
            try validateExtras(data, (local + 30 + length)..<payload)
            let directory = name.hasSuffix("/")
            let kind = data.u16(nameStart - 6) & 0o170000
            guard kind == 0 || kind == (directory ? 0o040000 : 0o100000),
                  validPath(name, directory: directory) else { throw Problem.archive }
            if flags & 8 == 0 {
                guard data.u32(local + 14) == crc, data.u32(local + 18) == size, data.u32(local + 22) == expanded else {
                    throw Problem.archive
                }
                local = payload + size
            } else {
                local = payload + size
                guard local + 16 <= start, data.u32(local) == 0x08074b50,
                      data.u32(local + 4) == crc, data.u32(local + 8) == size, data.u32(local + 12) == expanded else {
                    throw Problem.archive
                }
                local += 16
            }
            if directory {
                guard size == 0, expanded == 0, crc == 0 else { throw Problem.archive }
                continue
            }
            let output: Data
            if method == 0 {
                guard expanded == size else { throw Problem.archive }
                output = data.subdata(in: payload..<(payload + size))
            } else {
                guard size > 0 else { throw Problem.archive }
                var buffer = Data(count: expanded + 1)
                let written = data.withUnsafeBytes { source in
                    buffer.withUnsafeMutableBytes { destination in
                        compression_decode_buffer(destination.bindMemory(to: UInt8.self).baseAddress!, expanded + 1,
                            source.bindMemory(to: UInt8.self).baseAddress! + payload, size, nil, COMPRESSION_ZLIB)
                    }
                }
                guard written == expanded else { throw Problem.archive }
                buffer.removeLast()
                output = buffer
            }
            let actual = output.withUnsafeBytes { crc32(0, $0.bindMemory(to: UInt8.self).baseAddress, UInt32(expanded)) }
            guard actual == crc else { throw Problem.archive }
            let file = folder.appendingPathComponent(name)
            try fm.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
            try output.write(to: file, options: .withoutOverwriting)
            if name == binary { try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: file.path) }
        }
        guard central == end, local == start, [binary, plist, signature].allSatisfy({ seen.contains($0.lowercased()) }),
              let info = try? Data(contentsOf: folder.appendingPathComponent(plist)), info.count < 512 * 1024,
              let fields = (try? PropertyListSerialization.propertyList(from: info, format: nil)) as? [String: Any],
              fields["CFBundleIdentifier"] as? String == identifier, fields["CFBundlePackageType"] as? String == "APPL",
              fields["CFBundleExecutable"] as? String == target.executable,
              fields["CFBundleShortVersionString"] as? String == version.description else { throw Problem.archive }
        return try inspect(folder.appendingPathComponent(app))
    }

    private func inspect(_ url: URL) throws -> Signature {
        var code: SecStaticCode?
        let flags = SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSStrictValidate | kSecCSCheckNestedCode)
            .union(.noNetworkAccess)
        var info: CFDictionary?
        guard SecStaticCodeCreateWithPath(url as CFURL, [], &code) == errSecSuccess, let code,
              SecStaticCodeCheckValidity(code, flags, nil) == errSecSuccess,
              SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSSigningInformation), &info) == errSecSuccess,
              let fields = info as? [String: Any],
              fields[kSecCodeInfoIdentifier as String] as? String == identifier,
              let value = fields[kSecCodeInfoFlags as String] as? NSNumber else { throw Problem.signature }
        if value.uint32Value & SecCodeSignatureFlags.adhoc.rawValue != 0 { return .adHoc }
        return .signed(team: fields[kSecCodeInfoTeamIdentifier as String] as? String)
    }
}

private extension Data {
    // All reads are within the fixed-size headers checked above.
    func u16(_ offset: Int) -> Int {
        withUnsafeBytes { Int(UInt16(littleEndian: $0.loadUnaligned(fromByteOffset: offset, as: UInt16.self))) }
    }

    func u32(_ offset: Int) -> Int {
        withUnsafeBytes { Int(UInt32(littleEndian: $0.loadUnaligned(fromByteOffset: offset, as: UInt32.self))) }
    }
}
