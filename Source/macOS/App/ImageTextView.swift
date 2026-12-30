import SwiftUI
import Translation

struct TranslateButton: View {
    @Binding var text: String
    @ViewState private var show = false
    var body: some View {
        if #available(macOS 14.4, *) {
            Button(tr("Перевести", "Translate")) { show = true }
                .translationPresentation(isPresented: $show, text: text) { text = $0 }
                .disabled(text.isEmpty)
        }
    }
}

struct ImageTextView: View {
    let model: Workspace
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var info = ""
    @ViewState private var captured: WindowFrame?
    var body: some View {
        @Bindable var session = model.tools
        let capture = model.windowPreview
        HStack {
            Button(tr("Выбрать изображение…", "Choose image…")) {
                if let url = chooseFiles(types: [.image]).first { recognize(.file(url)) }
            }.disabled(job != nil || capture.takingImage)
            Button(tr("Из буфера обмена", "From clipboard")) {
                let board = NSPasteboard.general
                guard let data = board.data(forType: .png) ?? board.data(forType: .tiff) else {
                    prepare(tr("Из буфера обмена", "From clipboard"))
                    info = tr("В буфере обмена нет изображения.", "No image on the clipboard.")
                    return
                }
                recognize(.bytes(data))
            }.disabled(job != nil || capture.takingImage)
            if capture.takingImage {
                Button(tr("Отмена", "Cancel")) { capture.stop() }
            } else {
                Button(tr("Из окна…", "From window…")) {
                    let request = model.toolRequest
                    capture.choose { image in
                        guard request == model.toolRequest, model.page == .tools, model.tool == .ocr else { return }
                        captured = WindowFrame(image: image)
                    }
                }.disabled(job != nil || capture.active)
            }
            if job != nil {
                ProgressView().controlSize(.small)
                Button(tr("Остановить", "Stop")) { job?.cancel() }
            }
        }
        if capture.active && !capture.takingImage {
            Button(tr("Закрыть просмотр окна", "Close window preview")) { capture.stop() }
        }
        if !capture.warning.isEmpty { Text(capture.warning).foregroundStyle(.orange).lineLimit(3) }
        Text(tr("Для снимка области нажми ⌃⇧⌘4 и выбери «Из буфера обмена». Распознавание выполняется на Mac.",
                "Press ⌃⇧⌘4 to capture an area, then choose From clipboard. Recognition runs on your Mac."))
            .foregroundStyle(.secondary)
        if !session.recognitionSource.isEmpty {
            Text(session.recognitionSource).lineLimit(1).truncationMode(.middle).help(session.recognitionSource)
        }
        if !info.isEmpty { Text(info).foregroundStyle(.secondary) }
        TextEditor(text: $session.recognized).padding(6).border(.quaternary)
            .disabled(job != nil)
            .dropDestination(for: URL.self) { urls, _ in
                guard job == nil, !capture.takingImage, urls.count == 1, let url = urls.first, ToolFile.local(url) else { return false }
                recognize(.file(url))
                return true
            }
        HStack {
            if let prior = session.previousRecognition {
                Button(tr("Вернуть текст", "Restore text")) {
                    session.recognized = prior.text
                    session.recognitionSource = prior.source
                    session.previousRecognition = nil
                    info = ""
                }.disabled(job != nil)
            }
            TranslateButton(text: $session.recognized).disabled(job != nil)
            Button("TXT…") { saveDocument(session.recognized, as: "Text.txt", model: model) }
                .disabled(session.recognized.isEmpty || job != nil)
            Spacer()
            Button(tr("Очистить", "Clear")) {
                session.recognized = ""
                session.recognitionSource = ""
                session.previousRecognition = nil
                info = ""
            }.disabled(job != nil)
            Button(tr("Скопировать", "Copy")) { session.copy(session.recognized) }.buttonStyle(.borderedProminent)
                .disabled(session.recognized.isEmpty || job != nil)
        }
        .onAppear {
            if let url = model.toolURLs.first, session.recognitionRequest != model.toolRequest {
                session.recognitionRequest = model.toolRequest
                recognize(.file(url))
            }
        }
        .sheet(item: $captured) { frame in
            TextSelectionSheet(frame: frame) { image in
                captured = nil
                recognize(.pixels(image))
            }
        }
        .onDisappear {
            job?.cancel()
            captured = nil
            if capture.takingImage { capture.stop() }
        }
    }

