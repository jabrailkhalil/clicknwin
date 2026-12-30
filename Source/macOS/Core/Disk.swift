import Foundation
import Darwin

/// A pause belongs to one scan. Cancelling a paused task wakes it without polling.
final class DiskPause: @unchecked Sendable {
    private let condition = NSCondition()
    private var suspended = false
    private var stopped = false

    func setPaused(_ value: Bool) {
        condition.lock()
        suspended = value
        condition.broadcast()
        condition.unlock()
    }

    func stop() {
        condition.lock()
        stopped = true
        condition.broadcast()
        condition.unlock()
    }

    func checkpoint() throws {
        try Task.checkCancellation()
        condition.lock()
        defer { condition.unlock() }
        while suspended && !stopped { condition.wait() }
        if stopped { throw CancellationError() }
    }
}

struct DiskIndex: Sendable {
    /// A physical directory precedes its children in the array. Each subtree is a contiguous range.
    /// Siblings share the same parent String buffer. No URL/metadata cache is kept for every file.
    struct Entry: Identifiable, Sendable {
        let id: Int
        let parent: Int
        let name: String
        let folded: String
        let parentPath: String
        let directory: Bool
        let stamp: DiskStamp
        let owner: uid_t
        let changedSeconds: Int
        let changedNanoseconds: Int
        let additionalLink: Bool
        var size: Int64
        var allocated: Int64
        var end: Int
        var folders = 0
        var skipped = 0

        var path: String { parent < 0 ? parentPath : parentPath == "/" ? "/" + name : parentPath + "/" + name }
        var url: URL { URL(fileURLWithPath: path, isDirectory: directory) }
        var files: Int { directory ? end - id - 1 - folders : 1 }
        var isEmptyFolder: Bool { directory && end == id + 1 && skipped == 0 }
        var suffix: String {
            guard let dot = folded.lastIndex(of: "."), dot != folded.startIndex else { return "" }
            return String(folded[folded.index(after: dot)...])
        }
        func measure(_ onDisk: Bool) -> Int64 { onDisk ? allocated : size }
    }

    struct Miss: Sendable {
        enum Cause: String, Sendable { case link, volume, offline, denied, gone, other }
        let path: String
        let cause: Cause
    }

    let id = UUID()
    let started: Date
    let entries: [Entry]
    // Keep one compact rejection mask per entry. A selective search can skip
    // most of the index without fetching file metadata or copying Strings.
    private let masks: [UInt64]
    let skipped: Int
    let examples: [Miss]
    let reasons: [Miss.Cause: Int]
    let limited: Bool
    var root: Entry { entries[0] }

    // Cap metadata by available memory. Truncation is explicit and disables cleanup.
    static var defaultLimit: Int {
        min(8_000_000, max(500_000, Int(ProcessInfo.processInfo.physicalMemory / 4096)))
    }

