import AppKit
import ImageIO

@MainActor
enum FolderArt {
    enum Subject { case folder, alias }
    static func custom(_ url: URL) throws -> NSImage {
        guard let image = CGImageSourceCreateWithURL(url as CFURL, nil),
              let thumb = CGImageSourceCreateThumbnailAtIndex(image, 0, [
                kCGImageSourceCreateThumbnailFromImageAlways: true,
                kCGImageSourceCreateThumbnailWithTransform: true,
                kCGImageSourceThumbnailMaxPixelSize: 1024
              ] as CFDictionary) else { throw CocoaError(.fileReadCorruptFile) }
        return NSImage(cgImage: thumb, size: NSSize(width: thumb.width, height: thumb.height))
    }

    static func render(color: NSColor, badge: String) -> NSImage {
        let tint = color.usingColorSpace(.deviceRGB) ?? NSColor.systemBlue
        let symbol = badge.isEmpty ? nil : NSImage(systemSymbolName: badge, accessibilityDescription: nil)?
            .withSymbolConfiguration(.init(paletteColors: [.white.withAlphaComponent(0.9)]))
        return NSImage(size: NSSize(width: 512, height: 512), flipped: false) { _ in
            let dark = tint.blended(withFraction: 0.32, of: .black) ?? tint
            dark.setFill()
            NSBezierPath(roundedRect: NSRect(x: 28, y: 80, width: 456, height: 332), xRadius: 40, yRadius: 40).fill()
            NSBezierPath(roundedRect: NSRect(x: 28, y: 316, width: 200, height: 138), xRadius: 36, yRadius: 36).fill()
            NSColor.white.withAlphaComponent(0.95).setFill()
            NSBezierPath(roundedRect: NSRect(x: 44, y: 280, width: 424, height: 104), xRadius: 24, yRadius: 24).fill()
            let face = NSBezierPath(roundedRect: NSRect(x: 28, y: 58, width: 456, height: 307), xRadius: 38, yRadius: 38)
            let light = tint.blended(withFraction: 0.28, of: .white) ?? tint
            NSGradient(starting: tint, ending: light)?.draw(in: face, angle: 90)
            if let symbol {
                let ratio = min(150 / symbol.size.width, 138 / symbol.size.height)
                let size = CGSize(width: symbol.size.width * ratio, height: symbol.size.height * ratio)
                symbol.draw(in: NSRect(x: 256 - size.width / 2, y: 210 - size.height / 2,
                                       width: size.width, height: size.height))
            }
            return true
        }
    }

    struct Snapshot: Codable {
        let tiff: Data?

        var image: NSImage? {
            get throws {
                guard let tiff else { return nil }
                guard let image = NSImage(data: tiff) else { throw CocoaError(.fileReadCorruptFile) }
                return image
            }
        }
    }

    static func backupURL(_ url: URL, under root: URL? = nil, subject: Subject = .folder) throws -> URL {
        switch subject {
        case .folder: try ContextFiles.validate(url, folder: true)
        case .alias: _ = try FinderAlias.existing(url)
        }
        let info = try url.resourceValues(forKeys: [.isPackageKey, .isWritableKey, .volumeUUIDStringKey])
        guard info.isPackage != true, info.isWritable == true else { throw ContextFileError.folder }
        let metadata = try FileManager.default.attributesOfItem(atPath: url.path)
        guard let inode = metadata[.systemFileNumber] as? NSNumber, let device = metadata[.systemNumber] as? NSNumber,
              let created = metadata[.creationDate] as? Date else { throw ContextFileError.folder }
        let volume = info.volumeUUIDString.flatMap(UUID.init(uuidString:))?.uuidString ?? device.stringValue
        let file = "\(volume)-\(inode)-\(created.timeIntervalSinceReferenceDate.bitPattern).plist"
        let base = root ?? AppData.directory
            .appendingPathComponent(subject == .folder ? "FolderIcons" : "AliasIcons")
        return base.appendingPathComponent(file)
    }

    private static func currentIcon(_ folder: URL, subject: Subject) throws -> NSImage? {
        if subject == .alias { return try FinderAlias.customIcon(folder) }
        let custom = try URL(fileURLWithPath: folder.path).resourceValues(forKeys: [.customIconKey]).customIcon
        let marker = folder.appendingPathComponent("Icon\r")
        return custom ?? (FileManager.default.fileExists(atPath: marker.path) ? NSWorkspace.shared.icon(forFile: folder.path) : nil)
    }

    static func snapshot(_ folder: URL, subject: Subject = .folder) throws -> Snapshot {
        guard let icon = try currentIcon(folder, subject: subject) else { return Snapshot(tiff: nil) }
        guard let tiff = icon.tiffRepresentation(using: .lzw, factor: 1) ?? icon.tiffRepresentation,
              tiff.count < 32 * 1024 * 1024 else { throw CocoaError(.fileWriteUnknown) }
        return Snapshot(tiff: tiff)
    }

    private static func readBackup(_ url: URL) throws -> Snapshot {
        let info = try url.resourceValues(forKeys: [.fileSizeKey, .isSymbolicLinkKey, .isRegularFileKey])
        guard info.isRegularFile == true, info.isSymbolicLink != true, let size = info.fileSize, size <= 33 * 1024 * 1024
        else { throw CocoaError(.fileReadCorruptFile) }
        return try PropertyListDecoder().decode(Snapshot.self, from: Data(contentsOf: url))
    }

    static func apply(_ folders: [URL], image: NSImage?, restore: Bool = false, backupDirectory: URL? = nil,
                      subject: Subject = .folder) throws {
        guard (1...100).contains(folders.count) else { throw ContextFileError.folder }
        var plan = [(folder: URL, backup: URL, current: Snapshot, desired: NSImage?)]()
        for folder in folders {
            let backup = try backupURL(folder, under: backupDirectory, subject: subject)
            guard !plan.contains(where: { $0.backup == backup }) else { throw ContextFileError.folder }
            let current = try snapshot(folder, subject: subject)
            if restore {
                plan.append((folder, backup, current, try readBackup(backup).image))
            } else {
                if !FileManager.default.fileExists(atPath: backup.path) {
                    try FileManager.default.createDirectory(at: backup.deletingLastPathComponent(), withIntermediateDirectories: true,
                                                           attributes: [.posixPermissions: 0o700])
                    try PropertyListEncoder().encode(current).write(to: backup, options: .atomic)
                }
                // Refuse to overwrite an icon if the stored original cannot be decoded.
                _ = try readBackup(backup).image
                plan.append((folder, backup, current, image))
            }
        }
        var touched = 0
        do {
            for item in plan {
                guard try backupURL(item.folder, under: backupDirectory, subject: subject) == item.backup else { throw ContextFileError.changed }
                guard NSWorkspace.shared.setIcon(item.desired, forFile: item.folder.path, options: []) else {
                    throw SettingsError.save(item.folder.path)
                }
                touched += 1
                guard try (currentIcon(item.folder, subject: subject) != nil) == (item.desired != nil) else {
                    throw SettingsError.save(item.folder.path)
                }
            }
        } catch {
            var failed = [String]()
            for item in plan.prefix(touched).reversed() {
                do {
                    guard try backupURL(item.folder, under: backupDirectory, subject: subject) == item.backup,
                          NSWorkspace.shared.setIcon(try item.current.image, forFile: item.folder.path, options: [])
                    else { throw SettingsError.save(item.folder.path) }
                } catch { failed.append(item.folder.path) }
            }
            if !failed.isEmpty { throw SettingsError.rollback(failed.joined(separator: "\n")) }
            throw error
        }
    }
}
