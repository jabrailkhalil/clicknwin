import Foundation
import UniformTypeIdentifiers

struct Conversion: Identifiable, Sendable {
    let title: String
    let ext: String
    let options: [String]
    var id: String { title }
    init(_ title: String, _ ext: String, _ options: [String]) {
        self.title = title
        self.ext = ext
        self.options = options
    }

    static var images: [Conversion] { [
        .init("PNG", "png", ["-compression_level", "9"]),
        .init("JPEG", "jpg", ["-q:v", "2"]),
        .init("WebP · lossless", "webp", ["-c:v", "libwebp", "-lossless", "1"]),
        .init("WebP · 80%", "webp", ["-c:v", "libwebp", "-quality", "80"]),
        .init("PNG · 256 " + tr("цветов","colors"), "png", ["-filter_complex", "split[a][b];[a]palettegen[p];[b][p]paletteuse"])
    ] + [50,70,90,200].map {
        .init("PNG · \($0)%", "png", ["-vf", "scale=ceil(iw*\($0)/100):ceil(ih*\($0)/100):flags=lanczos"])
    } + [256,512,1024,2048].map {
        .init("PNG · \($0) px", "png", ["-vf", "scale='min(\($0),iw)':'min(\($0),ih)':force_original_aspect_ratio=decrease"])
    }

    }

    static let audio: [Conversion] = [
        Conversion("MP3 · 192 kb/s", "mp3", ["-c:a", "libmp3lame", "-b:a", "192k"]),
        Conversion("FLAC", "flac", ["-c:a", "flac"]),
        Conversion("WAV · PCM", "wav", ["-c:a", "pcm_s16le"]),
        Conversion("AAC · 192 kb/s", "m4a", ["-c:a", "aac", "-b:a", "192k"])
    ].map { Conversion($0.title, $0.ext, ["-map","0:a:0","-vn"] + $0.options) }

    static var movies: [Conversion] { [0,1080,720,480].map { h in
        let scale = h == 0 ? "pad=ceil(iw/2)*2:ceil(ih/2)*2" : "scale=-2:'min(\(h),ceil(ih/2)*2)'"
        return Conversion(h == 0 ? "MP4 · H.264" : "MP4 · \(h)p", "mp4",
                          ["-vf", scale, "-c:v", "libx264", "-preset", "fast", "-crf", "22", "-pix_fmt", "yuv420p",
                           "-c:a", "aac", "-movflags", "+faststart"])
    } + [
        .init("MKV · remux", "mkv", ["-c", "copy"]),
        .init("WebM · VP9 + Opus", "webm", ["-c:v", "libvpx-vp9", "-b:v", "0", "-crf", "34", "-c:a", "libopus"]),
        .init("GIF · 10 s", "gif", ["-t", "10", "-vf", "fps=12,scale='min(iw,640)':-1"]),
        .init("PNG · " + tr("первый кадр", "first frame"), "png", ["-frames:v", "1"])
    ]

    }

    private static let sound: Set<String> = ["mp3","wav","aiff","aif","m4a","m4b","flac","aac","ogg","opus","wma","alac"]
    private static let video: Set<String> = ["mp4","mkv","mov","avi","m4v","wmv","webm","mpg","mpeg","flv","ts"]
    private static let picture: Set<String> = ["png","jpg","jpeg","bmp","gif","tiff","tif","webp","avif","heic","heif"]

    private static func isAudio(_ input: URL) -> Bool {
        let ext = input.pathExtension.lowercased()
        if video.contains(ext) { return false }
        return sound.contains(ext) || UTType(filenameExtension: ext)?.conforms(to: .audio) == true
    }

    static func accepts(_ input: URL, image: Bool) -> Bool {
        guard ToolFile.local(input) else { return false }
        let ext = input.pathExtension.lowercased()
        if image { return picture.contains(ext) || UTType(filenameExtension: ext)?.conforms(to: .image) == true }
        return video.contains(ext) || isAudio(input) || UTType(filenameExtension: ext)?.conforms(to: .movie) == true
    }

    static func presets(for input: URL?, image: Bool) -> [Conversion] {
        presets(for: input.map { [$0] } ?? [], image: image)
    }

    static func presets(for inputs: [URL], image: Bool) -> [Conversion] {
        if image { return images }
        // Audio extraction is the common subset, independently of selection order.
        return inputs.contains(where: isAudio) ? audio : movies + audio
    }

