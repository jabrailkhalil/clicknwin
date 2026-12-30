import Foundation
import CoreGraphics
import ImageIO
import UniformTypeIdentifiers

enum ContextImageFormat: String, Sendable {
    case jpg, ico, icns

    var title: String {
        switch self {
        case .jpg: tr("JPEG на белом фоне", "JPEG on white")
        case .ico: tr("Значок Windows · ICO", "Windows icon · ICO")
        case .icns: tr("Значок macOS · ICNS", "macOS icon · ICNS")
        }
    }

    var symbol: String {
        switch self {
        case .jpg: "photo"
        case .ico: "square.grid.2x2"
        case .icns: "app.dashed"
        }
    }
}

enum ContextImageError: LocalizedError {
    case invalid, large, encode

    var errorDescription: String? {
        switch self {
        case .invalid: tr("Не удалось открыть изображение.", "Could not read the image.")
        case .large: tr("Разрешение больше 60 мегапикселей.", "Image exceeds 60 megapixels.")
        case .encode: tr("Не удалось создать или проверить результат.", "Could not create or verify the output.")
        }
    }
}

/// Draw with ImageIO/CoreGraphics. ICO stores the exact seven PNG resolutions
/// in ShellCommands.cs. ICNS stores standard and Retina representations.
struct ContextImageExport: Identifiable, Sendable {
    let id = UUID()
    let source: URL
    let format: ContextImageFormat
    let destination: URL
    let description: String
    let bytes: Data
    let preview: Data

    static let extensions: Set<String> = ["png","jpg","jpeg","jpe","gif","bmp","tiff","tif","webp","heic","heif","avif","ico","icns","jp2"]
    private static let imageTypes: Set<String> = [
        "public.png", "public.jpeg", "public.tiff", "public.jpeg-2000", "public.heic", "public.heif", "public.avif",
        "com.compuserve.gif", "com.microsoft.bmp", "org.webmproject.webp", "com.microsoft.ico", "com.apple.icns"
    ]
    static let windowsSizes = [16, 24, 32, 48, 64, 128, 256]
    static let macSizes = [("icp4", 16), ("icp5", 32), ("ic07", 128), ("ic08", 256), ("ic09", 512),
                           ("ic11", 32), ("ic12", 64), ("ic13", 256), ("ic14", 512), ("ic10", 1024)]

    static func prepare(_ file: URL, as format: ContextImageFormat) throws -> Self {
        try ContextFiles.validate(file)
        guard try file.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile == true,
              let source = CGImageSourceCreateWithURL(file as CFURL, nil),
              let type = CGImageSourceGetType(source), imageTypes.contains(type as String),
              let properties = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let width = properties[kCGImagePropertyPixelWidth] as? Int,
              let height = properties[kCGImagePropertyPixelHeight] as? Int,
              width > 0, height > 0 else { throw ContextImageError.invalid }
        guard width <= 60_000_000 / height else { throw ContextImageError.large }
        let limit = format == .jpg ? max(width, height) : (format == .ico ? 256 : 1024)
        guard let image = CGImageSourceCreateThumbnailAtIndex(source, 0, [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceThumbnailMaxPixelSize: limit
        ] as CFDictionary) else { throw ContextImageError.invalid }

        let bytes: Data
        let description: String
        let preview: Data
        switch format {
        case .jpg:
            let white = try render(image, side: nil)
            bytes = try encoded(white, jpeg: true)
            description = "\(white.width) × \(white.height) · JPEG 95%"
            guard let output = CGImageSourceCreateWithData(bytes as CFData, nil),
                  let thumbnail = CGImageSourceCreateThumbnailAtIndex(output, 0, [
                    kCGImageSourceCreateThumbnailFromImageAlways: true,
                    kCGImageSourceThumbnailMaxPixelSize: 360
                  ] as CFDictionary) else { throw ContextImageError.encode }
            preview = try encoded(thumbnail)
        case .ico:
            let frames = try windowsSizes.map { try encoded(render(image, side: $0)) }
            bytes = windowsIcon(frames)
            description = "16 · 24 · 32 · 48 · 64 · 128 · 256 px"
            preview = frames[frames.count - 1]
        case .icns:
            var frames = [Int: Data]()
            for (_, size) in macSizes where frames[size] == nil {
                frames[size] = try encoded(render(image, side: size))
            }
            bytes = try macIcon(frames)
            description = "16 · 32 · 128 · 256 · 512 pt · 1× / 2×"
            guard let png = frames[256] else { throw ContextImageError.encode }
            preview = png
        }
        guard let result = CGImageSourceCreateWithData(bytes as CFData, nil),
              CGImageSourceGetCount(result) > 0, CGImageSourceCreateImageAtIndex(result, 0, nil) != nil
        else { throw ContextImageError.encode }
        let stem = file.deletingPathExtension().lastPathComponent
        for index in 1...1_000 {
            let suffix = index == 1 ? "" : " (\(index))"
            let target = file.deletingLastPathComponent().appendingPathComponent(stem + suffix + "." + format.rawValue)
            if (try? FileManager.default.attributesOfItem(atPath: target.path)) == nil {
                return Self(source: file, format: format, destination: target, description: description,
                            bytes: bytes, preview: preview)
            }
        }
        throw CocoaError(.fileWriteFileExists)
    }

