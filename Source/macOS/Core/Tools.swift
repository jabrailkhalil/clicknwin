import Foundation
import Darwin

struct ToolError: LocalizedError, Sendable {
    let detail: String
    init(_ detail: String) { self.detail = detail }
    var errorDescription: String? { detail }
}

enum Utility: String, CaseIterable, Identifiable {
    case rename, text, history, ocr, media, image, download, diskImage, locks, network, power, light, defaults, desktop, shortcuts
    var id: String { rawValue }
    var title: String {
        switch self {
        case .rename: tr("Групповое переименование", "Batch rename")
        case .text: tr("Текст без форматирования", "Plain text")
        case .history: tr("История буфера обмена", "Clipboard history")
        case .ocr: tr("Текст с изображения", "Text from image")
        case .light: tr("Экранная подсветка", "Screen light")
        case .media: tr("Видео и звук", "Video & audio")
        case .image: tr("Обработка изображений", "Images")
        case .download: tr("Скачать с YouTube", "YouTube download")
        case .diskImage: tr("Сжатие папок · DMG и APFS", "Folder compression · DMG and APFS")
        case .locks: tr("Кто использует файл", "File in use")
        case .network: tr("Сеть и DNS", "Network & DNS")
        case .power: tr("Питание и таймер", "Power & timer")
        case .desktop: tr("Рабочий стол и процессы", "Desktop and processes")
        case .defaults: tr("Программы по умолчанию", "Default applications")
        case .shortcuts: tr("Системные инструменты", "System tools")
        }
    }
    var symbol: String {
        switch self {
        case .rename: "pencil.line"
        case .text: "text.alignleft"
        case .history: "doc.on.clipboard"
        case .ocr: "text.viewfinder"
        case .light: "lightbulb"
        case .media: "film"
        case .image: "photo"
        case .download: "arrow.down.to.line"
        case .diskImage: "externaldrive.badge.plus"
        case .locks: "lock.doc"
        case .network: "network"
        case .power: "timer"
        case .desktop: "macwindow.on.rectangle"
        case .defaults: "app.badge.checkmark"
        case .shortcuts: "gearshape.2"
        }
    }
}

struct ToolOutput: Sendable {
    let status: Int32
    let text: String
    func checked() throws -> String {
        guard status == 0 else { throw ToolError(text.isEmpty ? "Exit \(status)" : String(text.suffix(2048))) }
        return text
    }
}

enum MacCommand {
    static func locate(_ name: String) -> String? {
        ["/opt/homebrew/bin/", "/usr/local/bin/", "/usr/bin/"].map { $0 + name }
            .first(where: FileManager.default.isExecutableFile)
    }

    private static func check(_ code: Int32) throws {
        if code != 0 { throw POSIXError(POSIXErrorCode(rawValue: code) ?? .EIO) }
    }

    /// The new session puts the child alone in its own process group. Its descendants
    /// (notably ffmpeg launched by yt-dlp) inherit that group, unrelated apps cannot join it.
    private static func spawn(_ binary: String, _ arguments: [String], output: Int32) throws -> pid_t {
        guard binary.hasPrefix("/"), !binary.utf8.contains(0), !arguments.contains(where: { $0.utf8.contains(0) }) else {
            throw POSIXError(.EINVAL)
        }
        var attributes: posix_spawnattr_t?
        try check(posix_spawnattr_init(&attributes))
        defer { posix_spawnattr_destroy(&attributes) }
        let flags = POSIX_SPAWN_SETSID | POSIX_SPAWN_CLOEXEC_DEFAULT | POSIX_SPAWN_SETSIGMASK | POSIX_SPAWN_SETSIGDEF
        try check(posix_spawnattr_setflags(&attributes, Int16(flags)))
        var mask = sigset_t()
        sigemptyset(&mask)
        try check(posix_spawnattr_setsigmask(&attributes, &mask))
        for signal in [SIGTERM, SIGINT, SIGPIPE, SIGCHLD] { sigaddset(&mask, signal) }
        try check(posix_spawnattr_setsigdefault(&attributes, &mask))

        var actions: posix_spawn_file_actions_t?
        try check(posix_spawn_file_actions_init(&actions))
        defer { posix_spawn_file_actions_destroy(&actions) }
        try check(posix_spawn_file_actions_adddup2(&actions, output, STDOUT_FILENO))
        try check(posix_spawn_file_actions_adddup2(&actions, output, STDERR_FILENO))
        try check(posix_spawn_file_actions_addopen(&actions, STDIN_FILENO, "/dev/null", O_RDONLY, 0))
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        #if compiler(>=6.2)
        if #available(macOS 26, *) {
            try check(posix_spawn_file_actions_addchdir(&actions, home))
        } else {
            try check(posix_spawn_file_actions_addchdir_np(&actions, home))
        }
        #else
        // The SDK that ships with Swift 6.0 and 6.1 only declares the _np variant.
        try check(posix_spawn_file_actions_addchdir_np(&actions, home))
        #endif

