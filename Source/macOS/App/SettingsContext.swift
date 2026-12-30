import SwiftUI
import UniformTypeIdentifiers

/// Finder selects a fixed verb via NSUserData. Pasteboard input supplies URLs
/// only. Destructive operations always go through a separate confirmation.
@MainActor
final class MacServices: NSObject {
    private static let provider = MacServices()
    private weak var workspace: Workspace?

    init(model: Workspace? = nil) {
        workspace = model
        super.init()
    }

    static func register(_ model: Workspace) {
        provider.workspace = model
        NSApp.servicesProvider = provider
    }

    @objc(clicknwinService:userData:error:)
    func service(_ board: NSPasteboard, userData: String?, error: AutoreleasingUnsafeMutablePointer<NSString?>) {
        guard let model = workspace, let data = userData, let action = ContextAction(rawValue: data) else {
            error.pointee = ContextFileError.input.localizedDescription as NSString
            return
        }
        let urls = (board.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL]) ?? []
        guard action.supports(urls) else {
            error.pointee = ContextFileError.input.localizedDescription as NSString
            return
        }
        // Return to the service requester before bringing up any modal panel.
        Task { @MainActor in Self.perform(action, urls: urls, model: model) }
    }

    static func perform(_ action: ContextAction, urls: [URL], model: Workspace) {
        do {
            guard let first = urls.first, action.supports(urls) else { throw ContextFileError.input }
            for url in urls { try ContextFiles.validate(url) }
            let session = MacSettingsSession.shared
            if action != .path { model.showMain() }
            switch action {
            case .actions:
                session.serviceFiles = urls
                model.page = .context
            case .path:
                NSPasteboard.general.clearContents()
                guard NSPasteboard.general.setString(urls.map(\.path).joined(separator: "\n"), forType: .string) else {
                    throw CocoaError(.fileWriteUnknown)
                }
                model.log(action.title + " · \(urls.count)")
            case .freeSpace: model.page = .board; model.scan(first)
            case .duplicates: model.scanDuplicates(at: first)
            case .folderIcon:
                session.iconFolders = urls
                model.page = .appearance
                session.group = .icons
                session.search = ""
                session.iconEditor = true
            case .archive:
                guard session.progress.isEmpty else { return }
                let destination = ContextFiles.archiveDestination(first)
                guard model.confirm(action.title, destination.path, tr("Создать ZIP", "Create ZIP")) else { return }
                session.progress = action.title
                Task {
                    defer { session.progress = "" }
                    do {
                        let output = try await Task.detached { try ContextFiles.archive(first) }.value
                        NSWorkspace.shared.activateFileViewerSelecting([output])
                        model.log(action.title + " · " + output.lastPathComponent)
                    } catch { model.report(error.localizedDescription) }
                }
            case .diskImage: model.showTool(.diskImage, urls: [first])
            case .unarchive:
                let utility = URL(fileURLWithPath: "/System/Library/CoreServices/Applications/Archive Utility.app", isDirectory: true)
                guard Bundle(url: utility)?.bundleIdentifier == "com.apple.archiveutility" else { throw CocoaError(.fileNoSuchFile) }
                let note = tr("Место распаковки и сохранение исходного архива зависят от настроек Утилиты архивирования.",
                              "Archive Utility settings determine the destination and whether the original archive is kept.")
                guard model.confirm(action.title, first.path + "\n\n" + note, tr("Распаковать", "Expand")) else { return }
                open(first, with: utility, model: model)
            case .unpackFolder:
                let plan = try ContextFiles.planMove(first)
                let detail = first.path + "\n→ " + plan.parent.path + "\n\n" +
                    tr("Объектов", "Items") + " · \(plan.items.count)\n" +
                    plan.items.prefix(8).map(\.lastPathComponent).joined(separator: "\n") +
                    (plan.items.count > 8 ? "\n…" : "") + "\n\n" +
                    tr("Опустевшая папка будет перемещена в Корзину.", "The empty folder will be moved to Trash.")
                guard model.confirm(action.title, detail, tr("Перенести", "Move")) else { return }
                try ContextFiles.moveUp(plan) { try FileManager.default.trashItem(at: $0, resultingItemURL: nil) }
                session.serviceFiles = []
                model.log(action.title + " · \(plan.items.count)")
                NSWorkspace.shared.open(plan.parent)
            case .jpg, .ico, .icns:
                guard session.progress.isEmpty, let format = ContextImageFormat(rawValue: action.id) else { return }
                model.page = .context
                session.serviceFiles = urls
                session.progress = format.title
                Task {
                    defer { session.progress = "" }
                    do {
                        let job = try await Task.detached(priority: .userInitiated) {
                            try ContextImageExport.prepare(first, as: format)
                        }.value
                        if model.page == .context { session.imageExport = job }
                    } catch { model.report(error.localizedDescription) }
                }
            case .image: model.showTool(.image, urls: urls)
            case .ocr: model.showTool(.ocr, urls: urls)
            case .media: model.showTool(.media, urls: urls)
            case .locks: model.showTool(.locks, urls: urls)
            case .rename: model.showTool(.rename, urls: urls)
            case .download: model.showTool(.download, urls: urls)
            case .lens:
                guard model.confirm(action.title,
                    tr("Откроются Google Картинки и Finder. Файл не будет загружен автоматически.",
                       "Open Google Images and reveal the file in Finder. No automatic upload."),
                    tr("Открыть", "Open")) else { return }
                NSWorkspace.shared.activateFileViewerSelecting(urls)
                NSWorkspace.shared.open(URL(string: "https://images.google.com/")!)
            case .terminal:
                guard let terminal = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.apple.Terminal")
                else { throw CocoaError(.fileNoSuchFile) }
                open(first, with: terminal, model: model)
            case .clear: model.tools.clearClipboard(model)
            case .restart: Self.restart("Finder", model: model)
            }
        } catch { model.showMain(); model.report(error.localizedDescription) }
    }

    static func open(_ item: URL, with app: URL, model: Workspace) {
        NSWorkspace.shared.open([item], withApplicationAt: app, configuration: .init()) { _, error in
            if let error { Task { @MainActor in model.report(error.localizedDescription) } }
        }
    }

    static func restart(_ name: String, model: Workspace) {
        let bundle: String
        switch name {
        case "Finder": bundle = "com.apple.finder"
        case "Dock": bundle = "com.apple.dock"
        default: return
        }
        guard model.confirm(tr("Перезапустить", "Relaunch") + " \(name)?",
                            tr("Сначала завершите копирование файлов и другие операции. Окна могут закрыться.",
                               "Finish any file copies and other operations first. Windows may close."),
                            tr("Перезапустить", "Relaunch")) else { return }
        guard let app = NSRunningApplication.runningApplications(withBundleIdentifier: bundle).first,
              app.processIdentifier > 1, !app.isTerminated, kill(app.processIdentifier, SIGTERM) == 0 else {
            model.report(tr("Не удалось отправить запрос", "Could not request restart") + " · " + name)
            return
        }
        model.log(tr("Запрошен перезапуск", "Restart requested") + " · " + name)
    }
}

