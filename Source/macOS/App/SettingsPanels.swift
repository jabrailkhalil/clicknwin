import SwiftUI

/// Same six swatches as IconPalette.cs.
enum FolderTone: String, CaseIterable, Identifiable {
    case blue, mint, violet, rose, amber, gray
    var id: String { rawValue }
    var color: Color {
        let rgb: (Double, Double, Double) = switch self {
        case .blue: (25, 174, 246)
        case .mint: (25, 194, 139)
        case .violet: (144, 106, 244)
        case .rose: (239, 83, 145)
        case .amber: (239, 149, 32)
        case .gray: (156, 156, 156)
        }
        return Color(red: rgb.0 / 255, green: rgb.1 / 255, blue: rgb.2 / 255)
    }
    var title: String {
        switch self {
        case .blue: tr("Синий", "Blue")
        case .mint: tr("Мята", "Mint")
        case .violet: tr("Сирень", "Lilac")
        case .rose: tr("Роза", "Rose")
        case .amber: tr("Янтарь", "Amber")
        case .gray: tr("Серый", "Gray")
        }
    }
}

struct SettingsIconsPanel: View {
    let model: Workspace
    let session: MacSettingsSession
    @ViewState private var selected = Set<URL>()

    private var folders: [(url: URL, name: String, symbol: String)] {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return [
            ("Desktop", tr("Рабочий стол", "Desktop"), "desktopcomputer"),
            ("Documents", tr("Документы", "Documents"), "doc"),
            ("Downloads", tr("Загрузки", "Downloads"), "arrow.down.to.line"),
            ("Pictures", tr("Изображения", "Pictures"), "photo"),
            ("Music", tr("Музыка", "Music"), "music.note"),
            ("Movies", tr("Фильмы", "Movies"), "film")
        ].map { (home.appendingPathComponent($0.0, isDirectory: true), $0.1, $0.2) }
            .filter { FileManager.default.fileExists(atPath: $0.0.path) }
    }

    var body: some View {
        let personal = folders
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Text(tr("Цвет папок", "Folder colors")).font(.headline)
                Spacer()
                Button(tr("Перезапустить Finder…", "Relaunch Finder…")) { MacServices.restart("Finder", model: model) }
            }
            HStack(spacing: 6) {
                ForEach(FolderTone.allCases) { tone in
                    let current = session.folderTone == tone
                    Button { session.folderTone = tone } label: {
                        VStack(spacing: 2) {
                            Image(nsImage: FolderArt.render(color: NSColor(tone.color), badge: ""))
                                .resizable().scaledToFit().frame(width: 42, height: 42)
                            Text(tone.title).font(.callout).lineLimit(1).minimumScaleFactor(0.7)
                        }
                        .frame(maxWidth: .infinity).padding(.vertical, 7)
                        .background(current ? Color.accentColor.opacity(0.14) : Color.primary.opacity(0.035),
                                    in: .rect(cornerRadius: 9))
                        .overlay(RoundedRectangle(cornerRadius: 9).stroke(current ? Color.accentColor : Color.clear, lineWidth: 2))
                        .contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
            }
            HStack {
                ForEach(["", "star.fill", "heart.fill", "briefcase.fill", "book.fill", "camera.fill"], id: \.self) { symbol in
                    Button { session.folderBadge = symbol } label: {
                        Image(nsImage: FolderArt.render(color: NSColor(session.folderTone.color), badge: symbol))
                            .resizable().scaledToFit().frame(width: 30, height: 30).padding(4)
                            .background(session.folderBadge == symbol ? Color.accentColor.opacity(0.16) : Color.clear,
                                        in: .rect(cornerRadius: 7))
                            .contentShape(Rectangle())
                    }.buttonStyle(.plain)
                        .accessibilityLabel(symbol.isEmpty ? tr("Без символа", "No symbol") : symbol)
                }
                Spacer()
                Button(tr("Выбрать другие папки…", "Choose other folders…")) {
                    let panel = NSOpenPanel()
                    panel.canChooseDirectories = true
                    panel.canChooseFiles = false
                    panel.allowsMultipleSelection = true
                    guard panel.runModal() == .OK else { return }
                    MacServices.perform(.folderIcon, urls: panel.urls, model: model)
                }
            }
            HStack {
                Text(tr("Где изменить значки", "Select folders")).font(.headline)
                Spacer()
                Toggle(tr("Все папки ниже", "All folders below"), isOn: Binding(
                    get: { !personal.isEmpty && selected.count == personal.count },
                    set: { selected = $0 ? Set(personal.map(\.url)) : [] }))
                Button(tr("Просмотр", "Preview") + " · \(selected.count)…") {
                    MacServices.perform(.folderIcon, urls: personal.map(\.url).filter(selected.contains), model: model)
                }.buttonStyle(.borderedProminent).disabled(selected.isEmpty)
            }
            VStack(alignment: .leading, spacing: 8) {
                ForEach(personal.indices, id: \.self) { i in
                    let item = personal[i]
                    if i > 0 { Divider() }
                    HStack {
                        Toggle(isOn: Binding(get: { selected.contains(item.url) }, set: { flag in
                            if flag { selected.insert(item.url) } else { selected.remove(item.url) }
                        })) {
                            Label(item.name, systemImage: item.symbol)
                        }
                        Spacer()
                        Button("Finder") { NSWorkspace.shared.activateFileViewerSelecting([item.url]) }
                    }.help(item.url.path)
                }
            }.panel()
        }
    }
}

