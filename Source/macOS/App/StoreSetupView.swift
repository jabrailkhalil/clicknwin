import SwiftUI
import UniformTypeIdentifiers

struct ShifrusButton: View {
    let model: Workspace
    @ViewState private var saving = false

    var body: some View {
        if let source = ShifrusArchive.bundled {
            Button { save(source) } label: {
                Label("Shifrus · ZIP…", systemImage: "square.and.arrow.down")
            }.disabled(saving).help(tr("Сохранить Shifrus без скачивания", "Save the bundled Shifrus archive"))
        } else {
            Link("Shifrus ↗", destination: ShifrusArchive.releases)
        }
    }

    private func save(_ source: URL) {
        guard !saving else { return }
        model.packages.shifrusSaved = false
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.zip]
        panel.nameFieldStringValue = ShifrusArchive.filename
        panel.message = tr("Выбери новое имя ZIP. Существующие файлы не заменяются.",
                           "Choose an unused ZIP filename. Existing files will not be replaced.")
        guard panel.runModal() == .OK, let url = panel.url else { return }
        saving = true
        Task {
            defer { saving = false }
            do {
                try await ShifrusArchive.export(source, to: url)
                model.packages.shifrusSaved = true
                model.log("Shifrus · " + tr("ZIP сохранён", "ZIP saved"))
                reveal(url)
            } catch { model.report(error.localizedDescription) }
        }
    }
}

struct ShifrusGuide: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(tr("Распакуй ZIP. До первого запуска перенеси Shifrus.app в «Программы» или ~/Applications.",
                    "Unzip the archive. Move Shifrus.app to Applications or ~/Applications before opening it."))
            Text(tr("Для обновления выйди из Shifrus и замени в Finder только прежний Shifrus.app. Если нет доступа, отмени замену.",
                    "To update, quit Shifrus and replace only the old Shifrus.app in Finder. Cancel if you lack access."))
            let filters = ShifrusArchive.safariFilters(in: Bundle.main.infoDictionary ?? [:])
            if !filters.isEmpty {
                Text(tr("Safari → Настройки → Расширения. Выбери нужные фильтры. Safari может не показать их в тестовой сборке.",
                        "Choose filters in Safari → Settings → Extensions. Safari may omit them for test builds."))
                Text(filters.joined(separator: " · ")).foregroundStyle(.secondary)
            }
        }.font(.callout).fixedSize(horizontal: false, vertical: true)
    }
}

struct ShifrusExportNotice: View {
    let model: Workspace

    var body: some View {
        if model.packages.shifrusSaved {
            HStack(alignment: .top) {
                Image(systemName: "checkmark.circle").foregroundStyle(.green)
                VStack(alignment: .leading, spacing: 5) {
                    Text("Shifrus · " + tr("ZIP сохранён", "ZIP saved")).bold()
                    ShifrusGuide()
                }
                Spacer()
                Button { model.packages.shifrusSaved = false } label: { Image(systemName: "xmark") }
                    .buttonStyle(.plain).help(tr("Закрыть", "Close"))
            }.panel()
        }
    }
}

struct BrewSetupView: View {
    let model: Workspace
    private var packages: PackageCenter { model.packages }

    var body: some View {
        HStack {
            if let job = packages.setupJob {
                ProgressView().controlSize(.small)
                Text(tr("Загрузка", "Downloading") + " · Homebrew")
                Spacer()
                Button(tr("Отмена", "Cancel")) { job.cancel() }
            } else {
                Link("Homebrew ↗", destination: URL(string: "https://brew.sh/")!)
                Text(tr("Нужен для установки и обновления пакетов", "Required to install and update packages"))
                    .font(.callout).foregroundStyle(.secondary)
                Spacer()
                Button(tr("Настроить…", "Set up…")) { start() }
                    .buttonStyle(.borderedProminent).disabled(model.installing || packages.checking)
            }
        }.panel()
    }

    private func start() {
        guard Homebrew.executable == nil, packages.setupJob == nil else { return }
        let spec = BrewInstaller.package(for: .current)
        let install = BrewInstaller.toolsInstalled
        let title = install ? "Homebrew \(spec.version)" : "Apple Command Line Tools"
        let detail = install
            ? tr("Скачать пакет с GitHub, проверить подпись и открыть системный установщик?",
                 "Download from GitHub, verify the signature and open the system installer?")
                + "\n\(spec.source.absoluteString)\n" + ByteCountFormatter.string(fromByteCount: spec.bytes, countStyle: .file)
            : tr("Сначала установи инструменты Apple. Вернись в Store после установки.",
                 "Install Apple’s command line tools first. Return to Store when installation finishes.")
        guard model.confirm(title, detail, tr("Продолжить…", "Continue…")) else { return }
        packages.setupJob = Task {
            defer { packages.setupJob = nil; model.refresh() }
            do {
                guard Homebrew.executable == nil else { return }
                if install { try await spec.openInstaller() }
                else { _ = try await MacCommand.run("/usr/bin/xcode-select", ["--install"]).checked() }
                model.log(title + " · " + tr("Установка", "Installation"))
            } catch is CancellationError { return }
            catch { model.report(error.localizedDescription) }
        }
    }
}