struct SettingsContext: View {
    let model: Workspace
    @Bindable var session: MacSettingsSession

    private func makeAlias(_ url: URL) {
        let picker = NSSavePanel()
        picker.nameFieldStringValue = url.lastPathComponent + tr(" (псевдоним)", " alias")
        picker.directoryURL = url.deletingLastPathComponent()
        picker.message = tr("Значок стрелки псевдонимов управляется Finder.", "Finder controls the arrow badge on aliases.")
        guard picker.runModal() == .OK, let target = picker.url else { return }
        do {
            try ContextFiles.alias(url, to: target)
            model.log(tr("Создан псевдоним", "Alias created") + " · " + target.lastPathComponent)
            NSWorkspace.shared.activateFileViewerSelecting([target])
        } catch { model.report(error.localizedDescription) }
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text(tr("В Finder щёлкните правой кнопкой и выберите команду Click’n’Win в «Службах». Доступность команд настраивается в разделе «Клавиатура» → «Сочетания клавиш» → «Службы».",
                        "In Finder, right-click and choose a Click’n’Win action under Services. Enable or hide commands in Keyboard → Keyboard Shortcuts → Services."))
                    .foregroundStyle(.secondary)
                HStack {
                    Label(session.serviceFiles.isEmpty ? tr("Перетащите файлы и папки", "Drop files and folders") :
                            session.serviceFiles.count == 1 ? session.serviceFiles[0].lastPathComponent :
                            tr("Выбрано", "Selected") + " · \(session.serviceFiles.count)", systemImage: "square.and.arrow.down")
                        .lineLimit(1).truncationMode(.middle)
                    Spacer()
                    Button(tr("Выбрать…", "Choose…")) {
                        let panel = NSOpenPanel()
                        panel.canChooseDirectories = true
                        panel.canChooseFiles = true
                        panel.allowsMultipleSelection = true
                        panel.resolvesAliases = false
                        if panel.runModal() == .OK { session.serviceFiles = panel.urls }
                    }
                    if !session.serviceFiles.isEmpty {
                        Button { session.serviceFiles = [] } label: { Image(systemName: "xmark.circle") }
                    }
                }.panel().dropDestination(for: URL.self) { urls, _ in
                    guard !urls.isEmpty, urls.count <= 1_000, urls.allSatisfy(\.isFileURL) else { return false }
                    session.serviceFiles = urls
                    return true
                }
                if !session.progress.isEmpty {
                    HStack { ProgressView().controlSize(.small); Text(session.progress) }
                }
                if let first = session.serviceFiles.first, session.serviceFiles.count == 1 {
                    HStack {
                        Text(first.path).lineLimit(1).truncationMode(.middle).textSelection(.enabled)
                        Spacer()
                        if (try? first.resourceValues(forKeys: [.isAliasFileKey]).isAliasFile) == true {
                            Button(tr("Значок псевдонима", "Alias icon")) {
                                AliasPicker.edit(first, model: model, session: session)
                            }
                        } else if first.pathExtension.lowercased() == "app" {
                            Button(tr("Создать псевдоним…", "Make alias…")) {
                                AliasPicker.create(from: first, model: model, session: session)
                            }
                        } else {
                            Button(tr("Создать псевдоним…", "Make alias…")) { makeAlias(first) }
                        }
                        Menu(tr("Открыть в…", "Open with…")) {
                            let apps = NSWorkspace.shared.urlsForApplications(toOpen: first).filter { !model.defaultApps.hiddenInMenu($0) }
                            ForEach(apps, id: \.self) { app in
                                Button(app.deletingPathExtension().lastPathComponent) { MacServices.open(first, with: app, model: model) }
                            }
                            Divider()
                            Button(Utility.defaults.title) {
                                if let type = try? first.resourceValues(forKeys: [.contentTypeKey]).contentType,
                                   !type.isDynamic, !type.conforms(to: .executable), !type.conforms(to: .applicationBundle),
                                   type.conforms(to: .data), type != .data, type.preferredFilenameExtension != nil,
                                   !model.defaultApps.busy { model.defaultApps.content = type }
                                model.showTool(.defaults)
                            }
                        }.fixedSize()
                    }
                }
                let folderSelected = ContextAction.clear.supports(session.serviceFiles)
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 205))], alignment: .leading, spacing: 10) {
                    ForEach(ContextAction.allCases.dropFirst().filter { !$0.folderBackground || folderSelected }) { action in
                        Button {
                            MacServices.perform(action, urls: session.serviceFiles, model: model)
                        } label: {
                            Label(action.title, systemImage: action.symbol)
                                .frame(maxWidth: .infinity, alignment: .leading).padding(5)
                        }.disabled(!action.supports(session.serviceFiles) || !session.progress.isEmpty)
                    }
                }
                Divider()
                HStack {
                    if folderSelected {
                        Text(tr("Очистка буфера и перезапуск Finder не меняют содержимое папки.",
                                "Clearing the clipboard and relaunching Finder leave the folder contents unchanged."))
                            .font(.callout).foregroundStyle(.secondary)
                    }
                    Spacer()
                    Link(tr("Клавиатура", "Keyboard"), destination: URL(string: "x-apple.systempreferences:com.apple.Keyboard-Settings.extension")!)
                }
            }.padding(2)
        }
    }
}

