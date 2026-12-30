import SwiftUI
import UniformTypeIdentifiers

enum SettingsSection {
    case setup, appearance, context, optimization, transfer

    var groups: [SettingsGroup] {
        switch self {
        case .appearance: [.icons, .finder, .dock, .desktop, .pointer]
        case .optimization: [.windows, .typing, .saving]
        default: []
        }
    }
}

struct SettingsReview: Identifiable {
    let id = UUID()
    let name: String
    let changes: [SettingsChange]
    let apps: [Product]
    let skipped: [String]
    let unchanged: Int
    let finderPreviews: FinderPreviews?
}

@MainActor @Observable
final class MacSettingsSession {
    static let shared = MacSettingsSession()
    private let preferences = SettingsPreferences.system()
    let storage = SettingsStorage()
    let finder = FinderPreviewSession()
    let finderOptions = FinderOptionSession()
    var snapshot = SettingsSnapshot()
    var draft = [String: String]()
    var review: SettingsReview?
    var export = false
    var backups = [URL]()
    var group: SettingsGroup = .icons
    var search = ""
    var serviceFiles: [URL] = []
    var iconFolders: [URL] = []
    var backupNotice = ""
    var iconEditor = false
    var aliasEditor: FinderAlias?
    var imageExport: ContextImageExport?
    var folderTone = FolderTone.blue
    var folderBadge = ""
    var hasCustom = false
    var progress = ""

    static func open(_ spec: MacSetting, model: Workspace) {
        shared.group = spec.group.tab
        shared.search = spec.title
        model.page = SettingsSection.appearance.groups.contains(spec.group.tab) ? .appearance : .optimization
        model.showMain()
    }

    static func openFinderPreviews(model: Workspace) {
        shared.group = .finder
        shared.search = ""
        model.page = .appearance
        model.showMain()
    }

    func refresh() {
        snapshot = preferences.snapshot()
        backups = storage.backups
        hasCustom = FileManager.default.fileExists(atPath: storage.custom.path)
        draft = draft.filter { snapshot.values[$0.key] != $0.value }
    }

    func set(_ spec: MacSetting, _ value: String) {
        draft[spec.id] = value == snapshot.values[spec.id] ? nil : value
    }

    func preview(_ profile: SettingsProfile, name: String, model: Workspace) {
        do {
            var skipped = profile.skipped
            var values = [String: String]()
            for (key, value) in profile.values {
                if let issue = snapshot.unavailable[key] { skipped.append(issue) }
                else { values[key] = value }
            }
            let changes = try SettingsPreferences.plan(values, against: snapshot)
            let apps = Product.selected(Set(profile.programs))
            skipped += profile.programs.filter { Product.canonical($0) == nil }
            review = SettingsReview(name: name, changes: changes, apps: apps,
                                    skipped: skipped.sorted(), unchanged: values.count - changes.count,
                                    finderPreviews: profile.finderPreviews)
        } catch { model.report(error.localizedDescription) }
    }

