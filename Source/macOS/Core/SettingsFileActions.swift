import Foundation
import UniformTypeIdentifiers

enum ContextAction: String, CaseIterable, Identifiable {
    case actions, path, freeSpace, duplicates, folderIcon, archive, diskImage, unarchive, unpackFolder
    case image, jpg, ico, icns, ocr, lens, media, locks, rename, download, terminal
    case clear, restart

    var id: String { rawValue }
    // Finder provides a selected folder in place of Explorer's background.
    // These actions never receive it as an operation target.
    var folderBackground: Bool { self == .clear || self == .restart }
    var title: String {
        switch self {
        case .actions: tr("Действия с файлами", "File actions")
        case .path: tr("Скопировать полный путь", "Copy full path")
        case .freeSpace: "FreeSpace"
        case .duplicates: tr("Найти дубликаты", "Find duplicates")
        case .folderIcon: tr("Изменить значок папки…", "Change folder icon…")
        case .archive: tr("Сжать в ZIP…", "Compress to ZIP…")
        case .diskImage: Utility.diskImage.title + "…"
        case .unarchive: tr("Распаковать архив…", "Expand archive…")
        case .unpackFolder: tr("Извлечь на уровень выше…", "Move contents up…")
        case .jpg: ContextImageFormat.jpg.title + "…"
        case .ico: ContextImageFormat.ico.title + "…"
        case .icns: ContextImageFormat.icns.title + "…"
        case .ocr: tr("Распознать текст…", "Recognize text…")
        case .image: tr("Обработка изображений", "Convert image")
        case .lens: tr("Поиск по картинке…", "Image search…")
        case .media: tr("Видео и звук", "Video & audio")
        case .locks: tr("Кто использует файл", "Check open files")
        case .rename: tr("Групповое переименование", "Batch rename")
        case .download: tr("Скачать видео в папку", "Save video here")
        case .terminal: tr("Открыть в Терминале", "Open in Terminal")
        case .clear: tr("Очистить буфер…", "Clear clipboard…")
        case .restart: tr("Перезапустить Finder…", "Relaunch Finder…")
        }
    }

    var symbol: String {
        switch self {
        case .actions: "cursorarrow.click"
        case .path: "doc.on.doc"
        case .freeSpace: "chart.pie"
        case .duplicates: "square.on.square"
        case .folderIcon: "paintpalette"
        case .archive: "doc.zipper"
        case .diskImage: Utility.diskImage.symbol
        case .unarchive: "archivebox"
        case .unpackFolder: "arrow.up.forward.square"
        case .jpg: ContextImageFormat.jpg.symbol
        case .ico: ContextImageFormat.ico.symbol
        case .icns: ContextImageFormat.icns.symbol
        case .ocr: "text.viewfinder"
        case .image: "photo"
        case .lens: "photo.badge.magnifyingglass"
        case .media: "film"
        case .locks: "lock.doc"
        case .rename: "pencil.line"
        case .download: "arrow.down.to.line"
        case .terminal: "terminal"
        case .clear: "clipboard"
        case .restart: "arrow.clockwise"
        }
    }