struct SettingsImagePreview: View {
    let model: Workspace
    let job: ContextImageExport
    @Environment(\.dismiss) private var dismiss
    @ViewState private var target: URL?
    @ViewState private var failure = ""

    var body: some View {
        let url = target ?? job.destination
        VStack(alignment: .leading, spacing: 14) {
            Label(job.format.title, systemImage: job.format.symbol).font(.title2.bold())
            if let image = NSImage(data: job.preview) {
                Image(nsImage: image).resizable().scaledToFit()
                    .frame(maxWidth: .infinity, minHeight: 200, maxHeight: 240)
                    .padding(10).background(.primary.opacity(0.06), in: .rect(cornerRadius: 12))
            }
            Text(job.description + " · " + bytes(Int64(job.bytes.count))).font(.headline)
            Text(tr("Первый кадр. Исходный файл останется без изменений.", "First frame. The source file stays unchanged."))
                .foregroundStyle(.secondary)
            HStack {
                Text(url.path).lineLimit(2).truncationMode(.middle).textSelection(.enabled)
                Spacer()
                Button(tr("Другой путь…", "Save elsewhere…")) {
                    let panel = NSSavePanel()
                    panel.nameFieldStringValue = url.lastPathComponent
                    panel.directoryURL = url.deletingLastPathComponent()
                    if let type = UTType(filenameExtension: job.format.rawValue) { panel.allowedContentTypes = [type] }
                    if panel.runModal() == .OK { target = panel.url; failure = "" }
                }
            }
            if !failure.isEmpty { Text(failure).foregroundStyle(.red).textSelection(.enabled) }
            HStack {
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                Button(tr("Сохранить", "Save")) {
                    do {
                        try job.write(to: url)
                        model.log(job.format.title + " · " + url.lastPathComponent)
                        dismiss()
                        NSWorkspace.shared.activateFileViewerSelecting([url])
                    } catch { failure = error.localizedDescription }
                }.buttonStyle(.borderedProminent)
            }
        }.padding(24).frame(width: 540)
    }
}
