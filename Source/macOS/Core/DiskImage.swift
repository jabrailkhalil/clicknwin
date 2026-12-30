import Foundation
import Darwin
import CryptoKit

/// Capture a tree without opening link targets. Reading the source must not fetch
/// cloud placeholders, cross a volume boundary or block on a FIFO.
private struct ImageTree: Sendable, Equatable {
    let count: Int
    let bytes: Int64
    let links: Int
    let layout: Data
    let identity: Data
    let stats: FolderCopyStats
    let applications: [String]

    static func scan(_ root: URL, comparingWith copy: URL? = nil) throws -> Self {
        let fm = FileManager.default
        var rootDevice: dev_t?
        var remaining = [""]
        var count = 0, links = 0
        var bytes: Int64 = 0
        var layout = SHA256(), identity = SHA256()
        var stats = FolderCopyStats()
        var linked = [ino_t: String]()
        var applications = [String]()
        while let relative = remaining.popLast() {
            try Task.checkCancellation()
            let path = relative.isEmpty ? root.path : root.path + "/" + relative
            var info = stat()
            guard lstat(path, &info) == 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
            if rootDevice == nil { rootDevice = info.st_dev }
            let kind = info.st_mode & S_IFMT
            let excluded = UInt32(SF_DATALESS | UF_IMMUTABLE | SF_IMMUTABLE | UF_APPEND | SF_APPEND)
            guard rootDevice == info.st_dev, info.st_flags & excluded == 0,
                  !relative.isEmpty || kind == S_IFDIR else { throw unavailable(path) }

            var record = relative + "\0" + String(kind) + "\0"
            switch kind {
            case S_IFDIR:
                if path.lowercased().hasSuffix(".app") { applications.append(relative) }
                let prefix = relative.isEmpty ? "" : relative + "/"
                let names = try fm.contentsOfDirectory(atPath: path)
                for name in names.sorted(by: { $1.utf8.lexicographicallyPrecedes($0.utf8) }) {
                    remaining.append(prefix + name)
                }
            case S_IFREG:
                let (total, overflow) = bytes.addingReportingOverflow(info.st_size)
                guard !overflow, info.st_size >= 0 else { throw POSIXError(.EOVERFLOW) }
                bytes = total
                record += String(info.st_size) + "\0" + String(info.st_mode & 0o777)
                if let original = linked[info.st_ino] {
                    record += "\0link:" + original
                } else {
                    if info.st_nlink > 1 { linked[info.st_ino] = relative }
                    try stats.add(info)
                }
                if let copy { try FolderCopyVerifier.compare(path, copy.path + "/" + relative, expecting: info) }
            case S_IFLNK:
                record += try fm.destinationOfSymbolicLink(atPath: path)
                links += 1
            default: throw unavailable(path)
            }
            if !relative.isEmpty { count += 1 }
            layout.update(data: Data((record + "\0").utf8))
            // Include ctime to catch in-place edits even if the original mtime is restored.
            let stamp = "\(info.st_dev):\(info.st_ino):\(info.st_mode):\(info.st_nlink):\(info.st_flags):" +
                "\(info.st_mtimespec.tv_sec):\(info.st_mtimespec.tv_nsec):\(info.st_ctimespec.tv_sec):\(info.st_ctimespec.tv_nsec)\0"
            identity.update(data: Data(stamp.utf8))
        }
        return Self(count: count, bytes: bytes, links: links,
                    layout: Data(layout.finalize()), identity: Data(identity.finalize()), stats: stats, applications: applications)
    }

    private static func unavailable(_ path: String) -> ToolError {
        ToolError(tr("В папке есть защищённый, выгруженный или специальный объект либо другой том.",
                     "The folder contains a protected, offline or special item, or another volume.") + "\n" + path)
    }
}

private struct ImageDirectory: Sendable, Equatable {
    let device: dev_t
    let inode: ino_t

    init(_ url: URL) throws {
        var info = stat()
        guard lstat(url.path, &info) == 0, info.st_mode & S_IFMT == S_IFDIR else { throw POSIXError(.ENOTDIR) }
        device = info.st_dev
        inode = info.st_ino
    }

