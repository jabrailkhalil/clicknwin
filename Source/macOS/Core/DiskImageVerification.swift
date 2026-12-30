import Foundation
import Darwin
import Security

/// Count each physical file once within the tree. st_blocks is reported in
/// 512-byte units. It is an allocation measure, not a promise of free space.
struct FolderCopyStats: Sendable, Equatable {
    private(set) var files = 0
    private(set) var compressed = 0
    private(set) var allocated: Int64 = 0

    mutating func add(_ info: stat) throws {
        let (size, tooLarge) = info.st_blocks.multipliedReportingOverflow(by: 512)
        let (total, overflow) = allocated.addingReportingOverflow(size)
        guard !tooLarge, !overflow, size >= 0 else { throw POSIXError(.EOVERFLOW) }
        allocated = total
        files += 1
        if info.st_flags & UInt32(UF_COMPRESSED) != 0 { compressed += 1 }
    }
}

enum FolderCopyVerifier {
    static func checkVolume(_ directory: URL, compressing: Bool) throws {
        var fs = statfs()
        guard statfs(directory.path, &fs) == 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        let name = withUnsafeBytes(of: &fs.f_fstypename) { String(decoding: $0.prefix { $0 != 0 }, as: UTF8.self) }
        guard name == "apfs" || (!compressing && name == "hfs") else {
            throw ToolError(tr("Для сжатия выберите локальный том APFS. Для распаковки подходит также HFS+.",
                               "Choose a local APFS volume for compression. HFS+ also supports the uncompressed copy."))
        }
    }

    static func mismatch(_ path: String) -> ToolError {
        ToolError(tr("Копия не совпадает с исходником. Результат не сохранён.",
                     "The copy differs from the original. No output was saved.") + "\n" + path)
    }

    private static func openRegular(_ path: String) throws -> (Int32, stat) {
        // A replaced file must not cause us to follow a link, wait on a FIFO,
        // or silently fetch an offline file during the comparison.
        let fd = Darwin.open(path, O_RDONLY | O_CLOEXEC | O_NOFOLLOW_ANY | O_NONBLOCK)
        guard fd >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        var state = stat()
        guard fstat(fd, &state) == 0, state.st_mode & S_IFMT == S_IFREG,
              state.st_flags & UInt32(SF_DATALESS) == 0 else {
            close(fd)
            throw mismatch(path)
        }
        return (fd, state)
    }

    private static func unchanged(_ lhs: stat, _ rhs: stat) -> Bool {
        DiskStamp(lhs) == DiskStamp(rhs) && lhs.st_size == rhs.st_size &&
            lhs.st_ctimespec.tv_sec == rhs.st_ctimespec.tv_sec && lhs.st_ctimespec.tv_nsec == rhs.st_ctimespec.tv_nsec
    }

    /// Compare data forks byte-for-byte, including hard-linked names. A zero
    /// status from ditto does not guarantee that the payload was copied.
    static func compare(_ original: String, _ copy: String, expecting state: stat) throws {
        let (source, before) = try openRegular(original)
        defer { close(source) }
        let (target, staged) = try openRegular(copy)
        defer { close(target) }
        guard unchanged(state, before), before.st_size == staged.st_size,
              before.st_dev != staged.st_dev || before.st_ino != staged.st_ino else { throw mismatch(original) }
        try compareBlocks(source, target, size: before.st_size, path: original, resourceFork: false)
        // User resource forks contain data too. The default xattr view hides
        // the private resource fork APFS may use to store compressed blocks.
        let forkSize = try resourceSize(source)
        guard try resourceSize(target) == forkSize else { throw mismatch(original) }
        try compareBlocks(source, target, size: forkSize, path: original, resourceFork: true)
        var a = stat(), b = stat()
        guard fstat(source, &a) == 0, fstat(target, &b) == 0, unchanged(before, a), unchanged(staged, b) else {
            throw mismatch(original)
        }
    }

    private static func resourceSize(_ fd: Int32) throws -> Int64 {
        let size = fgetxattr(fd, "com.apple.ResourceFork", nil, 0, 0, 0)
        if size < 0 && (errno == ENOATTR || errno == ENOTSUP) { return 0 }
        guard size >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        return Int64(size)
    }

