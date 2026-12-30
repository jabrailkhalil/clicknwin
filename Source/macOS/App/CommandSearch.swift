import SwiftUI

struct CommandSearch: View {
    let model: Workspace
    @Environment(\.dismiss) private var dismiss
    @ViewState private var query = ""
    @ViewState private var windows = false
    @ViewState private var index = 0
    @FocusState private var focused: Bool
    struct Row: Identifiable {
        let title: String
        let group: String
        var command: WindowsCommand?
        let action: () -> Void
        var id: String { group + title }
    }

    // Build the aliases once. Switching interface languages never rewrites preferences or this index.
    static let aliases: [String: String] = {
        var index: [String: String] = [:]
        func add(_ id: String, _ text: String) { index[id, default: ""] += " " + text }
        for language in MacLanguage.modes where language != "system" {
            MacLanguage.$overrideCode.withValue(language) {
                for page in Page.allCases { add("page/" + page.id, page.title) }
                for tool in Utility.allCases { add("tool/" + tool.id, tool.title) }
                add("key/icons-only", FinderPreviews.title + " Finder thumbnails эскизы")
                for option in FinderViewOption.allCases { add("finder/" + option.id, option.title) }
                for guide in SettingsGuide.allCases { add("guide/" + guide.id, guide.title) }
                for spec in MacSetting.all { add("key/" + spec.id, spec.title + " " + spec.group.title) }
                for action in ContextAction.allCases { add("action/" + action.id, action.title) }
                for report in MacReport.allCases { add("report/" + report.id, report.title) }
                for (title, value) in SystemLinks.links { add("link/" + value, title) }
            }
        }
        add("page/board", "tree map storage size диск объём объем размеры папок дубликаты duplicates")
        add("page/file", "search finder поиск spotlight everything")
        add("page/apps", "uninstall remove удалить деинсталлятор")
        add("page/tray", "startup login автозапуск сочетания hotkey")
        add("page/media", "Music Spotify музыка плеер")
        add("tool/ocr", "Vision Click’n’Translate перевод переводчик распознать распознавание OCR")
        add("tool/light", "Softbeam webcam лампа видеозвонки")
        add("tool/desktop", "pin window поверх окон закрепить окно task terminate завершить процесс preview")
        add("tool/rename", "PowerRename переименовать")
        add("tool/diskImage", "DMG APFS files-pack menu-pack сжать папку распаковка compress decompress")
        add("tool/network", "DNS Jumper IPv4 IPv6")
        add("key/mission-control", "taskview")
        add("page/clean", "schedule profile расписание профиль очистки MiniBin trash корзина")
        add("page/tray", "launchd задачи планировщик сервисы службы services scheduler")
        return index
    }()

    private func matches(_ id: String, _ text: String = "") -> Bool {
        let input = (id + " " + text + (Self.aliases[id] ?? "")).lowercased()
        return query.lowercased().split(whereSeparator: \.isWhitespace).allSatisfy {
            input.contains($0) || input.contains(CatalogSearch.swapLayout(String($0)))
        }
    }

    private var results: [Row] {
        var rows: [Row] = []
        if windows {
            let terms = query.lowercased().split(whereSeparator: \.isWhitespace)
            for command in WindowsCommand.all where command.matches(terms) {
                let target = WindowsDestination(command)
                let section = [command.support.title, target?.title].compactMap { $0 }.joined(separator: " · ")
                rows.append(Row(title: command.title, group: section, command: command) { target?.open(model) })
            }
            return rows
        }
        for page in Page.allCases where matches("page/" + page.id) {
            rows.append(Row(title: page.title, group: "Click’n’Win") {
                if page == .tools { model.tool = nil }
                model.page = page
            })
        }
        for item in Utility.allCases where matches("tool/" + item.id) {
            rows.append(Row(title: item.title, group: Page.tools.title) { model.showTool(item) })
        }
        for spec in MacSetting.all where matches("key/" + spec.id, spec.key) {
            rows.append(Row(title: spec.title, group: spec.group.title) { MacSettingsSession.open(spec, model: model) })
        }
        if matches("key/icons-only") {
            rows.append(Row(title: FinderPreviews.title, group: Page.appearance.title) {
                MacSettingsSession.openFinderPreviews(model: model)
            })
        }
        for item in FinderViewOption.allCases where matches("finder/" + item.id) {
            rows.append(Row(title: item.title, group: "Finder") {
                WindowsDestination.settings(.finder, search: item.id, model: model)
            })
        }
        for guide in SettingsGuide.allCases where matches("guide/" + guide.id) {
            rows.append(Row(title: guide.title, group: guide.group.title) {
                WindowsDestination.settings(guide.group, search: guide.id, model: model)
            })
        }
        for item in ContextAction.allCases where matches("action/" + item.id) {
            rows.append(Row(title: item.title, group: Page.context.title) { model.page = .context })
        }
        for item in MacReport.allCases where matches("report/" + item.id) {
            let group = MacReport.hardware.contains(item) ? Page.drivers : Page.device
            rows.append(Row(title: item.title, group: group.title) { model.showReport(item) })
        }
        for (title, value) in SystemLinks.links where matches("link/" + value) {
            rows.append(Row(title: title, group: Utility.shortcuts.title) { SystemLinks.open(title, value, model: model) })
        }
        for item in RuntimeComponent.all where matches(item.name + " " + item.token) {
            rows.append(Row(title: item.name, group: Page.components.title) { model.page = .components })
        }
        for product in CatalogSearch.products(Product.all, query).prefix(25) {
            rows.append(Row(title: product.name, group: "Store") {
                model.packages.section = 1
                model.packages.query = product.windows ?? product.id
                model.page = .store
            })
        }
        return rows
    }

