import SwiftUI
import UniformTypeIdentifiers

struct DiskImageTool: View {
    let model: Workspace
    @ViewState private var source: URL?
    @ViewState private var mode = DiskImagePlan.Mode.dmg
    @ViewState private var name = ""
    @ViewState private var output: DiskImagePlan.Output?

    private var explanation: String {
        switch mode {
        case .dmg:
            tr("В образе DMG будет отдельная копия папки или программы. Исходные файлы останутся на месте. Чтобы восстановить копию, открой образ и перетащи её в Finder.",
               "The DMG holds a separate copy of the folder or app. The original stays in place. To restore the copy, open the image and drag the item out in Finder.")
        case .compress:
            tr("Создаёт отдельную папку или программу на томе APFS. macOS читает сжатые файлы напрямую. Степень сжатия зависит от содержимого.",
               "Creates a separate folder or app on an APFS volume. macOS reads compressed files directly. Compression depends on the contents.")
        case .expand:
            tr("Для папок и программ со сжатием файловой системы. Копия без сжатия сохранится по новому пути на APFS или HFS+. Оригинал останется на месте.",
               "For folders and apps using file system compression. The uncompressed copy uses a new path on APFS or HFS+. The original stays in place.")
        }
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Picker(tr("Режим", "Mode"), selection: $mode) {
                    ForEach(DiskImagePlan.Mode.allCases, id: \.self) { item in
                        Text(item.title).tag(item)
                    }
                }.pickerStyle(.segmented).labelsHidden().disabled(model.tools.conversion != nil)
                Text(explanation).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                VStack(alignment: .leading, spacing: 12) {
                    HStack {
                        Button(tr("Выбрать папку…", "Choose folder…")) {
                            if let folder = chooseFiles(folders: true).first { source = folder }
                        }
                        Button(tr("Выбрать программу…", "Choose app…")) {
                            if let app = chooseFiles(types: [.applicationBundle]).first { source = app }
                        }
                    }
                    if let source {
                        Text(source.path).textSelection(.enabled).lineLimit(3).truncationMode(.middle).help(source.path)
                        if mode != .dmg {
                            HStack {
                                Text(tr("Имя копии", "Copy name"))
                                TextField(DiskImagePlan.suggestedName(for: source, mode: mode), text: $name)
                                    .textFieldStyle(.roundedBorder)
                            }
                        }
                    } else {
                        Label(tr("Перетащи сюда папку или приложение", "Drop a folder or app here"), systemImage: "folder")
                            .foregroundStyle(.secondary)
                    }
                    Divider()
                    HStack {
                        Text(mode == .dmg ? "DMG · UDZO · " + tr("Только чтение", "Read only") :
                            tr("Только новый путь", "New path only")).font(.callout)
                        Spacer()
                        Button(tr("Выбрать путь и проверить…", "Choose destination and review…")) { review() }
                            .buttonStyle(.borderedProminent).disabled(source == nil)
                    }
                }.panel()
                .disabled(model.tools.conversion != nil)
                .dropDestination(for: URL.self) { urls, _ in
                    guard model.tools.conversion == nil, urls.count == 1, let url = urls.first, ToolFile.local(url),
                          let flags = try? url.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey]),
                          flags.isDirectory == true, flags.isSymbolicLink == false else { return false }
                    source = url
                    return true
                }
                if let output, output.url == model.tools.outputFiles.first {
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Image(systemName: "checkmark.seal.fill").foregroundStyle(.green)
                            Text(output.url.lastPathComponent).lineLimit(1).truncationMode(.middle).help(output.url.path)
                            Spacer()
                            Button(tr("Показать в Finder", "Reveal in Finder")) { reveal(output.url) }
                        }
                        if let summary = output.copySummary {
                            Text(summary).font(.callout).textSelection(.enabled)
                        }
                        if output.mode == .compress {
                            Button(tr("Распаковать эту копию…", "Expand this copy…")) {
                                source = output.url
                                mode = .expand
                            }.disabled(model.tools.conversion != nil)
                        }
                    }.panel()
                }
            }.padding(2)
        }
        .onAppear { if source == nil, let url = model.toolURLs.first, ToolFile.local(url) { source = url } }
        .onChange(of: mode) { name = ""; output = nil }
        .onChange(of: source) { name = ""; output = nil }
    }

    private func review() {
        guard let source else { return }
        let target: URL
        if mode == .dmg {
            let panel = NSSavePanel()
            panel.allowedContentTypes = [UTType(filenameExtension: "dmg") ?? .diskImage]
            panel.nameFieldStringValue = DiskImagePlan.suggestedName(for: source)
            panel.prompt = tr("Проверить", "Check")
            guard panel.runModal() == .OK, let url = panel.url else { return }
            target = url
        } else {
            var title = name.isEmpty ? DiskImagePlan.suggestedName(for: source, mode: mode) : name
            if source.pathExtension.lowercased() == "app" && !title.lowercased().hasSuffix(".app") { title += ".app" }
            guard DiskImagePlan.validName(title) else { model.report(CocoaError(.fileWriteInvalidFileName).localizedDescription); return }
            guard let parent = chooseFiles(folders: true, directory: source.deletingLastPathComponent()).first else { return }
            target = parent.appendingPathComponent(title, isDirectory: true)
        }
        output = nil
        model.tools.createImage(model, source: source, destination: target, mode: mode) { output = $0 }
    }
}