        var env = ProcessInfo.processInfo.environment
        env["PATH"] = "/usr/bin:/bin:/usr/sbin:/sbin:/opt/homebrew/bin:/usr/local/bin"
        // Components invokes brew through this runner instead of PackageProcess.
        env["HOMEBREW_NO_ANALYTICS"] = "1"
        env["HOMEBREW_NO_AUTO_UPDATE"] = "1"
        env["HOMEBREW_NO_INSTALL_CLEANUP"] = "1"
        env["LC_ALL"] = "en_US.UTF-8"
        var argv = ([binary] + arguments).map { strdup($0) }
        var envp = env.map { strdup($0.key + "=" + $0.value) }
        defer {
            for arg in argv { free(arg) }
            for entry in envp { free(entry) }
        }
        guard !argv.contains(nil), !envp.contains(nil) else { throw POSIXError(.ENOMEM) }
        argv.append(nil)
        envp.append(nil)
        var pid: pid_t = -1
        try Task.checkCancellation()
        try check(posix_spawn(&pid, binary, &actions, &attributes, &argv, &envp))
        return pid
    }

    /// No other waiter or delayed signal callback has this PID. Leave the session leader
    /// waitable until the last signal, pinning its PID even when it exits before a grandchild.
    private static func stop(_ pid: pid_t) async {
        func stillOurChild() -> Bool {
            guard pid > 1, pid != getpgrp() else { return false }
            var info = siginfo_t()
            while waitid(P_PID, id_t(pid), &info, WEXITED | WNOHANG | WNOWAIT) != 0 {
                if errno != EINTR { return false }
            }
            return info.si_pid == 0 || info.si_pid == pid
        }
        if stillOurChild(), kill(-pid, SIGTERM) == 0 {
            // A cancellation must not interrupt this grace period or the final wait.
            await Task.detached { try? await Task.sleep(for: .milliseconds(500)) }.value
            if stillOurChild() { _ = kill(-pid, SIGKILL) }
        }
        while waitpid(pid, nil, 0) < 0 && errno == EINTR {}
    }

    /// Keep a private, unlinked file to avoid pipe deadlocks and cap result memory.
    static func run(_ binary: String, _ arguments: [String] = [], timeout: TimeInterval = 60,
                    limit: Int = 2_000_000) async throws -> ToolOutput {
        try Task.checkCancellation()
        guard timeout.isFinite, timeout > 0, limit > 0 else { throw POSIXError(.EINVAL) }
        let temp = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        let fd = open(temp.path, O_RDWR | O_CREAT | O_EXCL | O_CLOEXEC, 0o600)
        guard fd >= 0 else { throw CocoaError(.fileWriteUnknown) }
        let handle = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? handle.close() }
        guard unlink(temp.path) == 0 else { throw CocoaError(.fileWriteUnknown) }

        let pid = try spawn(binary, arguments, output: fd)
        let deadline = ContinuousClock.now.advanced(by: .seconds(timeout))
        var status: Int32 = 0
        while true {
            if Task.isCancelled || ContinuousClock.now >= deadline {
                await stop(pid)
                try Task.checkCancellation()
                throw ToolError(tr("Превышено время ожидания", "Command timed out"))
            }
            let state = waitpid(pid, &status, WNOHANG)
            if state == pid { break }
            if state < 0 && errno != EINTR { try check(errno) }
            try? await Task.sleep(for: .milliseconds(30))
        }
        try Task.checkCancellation()
        let length = try handle.seekToEnd()
        let start = length > UInt64(limit) ? length - UInt64(limit) : 0
        try handle.seek(toOffset: start)
        let data = try handle.read(upToCount: limit) ?? Data()
        let output = (start > 0 ? "…\n" : "") + String(decoding: data, as: UTF8.self)
            .trimmingCharacters(in: .whitespacesAndNewlines)
        let signal = status & 0x7f
        return ToolOutput(status: signal == 0 ? (status >> 8) & 0xff : 128 + signal, text: output)
    }
}

/// Bind a file operation to the local, regular file shown in its preview.
struct ToolFile: Sendable {
    let url: URL
    let stamp: DiskStamp
    let size: Int64

    static func local(_ url: URL) -> Bool {
        guard url.isFileURL, url.path.hasPrefix("/"), !url.path.utf8.contains(0),
              url.user == nil, url.password == nil, url.port == nil,
              url.query == nil, url.fragment == nil else { return false }
        let host = url.host?.lowercased() ?? ""
        return host.isEmpty || host == "localhost"
    }

