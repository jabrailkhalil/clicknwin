import Foundation
import Darwin
import CryptoKit

struct DiskFilter: Equatable, Sendable {
    var text = ""
    var suffix: String?
    var minimum: Int64 = 0
    var age = 0
    var empty = false
}

struct DiskType: Identifiable, Sendable {
    let id: String
    var count = 0
    var bytes: Int64 = 0
}

struct DiskReport: Sendable {
    var items: [DiskIndex.Entry] = []
    var types: [DiskType] = []
    var copies: [Int: DiskCopy] = [:]
    var count = 0
    var bytes: Int64 = 0
    var unavailable = 0
}

struct DiskCopy: Sendable {
    let kept: DiskIndex.Entry
    let digest: SHA256.Digest
}

enum DiskIssue: LocalizedError {
    case changed, protected, mismatch, invalidSnapshot, tooLarge
    var errorDescription: String? {
        switch self {
        case .changed: tr("Файл изменился. Повтори анализ.", "The file changed. Scan again.")
        case .protected: tr("Файл защищён или занят.", "The file is protected or busy.")
        case .mismatch: tr("Выбери снимок той же папки.", "Choose a snapshot of the same folder.")
        case .invalidSnapshot: tr("Повреждённый или несовместимый снимок.", "Invalid or incompatible snapshot.")
        case .tooLarge: tr("Снимок больше 256 МБ.", "Snapshot is larger than 256 MB.")
        }
    }
}

extension DiskIndex.Entry {
    // Finder presents each of these directories as one document or application.
    // Its files are visible in disk reports but must not be trashed individually.
    private static let packages: Set<Substring> = [
        "app", "appex", "bundle", "framework", "kext", "plugin", "xpc", "photoslibrary",
        "musiclibrary", "photolibrary", "imovielibrary", "fcpbundle", "logicx", "band",
        "pages", "numbers", "key", "rtfd", "sparsebundle", "backupbundle", "vmwarevm",
        "pvm", "xcodeproj", "xcworkspace", "xcarchive"
    ]

    /// We only move regular, unlinked, user-writable files. Application internals and hidden
    /// locations can still be inspected in Finder but are not general cleanup targets.
    var canMove: Bool {
        guard !directory, owner == geteuid(), stamp.links == 1, stamp.mode & S_IWUSR != 0,
              stamp.flags & UInt32(UF_HIDDEN | UF_IMMUTABLE | SF_IMMUTABLE | SF_DATALESS | UF_APPEND | SF_APPEND) == 0,
              !name.hasPrefix("."), !parentPath.contains("/.") else { return false }
        // A whole startup-disk scan starts at the writable Data volume. Apply the same
        // exclusions as a direct scan of /Users even when that volume prefix is present.
        let prefix = "/System/Volumes/Data"
        let logical = parentPath.hasPrefix(prefix + "/") ? String(parentPath.dropFirst(prefix.count)) : parentPath
        let components = logical.lowercased().split(separator: "/")
        if let top = components.first, ["system", "bin", "sbin", "usr", "opt", "library", "applications"].contains(top) {
            return false
        }
        return !components.contains { component in
            guard let dot = component.lastIndex(of: ".") else { return false }
            return Self.packages.contains(component[component.index(after: dot)...])
        }
    }

    // A same-size overwrite can restore the old mtime. Compare ctime too, but only
    // for scan results. Rename/undo deliberately uses a stamp that survives renaming.
    private func matches(_ info: stat) -> Bool {
        DiskStamp(info) == stamp && info.st_size == size && info.st_uid == owner &&
            info.st_ctimespec.tv_sec == changedSeconds && info.st_ctimespec.tv_nsec == changedNanoseconds
    }