struct SettingsHighlightPicker: View {
    @Binding var value: String
    private var color: Color {
        if let rgb = HighlightColor(value) { return Color(red: rgb.red, green: rgb.green, blue: rgb.blue) }
        return Color(nsColor: .selectedTextBackgroundColor)
    }
    var body: some View {
        ColorPicker("", selection: Binding(get: { color }, set: { next in
            guard let rgb = NSColor(next).usingColorSpace(.sRGB) else { return }
            value = HighlightColor(red: rgb.redComponent, green: rgb.greenComponent, blue: rgb.blueComponent).raw
        }), supportsOpacity: false).labelsHidden()
        Menu {
            Button(tr("По умолчанию", "Default")) { value = MacSetting.inherited }
            Divider()
            ForEach(HighlightColor.palette.indices, id: \.self) { i in
                let rgb = HighlightColor.palette[i]
                Button(rgb.label) { value = rgb.raw }
            }
        } label: {
            Text(HighlightColor(value)?.label ?? tr("По умолчанию", "Default"))
        }.frame(width: 138)
    }
}

@MainActor
enum PointerBeacon {
    static func locate() {
        let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 124, height: 124),
                            styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.ignoresMouseEvents = true
        panel.level = .floating
        panel.hasShadow = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
        panel.contentView = NSHostingView(rootView:
            Circle().stroke(Color.yellow, lineWidth: 6).padding(10)
                .shadow(color: .black.opacity(0.9), radius: 3)
                .frame(width: 124, height: 124))
        Task {
            for step in 0..<90 {
                let point = NSEvent.mouseLocation
                panel.setFrameOrigin(NSPoint(x: point.x - 62, y: point.y - 62))
                if step == 0 { panel.orderFrontRegardless() }
                try? await Task.sleep(for: .milliseconds(22))
            }
            panel.orderOut(nil)
        }
    }
}

struct SettingsPointerPanel: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Label(tr("Найти указатель", "Find my pointer"), systemImage: "cursorarrow.rays").font(.headline)
                Spacer()
                Button(tr("Подсветить на 2 секунды", "Highlight for 2 seconds")) { PointerBeacon.locate() }
                    .keyboardShortcut("l", modifiers: [.command, .option])
            }
            Text(tr("Размер, цвет контура, заливка и поиск встряхиванием доступны в разделе «Универсальный доступ» → «Дисплей» → «Указатель».",
                    "Size, outline color, fill and shake-to-locate are in Accessibility → Display → Pointer."))
                .foregroundStyle(.secondary)
            Link(tr("Настроить системный указатель", "Adjust system pointer"),
                 destination: URL(string: "x-apple.systempreferences:com.apple.Accessibility-Settings.extension?Display")!)
        }.panel()
    }
}