    /// ditto preserves read-only directories. Only repair permissions on *directories*
    /// in our own private staging tree, never follow a link or chmod a hard-linked file.
    func discard(_ staging: URL) {
        let fm = FileManager.default
        guard (try? Self(staging)) == self else { return }
        do { try fm.removeItem(at: staging); return } catch {}
        guard (try? Self(staging)) == self,
              let walker = fm.enumerator(at: staging, includingPropertiesForKeys: nil) else { return }
        while let url = walker.nextObject() as? URL {
            var info = stat()
            guard lstat(url.path, &info) == 0, info.st_mode & S_IFMT == S_IFDIR else { continue }
            guard info.st_dev == device, info.st_uid == geteuid() else { walker.skipDescendants(); continue }
            if info.st_mode & 0o700 == 0o700 { continue }
            guard (try? Self(staging)) == self, let nested = try? Self(url),
                  nested.device == device, nested.inode == info.st_ino,
                  let fd = try? nested.descriptor(url) else { continue }
            _ = fchmod(fd, 0o700)
            close(fd)
        }
        if (try? Self(staging)) == self { try? fm.removeItem(at: staging) }
    }

    func descriptor(_ url: URL) throws -> Int32 {
        let fd = Darwin.open(url.path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW_ANY | O_CLOEXEC)
        guard fd >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        var state = stat()
        guard fstat(fd, &state) == 0, state.st_dev == device, state.st_ino == inode else {
            close(fd)
            throw POSIXError(.ESTALE)
        }
        return fd
    }
}

struct DiskImagePlan: Sendable {
    enum Mode: CaseIterable, Sendable {
        case dmg, compress, expand
        var title: String {
            switch self {
            case .dmg: "DMG"
            case .compress: tr("Сжатая копия APFS", "Compressed APFS copy")
            case .expand: tr("Копия без сжатия", "Uncompressed copy")
            }
        }

        var dittoOptions: [String] {
            var result = ["-X"]
            switch self {
            case .dmg: break
            case .compress: result += ["--noclone", "--hfsCompression"]
            case .expand: result += ["--noclone", "--nopreserveHFSCompression", "--nohfsCompression"]
            }
            return result + ["--rsrc", "--extattr", "--acl", "--qtn"]
        }
    }

    struct Output: Sendable {
        let url: URL
        let mode: Mode
        let before: FolderCopyStats
        let after: FolderCopyStats?
        let signedApps: Int
    }

    enum Step: Sendable { case staging, creating, verifying, checking, comparing, signatures }
    let mode: Mode
    let source: URL
    let destination: URL
    let volume: String
    let freeSpace: Int64?
    private let input: URL
    private let outputFolder: URL
    private let sourceID: ImageDirectory
    private let outputID: ImageDirectory
    private let tree: ImageTree
    var count: Int { tree.count }
    var bytes: Int64 { tree.bytes }
    var links: Int { tree.links }
    var stats: FolderCopyStats { tree.stats }
    var apps: Int { tree.applications.count }

    static func suggestedName(for source: URL, mode: Mode = .dmg) -> String {
        let name = source.pathExtension.lowercased() == "app" ? source.deletingPathExtension().lastPathComponent :
            source.lastPathComponent
        var title = validName(name) ? name : "ClicknWin"
        let suffix: String
        switch mode {
        case .dmg: suffix = ".dmg"
        case .compress: suffix = " (APFS)" + (source.pathExtension.lowercased() == "app" ? ".app" : "")
        case .expand: suffix = " (" + tr("без сжатия", "uncompressed") + ")" +
                (source.pathExtension.lowercased() == "app" ? ".app" : "")
        }
        while !title.isEmpty && title.utf8.count + suffix.utf8.count > 250 { title.removeLast() }
        return (title.isEmpty ? "ClicknWin" : title) + suffix
    }

    static func validName(_ name: String) -> Bool {
        !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && name.utf8.count <= 255 && !name.hasPrefix(".") &&
        name.rangeOfCharacter(from: CharacterSet(charactersIn: "/:\\").union(.controlCharacters)) == nil
    }