    init(_ url: URL) throws {
        var info = stat()
        guard Self.local(url), lstat(url.path, &info) == 0, info.st_mode & S_IFMT == S_IFREG else {
            throw ToolError(tr("Выберите локальный файл или папку.", "Select a local file or folder."))
        }
        self.url = url
        stamp = DiskStamp(info)
        size = info.st_size
    }

    func verify() throws {
        guard let current = try? ToolFile(url), current.stamp == stamp, current.size == size else {
            throw ToolError(tr("Файл изменился", "File changed") + " · " + url.path)
        }
    }
}

struct FileOwner: Sendable, Equatable {
    let pid: pid_t
    let command: String

    /// lsof's NUL-delimited fields keep spaces and tabs in command names intact.
    static func parse(_ output: String) -> [Self] {
        var owners: [Self] = []
        var pid: pid_t?
        for field in output.split(separator: "\0") {
            let item = field.drop(while: { $0 == "\n" || $0 == "\r" })
            if item.first == "p" {
                pid = pid_t(item.dropFirst())
            } else if item.first == "c", let value = pid, value > 0 {
                owners.append(Self(pid: value, command: String(item.dropFirst())))
                pid = nil
            }
        }
        return owners
    }

    static func inspect(_ file: ToolFile) async throws -> [Self] {
        try file.verify()
        let result = try await MacCommand.run("/usr/sbin/lsof", ["-nP", "-Fpc0", "--", file.url.path])
        try file.verify()
        if result.status == 1 && result.text.isEmpty { return [] }
        let output = try result.checked()
        let owners = parse(output)
        guard !owners.isEmpty || output.isEmpty else { throw ToolError(String(output.prefix(2048))) }
        return owners
    }
}

struct RenameItem: Identifiable, Sendable {
    let source: URL
    let target: URL
    let stamp: DiskStamp
    var id: URL { source }
    var inverse: RenameItem { RenameItem(source: target, target: source, stamp: stamp) }

    static func plan(_ urls: [URL], find: String, replace: String, prefix: String = "",
                     suffix: String = "", number: Bool = false, includeExtension: Bool = false) throws -> [RenameItem] {
        let fm = FileManager.default
        var names = Set<String>()
        var sources = Set<String>()
        var items: [RenameItem] = []
        for (i, url) in urls.enumerated() {
            guard ToolFile.local(url), sources.insert(url.standardizedFileURL.path).inserted else {
                throw ToolError(tr("Выберите локальный файл или папку.", "Select a local file or folder."))
            }
            let original = includeExtension ? url : url.deletingPathExtension()
            let ext = includeExtension || url.pathExtension.isEmpty ? "" : "." + url.pathExtension
            let base = original.lastPathComponent
            let changed = find.isEmpty ? base : base.replacingOccurrences(of: find, with: replace)
            let part = number ? String(format: "%03d ", i + 1) : ""
            let name = prefix + part + changed + suffix + ext
            if name == url.lastPathComponent { continue }
            guard !name.isEmpty, name != ".", name != "..", name.utf8.count <= 255,
                  name.rangeOfCharacter(from: CharacterSet(charactersIn: "/:").union(.controlCharacters)) == nil,
                  !name.hasPrefix(".") || url.lastPathComponent.hasPrefix(".") else {
                throw ToolError(tr("Недопустимое имя", "Invalid name") + " · " + name)
            }
            let target = url.deletingLastPathComponent().appendingPathComponent(name)
            guard !fm.fileExists(atPath: target.path), names.insert(target.path.lowercased()).inserted else {
                throw ToolError(tr("Имя уже занято", "Name already taken") + " · " + name)
            }
            items.append(.init(source: url, target: target, stamp: try ToolFile(url).stamp))
        }
        return items
    }

    // RENAME_EXCL makes the absence check atomic, including when a second process creates the destination.
    func move() throws {
        guard ToolFile.local(target), try ToolFile(source).stamp == stamp else { throw ToolError(tr("Файл изменился", "File changed") + " · " + source.path) }
        if renamex_np(source.path, target.path, UInt32(RENAME_EXCL)) != 0 {
            throw ToolError(source.path + " · " + String(cString: strerror(errno)))
        }
    }

    static func apply(_ items: [RenameItem]) throws {
        var done: [RenameItem] = []
        do {
            for item in items { try item.move(); done.append(item) }
        } catch {
            var remaining: [String] = []
            for item in done.reversed() {
                do { try item.inverse.move() } catch { remaining.append(item.target.path) }
            }
            guard remaining.isEmpty else {
                throw ToolError(error.localizedDescription + "\n" + tr("Не удалось вернуть имена", "Could not roll back") + "\n" + remaining.joined(separator: "\n"))
            }
            throw error
        }
    }
}

enum PlainText {
    static func oneLine(_ value: String) -> String {
        value.trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: #"[ \t]*[\r\n\x{2028}\x{2029}][\s]*"#, with: " ", options: .regularExpression)
    }
}
