import Foundation
import Darwin

/// A portable build is selected by its signed bundle metadata. A stray file next
/// to an installed build must never redirect user data or enable another profile.
enum AppData {
    static let identifier = Bundle.main.bundleIdentifier ?? "dev.clickn.clicknwin.mac"
    static let portable = identifier.hasSuffix(".portable")
    static let directory = root(for: identifier, app: Bundle.main.bundleURL, home: FileManager.default.homeDirectoryForCurrentUser)

    static func root(for identifier: String, app: URL, home: URL) -> URL {
        if identifier.hasSuffix(".portable") {
            return app.deletingLastPathComponent().resolvingSymlinksInPath()
                .appendingPathComponent("ClicknWin Portable Data", isDirectory: true)
        }
        return home.appendingPathComponent("Library/Application Support", isDirectory: true)
            .appendingPathComponent(identifier, isDirectory: true)
    }
}

/// A single private plist for portable copies. Open relative to a validated
/// folder, publish complete writes only, and refuse to replace a newer file.
private struct PortableFile {
    static let limit = 2 * 1024 * 1024
    private let folder: URL
    private let name = "Preferences.plist"
    private let device: dev_t
    private let inode: ino_t

    init(_ proposed: URL) throws {
        // Foundation can shorten /private/var to /var. Resolve the parent
        // with realpath before using O_NOFOLLOW_ANY, never the data folder itself.
        let parent = try DiskStamp.canonical(proposed.deletingLastPathComponent())
        let folder = URL(fileURLWithPath: parent, isDirectory: true)
            .appendingPathComponent(proposed.lastPathComponent, isDirectory: true)
        self.folder = folder
        if mkdir(folder.path, 0o700) != 0 && errno != EEXIST { throw CocoaError(.fileWriteNoPermission) }
        var state = stat()
        guard lstat(folder.path, &state) == 0, state.st_mode & S_IFMT == S_IFDIR,
              state.st_uid == geteuid(), state.st_mode & 0o022 == 0 else { throw CocoaError(.fileReadNoPermission) }
        device = state.st_dev
        inode = state.st_ino
    }

    private func openFolder() throws -> Int32 {
        let fd = open(folder.path, O_RDONLY | O_CLOEXEC | O_DIRECTORY | O_NOFOLLOW_ANY)
        guard fd >= 0 else { throw CocoaError(.fileReadNoPermission) }
        var state = stat()
        guard fstat(fd, &state) == 0, state.st_dev == device, state.st_ino == inode,
              state.st_uid == geteuid(), state.st_mode & 0o022 == 0 else {
            close(fd)
            throw CocoaError(.fileReadNoPermission)
        }
        return fd
    }

    func load() throws -> Data? {
        let fd = try openFolder()
        defer { close(fd) }
        guard faccessat(fd, ".", W_OK, 0) == 0 else { throw CocoaError(.fileWriteNoPermission) }
        return try read(fd)
    }