    func supports(_ urls: [URL]) -> Bool {
        guard let first = urls.first, urls.count <= 1_000, urls.allSatisfy(ContextFiles.localURL) else { return false }
        let directory = (try? first.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true
        switch self {
        case .actions, .path, .rename: return true
        case .folderIcon:
            return directory && urls.count <= 100 && urls.dropFirst().allSatisfy {
                (try? $0.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true
            }
        case .freeSpace, .duplicates, .unpackFolder, .download, .terminal: return urls.count == 1 && directory
        case .clear, .restart:
            guard urls.count == 1, directory, (try? ContextFiles.validate(first, folder: true)) != nil else { return false }
            return (try? first.resourceValues(forKeys: [.isPackageKey]).isPackage) != true
        case .diskImage: return urls.count == 1 && directory && (try? ContextFiles.validate(first)) != nil
        case .archive: return urls.count == 1
        case .unarchive: return urls.count == 1 && !directory && ContextFiles.archiveExtensions.contains(first.pathExtension.lowercased())
        case .locks: return urls.count == 1 && !directory
        case .lens, .image, .jpg, .ico, .icns, .ocr, .media:
            guard urls.count == 1, !directory else { return false }
            let ext = first.pathExtension.lowercased()
            let type = UTType(filenameExtension: ext)
            if self == .media {
                return type?.conforms(to: .audiovisualContent) == true ||
                    ["mp4","mkv","mov","avi","m4v","webm","mp3","wav","flac","m4a","aac","ogg","opus","aiff"].contains(ext)
            }
            if self == .jpg || self == .ico || self == .icns { return ContextImageExport.extensions.contains(ext) }
            return ContextImageExport.extensions.contains(ext) || type?.conforms(to: .image) == true
        }
    }
}


enum ContextFileError: LocalizedError {
    case input, folder, empty, changed, exists(String), rollback(String), archive(String)
    var errorDescription: String? {
        switch self {
        case .input: tr("Выберите локальный файл или папку.", "Select a local file or folder.")
        case .folder: tr("Выберите обычную вложенную папку без ссылок и специального оформления.",
                         "Choose an ordinary subfolder without links or custom icons.")
        case .empty: tr("В папке нет содержимого для переноса.", "No folder contents to move.")
        case .changed: tr("Состав папки изменился. Проверьте её снова.", "Folder contents changed. Review again.")
        case .exists(let name): tr("Имя уже занято", "Name already in use") + " · " + name
        case .rollback(let name): tr("Эти объекты остались на уровень выше", "These items remain in the parent folder") + "\n" + name
        case .archive(let reason): tr("Не удалось создать ZIP", "Could not create ZIP") + "\n" + reason
        }
    }
}

enum ContextFiles {
    static let archiveExtensions: Set<String> = [
        "zip", "7z", "xip", "aar", "aea", "cpio", "cpgz", "tar", "tgz", "gz", "z", "bz2", "tbz", "tbz2", "xz", "txz"
    ]

    static func localURL(_ url: URL) -> Bool {
        url.isFileURL && (url.host == nil || url.host == "" || url.host == "localhost")
    }

    static func validate(_ url: URL, folder: Bool = false) throws {
        guard localURL(url) else { throw ContextFileError.input }
        let info = try url.resourceValues(forKeys: [.isRegularFileKey, .isDirectoryKey, .isSymbolicLinkKey,
                                                   .isVolumeKey, .volumeIsLocalKey])
        guard info.isSymbolicLink != true, info.isVolume != true, info.volumeIsLocal == true,
              info.isDirectory == true || (!folder && info.isRegularFile == true) else {
            throw ContextFileError.input
        }
    }

    private static func occupied(_ url: URL) -> Bool {
        (try? FileManager.default.attributesOfItem(atPath: url.path)) != nil
    }

    /// Products and temporary files are on the same volume. Ask the file
    /// system to check for collisions as part of the move itself.
    static func moveIfVacant(_ source: URL, to destination: URL) throws {
        guard localURL(source), localURL(destination) else { throw ContextFileError.input }
        guard renamex_np(source.path, destination.path, UInt32(RENAME_EXCL)) == 0 else {
            let code = errno
            if code == EEXIST { throw ContextFileError.exists(destination.lastPathComponent) }
            throw POSIXError(POSIXErrorCode(rawValue: code) ?? .EIO)
        }
    }

    static func alias(_ source: URL, to destination: URL) throws {
        try validate(source)
        try validateDestination(destination)
        guard !occupied(destination) else { throw ContextFileError.exists(destination.lastPathComponent) }
        let fm = FileManager.default
        let folder = destination.deletingLastPathComponent().appendingPathComponent(".clicknwin-" + UUID().uuidString)
        try fm.createDirectory(at: folder, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? fm.removeItem(at: folder) }
        let temp = folder.appendingPathComponent("alias")
        let data = try source.bookmarkData(options: [.suitableForBookmarkFile], includingResourceValuesForKeys: nil, relativeTo: nil)
        try URL.writeBookmarkData(data, to: temp)
        let resolved = try URL(resolvingAliasFileAt: temp, options: [.withoutUI, .withoutMounting])
        guard resolved.resolvingSymlinksInPath().path == source.resolvingSymlinksInPath().path else { throw ContextFileError.changed }
        try moveIfVacant(temp, to: destination)
    }

    static func validateDestination(_ url: URL) throws {
        guard localURL(url) else { throw ContextFileError.input }
        let parent = url.deletingLastPathComponent().resolvingSymlinksInPath()
        guard !parent.pathComponents.contains(where: { $0.lowercased().hasSuffix(".app") }),
              try parent.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true else { throw ContextFileError.input }
    }

    static func archiveDestination(_ url: URL) -> URL {
        url.deletingLastPathComponent().appendingPathComponent(url.lastPathComponent + ".zip", isDirectory: false)
    }

    /// Build beside the source in a private, fresh directory. A move, rather
    /// than writing the final path directly, never replaces an existing item.
    static func archive(_ source: URL) throws -> URL {
        try validate(source)
        let fm = FileManager.default
        let destination = archiveDestination(source)
        guard !occupied(destination) else { throw ContextFileError.exists(destination.lastPathComponent) }
        let temp = source.deletingLastPathComponent().appendingPathComponent(".clicknwin-" + UUID().uuidString)
        try fm.createDirectory(at: temp, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? fm.removeItem(at: temp) }
        let output = temp.appendingPathComponent("content.zip")
        let command = Process()
        command.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        command.arguments = ["-c", "-k", "-X", "--keepParent", source.path, output.path]
        command.standardInput = FileHandle.nullDevice
        command.standardOutput = FileHandle.nullDevice
        let errors = Pipe()
        command.standardError = errors
        try command.run()
        let details = errors.fileHandleForReading.readDataToEndOfFile()
        command.waitUntilExit()
        guard command.terminationStatus == 0,
              (try output.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0) > 0 else {
            throw ContextFileError.archive(String(decoding: details.suffix(2048), as: UTF8.self))
        }
        try moveIfVacant(output, to: destination)
        return destination
    }

    struct Identity: Sendable, Equatable {
        let device: UInt64
        let inode: UInt64
        let created: Date

        init(_ url: URL) throws {
            let attributes = try FileManager.default.attributesOfItem(atPath: url.path)
            guard let volume = attributes[.systemNumber] as? NSNumber,
                  let number = attributes[.systemFileNumber] as? NSNumber,
                  let birth = attributes[.creationDate] as? Date else { throw ContextFileError.changed }
            device = volume.uint64Value
            inode = number.uint64Value
            created = birth
        }
    }

    struct MovePlan: Sendable, Equatable {
        let folder: URL
        let items: [URL]
        fileprivate let sourceID: Identity
        fileprivate let parentID: Identity
        fileprivate let itemIDs: [Identity]
        var parent: URL { folder.deletingLastPathComponent() }

        fileprivate func verifyFolders() throws {
            guard try Identity(folder) == sourceID, try Identity(parent) == parentID else { throw ContextFileError.changed }
        }
    }

    static func planMove(_ url: URL) throws -> MovePlan {
        try validate(url, folder: true)
        let fm = FileManager.default
        let folder = url.resolvingSymlinksInPath()
        let parent = folder.deletingLastPathComponent()
        let home = fm.homeDirectoryForCurrentUser.resolvingSymlinksInPath()
        let info = try folder.resourceValues(forKeys: [.isPackageKey, .isHiddenKey])
        guard folder.path.hasPrefix(home.path + "/"), parent.path != home.path,
              !folder.path.hasPrefix(home.path + "/Library/"), !folder.path.hasPrefix(home.path + "/Applications/"),
              !folder.pathComponents.contains(where: { $0.hasPrefix(".") }),
              info.isPackage != true, info.isHidden != true else { throw ContextFileError.folder }
        var ancestor = parent
        while ancestor.path != home.path {
            guard try ancestor.resourceValues(forKeys: [.isPackageKey]).isPackage != true else { throw ContextFileError.folder }
            let next = ancestor.deletingLastPathComponent()
            guard next != ancestor else { throw ContextFileError.folder }
            ancestor = next
        }
        let items = try fm.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.isSymbolicLinkKey])
            .filter { $0.lastPathComponent != ".DS_Store" }
            .sorted { $0.lastPathComponent < $1.lastPathComponent }
        guard !items.isEmpty else { throw ContextFileError.empty }
        for item in items {
            let name = item.lastPathComponent
            guard name != "Icon\r", name != ".localized" else { throw ContextFileError.folder }
            try validate(item)
            guard !occupied(parent.appendingPathComponent(name)) else { throw ContextFileError.exists(name) }
        }
        return try MovePlan(folder: folder, items: items, sourceID: Identity(folder),
                            parentID: Identity(parent), itemIDs: items.map(Identity.init))
    }