    private func prepare(_ title: String) {
        let session = model.tools
        if !session.recognized.isEmpty {
            session.previousRecognition = (session.recognitionSource, session.recognized)
        }
        session.recognized = ""
        session.recognitionSource = title
        info = ""
    }

    private func recognize(_ source: ImageText) {
        guard job == nil else { return }
        switch source {
        case .file(let url):
            guard ToolFile.local(url) else { return }
            prepare(url.path)
        case .bytes: prepare(tr("Из буфера обмена", "From clipboard"))
        case .pixels: prepare(tr("Область окна", "Window region"))
        }
        let request = model.toolRequest
        job = Task {
            defer { job = nil }
            let work = Task.detached(priority: .userInitiated) { try source.recognize() }
            do {
                let result = try await withTaskCancellationHandler { try await work.value } onCancel: { work.cancel() }
                try Task.checkCancellation()
                guard model.toolRequest == request, model.tools.recognized.isEmpty else { return }
                if result.isEmpty { info = tr("Текст не найден.", "No text found.") }
                else { model.tools.recognized = result }
            } catch is CancellationError { info = tr("Остановлено", "Stopped") }
            catch { info = error.localizedDescription }
        }
    }
}

private struct WindowFrame: Identifiable {
    let image: CGImage
    let id = UUID()
}

private struct TextSelectionSheet: View {
    let frame: WindowFrame
    let recognize: (CGImage) -> Void
    @Environment(\.dismiss) private var dismiss
    @ViewState private var selection: CGRect?

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(tr("Область окна", "Window region")).font(.title2.bold())
            Text(tr("Выдели фрагмент мышью или распознай всё окно. Снимок хранится только в памяти.",
                    "Drag to select a region or recognize the entire window. The image stays in memory."))
                .foregroundStyle(.secondary)
            GeometryReader { area in
                let pixels = CGSize(width: frame.image.width, height: frame.image.height)
                let scale = min(area.size.width / pixels.width, area.size.height / pixels.height)
                let size = CGSize(width: pixels.width * scale, height: pixels.height * scale)
                Image(decorative: frame.image, scale: 1)
                    .resizable().frame(width: size.width, height: size.height)
                    .overlay {
                        if let selection {
                            let rect = selection.applying(CGAffineTransform(scaleX: size.width, y: size.height))
                            Path { path in
                                path.addRect(CGRect(origin: .zero, size: size))
                                path.addRect(rect)
                            }.fill(.black.opacity(0.5), style: FillStyle(eoFill: true))
                            Path(rect).stroke(Color.accentColor, lineWidth: 2)
                        }
                    }
                    .contentShape(Rectangle())
                    .gesture(DragGesture(minimumDistance: 3).onChanged { drag in
                        selection = TextRegion.normalized(from: drag.startLocation, to: drag.location, size: size)
                    })
                    .position(x: area.size.width / 2, y: area.size.height / 2)
            }.background(.quaternary)
            HStack {
                Button(tr("Сбросить", "Reset")) { selection = nil }.disabled(selection == nil)
                Spacer()
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Button(selection == nil ? tr("Распознать всё окно", "Recognize entire window") :
                           tr("Распознать фрагмент", "Recognize selection")) {
                    if let image = TextRegion.crop(frame.image, to: selection) { recognize(image) }
                }.keyboardShortcut(.defaultAction)
            }
        }.padding(18).frame(minWidth: 500, idealWidth: 800, minHeight: 360, idealHeight: 550)
    }
}
