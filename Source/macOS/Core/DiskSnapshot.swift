import Foundation

/// Folder sizes only, in the same BinaryWriter envelope as SpaceReports.cs.
/// Imported paths are display strings and never become file operation targets.
struct DiskSnapshot: Sendable {
    struct Change: Identifiable, Sendable {
        let id: String
        let delta: Int64
    }

    struct Difference: Identifiable, Sendable {
        let id = UUID()
        let from: Date
        let to: Date
        let total: Int64
        let changes: [Change]
        let count: Int
    }

    let root: String
    let when: Date
    let sizes: [String: Int64]
    static let maximum = 256 * 1024 * 1024
    private static let epoch: Int64 = 621355968000000000
    private static let utc: Int64 = 1 << 62

    init(_ disk: DiskIndex) throws {
        self.root = disk.root.path
        self.when = disk.started
        var sizes: [String: Int64] = [:]
        for item in disk.entries {
            if item.id.isMultiple(of: 4096) { try Task.checkCancellation() }
            if item.directory { sizes[item.path] = item.size }
        }
        self.sizes = sizes
    }

    func compare(to disk: DiskIndex) throws -> Difference {
        guard disk.root.path == root, let old = sizes[root] else { throw DiskIssue.mismatch }
        var previous = sizes
        var changes: [Change] = []
        for item in disk.entries {
            if item.id.isMultiple(of: 4096) { try Task.checkCancellation() }
            guard item.directory, item.id > 0 else { continue }
            let delta = item.size - (previous.removeValue(forKey: item.path) ?? 0)
            if delta != 0 { changes.append(Change(id: item.path, delta: delta)) }
        }
        for (path, size) in previous where path != root && size > 0 {
            try Task.checkCancellation()
            changes.append(Change(id: path, delta: -size))
        }
        changes.sort { abs($0.delta) > abs($1.delta) }
        return Difference(from: when, to: disk.started, total: disk.root.size - old,
                          changes: Array(changes.prefix(500)), count: changes.count)
    }

    func save(to url: URL) throws {
        var data = Data()
        func integer<T: FixedWidthInteger>(_ n: T) {
            var value = n.littleEndian
            withUnsafeBytes(of: &value) { data.append(contentsOf: $0) }
        }
        func string(_ value: String) {
            var length = value.utf8.count
            while length >= 128 { data.append(UInt8(length & 127) | 128); length >>= 7 }
            data.append(UInt8(length))
            data.append(contentsOf: value.utf8)
        }
        string("FreeSpace/1")
        string(root)
        integer((Self.epoch + Int64(when.timeIntervalSince1970 * 10_000_000)) | Self.utc)
        integer(Int32(sizes.count))
        for (path, bytes) in sizes {
            try Task.checkCancellation()
            string(path)
            integer(bytes)
            guard data.count <= Self.maximum else { throw DiskIssue.tooLarge }
        }
        try Task.checkCancellation()
        try data.write(to: url, options: .atomic)
    }

    init(reading url: URL, root: String) throws {
        let attributes = try url.resourceValues(forKeys: [.isRegularFileKey, .fileSizeKey])
        guard attributes.isRegularFile == true, let size = attributes.fileSize else { throw DiskIssue.invalidSnapshot }
        guard size <= Self.maximum else { throw DiskIssue.tooLarge }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        let data = try file.read(upToCount: size + 1) ?? Data()
        guard data.count == size else { throw DiskIssue.invalidSnapshot }
        var offset = 0
        func integer<T: FixedWidthInteger>(_ type: T.Type) throws -> T {
            guard offset + MemoryLayout<T>.size <= data.count else { throw DiskIssue.invalidSnapshot }
            let n = data.withUnsafeBytes { $0.loadUnaligned(fromByteOffset: offset, as: T.self) }
            offset += MemoryLayout<T>.size
            return T(littleEndian: n)
        }
        func string() throws -> String {
            var length = 0
            for shift in [0, 7, 14] {
                let b = try integer(UInt8.self)
                length |= Int(b & 127) << shift
                if b < 128 {
                    guard length <= 32767, offset + length <= data.count,
                          let text = String(data: data[offset..<(offset + length)], encoding: .utf8),
                          !text.contains("\0") else { throw DiskIssue.invalidSnapshot }
                    offset += length
                    return text
                }
            }
            throw DiskIssue.invalidSnapshot
        }
        guard try string() == "FreeSpace/1" else { throw DiskIssue.invalidSnapshot }
        guard try string() == root else { throw DiskIssue.mismatch }
        let tick = try integer(Int64.self) & (Self.utc - 1)
        let count = Int(try integer(Int32.self))
        guard tick <= 3155378975999999999, count > 0, count <= min(8_000_001, data.count / 10) else {
            throw DiskIssue.invalidSnapshot
        }
        self.when = Date(timeIntervalSince1970: Double(tick - Self.epoch) / 10_000_000)
        self.root = root
        let prefix = root == "/" ? "/" : root + "/"
        var sizes: [String: Int64] = [:]
        for _ in 0..<count {
            try Task.checkCancellation()
            let path = try string()
            let bytes = try integer(Int64.self)
            guard bytes >= 0, path == root || path.hasPrefix(prefix),
                  !path.split(separator: "/").contains(where: { $0 == "." || $0 == ".." }),
                  sizes.updateValue(bytes, forKey: path) == nil else { throw DiskIssue.invalidSnapshot }
        }
        guard offset == data.count, sizes[root] != nil else { throw DiskIssue.invalidSnapshot }
        self.sizes = sizes
    }
}