    /// Check both the open descriptor and the current path. A replacement after the scan or a
    /// parent replaced by a symlink must not silently become the target of an action.
    func withVerifiedFile<T>(_ body: (FileHandle) throws -> T) throws -> T {
        guard canMove else { throw DiskIssue.protected }
        // Check before opening as well, so an evicted cloud placeholder is not downloaded.
        var before = stat()
        guard lstat(path, &before) == 0, matches(before) else {
            throw DiskIssue.changed
        }
        let fd = Darwin.open(path, O_RDONLY | O_NONBLOCK | O_CLOEXEC | O_NOFOLLOW_ANY)
        guard fd >= 0 else { throw DiskIssue.changed }
        let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? handle.close() }
        func verify() throws {
            var info = stat()
            guard fstat(fd, &info) == 0, matches(info),
                  info.st_mode & S_IFMT == S_IFREG else { throw DiskIssue.changed }
        }
        try verify()
        let result = try body(handle)
        try verify()
        var info = stat()
        guard lstat(path, &info) == 0, matches(info),
              try DiskStamp.canonical(url) == path else { throw DiskIssue.changed }
        return result
    }

    func digest() throws -> SHA256.Digest {
        try withVerifiedFile { handle in
            var hasher = SHA256()
            // Frame the two forks so different splits of the same bytes cannot match.
            withUnsafeBytes(of: size.bigEndian) { hasher.update(bufferPointer: $0) }
            var remaining = size
            while remaining > 0 {
                try Task.checkCancellation()
                let n = try autoreleasepool {
                    guard let chunk = try handle.read(upToCount: Int(min(remaining, 1_048_576))),
                          !chunk.isEmpty else { throw DiskIssue.changed }
                    hasher.update(data: chunk)
                    return chunk.count
                }
                remaining -= Int64(n)
            }
            try FolderCopyVerifier.readResourceFork(handle.fileDescriptor) { hasher.update(data: $0) }
            return hasher.finalize()
        }
    }

    func validateMove(copy: DiskCopy? = nil) throws {
        if let copy {
            guard copy.kept.path != path, try digest() == copy.digest,
                  try copy.kept.digest() == copy.digest else { throw DiskIssue.changed }
            try copy.kept.withVerifiedFile { _ in }
        }
        try withVerifiedFile { _ in }
    }

    func moveToTrash(copy: DiskCopy? = nil) throws {
        try validateMove(copy: copy)
        try Task.checkCancellation()
        try FileManager.default.trashItem(at: url, resultingItemURL: nil)
    }
}

extension DiskIndex {
    func fileReport(_ folder: Entry, filter: DiskFilter, onDisk: Bool, limit: Int = 1000,
                    now: Date = Date()) throws -> DiskReport {
        let term = DiskQuery.fold(filter.text.trimmingCharacters(in: .whitespacesAndNewlines))
        let before = now.addingTimeInterval(-Double(filter.age) * 86400)
        var report = DiskReport()
        var lastParent = -1
        var parentMatches = false
        for item in entries[(folder.id + 1)..<folder.end] {
            if item.id.isMultiple(of: 1024) { try Task.checkCancellation() }
            let bytes = item.measure(onDisk)
            if filter.empty {
                guard item.isEmptyFolder && !limited else { continue }
            } else {
                guard !item.directory, bytes >= filter.minimum, filter.age == 0 || item.stamp.modified <= before,
                      filter.suffix == nil || filter.suffix == item.suffix else { continue }
            }
            if !term.isEmpty {
                if item.parent != lastParent {
                    lastParent = item.parent
                    parentMatches = DiskQuery.fold(item.parentPath).contains(term)
                }
                if !parentMatches && !item.folded.contains(term) {
                    if !term.contains("/") || !DiskQuery.fold(item.path).contains(term) { continue }
                }
            }
            report.count += 1
            report.bytes += bytes
            guard limit > 0 else { continue }
            if report.items.count >= limit, let last = report.items.last, last.measure(onDisk) >= bytes { continue }
            var lower = 0, upper = report.items.count
            while lower < upper {
                let mid = (lower + upper) / 2
                if report.items[mid].measure(onDisk) >= bytes { lower = mid + 1 }
                else { upper = mid }
            }
            report.items.insert(item, at: lower)
            if report.items.count > limit { report.items.removeLast() }
        }
        return report
    }

