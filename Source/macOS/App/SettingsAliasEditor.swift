import SwiftUI
import UniformTypeIdentifiers

@MainActor
enum AliasPicker {
    static func create(from application: URL? = nil, model: Workspace, session: MacSettingsSession) {
        let app: URL
        if let application { app = application }
        else {
            let choose = NSOpenPanel()
            choose.directoryURL = URL(fileURLWithPath: "/Applications", isDirectory: true)
            choose.allowedContentTypes = [.applicationBundle]
            choose.resolvesAliases = false
            guard choose.runModal() == .OK, let url = choose.url else { return }
            app = url
        }
        let destination = NSSavePanel()
        destination.directoryURL = FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask).first
        destination.nameFieldStringValue = app.deletingPathExtension().lastPathComponent
        destination.prompt = tr("Далее", "Next")
        destination.message = tr("Выберите, где создать псевдоним программы. Затем настройте значок.",
                                 "Choose where to create the app alias, then customize its icon.")
        guard destination.runModal() == .OK, let url = destination.url else { return }
        do { session.aliasEditor = try FinderAlias.new(app: app, destination: url) }
        catch { model.report(error.localizedDescription) }
    }

    static func edit(_ alias: URL? = nil, model: Workspace, session: MacSettingsSession) {
        let file: URL
        if let alias { file = alias }
        else {
            let choose = NSOpenPanel()
            choose.directoryURL = FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask).first
            choose.resolvesAliases = false
            choose.message = tr("Выберите псевдоним Finder.", "Select a Finder alias.")
            guard choose.runModal() == .OK, let url = choose.url else { return }
            file = url
        }
        do { session.aliasEditor = try FinderAlias.existing(file) }
        catch { model.report(error.localizedDescription) }
    }
}

struct SettingsAliasPanel: View {
    let model: Workspace
    let session: MacSettingsSession

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Label(tr("Значки программ", "App icons"), systemImage: "square.grid.2x2").font(.headline)
                Spacer()
                Button(tr("Из программы…", "From app…")) { AliasPicker.create(model: model, session: session) }
                Button(tr("Выбрать псевдоним…", "Choose alias…")) { AliasPicker.edit(model: model, session: session) }
            }
            Text(tr("Измените цвет или изображение ярлыка в Finder. Исходная программа останется без изменений.",
                    "Customize the color or image of a Finder alias. The original app stays unchanged."))
                .foregroundStyle(.secondary)
        }.panel()
    }
}

struct SettingsAliasEditor: View {
    let model: Workspace
    let item: FinderAlias
    @Environment(\.dismiss) private var dismiss
    @ViewState private var color = FolderTone.blue.color
    @ViewState private var badge = ""
    @ViewState private var custom: NSImage?
    @ViewState private var original: NSImage?
    @ViewState private var canRestore = false
    @ViewState private var failure = ""

    var body: some View {
        let preview = custom ?? item.render(color: NSColor(color), badge: badge)
        return VStack(alignment: .leading, spacing: 14) {
            Label(tr("Значок псевдонима", "Alias icon"), systemImage: "arrowshape.turn.up.right")
                .font(.title2.bold())
            LabeledContent(tr("Оригинал", "Source"), value: item.target.path)
            LabeledContent(tr("Псевдоним", "Alias"), value: item.alias.path)
            HStack(spacing: 28) {
                Spacer()
                picture(original ?? item.sourceIcon, item.creating ? tr("Оригинал", "Source") : tr("Сейчас", "Current"))
                Image(systemName: "arrow.right")
                picture(preview, tr("Новый значок", "New icon"))
                Spacer()
            }
            HStack {
                ForEach(FolderTone.allCases) { tone in
                    Button { color = tone.color; custom = nil } label: {
                        Circle().fill(tone.color).frame(width: 26, height: 26)
                    }.buttonStyle(.plain).accessibilityLabel(tone.title)
                }
                ColorPicker("", selection: $color, supportsOpacity: false).labelsHidden()
                    .onChange(of: color) { custom = nil }
                Spacer()
                Button(tr("Из изображения…", "From image…")) {
                    let panel = NSOpenPanel()
                    panel.allowedContentTypes = [.image]
                    guard panel.runModal() == .OK, let url = panel.url else { return }
                    do { custom = try FolderArt.custom(url); failure = "" }
                    catch { failure = error.localizedDescription }
                }
            }
            HStack {
                Button(tr("Значок оригинала", "Source icon")) { badge = ""; custom = nil }
                ForEach(["star.fill", "heart.fill", "briefcase.fill", "book.fill", "film.fill", "music.note",
                         "photo.fill", "gamecontroller.fill", "hammer.fill", "terminal.fill"], id: \.self) { symbol in
                    Button { badge = symbol; custom = nil } label: {
                        Image(systemName: symbol).frame(width: 17)
                    }.controlSize(.small)
                }
            }
            Text(tr("Меняется только псевдоним. Его прежний значок сохранится на этом Mac. Стрелку на ярлыке добавляет Finder.",
                    "Only the alias changes. Its original icon is saved on this Mac. Finder adds the arrow badge."))
                .font(.callout).foregroundStyle(.secondary)
            if !failure.isEmpty { Text(failure).foregroundStyle(.red).textSelection(.enabled) }
            HStack {
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                if !item.creating {
                    Button(tr("Исходный…", "Original…")) { apply(nil, restore: true) }.disabled(!canRestore)
                }
                Button(tr("Стандартный…", "Default…")) { apply(nil) }
                Button(item.creating ? tr("Создать…", "Create…") : tr("Применить…", "Apply…")) {
                    apply(preview)
                }.buttonStyle(.borderedProminent)
            }
        }.padding(22).frame(width: 600)
            .onAppear {
                guard !item.creating else { return }
                do {
                    original = try FinderAlias.customIcon(item.alias)
                    let path = try FolderArt.backupURL(item.alias, subject: .alias)
                    canRestore = FileManager.default.fileExists(atPath: path.path)
                } catch { failure = error.localizedDescription }
            }
    }

    private func picture(_ image: NSImage, _ name: String) -> some View {
        VStack {
            Image(nsImage: image).resizable().scaledToFit().frame(width: 128, height: 128)
            Text(name).font(.caption)
        }
    }

    private func apply(_ image: NSImage?, restore: Bool = false) {
        let title = item.creating ? tr("Создать псевдоним?", "Create alias?") :
            (restore ? tr("Вернуть исходный значок?", "Restore original icon?") :
             tr("Изменить значок псевдонима?", "Change alias icon?"))
        guard model.confirm(title, item.alias.path, item.creating ? tr("Создать", "Create") : tr("Применить", "Apply")) else {
            return
        }
        do {
            try item.apply(image: image, restore: restore)
            model.log(tr("Значок псевдонима", "Alias icon") + " · " + item.alias.lastPathComponent)
            dismiss()
            NSWorkspace.shared.activateFileViewerSelecting([item.alias])
        } catch { failure = error.localizedDescription }
    }
}
