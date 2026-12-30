import SwiftUI
import UniformTypeIdentifiers

struct DriverPanel: View {
    let model: Workspace
    @ViewState private var tab = 0
    init(model: Workspace) {
        self.model = model
        _tab = ViewState(initialValue: model.driverTarget ?? 0)
    }
    @ViewState private var skipped: [String] = []
    @ViewState private var rows: [DriverBundle] = []
    @ViewState private var query = ""
    @ViewState private var older = false
    @ViewState private var busy = false
    var body: some View {
        Picker("", selection: $tab) {
            Text(tr("Устройства и отчёты", "Devices and reports")).tag(0)
            Text(tr("Копии расширений", "Extension backups")).tag(1)
            Text(tr("Пакеты установщика", "Installer packages")).tag(2)
        }.labelsHidden().pickerStyle(.segmented)
            .onAppear { model.driverTarget = nil }
        if tab == 2 {
            InstallerPanel(model: model)
        } else if tab == 1 {
            HStack {
                TextField(tr("Фильтр", "Filter"), text: $query).textFieldStyle(.roundedBorder)
                Toggle(tr("Только старые версии", "Older versions only"), isOn: $older)
                Button { refresh() } label: { Image(systemName: "arrow.clockwise") }
            }.disabled(busy)
            Text(tr("ZIP сохраняет файлы расширения. Для повторной установки нужен пакет разработчика. Удаляй расширения через программу, которая их установила.",
                    "ZIP preserves extension files. Reinstall with the vendor package. Remove extensions using their host app."))
                .foregroundStyle(.secondary)
            let visible = rows.filter { item in
                (!older || item.older(than: rows)) && item.matches(query)
            }
            HStack {
                Text("\(visible.count) / \(rows.count)")
                if !skipped.isEmpty {
                    Button(tr("Пропущено", "Skipped") + " · \(skipped.count)") {
                        model.message = skipped.prefix(12).joined(separator: "\n")
                    }
                }
                Spacer()
                Button(tr("Экспорт списка…", "Export list…")) { save(visible) }
                    .disabled(busy || model.driverExport || visible.isEmpty)
            }
            List(visible) { item in
                HStack {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(item.bundle + " · " + item.version + " (\(item.build))").bold().lineLimit(1)
                        Text(item.id).font(.caption).lineLimit(1).truncationMode(.middle).foregroundStyle(.secondary)
                    }.help(item.id)
                    Spacer()
                    if let owner = item.owner {
                        Button(tr("В программе", "Bundled in app")) { reveal(owner) }
                    } else { Text("/Library").foregroundStyle(.secondary) }
                    Button("Finder") { reveal(item.url) }
                    Button("ZIP…") { save(item) }.disabled(busy || model.driverExport)
                }.padding(.vertical, 4)
            }.overlay {
                if busy { ProgressView() }
                else if visible.isEmpty { Text(tr("Нет совпадений", "No matches")).foregroundStyle(.secondary) }
            }
            .onAppear { refresh() }
        } else {
            DiagnosticsPanel(model: model, drivers: true)
        }
    }
    private func refresh() {
        guard !busy else { return }
        busy = true
        Task {
            let result = await Task.detached { DriverBundle.scan(applications: AppInventory.list()) }.value
            rows = result.items
            skipped = result.skipped
            busy = false
        }
    }
    private func save(_ selected: [DriverBundle]) {
        guard !model.driverExport, let base = chooseFiles(folders: true).first else { return }
        let folder = base.appendingPathComponent("ClicknWin-Extensions-" + UUID().uuidString.prefix(8))
        guard model.confirm(tr("Сохранить копии расширений?", "Save extension backups?"),
                            "\(selected.count) ZIP · manifest.json\n" + folder.path,
                            tr("Сохранить", "Save")) else { return }
        model.driverExport = true
        Task {
            defer { model.driverExport = false }
            do {
                try await DriverBundle.export(selected, to: folder)
                model.log("ZIP · \(selected.count)")
                reveal(folder)
            } catch { model.report(error.localizedDescription) }
        }
    }

    private func save(_ item: DriverBundle) {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.zip]
        panel.nameFieldStringValue = item.url.lastPathComponent + ".zip"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        model.driverExport = true
        Task {
            defer { model.driverExport = false }
            do {
                try await item.export(to: url)
                model.log("ZIP · " + item.bundle)
                reveal(url)
            } catch { model.report(error.localizedDescription) }
        }
    }
}

