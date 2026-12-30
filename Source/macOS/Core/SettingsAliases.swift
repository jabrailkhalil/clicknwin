import AppKit
import ImageIO

/// The editable object is always a Finder bookmark file. The application or
/// document it points to is opened read-only for the preview.
@MainActor
struct FinderAlias: Identifiable {
    let id = UUID()
    let alias: URL
    let target: URL
    private let targetID: ContextFiles.Identity
    private let aliasID: ContextFiles.Identity?
    var creating: Bool { aliasID == nil }

    private init(alias: URL, target: URL, creating: Bool) throws {
        self.alias = alias
        self.target = target
        targetID = try ContextFiles.Identity(target)
        aliasID = creating ? nil : try ContextFiles.Identity(alias)
    }

    static func new(app: URL, destination: URL) throws -> Self {
        try ContextFiles.validate(app, folder: true)
        try ContextFiles.validateDestination(destination)
        guard app.pathExtension.lowercased() == "app",
              try app.resourceValues(forKeys: [.isApplicationKey]).isApplication == true else {
            throw ContextFileError.input
        }
        guard (try? FileManager.default.attributesOfItem(atPath: destination.path)) == nil else {
            throw ContextFileError.exists(destination.lastPathComponent)
        }
        return try Self(alias: destination, target: app, creating: true)
    }

    static func existing(_ file: URL) throws -> Self {
        try ContextFiles.validate(file)
        try ContextFiles.validateDestination(file)
        let info = try URL(fileURLWithPath: file.path).resourceValues(forKeys: [.isRegularFileKey, .isAliasFileKey, .isWritableKey])
        guard info.isRegularFile == true, info.isAliasFile == true, info.isWritable == true else {
            throw SettingsError.unsupported(tr("Выберите псевдоним Finder.", "Select a Finder alias."))
        }
        let target = try URL(resolvingAliasFileAt: file, options: [.withoutUI, .withoutMounting])
        try ContextFiles.validate(target)
        return try Self(alias: file, target: target, creating: false)
    }

    var sourceIcon: NSImage { NSWorkspace.shared.icon(forFile: target.path) }

    func apply(image: NSImage?, restore: Bool = false, backupDirectory: URL? = nil) throws {
        guard try ContextFiles.Identity(target) == targetID else { throw ContextFileError.changed }
        if creating {
            guard !restore else { throw ContextFileError.input }
            _ = try Self.new(app: target, destination: alias)
            let fm = FileManager.default
            let temp = alias.deletingLastPathComponent().appendingPathComponent(".clicknwin-" + UUID().uuidString)
            try fm.createDirectory(at: temp, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
            defer { try? fm.removeItem(at: temp) }
            let staged = temp.appendingPathComponent("Alias")
            try ContextFiles.alias(target, to: staged)
            let item = try Self.existing(staged)
            guard item.targetID == targetID else { throw ContextFileError.changed }
            if let image { try item.apply(image: image, backupDirectory: backupDirectory) }
            try ContextFiles.moveIfVacant(staged, to: alias)
            return
        }
        let before = try Self.existing(alias)
        guard before.aliasID == aliasID, before.targetID == targetID else { throw ContextFileError.changed }
        try FolderArt.apply([alias], image: image, restore: restore, backupDirectory: backupDirectory, subject: .alias)
        let after = try Self.existing(alias)
        guard after.aliasID == aliasID, after.targetID == targetID else { throw ContextFileError.changed }
    }

    /// The normal customIcon resource key can be nil for a Finder alias even
    /// when a custom icon is present. Read the alias's own icon resource,
    /// never the target icon or the badge that Finder overlays on the alias.
    static func customIcon(_ file: URL) throws -> NSImage? {
        var info = [UInt8](repeating: 0, count: 32)
        let count = getxattr(file.path, "com.apple.FinderInfo", &info, 32, 0, XATTR_NOFOLLOW)
        if count < 0 && errno == ENOATTR { return nil }
        guard count == 32 else { throw CocoaError(.fileReadCorruptFile) }
        guard info[8] & 0x04 != 0 else { return nil } // kHasCustomIcon
        let key = "com.apple.ResourceFork"
        let size = getxattr(file.path, key, nil, 0, 0, XATTR_NOFOLLOW)
        guard (16...32 * 1_024 * 1_024).contains(size) else { throw CocoaError(.fileReadCorruptFile) }
        var resources = Data(count: size)
        let read = resources.withUnsafeMutableBytes { raw in
            getxattr(file.path, key, raw.baseAddress, size, 0, XATTR_NOFOLLOW)
        }
        guard read == size else { throw CocoaError(.fileReadCorruptFile) }
        return try iconResource(resources)
    }

    static func iconResource(_ data: Data) throws -> NSImage {
        // Classic resource forks use a big-endian header and length-prefixed
        // records in the data section. Refuse an unreadable original rather
        // than replacing it without a restorable copy.
        func uint32(_ offset: Int) -> Int {
            data[offset..<(offset + 4)].reduce(0) { ($0 << 8) | Int($1) }
        }
        guard data.startIndex == 0, data.count >= 16 else { throw CocoaError(.fileReadCorruptFile) }
        var offset = uint32(0)
        let end = offset + uint32(8)
        guard offset >= 16, end <= data.count else { throw CocoaError(.fileReadCorruptFile) }
        while offset + 4 <= end {
            let size = uint32(offset)
            offset += 4
            guard size > 0, offset + size <= end else { throw CocoaError(.fileReadCorruptFile) }
            if size >= 8, uint32(offset) == 0x69636e73, uint32(offset + 4) == size {
                let bytes = data.subdata(in: offset..<(offset + size))
                guard let source = CGImageSourceCreateWithData(bytes as CFData, nil),
                      CGImageSourceGetType(source) as String? == "com.apple.icns",
                      let image = NSImage(data: bytes), image.isValid else { throw CocoaError(.fileReadCorruptFile) }
                return image
            }
            offset += size
        }
        throw CocoaError(.fileReadCorruptFile)
    }

    func render(color: NSColor, badge: String = "") -> NSImage {
        let original = sourceIcon
        let foreground = badge.isEmpty ? original :
            NSImage(systemSymbolName: badge, accessibilityDescription: nil)?
                .withSymbolConfiguration(.init(paletteColors: [.white.withAlphaComponent(0.95)])) ?? original
        let tint = color.usingColorSpace(.deviceRGB) ?? NSColor.systemBlue
        let symbol = !badge.isEmpty
        return NSImage(size: NSSize(width: 512, height: 512), flipped: false) { _ in
            let face = NSBezierPath(roundedRect: NSRect(x: 28, y: 28, width: 456, height: 456),
                                    xRadius: 104, yRadius: 104)
            let top = tint.blended(withFraction: 0.26, of: .white) ?? tint
            let bottom = tint.blended(withFraction: 0.14, of: .black) ?? tint
            NSGradient(starting: bottom, ending: top)?.draw(in: face, angle: 90)
            let side: CGFloat = symbol ? 250 : 400
            let ratio = side / max(foreground.size.width, foreground.size.height, 1)
            let size = CGSize(width: foreground.size.width * ratio, height: foreground.size.height * ratio)
            foreground.draw(in: CGRect(x: (512 - size.width) / 2, y: (512 - size.height) / 2,
                                       width: size.width, height: size.height))
            return true
        }
    }
}