    func typeReport(_ folder: Entry, onDisk: Bool) throws -> DiskReport {
        var groups: [String: DiskType] = [:]
        for item in entries[(folder.id + 1)..<folder.end] {
            if item.id.isMultiple(of: 1024) { try Task.checkCancellation() }
            guard !item.directory else { continue }
            let key = item.suffix
            groups[key, default: DiskType(id: key)].count += 1
            groups[key]?.bytes += item.measure(onDisk)
        }
        let types = groups.values.sorted { $0.bytes > $1.bytes }
        return DiskReport(types: types, count: types.count, bytes: folder.measure(onDisk))
    }

    func duplicates(_ folder: Entry, progress: @Sendable (String) -> Void = { _ in }) throws -> DiskReport {
        var counts: [Int64: Int] = [:]
        var result = DiskReport()
        let items = entries[(folder.id + 1)..<folder.end]
        for item in items {
            if item.id.isMultiple(of: 1024) { try Task.checkCancellation() }
            if !item.directory && item.size > 0 && !item.additionalLink { counts[item.size, default: 0] += 1 }
        }
        var seen: [SHA256.Digest: Int] = [:]
        var last = Date.distantPast
        for item in items {
            try Task.checkCancellation()
            guard !item.directory && item.size > 0 && !item.additionalLink &&
                  counts[item.size, default: 0] > 1 else { continue }
            if Date().timeIntervalSince(last) > 0.18 {
                last = Date()
                progress(item.path)
            }
            do {
                let hash = try item.digest()
                if let original = seen[hash] {
                    result.copies[item.id] = DiskCopy(kept: entries[original], digest: hash)
                    result.items.append(item)
                    result.bytes += item.size
                } else { seen[hash] = item.id }
            } catch is CancellationError { throw CancellationError() }
            catch { result.unavailable += 1 }
        }
        result.items.sort { $0.size > $1.size }
        result.count = result.items.count
        return result
    }

    func exportCSV(_ folder: Entry, to target: URL) throws {
        let temp = target.deletingLastPathComponent().appendingPathComponent(UUID().uuidString + ".tmp")
        let fd = Darwin.open(temp.path, O_WRONLY | O_CLOEXEC | O_CREAT | O_EXCL, 0o600)
        guard fd >= 0 else { throw CocoaError(.fileWriteNoPermission) }
        let out = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? out.close(); try? FileManager.default.removeItem(at: temp) }
        var chunk = Data("\u{FEFF}Path,Kind,SizeBytes,AllocatedBytes,Files,Subfolders,Skipped,ModifiedUTC,AdditionalHardLink\r\n".utf8)
        let format = ISO8601DateFormatter()
        for item in entries[folder.id..<folder.end] {
            try Task.checkCancellation()
            let path = item.path.replacingOccurrences(of: "\"", with: "\"\"")
            let kind = item.directory ? "Directory" : "File"
            let counts = item.directory ? "\(item.files),\(item.folders),\(item.skipped)" : ",,"
            let date = format.string(from: item.stamp.modified)
            let link = item.directory ? "" : item.additionalLink ? "1" : "0"
            let row = "\"\(path)\",\(kind),\(item.size),\(item.allocated),\(counts),\(date),\(link)\r\n"
            chunk.append(contentsOf: row.utf8)
            if chunk.count > 262_144 {
                try out.write(contentsOf: chunk)
                chunk.removeAll(keepingCapacity: true)
            }
        }
        try out.write(contentsOf: chunk)
        try out.close()
        try Task.checkCancellation()
        guard rename(temp.path, target.path) == 0 else {
            throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
        }
    }
}
