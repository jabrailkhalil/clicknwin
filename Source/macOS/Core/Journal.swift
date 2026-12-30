import Foundation
import Darwin

struct ActivityRecord: Codable, Identifiable, Sendable {
    let id: UUID
    let time: Date
    let text: String
    let package: PackageEvent?

    init(_ text: String, package: PackageEvent? = nil) {
        id = UUID()
        time = Date()
        self.text = String(text.prefix(4096))
        self.package = package?.valid == true ? package : nil
    }

    init(from decoder: Decoder) throws {
        let fields = try decoder.container(keyedBy: CodingKeys.self)
        id = try fields.decode(UUID.self, forKey: .id)
        time = try fields.decode(Date.self, forKey: .time)
        text = String(try fields.decode(String.self, forKey: .text).prefix(4096))
        let metadata = try? fields.decode(PackageEvent.self, forKey: .package)
        package = metadata?.valid == true ? metadata : nil
    }
    var display: String { time.formatted(date: .abbreviated, time: .standard) + "   " + text }
}

struct ActivityStore {
    let file: URL
    static let maximum = 120
    init(root: URL? = nil) {
        let base = root ?? AppData.directory
        file = base.appendingPathComponent("Activity.json")
    }

    func read() -> [ActivityRecord] {
        guard let parent = try? directory() else { return [] }
        defer { close(parent) }
        let fd = openat(parent, file.lastPathComponent, O_RDONLY | O_CLOEXEC | O_NOFOLLOW | O_NONBLOCK)
        guard fd >= 0 else { return [] }
        let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? handle.close() }
        var metadata = stat()
        guard fstat(fd, &metadata) == 0, metadata.st_uid == geteuid(), metadata.st_nlink == 1,
              metadata.st_mode & S_IFMT == S_IFREG, metadata.st_size <= 4_194_304,
              let data = try? handle.read(upToCount: 4_194_305), data.count <= 4_194_304,
              let entries = try? JSONDecoder().decode([ActivityRecord].self, from: data) else { return [] }
        var seen = Set<UUID>()
        return entries.prefix(Self.maximum).filter { seen.insert($0.id).inserted }
    }

    func write(_ entries: [ActivityRecord]) throws {
        let parent = file.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: parent, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let folder = try directory()
        defer { close(folder) }
        var previous = stat()
        if fstatat(folder, file.lastPathComponent, &previous, AT_SYMLINK_NOFOLLOW) == 0 {
            guard previous.st_mode & S_IFMT == S_IFREG, previous.st_uid == geteuid(), previous.st_nlink == 1 else {
                throw CocoaError(.fileWriteNoPermission)
            }
        } else if errno != ENOENT { throw CocoaError(.fileWriteNoPermission) }
        let temp = "." + UUID().uuidString
        let fd = openat(folder, temp, O_WRONLY | O_CLOEXEC | O_EXCL | O_CREAT | O_NOFOLLOW, 0o600)
        guard fd >= 0 else { throw CocoaError(.fileWriteNoPermission) }
        let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        do {
            try handle.write(contentsOf: JSONEncoder().encode(Array(entries.prefix(Self.maximum))))
            try handle.close()
            guard renameat(folder, temp, folder, file.lastPathComponent) == 0 else { throw CocoaError(.fileWriteUnknown) }
        } catch {
            unlinkat(folder, temp, 0)
            throw error
        }
    }

    private func directory() throws -> Int32 {
        let fd = open(file.deletingLastPathComponent().path, O_RDONLY | O_NOFOLLOW | O_DIRECTORY | O_CLOEXEC)
        guard fd >= 0 else { throw CocoaError(.fileWriteNoPermission) }
        var metadata = stat()
        guard fstat(fd, &metadata) == 0, metadata.st_uid == geteuid() else {
            close(fd)
            throw CocoaError(.fileWriteNoPermission)
        }
        return fd
    }
}