    var body: some View {
        let rows = results
        VStack {
            HStack {
                Image(systemName: "magnifyingglass")
                TextField(tr("Настройка, утилита или программа", "Setting, utility or app"), text: $query)
                    .focused($focused).textFieldStyle(.plain)
                    .onChange(of: query) { index = 0 }
                    .onSubmit {
                        if rows.indices.contains(index), rows[index].command?.support != .windows {
                            dismiss(); rows[index].action()
                        }
                    }
                    .onKeyPress(.downArrow) { index = max(0, min(rows.count - 1, index + 1)); return .handled }
                    .onKeyPress(.upArrow) { index = max(0, index - 1); return .handled }
                Toggle("Windows", isOn: $windows).toggleStyle(.button).controlSize(.small)
                    .help(tr("Искать по названиям из Windows", "Search Windows command names"))
                    .onChange(of: windows) { index = 0; focused = true }
                Button(tr("Закрыть", "Close")) { dismiss() }.keyboardShortcut(.cancelAction)
            }.font(.title3).padding(10)
            if windows {
                HStack {
                    Text("Windows · \(rows.count) / \(WindowsCommand.all.count)")
                    Spacer()
                    Text(tr("Выбери команду, чтобы перейти к её аналогу на Mac.", "Choose a command to open its Mac equivalent."))
                }.font(.callout).foregroundStyle(.secondary).padding(.horizontal, 10)
            }
            Divider()
            ScrollViewReader { reader in
                ScrollView {
                    LazyVStack(spacing: 3) {
                        ForEach(rows.indices, id: \.self) { i in
                            let row = rows[i]
                            Button { dismiss(); row.action() } label: {
                                HStack {
                                    if let command = row.command {
                                        Image(systemName: command.support.symbol).foregroundStyle(.secondary)
                                        VStack(alignment: .leading) {
                                            Text(row.title)
                                            Text(command.id).font(.caption.monospaced()).foregroundStyle(.secondary)
                                        }
                                    } else { Text(row.title) }
                                    Spacer()
                                    Text(row.group).foregroundStyle(.secondary).multilineTextAlignment(.trailing)
                                }.padding(9).background(i == index ? Color.accentColor.opacity(0.18) : .clear, in: .rect(cornerRadius: 6))
                                    .contentShape(Rectangle())
                            }.buttonStyle(.plain).disabled(row.command?.support == .windows).id(i)
                        }
                    }
                }
                .onChange(of: index) { reader.scrollTo(index) }
                .onChange(of: query) { reader.scrollTo(0) }
                .onChange(of: windows) { reader.scrollTo(0) }
                .overlay { if rows.isEmpty { Text(tr("Нет совпадений", "No matches")).foregroundStyle(.secondary) } }
            }
        }.padding(14).frame(width: 685, height: 460).onAppear { focused = true }
    }
}

struct Sidebar: View {
    @Bindable var model: Workspace
    var body: some View {
        VStack(spacing: 2) {
            Button { model.commandSearch = true } label: {
                HStack {
                    Image(systemName: "magnifyingglass")
                    Text(tr("Поиск настроек", "Search settings"))
                    Spacer()
                    Text("⌘K").font(.caption)
                }.foregroundStyle(.secondary).padding(9).background(.primary.opacity(0.06), in: .rect(cornerRadius: 8))
                    .contentShape(Rectangle())
            }.buttonStyle(.plain).padding(.horizontal, 12).padding(.bottom, 6)
            List(selection: $model.page) {
                group([.home, .store, .apps, .clean, .board, .file])
                group([.appearance, .context, .optimization, .drivers, .components, .tools])
                group([.setup, .transfer, .startup, .player, .journal, .device])
            }
            .onChange(of: model.page) { old, _ in
                if old == .tools { model.tool = nil; model.toolURLs = [] }
            }
        }
        .navigationSplitViewColumnWidth(min: 200, ideal: 220, max: 280)
    }
    private func group(_ pages: [Page]) -> some View {
        Section {
            ForEach(pages) { page in
                Label {
                    Text(page.title)
                } icon: {
                    art(page.rawValue).resizable().scaledToFit().frame(width: 21, height: 21)
                }.padding(.vertical, 2).tag(page)
            }
        }
    }
}

struct WindowStyle: NSViewRepresentable {
    let pin: Bool
    let opacity: Double
    final class Holder: NSView {
        var pin = false
        var opacity = 1.0
        override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); apply() }
        func apply() {
            window?.level = pin ? .floating : .normal
            window?.alphaValue = max(0.4, min(opacity, 1))
        }
    }
    func makeNSView(context: Context) -> Holder { Holder() }
    func updateNSView(_ view: Holder, context: Context) {
        view.pin = pin
        view.opacity = opacity
        view.apply()
    }
}