    static func moveUp(_ plan: MovePlan, trash: (URL) throws -> Void) throws {
        guard try planMove(plan.folder) == plan else { throw ContextFileError.changed }
        let fm = FileManager.default
        var moved = [(from: URL, to: URL, id: Identity)]()
        do {
            for (source, id) in zip(plan.items, plan.itemIDs) {
                let target = plan.parent.appendingPathComponent(source.lastPathComponent)
                try plan.verifyFolders()
                guard try Identity(source) == id else { throw ContextFileError.changed }
                try moveIfVacant(source, to: target)
                moved.append((source, target, id))
            }
            try plan.verifyFolders()
            guard try fm.contentsOfDirectory(atPath: plan.folder.path).allSatisfy({ $0 == ".DS_Store" }) else {
                throw ContextFileError.changed
            }
            try trash(plan.folder)
        } catch {
            var failed = [String]()
            for move in moved.reversed() {
                do {
                    try plan.verifyFolders()
                    guard try Identity(move.to) == move.id else { throw ContextFileError.changed }
                    try moveIfVacant(move.to, to: move.from)
                }
                catch { failed.append(move.to.lastPathComponent) }
            }
            if !failed.isEmpty { throw ContextFileError.rollback(failed.joined(separator: ", ")) }
            throw error
        }
    }
}
