import SwiftUI
import UniformTypeIdentifiers

struct SettingsTransfer: View {
    let model: Workspace
    let session: MacSettingsSession
    let setup: Bool
    @ViewState private var github = ""
    @ViewState private var fetching = false
    @ViewState private var request: Task<Void, Never>?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                if setup {
                    Text(tr("Проверьте набор и оставьте нужные изменения. Программы устанавливаются отдельно в Store.",
                            "Review a preset and choose changes. Install apps separately in Store.")).foregroundStyle(.secondary)
                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 255))], spacing: 12) {
                        preset(tr("Базовая настройка", "Basic setup"), "slider.horizontal.3",
                               tr("Расширения, пути, статус и папки сверху", "Extensions, paths, status and folders first"),
                               ["extensions": "on", "path": "on", "status": "on", "folders-first": "on"])
                        preset(tr("Работа с файлами", "File management"), "folder.badge.gearshape",
                               tr("Скрытые файлы, поиск в папке и список", "Hidden files, folder search and list view"),
                               ["extensions": "on", "hidden": "on", "start-folder": "PfCm", "view": "Nlsv", "search-scope": "SCcf"])
                        preset(tr("Тёмное оформление", "Dark appearance"), "moon.stars",
                               tr("Тёмная тема macOS и cliknwin", "Dark mode for macOS and cliknwin"),
                               ["system-theme": "Dark", "theme-auto": "off", "local-theme": "2"])
                        preset(tr("Компактный Dock", "Compact Dock"), "dock.rectangle",
                               tr("Меньше значки, без недавних программ", "Smaller icons, no recent apps"),
                               ["dock-size": "36", "dock-recent": "off", "dock-zoom": "off", "dock-group": "on"])
                    }
                    HStack {
                        art("person").resizable().frame(width: 26, height: 26)
                        Text(tr("Программы автора", "Author's apps")).bold()
                        Spacer()
                        Button("Softbeam · Store") {
                            model.packages.section = 0
                            model.page = .store
                        }
                    }.panel()
                    HStack {
                        art("config").resizable().frame(width: 26, height: 26)
                        Text(tr("Мой набор", "My preset")).bold()
                        Spacer()
                        Button(tr("Составить…", "Create…")) { session.export = true }
                        Button(tr("Открыть…", "Open…")) { session.load(session.storage.custom, model: model) }
                            .disabled(!session.hasCustom)
                    }.panel()
                }
                VStack(alignment: .leading, spacing: 12) {
                    Text(tr("Перенос настроек и программ", "Transfer settings and apps")).font(.headline)
                    Text(tr("Импортируйте профиль macOS, набор Windows v1–v3 или список WinUtil. Перед применением вы увидите изменения и пропуски.",
                            "Import a macOS profile, Windows v1–v3 profile or WinUtil list. Review changes and skipped entries before applying."))
                        .foregroundStyle(.secondary)
                    HStack {
                        Button(tr("Из файла…", "From file…")) { session.choose(model: model) }
                        Button(tr("Экспорт…", "Export…")) { session.export = true }
                        Spacer()
                        Button(tr("Выбрать программы", "Select apps")) { model.page = .store }
                    }
                    Divider()
                    HStack {
                        TextField("https://github.com/…/blob/main/…json", text: $github)
                            .textFieldStyle(.roundedBorder)
                        if fetching {
                            ProgressView().controlSize(.small)
                            Button(tr("Отмена", "Cancel")) { request?.cancel() }
                        } else {
                            Button(tr("С GitHub…", "From GitHub…")) { fetch() }.disabled(github.isEmpty)
                        }
                    }
                }.panel()
                if !setup {
                    HStack {
                        Text(tr("Резервные копии", "Backups")).font(.headline)
                        Spacer()
                        Button { session.refresh() } label: { Image(systemName: "arrow.clockwise") }
                    }
                    Text(tr("Перед записью сохраняются прежние значения изменяемых параметров. Восстановление тоже можно отменить.",
                            "Previous values are saved before each edit. Restoring settings creates a new backup."))
                        .foregroundStyle(.secondary)
                    if session.backups.isEmpty {
                        Text(tr("Сохранённых изменений пока нет.", "No saved changes yet.")).foregroundStyle(.secondary)
                    }
                    ForEach(session.backups, id: \.self) { url in
                        HStack {
                            Label(SettingsStorage.date(url).formatted(date: .abbreviated, time: .standard), systemImage: "clock.arrow.circlepath")
                            if url.lastPathComponent.hasPrefix("Before-Finder-") { Text("Finder").foregroundStyle(.secondary) }
                            Spacer()
                            Button("Finder") { NSWorkspace.shared.activateFileViewerSelecting([url]) }
                            Button(tr("Восстановить…", "Restore…")) { session.load(url, model: model) }
                        }.panel()
                    }
                } else {
                    Button(tr("Открыть резервные копии", "Open backups")) { model.page = .transfer }
                }
            }.padding(2)
        }.onDisappear { request?.cancel() }
    }

    private func preset(_ name: String, _ symbol: String, _ detail: String, _ values: [String: String]) -> some View {
        Button {
            session.preview(SettingsProfile(values: values), name: name, model: model)
        } label: {
            VStack(alignment: .leading, spacing: 6) {
                Label(name, systemImage: symbol).font(.headline)
                Text(detail).foregroundStyle(.secondary).lineLimit(2, reservesSpace: true)
            }.frame(maxWidth: .infinity, alignment: .leading).panel().contentShape(Rectangle())
        }.buttonStyle(.plain)
    }

    private func fetch() {
        fetching = true
        request = Task {
            defer { fetching = false }
            do {
                let profile = try await SettingsProfile.fetch(github)
                try Task.checkCancellation()
                session.preview(profile, name: "GitHub", model: model)
            } catch {
                if !Task.isCancelled { model.report(error.localizedDescription) }
            }
        }
    }
}

