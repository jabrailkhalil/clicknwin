import Foundation
import CryptoKit
import Darwin

enum PackageCacheExport {
    private static let checksumName = "SHA256SUMS"
    private static let manifestName = "Packages.json"

    private struct Manifest: Encodable {
        let version = 1
        let system = ProcessInfo.processInfo.operatingSystemVersionString
        #if arch(arm64)
        let architecture = "arm64"
        #else
        let architecture = "x86_64"
        #endif
        struct Entry: Encodable {
            let package: String
            let primary: String
            let additional: [String]
        }
        let packages: [Entry]
        let originalNames: [String: String]
    }

    private struct Identity {
        let device: dev_t
        let inode: ino_t

        init(_ fd: Int32) throws {
            var info = stat()
            guard fstat(fd, &info) == 0 else { throw failure() }
            device = info.st_dev
            inode = info.st_ino
        }

        func matches(_ directory: Int32, _ name: String) -> Bool {
            var info = stat()
            return fstatat(directory, name, &info, AT_SYMLINK_NOFOLLOW) == 0 &&
                info.st_dev == device && info.st_ino == inode
        }
    }

    private static func failure() -> POSIXError {
        POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
    }

    private static func verifyFolder(_ fd: Int32, files: [String: Identity]) throws {
        let copy = dup(fd)
        guard copy >= 0 else { throw failure() }
        guard let listing = fdopendir(copy) else {
            let error = failure()
            close(copy)
            throw error
        }
        defer { closedir(listing) }
        var remaining = files
        while true {
            errno = 0
            guard let item = readdir(listing) else {
                if errno != 0 { throw failure() }
                break
            }
            let name = withUnsafeBytes(of: item.pointee.d_name) {
                String(decoding: $0.prefix { $0 != 0 }, as: UTF8.self)
            }
            if name == "." || name == ".." { continue }
            var info = stat()
            guard remaining.removeValue(forKey: name)?.matches(fd, name) == true,
                  fstatat(fd, name, &info, AT_SYMLINK_NOFOLLOW) == 0,
                  info.st_mode & S_IFMT == S_IFREG, info.st_nlink == 1 else { throw PackageCache.invalid }
        }
        guard remaining.isEmpty else { throw PackageCache.invalid }
    }

    private static func hex(_ digest: SHA256.Digest) -> String {
        digest.map { String(format: "%02x", $0) }.joined()
    }

    private static func copy(_ file: PackageCacheFile, to target: FileHandle) throws -> String {
        let fd = open(file.url.path, O_RDONLY | O_NONBLOCK | O_CLOEXEC | O_NOFOLLOW_ANY)
        guard fd >= 0 else { throw failure() }
        let source = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? source.close() }
        var info = stat()
        guard fstat(fd, &info) == 0, info.st_mode & S_IFMT == S_IFREG, info.st_nlink == 1,
              info.st_dev == file.stamp.device, info.st_ino == file.stamp.inode, info.st_flags & UInt32(SF_DATALESS) == 0,
              file.unchanged else { throw PackageCache.invalid }

        // Export opaque data files, never executables or launchable installers.
        // If a file was quarantined by Homebrew, keep that attribute on the copy.
        let attribute = "com.apple.quarantine"
        let size = fgetxattr(fd, attribute, nil, 0, 0, 0)
        if size > 0 {
            guard size <= 65536 else { throw PackageCache.invalid }
            var value = [UInt8](repeating: 0, count: size)
            guard fgetxattr(fd, attribute, &value, size, 0, 0) == size,
                  fsetxattr(target.fileDescriptor, attribute, value, size, 0, 0) == 0 else { throw failure() }
        } else if size < 0 && errno != ENOATTR && errno != ENOTSUP { throw failure() }

        var hash = SHA256()
        var remaining = file.stamp.bytes
        while remaining > 0 {
            try Task.checkCancellation()
            guard let data = try source.read(upToCount: Int(min(remaining, 1024 * 1024))),
                  !data.isEmpty else { throw PackageCache.invalid }
            try target.write(contentsOf: data)
            hash.update(data: data)
            remaining -= Int64(data.count)
        }
        guard file.unchanged else { throw PackageCache.invalid }
        return hex(hash.finalize())
    }

    static func write(_ results: [PackageCacheResult], into parent: URL, identifier: UUID = UUID(),
                      progress: @Sendable (Int, Int) -> Void = { _, _ in }) throws -> URL {
        try Task.checkCancellation()
        let files = try PackageCache.files(results)
        guard !files.isEmpty, parent.isFileURL,
              let resolved = realpath(parent.path, nil) else { throw CocoaError(.fileWriteInvalidFileName) }
        defer { free(resolved) }
        let path = String(cString: resolved)
        guard path == parent.path, files.allSatisfy({ file in
            let cache = file.url.deletingLastPathComponent().deletingLastPathComponent().path
            return file.unchanged && path != cache && !path.hasPrefix(cache + "/")
        }) else { throw PackageCache.invalid }

        let directory = open(path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW_ANY | O_CLOEXEC)
        guard directory >= 0 else { throw failure() }
        defer { close(directory) }
        let parentID = try Identity(directory)
        let destination = "ClicknWin-Cache-" + identifier.uuidString
        let staging = "." + destination + ".partial"
        guard mkdirat(directory, staging, 0o700) == 0 else { throw failure() }
        let folder = openat(directory, staging, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC)
        guard folder >= 0 else { throw failure() }
        defer { close(folder) }
        let folderID = try Identity(folder)
        var created: [String: Identity] = [:]
        var published = false
        defer {
            // No recursive deletion, even if another program changed the directory.
            if !published && folderID.matches(directory, staging) {
                for (name, identity) in created where identity.matches(folder, name) {
                    _ = unlinkat(folder, name, 0)
                }
                _ = unlinkat(directory, staging, AT_REMOVEDIR)
            }
        }

        func writeNew<T>(_ name: String, _ body: (FileHandle) throws -> T) throws -> T {
            try Task.checkCancellation()
            let fd = openat(folder, name, O_WRONLY | O_CLOEXEC | O_NOFOLLOW | O_CREAT | O_EXCL, 0o600)
            guard fd >= 0 else { throw failure() }
            let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
            defer { try? handle.close() }
            created[name] = try Identity(fd)
            let result = try body(handle)
            try handle.synchronize()
            return result
        }

        var checksums = ""
        for (index, file) in files.enumerated() {
            progress(index + 1, files.count)
            let hash = try writeNew(file.exportName) { try copy(file, to: $0) }
            checksums += "\(hash)  \(file.exportName)\n"
        }
        let manifest = Manifest(packages: results.map {
            Manifest.Entry(package: $0.package.id, primary: $0.primary.exportName, additional: $0.additional.map(\.exportName))
        }, originalNames: Dictionary(uniqueKeysWithValues: files.map { ($0.exportName, $0.url.lastPathComponent) }))
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        let data = try encoder.encode(manifest)
        try writeNew(manifestName) { try $0.write(contentsOf: data) }
        checksums += "\(hex(SHA256.hash(data: data)))  \(manifestName)\n"
        try writeNew(checksumName) { try $0.write(contentsOf: Data(checksums.utf8)) }
        try verifyFolder(folder, files: created)
        try Task.checkCancellation()
        guard parentID.matches(AT_FDCWD, path), folderID.matches(directory, staging) else { throw PackageCache.invalid }
        guard renameatx_np(directory, staging, directory, destination, UInt32(RENAME_EXCL)) == 0 else { throw failure() }
        published = true
        return parent.appendingPathComponent(destination, isDirectory: true)
    }
}
