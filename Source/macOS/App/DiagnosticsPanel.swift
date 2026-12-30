import SwiftUI
import UniformTypeIdentifiers

struct DiagnosticsPanel: View {
    let model: Workspace
    let drivers: Bool
    @ViewState private var section = MacReport.overview
    @ViewState private var output = ""
    @ViewState private var filter = ""
    @ViewState private var volume = "/"
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var volumes = ["/"]
    @ViewState private var reportTitle = ""

    private var filtered: String {
        if filter.isEmpty { return output }
        return output.components(separatedBy: .newlines).filter { $0.localizedCaseInsensitiveContains(filter) }.joined(separator: "\n")
    }

    var body: some View {
        HStack {
            Picker("", selection: $section) {
                ForEach(drivers ? MacReport.hardware : MacReport.device) { Text($0.title).tag($0) }
            }.labelsHidden().disabled(job != nil)
            if job == nil {
                Button(tr("Проверить", "Check")) { run() }
                    .keyboardShortcut(KeyEquivalent(Character(UnicodeScalar(NSF5FunctionKey)!)), modifiers: [])
                    .buttonStyle(.borderedProminent)
            } else {
                ProgressView().controlSize(.small)
                Button(tr("Остановить", "Stop")) { job?.cancel() }
            }
            Button(tr("Экспорт…", "Export…")) { saveDocument(output, as: "ClicknWin-\(section.id).txt", model: model) }
                .disabled(output.isEmpty)
        }
        if section == .verify {
            Picker(tr("Том", "Volume"), selection: $volume) {
                ForEach(volumes, id: \.self) { Text($0).tag($0) }
            }.disabled(job != nil)
        }
        if section == .hosts {
            HStack {
                Text("/etc/hosts").textSelection(.enabled).font(.system(.caption, design: .monospaced))
                Button(tr("Показать в Finder", "Show in Finder")) { reveal(URL(fileURLWithPath: "/etc/hosts")) }
            }
        }
        if section == .snapshots {
            HStack {
                Button(tr("Открыть Time Machine", "Open Time Machine")) {
                    let app = URL(fileURLWithPath: "/System/Applications/Time Machine.app")
                    guard Bundle(url: app)?.bundleIdentifier == "com.apple.backup.launcher", NSWorkspace.shared.open(app)
                        else { model.report(tr("Не удалось открыть", "Unable to open") + " · Time Machine"); return }
                }
                Link(tr("Настройки Time Machine", "Time Machine settings"),
                     destination: URL(string: "x-apple.systempreferences:com.apple.Time-Machine-Settings.extension")!)
            }
        }
        HStack {
            Text(reportTitle).bold()
            TextField(tr("Фильтр строк", "Filter lines"), text: $filter).textFieldStyle(.roundedBorder)
        }
        ScrollView([.vertical, .horizontal]) {
            Text(filtered).textSelection(.enabled).font(.system(.callout, design: .monospaced))
                .fixedSize(horizontal: true, vertical: true).padding(10)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .background(.primary.opacity(0.035), in: .rect(cornerRadius: 10))
        if drivers {
            HStack {
                Button(tr("Проверить пакет .pkg…", "Inspect .pkg…")) { inspectPackage() }.disabled(job != nil)
                Link(tr("Расширения", "Extensions"), destination: URL(string: "x-apple.systempreferences:com.apple.LoginItems-Settings.extension")!)
                Spacer()
                Link(tr("Обновление ПО", "Software Update"), destination: URL(string: "x-apple.systempreferences:com.apple.Software-Update-Settings.extension")!)
            }
        } else {
            HStack {
                Button(tr("Создать снимок…", "Create snapshot…")) {
                    guard model.confirm("Time Machine", tr("Создать локальный снимок доступных томов APFS?",
                                                           "Create a local snapshot of eligible APFS volumes?"), tr("Создать", "Create")) else { return }
                    start("Time Machine") { try await SnapshotReview.create() }
                }.disabled(job != nil)
                Button(tr("Дисковая утилита", "Disk Utility")) {
                    NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/Utilities/Disk Utility.app"))
                }
                Spacer()
                Button(tr("Мониторинг системы", "Activity Monitor")) {
                    NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/Utilities/Activity Monitor.app"))
                }
            }
        }
        Text(tr("Отчёты могут содержать идентификаторы устройств. Проверь их перед отправкой.",
                "Reports may contain device identifiers. Review before sharing.")).font(.caption).foregroundStyle(.secondary)
            .onAppear {
                let allowed = drivers ? MacReport.hardware : MacReport.device
                if let target = model.reportTarget, allowed.contains(target) { section = target }
                else { section = drivers ? .extensions : .overview }
                model.reportTarget = nil
                volumes = FileManager.default.mountedVolumeURLs(includingResourceValuesForKeys: nil, options: [.skipHiddenVolumes])?.map(\.path) ?? ["/"]
                if !volumes.contains("/") { volumes.insert("/", at: 0) }
                if section != .verify && section != .updates { run() }
            }
            .onChange(of: section) {
                guard job == nil else { return }
                output = ""; reportTitle = ""; filter = ""
                if section != .verify && section != .updates { run() }
            }
            .onDisappear { job?.cancel() }
    }

    private func start(_ title: String, operation: @escaping @MainActor () async throws -> String) {
        guard job == nil else { return }
        reportTitle = title; filter = ""; output = ""
        job = Task {
            defer { job = nil }
            do {
                output = try await operation()
                model.log(title + " · " + (output.hasPrefix("Exit ") ? String(output.prefix(10)) : tr("Отчёт", "Report")))
            } catch is CancellationError { output = tr("Остановлено", "Stopped") }
            catch { output = error.localizedDescription }
        }
    }
    private func run() {
        let choice = section, path = volume
        if choice == .verify && !model.confirm(choice.title, path + "\n" + tr("Проверка может временно замедлить работу с диском.",
                                                                            "Verification may temporarily slow disk access."), tr("Проверить", "Verify")) { return }
        start(choice.title) { try await choice.run(volume: path) }
    }
    private func inspectPackage() {
        guard let url = chooseFiles(types: [UTType(filenameExtension: "pkg")!]).first else { return }
        start(url.lastPathComponent) {
            guard let package = InstallerPackage(url) else { throw CocoaError(.fileReadUnsupportedScheme) }
            let result = try await package.inspect()
            if result.status == 0 && model.confirm(tr("Открыть в установщике macOS?", "Open in macOS Installer?"),
                                                    url.path + "\n" + String(result.text.prefix(850)), tr("Открыть", "Open")) {
                InstallerPanel.open(package, model: model)
            }
            return result.text
        }
    }
}

struct Components: View {
    let model: Workspace
    @ViewState private var selection = Set<String>()
    @ViewState private var action = "install"
    @ViewState private var receipts: [BrewPackage:String] = [:]
    var body: some View {
        HStack {
            Picker("", selection: $action) {
                Text(tr("Установить", "Install")).tag("install")
                Text(tr("Обновить", "Upgrade")).tag("upgrade")
                Text(tr("Загрузить в кэш", "Cache downloads")).tag("fetch")
            }.labelsHidden().pickerStyle(.segmented).onChange(of: action) { selection = [] }
            Button { refresh() } label: { Image(systemName: "arrow.clockwise") }
        }
        if Homebrew.executable == nil { Link("Homebrew", destination: URL(string: "https://brew.sh")!) }
        List(RuntimeComponent.all) { item in
            let version = BrewPackage(token: item.token, formula: true).flatMap { receipts[$0] }
            HStack {
                Toggle(item.name, isOn: Binding(get: { selection.contains(item.token) }, set: { on in
                    if on { selection.insert(item.token) } else { selection.remove(item.token) }
                }))
                Spacer()
                if let version { Text(version).foregroundStyle(.secondary) }
                else if let path = MacCommand.locate(item.executable) { Text(path).font(.caption).foregroundStyle(.secondary) }
                else { Text(item.token).font(.caption).foregroundStyle(.secondary) }
                Link(destination: URL(string: "https://formulae.brew.sh/formula/" + item.token)!) {
                    Image(systemName: "arrow.up.right.square")
                }
            }.padding(.vertical, 4)
                .disabled(model.installing || (action == "install" && version != nil) || (action == "upgrade" && version == nil))
        }.listStyle(.inset)
        HStack {
            Button(".NET SDK / Runtime") {
                model.packages.section = 1; model.packages.query = "dotnet"; model.page = .store
            }
            Spacer()
            Button(tr("Продолжить…", "Continue…") + " \(selection.count)") { apply() }
                .buttonStyle(.borderedProminent).disabled(model.installing || selection.isEmpty || Homebrew.executable == nil)
        }.onAppear { refresh() }.onChange(of: model.installing) { if !model.installing { refresh() } }
    }
    private func refresh() { receipts = Homebrew.receipts(); selection = [] }
    private func apply() {
        guard let brew = Homebrew.executable, ["install","upgrade","fetch"].contains(action) else { return }
        let tokens = RuntimeComponent.all.map(\.token).filter(selection.contains)
        let args = [action, "--formula"] + (action == "fetch" ? ["--deps"] : []) + tokens
        let command = "brew " + args.joined(separator: " ")
        guard !tokens.isEmpty, model.confirm("Homebrew", command, tr("Применить", "Apply")) else { return }
        let before = action == "fetch" ? nil : Homebrew.receipts()
        model.installing = true
        model.log(command)
        Task {
            defer { model.installing = false; model.refresh() }
            do {
                let output = try await MacCommand.run(brew.path, args, timeout: 7200, limit: 32768)
                model.installOutput = output.text
                if output.status == 0, let before {
                    model.packages.recordComponents(tokens, before: before, model: model)
                }
                model.report(output.status == 0 ? tr("Готово", "Done") : tr("Проверь журнал действий", "Check Activity"))
            } catch { model.report(error.localizedDescription) }
        }
    }
}