    init(source input: URL, destination output: URL, mode: Mode = .dmg) throws {
        try Task.checkCancellation()
        self.mode = mode
        let validOutput = mode == .dmg ? !output.hasDirectoryPath && output.pathExtension.lowercased() == "dmg" :
            (input.pathExtension.lowercased() == "app") == (output.pathExtension.lowercased() == "app")
        guard ToolFile.local(input), ToolFile.local(output), validOutput,
              Self.validName(input.lastPathComponent), Self.validName(output.lastPathComponent) else {
            throw CocoaError(.fileWriteInvalidFileName)
        }
        let sourceID = try ImageDirectory(input)
        let parent = output.deletingLastPathComponent()
        let root = URL(fileURLWithPath: try DiskStamp.canonical(input), isDirectory: true)
        let target = URL(fileURLWithPath: try DiskStamp.canonical(parent), isDirectory: true)
        let flags = try root.resourceValues(forKeys: [.volumeIsLocalKey, .isVolumeKey])
        guard flags.volumeIsLocal == true, flags.isVolume != true,
              try target.resourceValues(forKeys: [.volumeIsLocalKey]).volumeIsLocal == true else {
            throw ToolError(tr("Выберите локальный файл или папку.", "Select a local file or folder."))
        }
        if mode != .dmg { try FolderCopyVerifier.checkVolume(target, compressing: mode == .compress) }
        freeSpace = try target.resourceValues(forKeys: [.volumeAvailableCapacityKey]).volumeAvailableCapacity.map(Int64.init)
        self.input = input
        self.outputFolder = parent
        self.sourceID = sourceID
        self.outputID = try ImageDirectory(target)
        source = root
        destination = target.appendingPathComponent(output.lastPathComponent, isDirectory: mode != .dmg)
        var label = String(Self.suggestedName(for: root).dropLast(4))
        while label.utf16.count > 27 { label.removeLast() }
        volume = label.isEmpty ? "ClicknWin" : label
        try Self.checkDestination(destination, sourceID: sourceID)
        tree = try ImageTree.scan(root)
        try validatePaths()
    }

    private static func checkDestination(_ output: URL, sourceID: ImageDirectory) throws {
        // Compare file identities too, covering aliases such as the APFS Data volume.
        var ancestor = output.deletingLastPathComponent()
        while true {
            guard try ImageDirectory(ancestor) != sourceID else {
                throw ToolError(tr("Сохрани результат вне исходной папки.", "Save the result outside the source folder."))
            }
            if ancestor.path == "/" { break }
            ancestor.deleteLastPathComponent()
        }
        var existing = stat()
        guard lstat(output.path, &existing) != 0, errno == ENOENT else { throw CocoaError(.fileWriteFileExists) }
    }

    private var parent: URL { destination.deletingLastPathComponent() }

    private func validatePaths() throws {
        guard try ImageDirectory(source) == sourceID, try ImageDirectory(parent) == outputID,
              try DiskStamp.canonical(input) == source.path, try DiskStamp.canonical(outputFolder) == parent.path else {
            throw POSIXError(.ESTALE)
        }
        try Self.checkDestination(destination, sourceID: sourceID)
    }

    private func checkSource() throws {
        try validatePaths()
        guard try ImageTree.scan(source) == tree else {
            throw ToolError(tr("Файл изменился. Повтори анализ.", "The file changed. Scan again."))
        }
    }

    func create(progress: @Sendable (Step) async -> Void = { _ in }) async throws -> URL {
        try await execute(progress: progress).url
    }