private extension DiskImagePlan.Output {
    var copySummary: String? {
        guard let after else { return nil }
        var result = [
            tr("Проверено файлов", "Files checked") + " · \(after.files.formatted())",
            tr("Файлов со сжатием", "Compressed files") + " · \(before.compressed.formatted()) → \(after.compressed.formatted())",
            tr("Выделено под данные файлов", "Allocated file data") + " · " + bytes(before.allocated) + " → " + bytes(after.allocated)
        ]
        if signedApps > 0 { result.append(tr("Подписей проверено", "Signatures verified") + " · \(signedApps)") }
        if mode == .compress && after.compressed == 0 {
            result.append(tr("macOS не применила сжатие ни к одному файлу.", "macOS did not compress any files."))
        }
        return result.joined(separator: "\n")
    }
}

private extension ToolSession {
    func createImage(_ model: Workspace, source: URL, destination: URL, mode: DiskImagePlan.Mode,
                     completion: @escaping @MainActor (DiskImagePlan.Output) -> Void) {
        guard conversion == nil else { return }
        let request = model.toolRequest
        outputFiles = []
        progress = tr("Проверка содержимого папки…", "Checking folder contents…")
        conversion = Task {
            defer { progress = ""; conversion = nil }
            do {
                let worker = Task.detached(priority: .userInitiated) {
                    try DiskImagePlan(source: source, destination: destination, mode: mode)
                }
                let plan = try await withTaskCancellationHandler { try await worker.value } onCancel: { worker.cancel() }
                try Task.checkCancellation()
                guard model.page == .tools, model.tool == .diskImage, model.toolRequest == request else { return }
                let route = plan.source.path + "\n↓\n" + plan.destination.path
                var summary = tr("Объектов", "Items") + " · \(plan.count.formatted()) · " + bytes(plan.bytes)
                let space = plan.freeSpace.map { "\n" + tr("Свободно", "Free") + " · " + bytes($0) } ?? ""
                let links = plan.links == 0 ? "" : "\n" +
                    tr("Символические ссылки сохранятся как ссылки", "Symbolic links will remain links") + " · \(plan.links)"
                let title: String
                let note: String
                if mode == .dmg {
                    title = tr("Создать сжатый образ DMG?", "Create compressed DMG?")
                    note = tr("Для создания нужна временная копия. Проверь свободное место. Образ будет сжат, проверен и сохранён без шифрования.",
                              "Creation requires a temporary copy. Check available space. The image will be compressed, verified and saved without encryption.")
                } else {
                    title = mode.title
                    summary += "\n" + tr("Файлов со сжатием", "Compressed files") + " · \(plan.stats.compressed) / \(plan.stats.files)"
                    note = tr("Перед сохранением проверим содержимое всех файлов и подписи программ. Оригинал сохранится. Для копии может понадобиться полный размер исходной папки.",
                              "All file contents and app signatures will be checked before saving. The original stays intact. The copy may require the full size of the source folder.")
                }
                guard model.confirm(title, route + "\n\n" + summary + links + space + "\n\n" + note,
                                    tr("Создать", "Create")) else { return }
                let result = try await plan.execute { step in
                    await MainActor.run {
                        switch step {
                        case .staging: self.progress = tr("Подготовка временной копии…", "Preparing a temporary copy…")
                        case .creating: self.progress = tr("Сжатие образа DMG…", "Compressing DMG…")
                        case .verifying: self.progress = tr("Проверка образа DMG…", "Verifying DMG…")
                        case .checking: self.progress = tr("Проверка исходной папки…", "Rechecking source folder…")
                        case .comparing: self.progress = tr("Сверка файлов с оригиналом…", "Comparing files with the original…")
                        case .signatures: self.progress = tr("Проверка подписей программ…", "Checking app signatures…")
                        }
                    }
                }
                outputFiles = [result.url]
                if model.toolRequest == request { completion(result) }
                let details = result.copySummary.map { "\n" + $0 } ?? ""
                model.log(mode.title + " · " + result.url.path + details)
            } catch is CancellationError {
                model.log(mode.title + " · " + tr("Остановлено", "Stopped"))
            } catch { model.report(error.localizedDescription) }
        }
    }
}
