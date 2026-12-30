import SwiftUI
import ServiceManagement

struct Startup: View {
    let model: Workspace
    @ViewState private var items: [LoginItem] = []
    @ViewState private var loaded = false
    @ViewState private var busy = false
    @ViewState private var hidden = false
    @ViewState private var query = ""
    @ViewState private var status = SMAppService.mainApp.status
    @ViewState private var candidates: [LoginCandidate] = []
    @ViewState private var chosen = Set<String>()
    @ViewState private var review = false
    @ViewState private var skipped = 0
    @ViewState private var showAgents = false
    @ViewState private var agents: [AgentDetails] = []
    @ViewState private var scheduled = false
    @ViewState private var system = false
    @ViewState private var generation = UUID()
    @ViewState private var unavailable = 0
    @AppOption("showTray") private var showTray = !AppRole.isSearch
    @Environment(\.scenePhase) private var phase

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                VStack(alignment: .leading, spacing: 6) {
                    Toggle(tr("Click’n’Win при входе", "Start Click’n’Win at login"),
                           isOn: Binding(get: { status == .enabled || status == .requiresApproval }, set: setLogin))
                        .disabled(AppData.portable)
                    if AppData.portable {
                        Text(tr("В Portable автозапуск Click’n’Win отключён.", "Click’n’Win login is disabled in Portable."))
                            .font(.caption).foregroundStyle(.secondary)
                    }
                    if status == .requiresApproval {
                        Text(tr("Регистрация ожидает разрешения в настройках macOS.",
                                "Registration is waiting for approval in System Settings."))
                            .font(.caption).foregroundStyle(.secondary)
                    }
                    Toggle(tr("Значок в строке меню", "Show in menu bar"), isOn: $showTray)
                }
                Spacer()
                Button(status == .requiresApproval ? tr("Разрешить в настройках", "Approve in Settings") :
                        tr("Объекты входа macOS", "macOS Login Items")) { SMAppService.openSystemSettingsLoginItems() }
            }.panel()
            SearchShortcutPicker()
            Picker("", selection: $showAgents) {
                Text(tr("Программы", "Applications")).tag(false)
                Text(tr("Фоновые службы", "Background services")).tag(true)
            }.labelsHidden().pickerStyle(.segmented)
            HStack {
                TextField(tr("Фильтр", "Filter"), text: $query).textFieldStyle(.roundedBorder)
                Button(tr("Обновить", "Refresh")) { showAgents ? loadAgents() : reload() }
                if busy || model.updatingLoginItems { ProgressView().controlSize(.small) }
            }
            if showAgents {
                HStack {
                    Toggle(tr("Только по расписанию", "Scheduled only"), isOn: $scheduled)
                    Toggle(tr("Службы macOS", "macOS services"), isOn: $system).onChange(of: system) { loadAgents() }
                    Spacer()
                    Text(tr("Файлы конфигурации", "Configuration files") + " · \(agents.count)")
                    if unavailable > 0 { Text(tr("Пропущено", "Skipped") + " · \(unavailable)") }
                }
                List(agents.filter { item in
                    (!scheduled || item.scheduled) && (query.isEmpty || item.label.localizedCaseInsensitiveContains(query)
                        || item.description.localizedCaseInsensitiveContains(query))
                }) { item in
                    DisclosureGroup {
                        Text(item.description).textSelection(.enabled).font(.system(.caption, design: .monospaced))
                            .frame(maxWidth: .infinity, alignment: .leading)
                        LaunchStatusRow(item: item).id(generation)
                    } label: {
                        HStack {
                            Text(item.label).lineLimit(1)
                            Spacer()
                            if item.scheduled { Image(systemName: "calendar.badge.clock") }
                            Button("Finder") { reveal(item.url) }
                        }
                    }
                }.onAppear { loadAgents() }
            } else {
                if !loaded {
                    Text(tr("Чтение и изменение объектов входа требует разрешения для System Events. Записи фоновых служб управляются в настройках macOS.",
                            "Reading or editing login items requires System Events permission. Manage background services in System Settings."))
                        .foregroundStyle(.secondary)
                    Button(tr("Показать объекты входа", "Load login items")) { reload() }.buttonStyle(.borderedProminent)
                }
                List(items.filter { query.isEmpty || $0.path.localizedCaseInsensitiveContains(query) }) { item in
                    HStack {
                        VStack(alignment: .leading) {
                            Text(item.name).bold()
                            Text(item.path).lineLimit(1).truncationMode(.middle).font(.caption).foregroundStyle(.secondary)
                        }
                        Spacer()
                        if item.hidden { Image(systemName: "eye.slash") }
                        Button("Finder") { reveal(URL(fileURLWithPath: item.path)) }
                        Button(tr("Убрать…", "Remove…")) { remove(item) }
                    }
                }
                .overlay {
                    if items.isEmpty { Text(tr("Перетащи сюда приложение .app", "Drop an .app here")).foregroundStyle(.secondary) }
                }
                .dropDestination(for: URL.self) { urls, _ in
                    guard !urls.isEmpty, urls.allSatisfy(\.isFileURL) else { return false }
                    prepare(urls.map { ($0, hidden, nil) })
                    return true
                }
                HStack {
                    Button(tr("Добавить…", "Add…")) {
                        let urls = chooseFiles(multiple: true, types: [.applicationBundle])
                        if !urls.isEmpty { prepare(urls.map { ($0, hidden, nil) }) }
                    }
                    Toggle(tr("Скрыто", "Hidden"), isOn: $hidden)
                    Spacer()
                    Button(tr("Импорт…", "Import…")) { loadProfile() }
                    Button(tr("Экспорт…", "Export…")) { saveProfile() }.disabled(items.isEmpty)
                }
            }
        }
        .disabled(busy || model.updatingLoginItems)
        .onAppear {
            if let url = model.startupCandidate {
                model.startupCandidate = nil
                prepare([(url, false, nil)])
            }
        }
        .onChange(of: phase) { if phase == .active { status = SMAppService.mainApp.status } }
        .onChange(of: model.agentTarget, initial: true) {
            if let value = model.agentTarget {
                query = ""
                scheduled = value
                showAgents = true
                model.agentTarget = nil
            }
        }
        .sheet(isPresented: $review) {
            VStack(alignment: .leading, spacing: 14) {
                Text(tr("Добавить при входе", "Add at login")).font(.title2.bold())
                Text(tr("Уже есть, недоступны или пропущены", "Present, unavailable or skipped") + " · \(skipped)")
                List(candidates) { entry in
                    Toggle(isOn: Binding(get: { chosen.contains(entry.id) }, set: { on in
                        if on { chosen.insert(entry.id) } else { chosen.remove(entry.id) }
                    })) {
                        VStack(alignment: .leading, spacing: 3) {
                            Text(entry.item.path).lineLimit(2).truncationMode(.middle).help(entry.item.path)
                            HStack {
                                Text(entry.bundleID).foregroundStyle(.secondary)
                                if entry.item.hidden { Label(tr("Скрыто", "Hidden"), systemImage: "eye.slash") }
                            }.font(.caption)
                        }
                    }
                }
                HStack {
                    Button(tr("Отмена", "Cancel")) { review = false }.keyboardShortcut(.cancelAction)
                    Spacer()
                    Button(tr("Добавить", "Add") + " · \(chosen.count)") {
                        review = false
                        apply(candidates.filter { chosen.contains($0.id) }.map(LoginItem.Change.insert))
                    }.disabled(chosen.isEmpty).buttonStyle(.borderedProminent)
                }
            }.padding(20).frame(width: 610, height: 400)
        }
    }

    private func setLogin(_ on: Bool) {
        guard !AppData.portable else { return }
        do {
            if on { try SMAppService.mainApp.register() }
            else { try SMAppService.mainApp.unregister() }
            status = SMAppService.mainApp.status
            model.log("Click’n’Win · " + (on ? tr("Автозагрузка запрошена", "Login requested") : tr("Автозагрузка отключена", "Login disabled")))
        } catch { status = SMAppService.mainApp.status; model.report(error.localizedDescription) }
    }

    private func loadAgents() {
        guard !busy else { return }
        busy = true
        let includeSystem = system
        Task {
            let result = await Task.detached(priority: .utility) { AgentDetails.inventory(system: includeSystem) }.value
            generation = UUID()
            agents = result.items
            unavailable = result.skipped
            busy = false
        }
    }

    private func reload() {
        guard !busy else { return }
        busy = true
        Task {
            defer { busy = false }
            do { items = try await LoginItem.read(); loaded = true } catch { model.report(error.localizedDescription) }
        }
    }

    private func prepare(_ apps: [(URL, Bool, String?)], unavailable: Int = 0) {
        guard !busy, !model.updatingLoginItems else { return }
        busy = true
        Task {
            defer { busy = false }
            do {
                items = try await LoginItem.read()
                loaded = true
                var seen = Set(items.map(\.path))
                candidates = apps.compactMap { url, hidden, expectedID in
                    guard let entry = try? LoginCandidate(url, hidden: hidden, expectedID: expectedID),
                          seen.insert(entry.id).inserted else { return nil }
                    return entry
                }
                chosen = Set(candidates.map(\.id))
                skipped = unavailable + apps.count - candidates.count
                review = true
            } catch { model.report(error.localizedDescription) }
        }
    }

    private func apply(_ changes: [LoginItem.Change]) {
        guard !busy, !model.updatingLoginItems else { return }
        model.updatingLoginItems = true
        Task {
            defer { model.updatingLoginItems = false }
            for change in changes {
                do {
                    items = try await LoginItem.change(change)
                    model.log(Page.startup.title + (change.adding ? " + " : " − ") + change.item.name)
                } catch {
                    if let fresh = try? await LoginItem.read() { items = fresh }
                    model.report(error.localizedDescription)
                    break
                }
            }
        }
    }

    private func remove(_ item: LoginItem) {
        if model.confirm(tr("Убрать из автозагрузки?", "Remove from login items?"), item.path, tr("Убрать", "Remove")) {
            apply([.remove(item)])
        }
    }

    private func saveProfile() {
        var seen = Set<String>()
        let apps = items.compactMap { item -> LoginProfile.Choice? in
            guard let id = Bundle(path: item.path)?.bundleIdentifier, seen.insert(id).inserted else { return nil }
            return .init(bundleID: id, hidden: item.hidden)
        }
        do {
            guard !apps.isEmpty else { throw ToolError(tr("Нет приложений с идентификатором.", "No apps with bundle IDs.")) }
            let data = try LoginProfile(version: 1, applications: apps).encode()
            saveDocument(String(decoding: data, as: UTF8.self), as: "ClicknWin-Startup.plist", model: model)
        } catch { model.report(error.localizedDescription) }
    }

    private func loadProfile() {
        guard let url = chooseFiles(types: [.propertyList, .xml]).first else { return }
        do {
            let profile = try LoginProfile.read(url)
            model.refresh()
            let apps = profile.applications.compactMap { choice -> (URL, Bool, String?)? in
                let matches = model.packages.apps.filter { $0.bundleID == choice.bundleID }
                guard matches.count == 1 else { return nil }
                return (matches[0].url, choice.hidden, choice.bundleID)
            }
            prepare(apps, unavailable: profile.applications.count - apps.count)
        } catch { model.report(error.localizedDescription) }
    }
}

private struct LaunchStatusRow: View {
    let item: AgentDetails
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var text = ""

    var body: some View {
        HStack {
            Button(tr("Проверить состояние", "Check status")) {
                job = Task {
                    defer { job = nil }
                    let status = try? await LaunchStatus.read(item)
                    guard !Task.isCancelled else { return }
                    text = status?.summary ?? tr("Служба не загружена или статус недоступен.",
                                                 "Service is not loaded or its status is unavailable.")
                }
            }.disabled(job != nil || item.service == nil)
            if job != nil { ProgressView().controlSize(.small) }
            else { Text(text).font(.callout).textSelection(.enabled) }
            Spacer()
        }.onDisappear { job?.cancel() }
    }
}