struct SettingsReviewView: View {
    let model: Workspace
    let session: MacSettingsSession
    let review: SettingsReview
    @Environment(\.dismiss) private var dismiss
    @ViewState private var omitted = Set<String>()
    @ViewState private var omittedApps = Set<String>()
    @ViewState private var includeFinder = true
    @ViewState private var failure = ""

    private var changes: [SettingsChange] { review.changes.filter { !omitted.contains($0.id) } }
    private var apps: Set<String> { Set(review.apps.map(\.id)).subtracting(omittedApps) }
    private var requestedFinder: FinderPreviews? { includeFinder ? review.finderPreviews : nil }
    private var action: String {
        if requestedFinder == nil { return tr("Применить", "Apply") + " · \(changes.count + apps.count)" }
        if changes.isEmpty && apps.isEmpty { return tr("Проверить Finder…", "Review Finder…") }
        return tr("Применить и проверить Finder…", "Apply and review Finder…")
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(review.name).font(.title2.bold()).lineLimit(1).truncationMode(.middle)
            Text(tr("Без изменений", "Unchanged") + " · \(review.unchanged)    " +
                 tr("Пропущено", "Skipped") + " · \(review.skipped.count)").foregroundStyle(.secondary)
            List {
                if !review.changes.isEmpty {
                    Section(tr("Настройки", "Settings")) {
                        ForEach(review.changes) { change in
                            Toggle(isOn: include(change.id, omitted: $omitted)) {
                                HStack {
                                    Text(change.spec.title)
                                    Spacer()
                                    Text(change.spec.label(change.before)).foregroundStyle(.secondary)
                                    Image(systemName: "arrow.right")
                                    Text(change.spec.label(change.after)).bold()
                                }
                            }.padding(.vertical, 3)
                        }
                    }
                }
                if !review.apps.isEmpty {
                    Section(tr("Заменить выбор в Store, без установки", "Replace Store selection without installing")) {
                        ForEach(review.apps) { product in
                            Toggle(product.name, isOn: include(product.id, omitted: $omittedApps))
                        }
                    }
                }
                if let previews = review.finderPreviews {
                    Section(FinderPreviews.title) {
                        Toggle(previews.summary, isOn: $includeFinder)
                        Text(tr("Чтение и изменение параметров Finder потребуют отдельного подтверждения.",
                                "Reading and changing Finder settings require separate confirmation."))
                            .font(.callout).foregroundStyle(.secondary)
                    }
                }
                if !review.skipped.isEmpty {
                    Section(tr("Не поддерживается на этом Mac", "Unsupported on this Mac")) {
                        ForEach(review.skipped.indices, id: \.self) { index in
                            let choice = review.skipped[index]
                            VStack(alignment: .leading, spacing: 4) {
                                Text(choice).foregroundStyle(.secondary).textSelection(.enabled)
                                if let guide = SettingsGuide.forSkipped(choice) {
                                    SettingsGuideRow(model: model, guide: guide)
                                } else if let entry = WindowsStore.recommendation(for: choice),
                                          let destination = entry.destination {
                                    let title = tr("Аналог macOS", "macOS equivalent") + " · " + entry.macTitle
                                    if review.changes.isEmpty && review.apps.isEmpty && review.finderPreviews == nil {
                                        Button(title) { dismiss(); destination.open(model) }.buttonStyle(.link)
                                    } else {
                                        Text(title).font(.callout)
                                    }
                                }
                            }
                        }
                    }
                }
            }
            if !failure.isEmpty { Text(failure).foregroundStyle(.red).textSelection(.enabled) }
            Text(tr("Будет создана резервная копия изменяемых настроек. Системные изменения могут потребовать повторного входа.",
                    "Edited settings will be backed up. Some changes may require signing in again.")).font(.callout).foregroundStyle(.secondary)
            HStack {
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                Button(action) {
                    do {
                        try session.apply(changes, selection: apps, finderPreviews: requestedFinder, model: model)
                    } catch {
                        session.refresh()
                        failure = error.localizedDescription
                        model.log(failure)
                    }
                }.buttonStyle(.borderedProminent)
                    .disabled((changes.isEmpty && apps.isEmpty && requestedFinder == nil) || !failure.isEmpty ||
                              (!apps.isEmpty && model.installing) || (requestedFinder != nil && session.finder.busy))
            }
        }.padding(22).frame(width: 655, height: 500)
    }

    private func include(_ id: String, omitted: Binding<Set<String>>) -> Binding<Bool> {
        Binding(get: { !omitted.wrappedValue.contains(id) }, set: { enabled in
            if enabled { omitted.wrappedValue.remove(id) } else { omitted.wrappedValue.insert(id) }
        })
    }
}