    func apply(_ changes: [SettingsChange], selection: Set<String>, finderPreviews: FinderPreviews? = nil, model: Workspace) throws {
        if !selection.isEmpty && model.installing { throw SettingsError.changed("Store") }
        if finderPreviews != nil && finder.busy { throw SettingsError.changed(FinderPreviews.title) }
        var backup: URL?
        var target = preferences
        target.write = { [preferences] spec, value in
            if spec.id == "search-key" {
                guard let index = value == MacSetting.inherited ? 0 : Int(value),
                      let key = SearchKey(rawValue: index) else { throw SettingsError.invalid }
                let shortcut = SearchShortcut.shared
                shortcut.set(key)
                guard shortcut.choice == key else { throw SettingsError.unsupported(shortcut.error) }
            }
            try preferences.write(spec, value)
            if spec.id == "mission-control", let error = MissionControlButton.sync() {
                throw ToolError(error)
            }
        }
        try target.apply(changes) { profile in backup = try storage.checkpoint(profile) }
        // A language change may rebuild the presenting view. Clear the
        // shared binding synchronously, so it cannot reopen a stale review.
        review = nil
        for item in changes {
            draft.removeValue(forKey: item.id)
            model.log(item.spec.title + " · " + item.spec.label(item.before) + " → " + item.spec.label(item.after))
        }
        if !selection.isEmpty {
            model.selection = selection
            model.log(tr("Выбрано в Store", "Selected in Store") + " · \(selection.count)")
        }
        refresh()
        var notes = [String]()
        if let backup {
            notes.append(tr("Резервная копия сохранена", "Backup saved") + " · " + SettingsStorage.date(backup).formatted())
            notes.append(tr("Часть настроек вступит в силу после перезапуска программ или повторного входа.",
                            "Some changes take effect after relaunching apps or signing in again."))
        }
        if !selection.isEmpty { notes.append(tr("Программы выбраны в Store. Установка запускается отдельно.",
                                               "Apps selected in Store. Start installation separately.")) }
        backupNotice = notes.joined(separator: " ")
        if let finderPreviews {
            finder.review(finderPreviews)
            Self.openFinderPreviews(model: model)
        }
    }

    func load(_ url: URL, model: Workspace) {
        do { preview(try SettingsProfile.read(url), name: url.lastPathComponent, model: model) }
        catch { model.report(error.localizedDescription) }
    }

    func choose(model: Workspace) {
        let picker = NSOpenPanel()
        picker.allowedContentTypes = [.json]
        guard picker.runModal() == .OK, let url = picker.url else { return }
        load(url, model: model)
    }
}