    private func read(_ directory: Int32) throws -> Data? {
        let fd = openat(directory, name, O_RDONLY | O_NOFOLLOW | O_NONBLOCK | O_CLOEXEC)
        if fd < 0 && errno == ENOENT { return nil }
        guard fd >= 0 else { throw CocoaError(.fileReadNoPermission) }
        let file = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? file.close() }
        var info = stat()
        guard fstat(fd, &info) == 0, info.st_uid == geteuid(), info.st_nlink == 1,
              info.st_mode & S_IFMT == S_IFREG, info.st_mode & 0o022 == 0,
              info.st_flags & UInt32(SF_DATALESS) == 0, (1...Int64(Self.limit)).contains(info.st_size),
              let data = try file.read(upToCount: Self.limit + 1), data.count == info.st_size
        else { throw CocoaError(.fileReadCorruptFile) }
        return data
    }

    func save(_ data: Data, replacing previous: Data?) throws {
        guard data.count <= Self.limit else { throw CocoaError(.fileWriteOutOfSpace) }
        let directory = try openFolder()
        defer { close(directory) }
        guard flock(directory, LOCK_EX | LOCK_NB) == 0 else { throw CocoaError(.fileWriteFileExists) }
        let temporary = "." + UUID().uuidString
        let fd = openat(directory, temporary, O_WRONLY | O_CLOEXEC | O_CREAT | O_EXCL | O_NOFOLLOW, 0o600)
        guard fd >= 0 else { throw CocoaError(.fileWriteNoPermission) }
        let file = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        do {
            try file.write(contentsOf: data)
            try file.close()
            guard try read(directory) == previous else { throw CocoaError(.fileWriteFileExists) }
            let flags = previous == nil ? UInt32(RENAME_EXCL) : 0
            guard renameatx_np(directory, temporary, directory, name, flags) == 0 else {
                throw CocoaError(.fileWriteUnknown)
            }
        } catch {
            unlinkat(directory, temporary, 0)
            throw error
        }
    }
}

/// The portable dictionary and its serialized copy are protected by one lock.
/// The ordinary edition continues to use the native per-bundle UserDefaults.
final class AppPreferences: @unchecked Sendable {
    static let standard = AppPreferences(portableAt: AppData.portable ? AppData.directory : nil)
    static let changed = Notification.Name("ClicknWin.portablePreferencesChanged")
    let portable: Bool
    private let lock = NSLock()
    private let file: PortableFile?
    private var contents: Data?
    private var values: [String: Any] = [:]
    private var failure: String?
    var problem: String? { lock.withLock { failure } }

    init(portableAt url: URL?) {
        portable = url != nil
        guard let url else { file = nil; return }
        do {
            let storage = try PortableFile(url)
            if let data = try storage.load() {
                guard let dictionary = try PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any],
                      dictionary.count <= 256 else { throw CocoaError(.fileReadCorruptFile) }
                values = dictionary
                contents = data
            } else {
                let empty = try PropertyListSerialization.data(fromPropertyList: values, format: .binary, options: 0)
                try storage.save(empty, replacing: nil)
                contents = empty
            }
            file = storage
        } catch {
            file = nil
            failure = error.localizedDescription
        }
    }

    func object(forKey key: String) -> Any? {
        if !portable { return UserDefaults.standard.object(forKey: key) }
        return lock.withLock { values[key] }
    }

    func string(forKey key: String) -> String? { object(forKey: key) as? String }
    func stringArray(forKey key: String) -> [String]? { object(forKey: key) as? [String] }
    func data(forKey key: String) -> Data? { object(forKey: key) as? Data }
    func integer(forKey key: String) -> Int { object(forKey: key) as? Int ?? 0 }
    func bool(forKey key: String) -> Bool { object(forKey: key) as? Bool ?? false }
    func removeObject(forKey key: String) { set(nil, forKey: key) }

    func set(_ value: Any?, forKey key: String) {
        try? store(value, forKey: key)
    }

    func store(_ value: Any?, forKey key: String) throws {
        guard portable else {
            if let value { UserDefaults.standard.set(value, forKey: key) }
            else { UserDefaults.standard.removeObject(forKey: key) }
            return
        }
        defer { NotificationCenter.default.post(name: Self.changed, object: self) }
        try lock.withLock {
            do {
                guard let file else { throw CocoaError(.fileWriteNoPermission) }
                var next = values
                next[key] = value
                guard next.count <= 256, PropertyListSerialization.propertyList(next, isValidFor: .binary)
                else { throw CocoaError(.propertyListWriteInvalid) }
                let data = try PropertyListSerialization.data(fromPropertyList: next, format: .binary, options: 0)
                try file.save(data, replacing: contents)
                values = next
                contents = data
                failure = nil
            } catch {
                failure = error.localizedDescription
                throw error
            }
        }
    }
}