struct SettingsExportView: View {
    let model: Workspace
    let session: MacSettingsSession
    @Environment(\.dismiss) private var dismiss
    @ViewState private var selected = Set<String>()
    @ViewState private var appSource = 0
    @ViewState private var includeFinder = false
    @ViewState private var failure = ""

    private var values: [String: String] { session.snapshot.values.merging(session.draft) { _, staged in staged } }
    private var apps: [Product] {
        switch appSource {
        case 0: Product.selected(model.selection)
        case 1: Product.all.filter { model.packages.present($0) }
        default: []
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(tr("Выберите содержимое профиля", "Choose profile contents")).font(.title2.bold())
                Spacer()
                Button(tr("Все", "All")) {
                    selected = Set(values.keys)
                    includeFinder = session.finder.current != nil
                }
                Button(tr("Снять", "None")) { selected.removeAll(); includeFinder = false }
            }
            Text(tr("Неприменённые правки будут использованы вместо текущих значений. «По умолчанию» удаляет локальное значение при импорте.",
                    "Pending edits override current values. Default removes the local override when imported."))
                .foregroundStyle(.secondary)
            List(MacSetting.all.filter { values[$0.id] != nil }) { spec in
                Toggle(isOn: Binding(get: { selected.contains(spec.id) }, set: { enabled in
                    if enabled { selected.insert(spec.id) } else { selected.remove(spec.id) }
                })) {
                    HStack {
                        Text(spec.title)
                        Spacer()
                        Text(spec.label(values[spec.id] ?? MacSetting.inherited)).foregroundStyle(.secondary)
                    }
                }
            }
            HStack {
                if let previews = session.finder.current {
                    Toggle(FinderPreviews.title, isOn: $includeFinder)
                    Text(previews.summary).font(.caption).foregroundStyle(.secondary)
                } else {
                    Text(FinderPreviews.title).foregroundStyle(.secondary)
                }
                Spacer()
                if session.finder.busy { ProgressView().controlSize(.small) }
                Button(tr("Считать из Finder", "Read from Finder")) {
                    includeFinder = false
                    session.finder.read(session)
                }.disabled(session.finder.busy || !session.progress.isEmpty)
            }
            if !session.finder.error.isEmpty {
                Text(session.finder.error).font(.caption).foregroundStyle(.red).lineLimit(3).help(session.finder.error)
            }
            HStack {
                Picker(tr("Программы", "Apps"), selection: $appSource) {
                    Text(tr("Выбранные в Store", "Store selection")).tag(0)
                    Text(tr("Установленные из каталога", "Installed catalog apps")).tag(1)
                    Text(tr("Не включать", "Do not include")).tag(2)
                }.onChange(of: appSource) { if appSource == 1 { model.refresh() } }
                Text("\(apps.count)").monospacedDigit()
            }
            if !failure.isEmpty { Text(failure).foregroundStyle(.red) }
            HStack {
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                Button(tr("Мой набор", "My preset")) { save(preset: true) }
                Button("Windows v3…") { save(windows: true) }
                Button("macOS…") { save() }.buttonStyle(.borderedProminent)
            }
        }.padding(22).frame(width: 625, height: 520)
            .onAppear { selected = Set(values.filter { $0.value != MacSetting.inherited || session.draft[$0.key] != nil }.keys) }
    }

    private func save(preset: Bool = false, windows: Bool = false) {
        let profile = SettingsProfile(values: values.filter { selected.contains($0.key) }, programs: apps.map(\.id),
                                      finderPreviews: includeFinder ? session.finder.current : nil)
        do {
            if preset {
                if FileManager.default.fileExists(atPath: session.storage.custom.path) &&
                    !model.confirm(tr("Заменить мой набор?", "Replace my preset?"), "", tr("Заменить", "Replace")) { return }
                try session.storage.saveCustom(profile)
                session.hasCustom = true
                session.backupNotice = tr("Мой набор сохранён.", "My preset saved.")
            } else {
                let data: Data
                if windows {
                    let mapped = apps.compactMap(\.windowsChoice)
                    let exported = try profile.windowsExport(apps: mapped)
                    let count = selected.count + (profile.finderPreviews == nil ? 0 : 1)
                    let detail = tr("Параметры", "Settings") + " · \(exported.settings)/\(count)\n" +
                        tr("Программы", "Apps") + " · \(mapped.count)/\(apps.count)"
                    guard model.confirm(tr("Экспортировать совместимые пункты?", "Export compatible items?"),
                                        detail, tr("Продолжить", "Continue")) else { return }
                    data = exported.data
                } else { data = try profile.encode() }
                let panel = NSSavePanel()
                panel.allowedContentTypes = [.json]
                panel.nameFieldStringValue = windows ? "clicknwin-windows.json" : "clicknwin-mac.json"
                guard panel.runModal() == .OK, let url = panel.url else { return }
                try data.write(to: url, options: .atomic)
                _ = try SettingsProfile.read(url)
                session.backupNotice = tr("Профиль сохранён", "Profile saved") + " · " + url.lastPathComponent
            }
            model.log(session.backupNotice)
            dismiss()
        } catch { failure = error.localizedDescription }
    }
}