struct MacSettings: View {
    let model: Workspace
    let section: SettingsSection
    @ViewState private var session = MacSettingsSession.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if !session.backupNotice.isEmpty {
                HStack {
                    Image(systemName: "checkmark.circle.fill").foregroundStyle(.green)
                    Text(session.backupNotice).font(.callout)
                    Spacer()
                    Button { session.backupNotice = "" } label: { Image(systemName: "xmark") }.buttonStyle(.plain)
                }.panel()
            }
            switch section {
            case .context:
                SettingsContext(model: model, session: session)
            case .setup, .transfer:
                SettingsTransfer(model: model, session: session, setup: section == .setup)
            case .appearance, .optimization:
                preferences
            }
        }
        .onAppear {
            session.refresh()
            if !section.groups.isEmpty && !section.groups.contains(session.group) { session.search = "" }
        }
        .sheet(item: $session.review) { item in
            SettingsReviewView(model: model, session: session, review: item)
        }
        .sheet(isPresented: $session.export) { SettingsExportView(model: model, session: session) }
        .sheet(item: $session.imageExport) { job in SettingsImagePreview(model: model, job: job) }
        .sheet(item: $session.aliasEditor) { item in SettingsAliasEditor(model: model, item: item) }
        .sheet(isPresented: $session.iconEditor) { SettingsFolderEditor(model: model, session: session) }
    }

    private var preferences: some View {
        let group = section.groups.contains(session.group) ? session.group : section.groups[0]
        let search = session.search.trimmingCharacters(in: .whitespaces)
        let showFinder = section == .appearance && (search.isEmpty ? group == .finder :
            [FinderPreviews.title, "icons-only", "thumbnails", "эскизы"].contains { $0.localizedCaseInsensitiveContains(search) })
        let options = FinderViewOption.allCases.filter { option in
            section == .appearance && (search.isEmpty ? group == .finder :
                [option.title, option.rawValue, "Finder"].contains { $0.localizedCaseInsensitiveContains(search) })
        }
        let guides = SettingsGuide.allCases.filter { guide in
            guard section.groups.contains(guide.group) else { return false }
            if search.isEmpty { return guide.group == group }
            return [guide.title, guide.rawValue, guide.detail].contains { $0.localizedCaseInsensitiveContains(search) }
        }
        let visible = MacSetting.all.filter { spec in
            guard section.groups.contains(spec.group.tab) else { return false }
            if search.isEmpty { return spec.group.tab == group }
            let names = [spec.title, spec.key, spec.id, spec.group.title, spec.id == "mission-control" ? "taskview" : ""]
            return names.contains { $0.localizedCaseInsensitiveContains(search) }
        }
        return VStack(alignment: .leading, spacing: 12) {
            HStack {
                TextField(tr("Поиск по названию или ключу", "Search by name or key"), text: $session.search)
                    .textFieldStyle(.roundedBorder)
                if !search.isEmpty {
                    Button(tr("Сбросить", "Clear")) { session.search = "" }
                }
                Button { session.refresh() } label: { Image(systemName: "arrow.clockwise") }
                    .help(tr("Считать текущие настройки", "Read current preferences"))
                Button(tr("Перенос", "Transfer")) { model.page = .transfer }
            }
            HStack(spacing: 3) {
                ForEach(section.groups) { item in
                    Button {
                        session.group = item
                        session.search = ""
                    } label: {
                        VStack(spacing: 4) {
                            Image(systemName: item.symbol).font(.title3)
                            Text(item.title).font(.callout).lineLimit(1).minimumScaleFactor(0.75)
                        }
                        .frame(maxWidth: .infinity, minHeight: 50)
                        .foregroundStyle(group == item ? Color.accentColor : Color.primary)
                        .background(group == item ? Color.accentColor.opacity(0.15) : Color.clear,
                                    in: .rect(cornerRadius: 8)).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
            }.padding(3).background(.primary.opacity(0.04), in: .rect(cornerRadius: 10))
            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    if showFinder { SettingsFinderPanel(model: model, session: session) }
                    if !options.isEmpty {
                        SettingsFinderOptions(model: model, session: session, options: options)
                    }
                    if search.isEmpty && group == .icons {
                        SettingsIconsPanel(model: model, session: session)
                        SettingsAliasPanel(model: model, session: session)
                    }
                    if search.isEmpty && group == .pointer {
                        SettingsPointerPanel()
                    }
                    if search.isEmpty && group == .desktop {
                        SettingsAppearanceActions(model: model, session: session)
                    }
                    if search.isEmpty && section == .optimization && group == .windows {
                        SettingsPowerView(model: model)
                    }
                    if visible.isEmpty && !search.isEmpty && !showFinder && options.isEmpty && guides.isEmpty {
                        Text(tr("Нет подходящих параметров", "No matching settings")).foregroundStyle(.secondary)
                    } else if !visible.isEmpty {
                        VStack(spacing: 10) {
                            ForEach(visible) { spec in
                                setting(spec)
                                if spec.id != visible.last?.id { Divider() }
                            }
                        }.panel()
                    }
                    if !guides.isEmpty {
                        VStack(alignment: .leading, spacing: 10) {
                            Text(tr("Настроить вручную в macOS", "Adjust manually in macOS")).font(.headline)
                            ForEach(guides) { guide in
                                SettingsGuideRow(model: model, guide: guide)
                                if guide != guides.last { Divider() }
                            }
                        }.panel()
                    }
                    if search.isEmpty && group != .icons { SettingsPaneLinks(model: model, group: group) }
                }.padding(2)
            }.id(group)
            HStack {
                Text(tr("По умолчанию — без пользовательской записи.", "Default means no user override."))
                    .font(.caption).foregroundStyle(.secondary)
                Spacer()
                Button(tr("Отменить", "Discard")) { session.draft.removeAll() }.disabled(session.draft.isEmpty)
                Button(tr("Проверить", "Review") + " · \(session.draft.count)…") {
                    session.preview(SettingsProfile(values: session.draft), name: tr("Изменения", "Changes"), model: model)
                }.buttonStyle(.borderedProminent).disabled(session.draft.isEmpty)
            }
        }
    }

    private func setting(_ spec: MacSetting) -> some View {
        HStack {
            VStack(alignment: .leading, spacing: 3) {
                Text(spec.title).fontWeight(.medium)
                Text(spec.domain.name + " · " + spec.key).font(.caption).foregroundStyle(.secondary)
                    .lineLimit(1).truncationMode(.middle)
            }
            Spacer()
            if let original = session.snapshot.values[spec.id] {
                if session.draft[spec.id] != nil {
                    Button { session.set(spec, original) } label: { Image(systemName: "arrow.uturn.backward") }
                        .buttonStyle(.borderless).help(spec.label(original))
                }
                let binding = Binding(get: { session.draft[spec.id] ?? original }, set: { session.set(spec, $0) })
                if case .highlight = spec.kind {
                    SettingsHighlightPicker(value: binding)
                } else {
                    Picker(spec.title, selection: binding) {
                        Text(spec.label(MacSetting.inherited)).tag(MacSetting.inherited)
                        Divider()
                        ForEach(spec.kind.choices) { option in Text(option.label).tag(option.id) }
                    }.labelsHidden().frame(width: 175)
                }
            } else {
                Label(tr("Недоступно", "Unavailable"), systemImage: "lock")
                    .foregroundStyle(.secondary).help(session.snapshot.unavailable[spec.id] ?? "")
            }
        }
    }
}

