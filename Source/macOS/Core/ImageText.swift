import Foundation
import ImageIO
import Vision

enum ImageText: Sendable {
    case file(URL)
    case bytes(Data)
    case pixels(CGImage)

    /// Vision works on a bounded, upright bitmap. Never send image contents to a server.
    func recognize() throws -> String {
        let source: CGImageSource?
        let limit = 128 * 1024 * 1024
        switch self {
        case .file(let url):
            guard url.isFileURL,
                  let attrs = try? url.resourceValues(forKeys: [.isRegularFileKey, .fileSizeKey]),
                  attrs.isRegularFile == true, (attrs.fileSize ?? 0) <= limit else { throw Self.badImage }
            source = CGImageSourceCreateWithURL(url as CFURL, nil)
        case .bytes(let data):
            guard data.count <= limit else { throw Self.badImage }
            source = CGImageSourceCreateWithData(data as CFData, nil)
        case .pixels(let image):
            guard image.width <= 6000, image.height <= 6000 else { throw Self.badImage }
            return try Self.read(image)
        }
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceThumbnailMaxPixelSize: 6000,
            kCGImageSourceCreateThumbnailWithTransform: true
        ]
        guard let source, let image = CGImageSourceCreateThumbnailAtIndex(source, 0, options as CFDictionary) else {
            throw Self.badImage
        }
        return try Self.read(image)
    }

    private static func read(_ image: CGImage) throws -> String {
        try Task.checkCancellation()
        let request = VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.automaticallyDetectsLanguage = true
        request.usesLanguageCorrection = true
        let languages = try request.supportedRecognitionLanguages()
        let preferred = [MacLanguage.current, "en", "ru", "de", "fr", "es", "zh"]
        var chosen: [String] = []
        for code in preferred {
            if let match = languages.first(where: { $0.hasPrefix(code) }), !chosen.contains(match) { chosen.append(match) }
        }
        if !chosen.isEmpty { request.recognitionLanguages = chosen }
        try VNImageRequestHandler(cgImage: image, options: [:]).perform([request])
        try Task.checkCancellation()
        return (request.results ?? []).compactMap { $0.topCandidates(1).first?.string }.joined(separator: "\n")
    }

    private static var badImage: ToolError {
        ToolError(tr("Выбери читаемое изображение до 128 МБ.", "Choose a readable image up to 128 MB."))
    }
}

/// Both the SwiftUI drag and CGImage cropping use a top-left origin. Store
/// the region as fractions so resizing a sheet cannot move the selection.
enum TextRegion {
    static func normalized(from start: CGPoint, to end: CGPoint, size: CGSize) -> CGRect? {
        guard size.width > 0, size.height > 0,
              [size.width, size.height, start.x, start.y, end.x, end.y].allSatisfy(\.isFinite) else { return nil }
        let raw = CGRect(x: start.x, y: start.y, width: end.x - start.x, height: end.y - start.y)
        let rect = raw.standardized.intersection(CGRect(origin: .zero, size: size))
        guard !rect.isNull, rect.width >= 3, rect.height >= 3 else { return nil }
        return CGRect(x: rect.minX / size.width, y: rect.minY / size.height,
                      width: rect.width / size.width, height: rect.height / size.height)
    }

    static func crop(_ image: CGImage, to selection: CGRect?) -> CGImage? {
        guard let selection else { return image }
        guard [selection.minX, selection.minY, selection.width, selection.height].allSatisfy(\.isFinite),
              selection.width > 0, selection.height > 0 else { return nil }
        let size = CGSize(width: image.width, height: image.height)
        let scaled = selection.applying(CGAffineTransform(scaleX: size.width, y: size.height))
        let crop = scaled.integral.intersection(CGRect(origin: .zero, size: size))
        guard !crop.isNull, !crop.isEmpty else { return nil }
        return image.cropping(to: crop)
    }
}