    func convert(_ url: URL, folder: URL, image: Bool) async throws -> URL {
        guard let binary = MacCommand.locate("ffmpeg") else { throw ToolError(tr("Установи FFmpeg в Компонентах.", "Install FFmpeg in Components.")) }
        try Task.checkCancellation()
        guard ToolFile.local(folder), Self.accepts(url, image: image) else {
            throw ToolError(tr("Этот формат не поддерживается.", "Unsupported format."))
        }
        let source = try ToolFile(url)
        let tmp = folder.appendingPathComponent(".clicknwin-\(UUID().uuidString)." + ext)
        defer { try? FileManager.default.removeItem(at: tmp) }
        let args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-threads", "4", "-filter_threads", "2",
                    "-protocol_whitelist", "file", "-i", url.path, "-map_metadata", "-1"]
        var streams: [String] = []
        if !image && !options.contains("-vn") {
            streams = ["-map", "0:V:0"]
            if ext != "gif", ext != "png" { streams += ["-map", "0:a:0?"] }
        }
        let end = (image ? ["-frames:v", "1"] : []) + ["-threads", "4", tmp.path]
        if ext == "webp", let cwebp = MacCommand.locate("cwebp") {
            // Homebrew FFmpeg may omit libwebp. Decode frame one, including for non-PNG sources.
            let frame = tmp.deletingPathExtension().appendingPathExtension("png")
            defer { try? FileManager.default.removeItem(at: frame) }
            _ = try await MacCommand.run(binary, args + ["-frames:v", "1", frame.path]).checked()
            let flags = options.contains("-lossless") ? ["-lossless"] : ["-q", "80"]
            _ = try await MacCommand.run(cwebp, flags + [frame.path, "-o", tmp.path]).checked()
        } else {
            _ = try await MacCommand.run(binary, args + streams + options + end, timeout: 86400).checked()
        }
        try source.verify()
        return try Self.publish(tmp, to: folder, name: url.deletingPathExtension().lastPathComponent + " · Click’n’Win")
    }

    private static func publish(_ tmp: URL, to folder: URL, name: String) throws -> URL {
        try Task.checkCancellation()
        let file = try ToolFile(tmp)
        guard file.size > 0, file.stamp.links == 1, ToolFile.local(folder) else {
            throw ToolError(tr("Проверь папку назначения.", "Check the output folder."))
        }
        let ext = "." + tmp.pathExtension
        for i in 1...1000 {
            try Task.checkCancellation()
            let code = i == 1 ? "" : " (\(i))"
            var title = name
            while title.utf8.count + code.utf8.count + ext.utf8.count > 255 && !title.isEmpty {
                title.removeLast()
            }
            guard !title.isEmpty else { throw CocoaError(.fileWriteInvalidFileName) }
            let result = folder.appendingPathComponent(title + code + ext)
            if renamex_np(tmp.path, result.path, UInt32(RENAME_EXCL)) == 0 { return result }
            if errno != EEXIST { throw ToolError(String(cString: strerror(errno))) }
        }
        throw CocoaError(.fileWriteFileExists)
    }

    /// Keep only a video ID. --no-playlist alone cannot reject channel or playlist-only URLs.
    static func watchURL(_ address: String) throws -> String {
        let invalid = ToolError(tr("Вставь HTTPS-ссылку на один ролик YouTube.", "Enter a YouTube HTTPS link to one video."))
        let value = address.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let url = URLComponents(string: value), url.scheme?.lowercased() == "https",
              let host = url.host?.lowercased(), url.user == nil, url.password == nil,
              url.port == nil || url.port == 443 else { throw invalid }
        let id: String
        let path = url.percentEncodedPath
        if host == "youtu.be" {
            id = String(path.trimmingCharacters(in: CharacterSet(charactersIn: "/")))
        } else {
            guard ["youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com"].contains(host) else {
                throw invalid
            }
            if path == "/watch" {
                let items = url.queryItems?.filter { $0.name == "v" } ?? []
                guard items.count == 1, let video = items[0].value else { throw invalid }
                id = video
            } else if path.hasPrefix("/shorts/") {
                id = String(path.dropFirst(8)).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            } else { throw invalid }
        }
        guard id.utf8.count == 11, id.utf8.allSatisfy({
            (65...90).contains($0) || (97...122).contains($0) || (48...57).contains($0) || $0 == 45 || $0 == 95
        }) else { throw invalid }
        return "https://www.youtube.com/watch?v=" + id
    }

    static func downloadArguments(_ address: String, folder: URL, audioOnly: Bool) throws -> [String] {
        let url = try watchURL(address)
        guard ToolFile.local(folder) else { throw CocoaError(.fileWriteInvalidFileName) }
        let mode = audioOnly ? ["-x", "--audio-format", "mp3", "--audio-quality", "192K"] :
            ["-f", "bv*+ba/b", "-S", "vcodec:h264,acodec:aac,res:1080",
             "--merge-output-format", "mp4", "--remux-video", "mp4"]
        return ["--ignore-config", "--no-plugin-dirs", "--no-cache-dir", "--no-playlist", "--no-overwrites",
                "--no-progress", "--no-simulate", "-P", folder.path, "-o", "%(title).170B [%(id)s].%(ext)s"] +
                mode + ["--", url]
    }

    static func download(_ address: String, folder: URL, audioOnly: Bool,
                         fetch: @Sendable ([String]) async throws -> Void) async throws -> URL {
        try Task.checkCancellation()
        let temp = folder.appendingPathComponent(".clicknwin-" + UUID().uuidString, isDirectory: true)
        let arguments = try downloadArguments(address, folder: temp, audioOnly: audioOnly)
        let fm = FileManager.default
        try fm.createDirectory(at: temp, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        var original = stat()
        guard lstat(temp.path, &original) == 0, original.st_mode & S_IFMT == S_IFDIR else { throw POSIXError(.ESTALE) }
        func originalDirectory() -> Bool {
            var current = stat()
            return lstat(temp.path, &current) == 0 && current.st_mode & S_IFMT == S_IFDIR &&
                current.st_dev == original.st_dev && current.st_ino == original.st_ino
        }
        defer { if originalDirectory() { try? fm.removeItem(at: temp) } }
        try await fetch(arguments)
        try Task.checkCancellation()
        guard originalDirectory() else { throw POSIXError(.ESTALE) }
        // The private staging folder is the source of truth, never stdout/stderr.
        let files = try fm.contentsOfDirectory(at: temp, includingPropertiesForKeys: nil)
        guard files.count == 1, let file = files.first,
              file.pathExtension.lowercased() == (audioOnly ? "mp3" : "mp4") else {
            throw ToolError(tr("Проверь папку назначения.", "Check the output folder."))
        }
        let title = file.deletingPathExtension().lastPathComponent
        return try publish(file, to: folder, name: title.hasPrefix(".") ? "YouTube " + title : title)
    }
}