struct SettingsPaneLinks: View {
    let model: Workspace
    let group: SettingsGroup

    var body: some View {
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 165))], alignment: .leading, spacing: 10) {
            switch group {
            case .windows, .saving:
                pane(tr("Питание", "Power"), "Battery")
                pane(tr("Экран блокировки", "Lock screen"), "Lock-Screen")
                pane(tr("Обновления", "Updates"), "Software-Update")
                pane(tr("Уведомления", "Notifications"), "Notifications")
                pane(tr("Конфиденциальность", "Privacy"), "PrivacySecurity", custom: "com.apple.settings.PrivacySecurity.extension")
                pane("Spotlight", "Spotlight")
                pane(tr("Общий доступ", "Sharing"), "Sharing")
                Button(tr("Сеть и DNS", "Network & DNS")) { model.showTool(.network) }
            case .typing, .pointer:
                pane(tr("Клавиатура", "Keyboard"), "Keyboard")
                pane(tr("Мышь", "Mouse"), "Mouse")
                pane(tr("Трекпад", "Trackpad"), "Trackpad")
                pane(tr("Универсальный доступ", "Accessibility"), "Accessibility")
            case .dock, .clock:
                pane(tr("Строка меню", "Menu bar"), "ControlCenter")
                pane(tr("Рабочий стол и Dock", "Desktop & Dock"), "Desktop")
                pane(tr("Дата и время", "Date & time"), "Date-Time")
                Button(tr("Перезапустить Dock…", "Relaunch Dock…")) { MacServices.restart("Dock", model: model) }
                Button(tr("Плеер", "Player")) { model.page = .player }
            default:
                pane(tr("Оформление", "Appearance"), "Appearance")
                pane(tr("Рабочий стол и Dock", "Desktop & Dock"), "Desktop")
                pane(tr("Обои", "Wallpaper"), "Wallpaper")
                pane(tr("Дата и время", "Date & time"), "Date-Time")
                pane(tr("Указатель", "Pointer"), "Accessibility", custom: "com.apple.Accessibility-Settings.extension?Display")
                Button(tr("Перезапустить Finder…", "Relaunch Finder…")) { MacServices.restart("Finder", model: model) }
                Button(tr("Перезапустить Dock…", "Relaunch Dock…")) { MacServices.restart("Dock", model: model) }
            }
        }
    }

    private func pane(_ title: String, _ id: String, custom: String? = nil) -> some View {
        let target = custom ?? "com.apple." + id + "-Settings.extension"
        return Link(destination: URL(string: "x-apple.systempreferences:" + target)!) {
            Label(title, systemImage: "arrow.up.forward.square")
        }
    }
}