    static func scan(_ root: URL, limit: Int = defaultLimit, shallow: Bool = false, pause: DiskPause = DiskPause(),
                     expectedRoot: Entry? = nil, progress: @Sendable (Int) -> Void = { _ in }) throws -> Self {
        try pause.checkpoint()
        let started = Date()
        let path = try DiskStamp.canonical(root)
        if let expectedRoot, path != expectedRoot.path { throw POSIXError(.ESTALE) }
        guard let arg = strdup(path) else { throw POSIXError(.ENOMEM) }
        defer { free(arg) }
        var args: [UnsafeMutablePointer<CChar>?] = [arg, nil]
        guard let tree = fts_open(&args, FTS_PHYSICAL | FTS_NOCHDIR | FTS_XDEV, nil) else {
            throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
        }
        defer { fts_close(tree) }

        var items: [Entry] = []
        var masks: [UInt64] = []
        var ancestors: [(id: Int, path: String)] = []
        var links: Set<UInt64> = []
        var reasons: [Miss.Cause: Int] = [:]
        var examples: [Miss] = []
        var limited = false
        var rootDevice: dev_t = 0
        var iterations = 0

        func miss(_ ptr: UnsafeMutablePointer<FTSENT>, cause: Miss.Cause) {
            reasons[cause, default: 0] += 1
            if examples.count < 60 {
                examples.append(Miss(path: String(cString: ptr.pointee.fts_path), cause: cause))
            }
            if let parent = ancestors.last { items[parent.id].skipped += 1 }
        }
        while true {
            if iterations.isMultiple(of: 128) { try pause.checkpoint() }
            iterations += 1
            errno = 0
            guard let ptr = fts_read(tree) else {
                if errno != 0 { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
                break
            }
            let kind = Int32(ptr.pointee.fts_info)
            let depth = Int(ptr.pointee.fts_level)
            if kind == FTS_DP { continue }
            if kind != FTS_D && kind != FTS_F {
                let code = ptr.pointee.fts_errno
                if depth == 0 { throw POSIXError(POSIXErrorCode(rawValue: code) ?? .EACCES) }
                // Failed directory reads follow a pre-order FTS_D for that same folder.
                if kind != FTS_DNR && kind != FTS_ERR && depth < ancestors.count {
                    ancestors.removeLast(ancestors.count - depth)
                }
                let cause: Miss.Cause
                switch kind {
                case FTS_SL, FTS_SLNONE, FTS_DC: cause = .link
                default: cause = code == ENOENT ? .gone : code == EPERM || code == EACCES ? .denied : .other
                }
                miss(ptr, cause: cause)
                continue
            }
            if depth == 0 && kind != FTS_D { throw POSIXError(.ENOTDIR) }
            if items.count > limit { limited = true; break }
            if depth < ancestors.count { ancestors.removeLast(ancestors.count - depth) }
            guard depth == ancestors.count, let metadata = ptr.pointee.fts_statp else {
                throw POSIXError(.EIO)
            }
            let info = metadata.pointee
            if depth == 0 {
                rootDevice = info.st_dev
                if let expectedRoot, expectedRoot.stamp.device != info.st_dev || expectedRoot.stamp.inode != info.st_ino {
                    throw POSIXError(.ESTALE)
                }
            }
            if info.st_dev != rootDevice || info.st_flags & UInt32(SF_DATALESS) != 0 {
                if depth == 0 { throw POSIXError(.ENODATA) }
                if kind == FTS_D { fts_set(tree, ptr, FTS_SKIP) }
                miss(ptr, cause: info.st_dev != rootDevice ? .volume : .offline)
                continue
            }

            let name = withUnsafePointer(to: &ptr.pointee.fts_name) { field in
                String(validatingCString: UnsafeRawPointer(field).assumingMemoryBound(to: CChar.self))
            }
            guard let name else {
                if depth == 0 { throw POSIXError(.EINVAL) }
                if kind == FTS_D { fts_set(tree, ptr, FTS_SKIP) }
                miss(ptr, cause: .other)
                continue
            }
            let directory = kind == FTS_D
            let linked = !directory && info.st_nlink > 1 && !links.insert(info.st_ino).inserted
            let folded = DiskQuery.fold(name)
            let id = items.count
            let (allocation, overflow) = info.st_blocks.multipliedReportingOverflow(by: 512)
            guard !overflow else { throw POSIXError(.EOVERFLOW) }
            let item = Entry(id: id, parent: ancestors.last?.id ?? -1, name: name,
                             folded: folded,
                             parentPath: ancestors.last?.path ?? path, directory: directory,
                             stamp: DiskStamp(info), owner: info.st_uid,
                             changedSeconds: info.st_ctimespec.tv_sec, changedNanoseconds: info.st_ctimespec.tv_nsec,
                             additionalLink: linked,
                             size: directory ? 0 : max(0, info.st_size),
                             allocated: directory || linked ? 0 : max(0, allocation), end: id + 1)
            items.append(item)
            masks.append(DiskQuery.signature(folded))
            if directory {
                ancestors.append((id, item.path))
                if shallow && depth > 0 { fts_set(tree, ptr, FTS_SKIP) }
            }
            if id > 0 && id.isMultiple(of: 1000) { progress(id) }
        }
        guard !items.isEmpty else { throw POSIXError(.ENOENT) }
        for i in items.indices.dropFirst().reversed() {
            if i.isMultiple(of: 4096) { try pause.checkpoint() }
            let child = items[i]
            let p = child.parent
            items[p].end = max(items[p].end, child.end)
            let (size, sizeOverflow) = items[p].size.addingReportingOverflow(child.size)
            let (allocated, allocatedOverflow) = items[p].allocated.addingReportingOverflow(child.allocated)
            guard !sizeOverflow && !allocatedOverflow else { throw POSIXError(.EOVERFLOW) }
            items[p].size = size
            items[p].allocated = allocated
            items[p].folders += child.folders + (child.directory ? 1 : 0)
            items[p].skipped += child.skipped
        }
        try pause.checkpoint()
        return Self(started: started, entries: items, masks: masks, skipped: reasons.values.reduce(0, +),
                    examples: examples, reasons: reasons, limited: limited)
    }

    func children(_ parent: Int, onDisk: Bool = false) -> [Entry] {
        guard entries.indices.contains(parent) else { return [] }
        var index = parent + 1
        var items: [Entry] = []
        while index < entries[parent].end {
            items.append(entries[index])
            index = entries[index].end
        }
        items.sort { $0.measure(onDisk) > $1.measure(onDisk) }
        return items
    }

    func search(_ query: String, limit: Int = 500) throws -> [Entry] {
        try matches(DiskQuery(query), limit: limit).hits
    }

    func matches(_ query: DiskQuery, limit: Int = 500) throws -> (hits: [Entry], total: Int) {
        guard !query.terms.isEmpty, limit > 0 else { return ([], 0) }
        var ranks = [[Entry](), [Entry](), [Entry]()]
        var total = 0
        for id in masks.indices.dropFirst() {
            if id.isMultiple(of: 1024) { try Task.checkCancellation() }
            let mask = masks[id]
            guard query.mayMatch(mask) else { continue }
            let entry = entries[id]
            guard query.matches(entry, mask: mask) else { continue }
            total += 1
            let rank = query.rank(entry.folded)
            if ranks[rank].count < limit { ranks[rank].append(entry) }
        }
        return (Array(ranks.joined().prefix(limit)), total)
    }
}
