import SwiftUI
import UniformTypeIdentifiers

struct MediaTools: View {
    let model: Workspace
    let utility: Utility
    @ViewState private var inputs: [URL] = []
    @ViewState private var selected = ""
    @ViewState private var audio = false
    @ViewState private var address = ""
    private var image: Bool { utility == .image }
    private var formats: [Conversion] { Conversion.presets(for: inputs, image: image) }
    private var format: Conversion { formats.first { $0.id == selected } ?? formats[0] }

    var body: some View {
        if utility == .download {
            TextField("https://www.youtube.com/watch?v=…", text: $address).textFieldStyle(.roundedBorder)
            Toggle(tr("Только звук · MP3", "Audio only · MP3"), isOn: $audio)
            Text(tr("Один ролик, без плейлистов. Выбирай материалы, которые можешь скачать.",
                    "Single video, no playlists. Only download media you have permission to save."))
                .foregroundStyle(.secondary)
        } else {
            HStack {
                Button(tr("Выбрать файлы…", "Select files…")) {
                    let urls = chooseFiles(multiple: true, types: image ? [.image] : [.movie, .audio, .audiovisualContent])
                    if !urls.isEmpty { _ = select(urls) }
                }
                Picker(tr("Формат", "Format"), selection: Binding(get: { format.id }, set: { selected = $0 })) {
                    ForEach(formats) { f in Text(f.title).tag(f.id) }
                }
            }
            List(inputs, id: \.self) { url in
                Text(url.path).lineLimit(1).truncationMode(.middle).help(url.path)
            }
            .overlay {
                if inputs.isEmpty { Text(tr("Перетащи файлы сюда", "Drop files here")).foregroundStyle(.secondary) }
            }
            .dropDestination(for: URL.self) { urls, _ in select(urls) }
            .onAppear { if !model.toolURLs.isEmpty { _ = select(model.toolURLs) } }
        }
        HStack {
            Button(tr("Компоненты", "Components")) { model.page = .components }
            Text(utility == .download ? "yt-dlp + FFmpeg" : format.ext == "webp" ? "FFmpeg + WebP" : "FFmpeg")
                .foregroundStyle(.secondary)
            Spacer()
            Button(utility == .download ? tr("Скачать в…", "Download to…") : tr("Конвертировать в…", "Convert to…")) {
                if utility == .download {
                    do { _ = try Conversion.watchURL(address) }
                    catch { model.report(error.localizedDescription); return }
                }
                guard let destination = chooseFiles(folders: true, directory: utility == .download ? model.toolURLs.first : nil).first else { return }
                if utility == .download {
                    model.tools.download(model, address: address, audio: audio, destination: destination)
                } else {
                    model.tools.process(model, inputs: inputs, format: format, destination: destination, image: image)
                }
            }
            .buttonStyle(.borderedProminent)
            .disabled(model.tools.conversion != nil || (utility == .download ? address.isEmpty : inputs.isEmpty))
        }
        if !model.tools.outputFiles.isEmpty {
            Button(tr("Показать результат в Finder", "Reveal results in Finder") + " · \(model.tools.outputFiles.count)") {
                NSWorkspace.shared.activateFileViewerSelecting(model.tools.outputFiles)
            }
        }
    }

    private func select(_ urls: [URL]) -> Bool {
        guard !urls.isEmpty else { return false }
        guard urls.allSatisfy({ Conversion.accepts($0, image: image) && (try? ToolFile($0)) != nil }) else {
            model.report(tr("Этот формат не поддерживается.", "Unsupported format."))
            return false
        }
        var seen = Set<URL>()
        inputs = urls.filter { seen.insert($0).inserted }
        return true
    }
}

struct FileUsers: View {
    let model: Workspace
    @ViewState private var file: URL?
    @ViewState private var reviewed: ToolFile?
    @ViewState private var result = ""
    @ViewState private var running = false
    @ViewState private var apps: [NSRunningApplication] = []
    var body: some View {
        HStack {
            Button(tr("Выбрать файл…", "Choose file…")) {
                if let url = chooseFiles().first { file = url; inspect(url) }
            }.disabled(running)
            Text(file?.path ?? "").lineLimit(1).truncationMode(.middle)
            Spacer()
            if let file {
                Button(tr("Обновить", "Refresh")) { inspect(file) }.disabled(running)
                Button(tr("В Корзину…", "Move to Trash…")) {
                    guard let reviewed, reviewed.url == file,
                          model.confirm(tr("Переместить выбранный файл в Корзину?", "Move selected file to Trash?"),
                                        file.path, tr("Переместить", "Move")) else { return }
                    do {
                        try reviewed.verify()
                        try FileManager.default.trashItem(at: file, resultingItemURL: nil)
                        model.log(tr("В Корзине", "Trashed") + " · " + file.lastPathComponent)
                        self.file = nil; self.reviewed = nil; apps = []; result = ""
                    } catch { self.reviewed = nil; apps = []; model.report(error.localizedDescription) }
                }.disabled(running || reviewed == nil)
            }
        }
        Text(tr("Показаны процессы, видимые текущему пользователю. Открытый файл может быть доступен для записи.",
                "Only processes visible to this user are listed. An open file may still be writable."))
            .foregroundStyle(.secondary)
        if running { ProgressView() }
        ForEach(apps, id: \.processIdentifier) { app in
            HStack {
                Text(app.localizedName ?? String(app.processIdentifier))
                Spacer()
                Button(tr("Закрыть программу…", "Quit app…")) {
                    requestQuit(app)
                }.disabled(running || reviewed == nil)
            }.panel()
        }
        ScrollView([.horizontal, .vertical]) { Text(result).font(.system(.caption, design: .monospaced)).textSelection(.enabled) }
            .onAppear { if let url = model.toolURLs.first { file = url; inspect(url) } }
    }
    private func requestQuit(_ app: NSRunningApplication) {
        guard let reviewed, !running, !app.isTerminated,
              model.confirm(tr("Запросить завершение?", "Request quit?"),
                            app.localizedName ?? "", tr("Закрыть", "Quit")) else { return }
        running = true
        Task {
            defer { running = false }
            do {
                let current = try await FileOwner.inspect(reviewed)
                guard current.contains(where: { $0.pid == app.processIdentifier }), !app.isTerminated,
                      NSRunningApplication(processIdentifier: app.processIdentifier) == app, app.terminate() else {
                    throw ToolError(tr("Не удалось закрыть программу.", "Unable to quit app."))
                }
            } catch { model.report(error.localizedDescription) }
        }
    }

    private func inspect(_ url: URL) {
        guard !running else { return }
        running = true; apps = []; result = ""; reviewed = nil
        Task {
            defer { running = false }
            do {
                let selected = try ToolFile(url)
                let owners = try await FileOwner.inspect(selected)
                guard file == url else { return }
                result = owners.isEmpty ? tr("Открытых дескрипторов не найдено.", "No open descriptors found.") :
                    owners.map { "\($0.pid) · " + $0.command }.joined(separator: "\n")
                let pids = Set(owners.map(\.pid))
                apps = NSWorkspace.shared.runningApplications.filter {
                    pids.contains($0.processIdentifier) && $0.activationPolicy == .regular &&
                        $0 != NSRunningApplication.current && $0.bundleIdentifier != "com.apple.finder"
                }
                reviewed = selected
            } catch { result = error.localizedDescription }
        }
    }
}