struct InstallerPanel: View {
    let model: Workspace
    @ViewState private var packages: [InstallerPackage] = []
    @ViewState private var limited = false
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var selected: InstallerPackage?
    @ViewState private var signature = ""
    var body: some View {
        HStack {
            Button(tr("Пакеты…", "Packages…")) {
                let urls = chooseFiles(multiple: true, types: ["pkg", "mpkg"].compactMap { UTType(filenameExtension: $0) })
                if urls.isEmpty { return }
                packages = urls.compactMap { InstallerPackage($0) }
                limited = packages.count != urls.count
            }.disabled(job != nil)
            Button(tr("Выбрать папку…", "Choose folder…")) {
                if let url = chooseFiles(folders: true).first { load(url) }
            }.disabled(job != nil)
            if job != nil { ProgressView().controlSize(.small) }
            Spacer()
            Text("\(packages.count) · PKG / MPKG")
        }
        Text(tr("Проверь подпись и издателя. Каждый пакет открывается отдельно в установщике macOS после подтверждения.",
                "Check the signature and publisher. Each package opens separately in macOS Installer after confirmation."))
            .foregroundStyle(.secondary)
        if limited {
            Text(tr("Часть файлов пропущена. До 200 пакетов, 25 000 объектов и 6 уровней вложенности.",
                    "Some files were skipped. Limits are 200 packages, 25,000 items and 6 levels.")).foregroundStyle(.orange)
        }
        List(packages) { package in
            HStack {
                VStack(alignment: .leading, spacing: 5) {
                    Text(package.url.lastPathComponent).bold()
                    Text(package.id).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                }
                Spacer()
                Text(bytes(package.size)).monospacedDigit()
                Button(tr("Проверить подпись", "Check signature")) { inspect(package) }.disabled(job != nil)
            }.padding(.vertical, 4)
        }.listStyle(.inset)
            .overlay { if packages.isEmpty && job == nil { Text(tr("Нет совпадений", "No matches")).foregroundStyle(.secondary) } }
            .sheet(item: $selected) { package in
                VStack(alignment: .leading, spacing: 14) {
                    Text(package.id).bold().textSelection(.enabled)
                    ScrollView {
                        Text(signature).font(.system(.body, design: .monospaced)).textSelection(.enabled)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    HStack {
                        Button(tr("Отмена", "Cancel")) { selected = nil }.keyboardShortcut(.cancelAction)
                        Spacer()
                        Button(tr("Открыть в установщике macOS", "Open in macOS Installer")) {
                            selected = nil
                            Self.open(package, model: model)
                        }.buttonStyle(.borderedProminent)
                    }
                }.padding().frame(width: 615, height: 440)
            }
            .onDisappear { job?.cancel() }
    }

    private func load(_ folder: URL) {
        job = Task {
            defer { job = nil }
            let scan = Task.detached { try InstallerPackage.find(in: folder) }
            do {
                let result = try await withTaskCancellationHandler { try await scan.value } onCancel: { scan.cancel() }
                try Task.checkCancellation()
                packages = result.items
                limited = result.limited
            } catch is CancellationError {} catch { model.report(error.localizedDescription) }
        }
    }

    private func inspect(_ package: InstallerPackage) {
        job = Task {
            defer { job = nil }
            do {
                signature = try await package.inspect().checked()
                try Task.checkCancellation()
                selected = package
            } catch is CancellationError {} catch { model.report(error.localizedDescription) }
        }
    }

    static func open(_ package: InstallerPackage, model: Workspace) {
        let installer = URL(fileURLWithPath: "/System/Library/CoreServices/Installer.app", isDirectory: true)
        guard package.unchanged, Bundle(url: installer)?.bundleIdentifier == "com.apple.installer" else {
            model.report(tr("Файл изменился", "File changed") + " · " + package.id)
            return
        }
        MacServices.open(package.url, with: installer, model: model)
        model.log(tr("Передано установщику", "Sent to Installer") + " · " + package.url.lastPathComponent)
    }
}