    func write(to url: URL) throws {
        guard ContextFiles.localURL(url), url.pathExtension.lowercased() == format.rawValue else { throw ContextImageError.invalid }
        let temporary = url.deletingLastPathComponent().appendingPathComponent(".clicknwin-" + UUID().uuidString)
        try bytes.write(to: temporary, options: .withoutOverwriting)
        defer { try? FileManager.default.removeItem(at: temporary) }
        try ContextFiles.moveIfVacant(temporary, to: url)
    }

    private static func render(_ image: CGImage, side: Int?) throws -> CGImage {
        let width = side ?? image.width, height = side ?? image.height
        let alpha: CGImageAlphaInfo = side == nil ? .noneSkipLast : .premultipliedLast
        guard let color = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8,
                                      bytesPerRow: 0, space: color, bitmapInfo: alpha.rawValue) else {
            throw ContextImageError.encode
        }
        let bounds = CGRect(x: 0, y: 0, width: width, height: height)
        if side == nil {
            context.setFillColor(red: 1, green: 1, blue: 1, alpha: 1)
            context.fill(bounds)
        } else {
            context.clear(bounds)
        }
        let scale = min(bounds.width / CGFloat(image.width), bounds.height / CGFloat(image.height))
        let w = CGFloat(image.width) * scale, h = CGFloat(image.height) * scale
        context.interpolationQuality = .high
        context.draw(image, in: CGRect(x: (bounds.width - w) / 2, y: (bounds.height - h) / 2, width: w, height: h))
        guard let result = context.makeImage() else { throw ContextImageError.encode }
        return result
    }

    private static func encoded(_ image: CGImage, jpeg: Bool = false) throws -> Data {
        let output = NSMutableData()
        let type = jpeg ? UTType.jpeg : UTType.png
        guard let writer = CGImageDestinationCreateWithData(output, type.identifier as CFString, 1, nil) else {
            throw ContextImageError.encode
        }
        let options: CFDictionary? = jpeg ? [kCGImageDestinationLossyCompressionQuality: 0.95] as CFDictionary : nil
        CGImageDestinationAddImage(writer, image, options)
        guard CGImageDestinationFinalize(writer) else { throw ContextImageError.encode }
        return output as Data
    }

    private static func windowsIcon(_ frames: [Data]) -> Data {
        var offset = 6 + frames.count * 16
        var output = Data([0, 0, 1, 0, UInt8(frames.count), 0])
        for (size, frame) in zip(windowsSizes, frames) {
            let dim = UInt8(truncatingIfNeeded: size)
            output.append(contentsOf: [dim, dim, 0, 0, 1, 0, 32, 0])
            withUnsafeBytes(of: UInt32(frame.count).littleEndian) { output.append(contentsOf: $0) }
            withUnsafeBytes(of: UInt32(offset).littleEndian) { output.append(contentsOf: $0) }
            offset += frame.count
        }
        frames.forEach { output.append($0) }
        return output
    }

    private static func macIcon(_ frames: [Int: Data]) throws -> Data {
        var body = Data()
        for (code, size) in macSizes {
            guard let frame = frames[size] else { throw ContextImageError.encode }
            body.append(contentsOf: code.utf8)
            withUnsafeBytes(of: UInt32(frame.count + 8).bigEndian) { body.append(contentsOf: $0) }
            body.append(frame)
        }
        var result = Data("icns".utf8)
        withUnsafeBytes(of: UInt32(body.count + 8).bigEndian) { result.append(contentsOf: $0) }
        result.append(body)
        return result
    }
}