    func execute(progress: @Sendable (Step) async throws -> Void = { _ in }) async throws -> Output {
        try Task.checkCancellation()
        try checkSource()
        let fm = FileManager.default
        let staging = parent.appendingPathComponent(".clicknwin-image-" + UUID().uuidString, isDirectory: true)
        let directory = try outputID.descriptor(parent)
        defer { close(directory) }
        guard mkdirat(directory, staging.lastPathComponent, 0o700) == 0 else {
            throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO)
        }
        let privateID = try ImageDirectory(staging)
        defer { privateID.discard(staging) }
        let stageFD = try privateID.descriptor(staging)
        defer { close(stageFD) }
        func validateStage() throws {
            try Task.checkCancellation()
            try validatePaths()
            guard try ImageDirectory(staging) == privateID else { throw POSIXError(.ESTALE) }
        }
        if mode != .dmg {
            let copy = staging.appendingPathComponent(destination.lastPathComponent, isDirectory: true)
            if !tree.applications.isEmpty { try await progress(.signatures) }
            try validateStage()
            let signatures = try FolderCopyVerifier.signatures(tree.applications, in: source)
            try await progress(.staging)
            try validateStage()
            try checkSource()
            try validateStage()
            var prior = stat()
            guard fstatat(stageFD, copy.lastPathComponent, &prior, AT_SYMLINK_NOFOLLOW) != 0, errno == ENOENT else {
                throw CocoaError(.fileWriteFileExists)
            }
            _ = try await MacCommand.run("/usr/bin/ditto", mode.dittoOptions + [source.path, copy.path],
                                         timeout: 86400).checked()
            try validateStage()
            let copyID = try ImageDirectory(copy)
            guard copyID != sourceID, copyID.device == outputID.device else { throw POSIXError(.ESTALE) }
            try await progress(.comparing)
            try validateStage()
            let staged = try ImageTree.scan(copy)
            guard staged.layout == tree.layout, staged.applications == tree.applications else {
                throw FolderCopyVerifier.mismatch(source.path)
            }
            guard mode != .expand || staged.stats.compressed == 0 else {
                throw ToolError(tr("В копии остались сжатые файлы. Результат не сохранён.",
                                   "Some files are still compressed. No output was saved."))
            }
            guard try ImageTree.scan(source, comparingWith: copy) == tree else {
                throw FolderCopyVerifier.mismatch(source.path)
            }
            if !tree.applications.isEmpty {
                try await progress(.signatures)
                try validateStage()
                guard try FolderCopyVerifier.signatures(staged.applications, in: copy) == signatures else {
                    throw ToolError(tr("Подпись копии не совпадает с исходной.", "The copy has a different code signature."))
                }
            }
            try await progress(.checking)
            try validateStage()
            guard try ImageTree.scan(copy) == staged else { throw FolderCopyVerifier.mismatch(source.path) }
            try checkSource()
            try validateStage()
            guard try ImageDirectory(copy) == copyID else { throw POSIXError(.ESTALE) }
            try Task.checkCancellation()
            guard renameatx_np(stageFD, copy.lastPathComponent, directory, destination.lastPathComponent,
                               UInt32(RENAME_EXCL)) == 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
            return Output(url: destination, mode: mode, before: tree.stats, after: staged.stats, signedApps: signatures.count)
        }

        // Wrap the folder itself at the disk image root. Never open or attach the resulting image.
        let contents = staging.appendingPathComponent("Contents", isDirectory: true)
        let copy = contents.appendingPathComponent(source.lastPathComponent, isDirectory: true)
        let image = staging.appendingPathComponent("archive.dmg")
        try await progress(.staging)
        try validateStage()
        try fm.createDirectory(at: contents, withIntermediateDirectories: false)
        _ = try await MacCommand.run("/usr/bin/ditto", mode.dittoOptions + [source.path, copy.path],
                                     timeout: 86400).checked()
        try validateStage()
        try await progress(.comparing)
        try validateStage()
        let staged = try ImageTree.scan(copy)
        guard staged.layout == tree.layout, try ImageTree.scan(source, comparingWith: copy) == tree else {
            throw FolderCopyVerifier.mismatch(source.path)
        }
        try await progress(.creating)
        try validateStage()
        let arguments = ["create", "-srcfolder", contents.path, "-format", "UDZO",
                         "-volname", volume, "-nospotlight", "-noskipunreadable", "-srcowners", "any", image.path]
        _ = try await MacCommand.run("/usr/bin/hdiutil", arguments, timeout: 86400).checked()
        try validateStage()
        let result = try ToolFile(image)
        guard result.size > 0, result.stamp.links == 1 else { throw CocoaError(.fileReadCorruptFile) }
        try await progress(.verifying)
        try validateStage()
        _ = try await MacCommand.run("/usr/bin/hdiutil", ["verify", "-nocache", image.path],
                                     timeout: 86400).checked()
        try await progress(.checking)
        try validateStage()
        guard try ImageTree.scan(copy) == staged else { throw FolderCopyVerifier.mismatch(source.path) }
        try checkSource()
        try result.verify()
        try validateStage()
        guard renameatx_np(stageFD, image.lastPathComponent, directory, destination.lastPathComponent,
                           UInt32(RENAME_EXCL)) == 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        return Output(url: destination, mode: mode, before: tree.stats, after: nil, signedApps: 0)
    }
}