    /// Read user-visible resource bytes in bounded chunks using the same view as
    /// folder verification. Private APFS compression data stays hidden.
    static func readResourceFork(_ fd: Int32, consume: (Data) -> Void) throws {
        let size = try resourceSize(fd)
        var offset: Int64 = 0
        while offset < size {
            try Task.checkCancellation()
            let count = Int(min(size - offset, 512 * 1024))
            var chunk = Data(count: count)
            try chunk.withUnsafeMutableBytes { (bytes: UnsafeMutableRawBufferPointer) in
                try fill(fd, bytes.baseAddress!, offset: offset, length: count, fork: true)
            }
            consume(chunk)
            offset += Int64(count)
        }
    }

    private static func compareBlocks(_ source: Int32, _ target: Int32, size: Int64, path: String, resourceFork: Bool) throws {
        guard size > 0 else { return }
        let capacity = min(Int(size), 512 * 1024)
        var left = [UInt8](repeating: 0, count: capacity)
        var right = [UInt8](repeating: 0, count: capacity)
        var offset: Int64 = 0
        while offset < size {
            try Task.checkCancellation()
            let length = min(capacity, Int(size - offset))
            let equal = try left.withUnsafeMutableBytes { first in
                try right.withUnsafeMutableBytes { second in
                    try fill(source, first.baseAddress!, offset: offset, length: length, fork: resourceFork)
                    try fill(target, second.baseAddress!, offset: offset, length: length, fork: resourceFork)
                    return memcmp(first.baseAddress!, second.baseAddress!, length) == 0
                }
            }
            guard equal else { throw mismatch(path) }
            offset += Int64(length)
        }
    }

    private static func fill(_ fd: Int32, _ buffer: UnsafeMutableRawPointer, offset: Int64, length: Int, fork: Bool) throws {
        var count = 0
        while count < length {
            try Task.checkCancellation()
            let position = offset + Int64(count)
            let n: Int
            if fork {
                guard let start = UInt32(exactly: position) else { throw POSIXError(.EOVERFLOW) }
                n = fgetxattr(fd, "com.apple.ResourceFork", buffer.advanced(by: count), length - count, start, 0)
            } else {
                n = pread(fd, buffer.advanced(by: count), length - count, position)
            }
            if n < 0 && errno == EINTR { continue }
            guard n > 0 else { throw POSIXError(n < 0 ? POSIXErrorCode(rawValue: errno) ?? .EIO : .EIO) }
            count += n
        }
    }

    /// No code is run, re-signed or granted trust. Validate signed bundles
    /// offline, including nested code and all architectures. A malformed
    /// signature must not be mistaken for an unsigned application.
    static func signatures(_ applications: [String], in root: URL) throws -> [String: Data] {
        var signed: [String: Data] = [:]
        for relative in applications {
            try Task.checkCancellation()
            let app = relative.isEmpty ? root : root.appendingPathComponent(relative, isDirectory: true)
            let invalid = ToolError(tr("Не удалось проверить программу или её подпись.",
                                       "The app or its signature could not be verified.") + "\n" + app.path)
            var object: SecStaticCode?
            var dictionary: CFDictionary?
            guard SecStaticCodeCreateWithPath(app as CFURL, [], &object) == errSecSuccess, let object,
                  SecCodeCopySigningInformation(object, [], &dictionary) == errSecSuccess,
                  let fields = dictionary as? [String: Any],
                  let executable = fields[kSecCodeInfoMainExecutable as String] as? URL,
                  executable.path.hasPrefix(app.path + "/") else { throw invalid }
            let (fd, info) = try openRegular(executable.path)
            close(fd)
            guard info.st_mode & 0o111 != 0, access(executable.path, X_OK) == 0 else { throw invalid }
            let flags = SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSStrictValidate | kSecCSCheckNestedCode)
                .union(.noNetworkAccess)
            let result = SecStaticCodeCheckValidity(object, flags, nil)
            if result == errSecCSUnsigned, fields[kSecCodeInfoIdentifier as String] == nil {
                let resources = app.appendingPathComponent("Contents/_CodeSignature")
                var marker = stat()
                guard lstat(resources.path, &marker) != 0, errno == ENOENT else { throw invalid }
                continue
            }
            guard result == errSecSuccess, fields[kSecCodeInfoIdentifier as String] != nil,
                  let identity = fields[kSecCodeInfoUnique as String] as? Data, !identity.isEmpty else { throw invalid }
            signed[relative] = identity
        }
        return signed
    }
}
