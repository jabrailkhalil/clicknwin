import SwiftUI
import UniformTypeIdentifiers

// Resources are loose PNGs shared with Windows, outside an Xcode asset catalog.
@MainActor private var images: [String: Image] = [:]
@MainActor func art(_ name: String) -> Image {
    if let cached = images[name] { return cached }
    guard let url = Bundle.main.url(forResource: name, withExtension: "png"),
          let image = NSImage(contentsOf: url) else { return Image(systemName: "app.fill") }
    let result = Image(nsImage: image).renderingMode(.original)
    images[name] = result
    return result
}

enum Page: String, CaseIterable, Identifiable {
    case home, store, apps, clean, board, file
    case appearance, context = "menu", optimization = "bright", drivers, components = "list", tools
    case startup = "tray", player = "media", journal, device = "system"
    case setup = "config", transfer = "cloud"
    var id: String { rawValue }
    var title: String {
        switch self {
        case .home: tr("Главная", "Home")
        case .store: "Store"
        case .apps: tr("Программы", "Applications")
        case .board: "FreeSpace"
        case .file: tr("Поиск файлов", "File search")
        case .clean: tr("Очистка", "Cleanup")
        case .tools: tr("Утилиты", "Utilities")
        case .appearance: tr("Оформление", "Appearance")
        case .context: tr("Контекстное меню", "Context menu")
        case .optimization: tr("Оптимизация", "Optimization")
        case .drivers: tr("Драйверы", "Drivers")
        case .components: tr("Компоненты", "Components")
        case .startup: tr("Автозагрузка", "Startup")
        case .player: tr("Плеер", "Player")
        case .device: tr("Об устройстве", "Device")
        case .setup: tr("Базовая настройка", "Basic setup")
        case .transfer: tr("Перенос на другой Mac", "Transfer to Mac")
        case .journal: tr("Журнал действий", "Activity")
        }
    }
}

enum AppRole {
    static let isSearch = Bundle.main.bundleIdentifier?.hasSuffix(".search") == true
}

@MainActor
final class ApplicationDelegate: NSObject, NSApplicationDelegate {
    let workspace = Workspace()

    #if CLICKNWIN_LAUNCH_TEST
    override init() {
        super.init()
        LaunchCheck.prepare(workspace)
    }
    #endif

    func applicationDidFinishLaunching(_ notification: Notification) {
        if AppData.portable, let problem = AppPreferences.standard.problem {
            let alert = NSAlert()
            alert.messageText = tr("Portable не может открыть папку данных.", "Portable cannot open its data folder.")
            alert.informativeText = tr("Помести приложение в папку с правом записи. Сохрани имеющиеся данные.",
                                       "Move the app to a writable folder. Keep any existing data.") +
                "\n\n" + AppData.directory.path + "\n" + problem
            alert.runModal()
            NSApp.terminate(self)
            return
        }
        if Bundle.main.infoDictionary?["NSServices"] != nil { MacServices.register(workspace) }
        if let issue = MissionControlButton.sync() { workspace.report(issue) }
        workspace.diskSession.cleanup.startSchedule(workspace)
        workspace.releases.start()
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        !(AppPreferences.standard.object(forKey: "showTray") as? Bool ?? !AppRole.isSearch)
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if workspace.installing || workspace.diskSession.cleanup.busy || workspace.trashBusy || workspace.network.writing ||
           workspace.defaultApps.busy || workspace.updatingLoginItems ||
           !MacSettingsSession.shared.progress.isEmpty || workspace.driverExport {
            workspace.showMain()
            workspace.message = tr("Дождись завершения текущей операции перед выходом.", "Wait for the current operation to finish before quitting.")
            return .terminateCancel
        }
        if workspace.tools.conversion != nil || workspace.power.deadline != nil {
            if !workspace.confirm(tr("Выйти из cliknwin?", "Quit cliknwin?"),
                                  tr("Активная обработка файлов и таймер будут остановлены.",
                                     "Active file processing and the timer will stop."),
                                  tr("Выйти", "Quit")) { return .terminateCancel }
            workspace.power.cancel()
            if let job = workspace.tools.conversion {
                job.cancel()
                Task {
                    await job.value
                    workspace.windowPreview.stop()
                    workspace.light.stop()
                    sender.reply(toApplicationShouldTerminate: true)
                }
                return .terminateLater
            }
        }
        workspace.windowPreview.stop()
        workspace.light.stop()
        return .terminateNow
    }
}

#if !CLICKNWIN_TESTING
@main
#endif
struct ClicknWin: App {
    @NSApplicationDelegateAdaptor(ApplicationDelegate.self) private var delegate
    private var model: Workspace { delegate.workspace }
    @AppOption("language") private var language = "system"
    @AppOption("showTray") private var showTray = !AppRole.isSearch

    private func window(search: Bool) -> some Scene {
        Window(search ? "cliknwin Search" : "cliknwin", id: search ? "search" : "main") {
            Group {
                if search {
                    DiskSearchWindow(model: model)
                } else {
                    MainView(model: model)
                        .frame(minWidth: 940, minHeight: 650)
                        .onChange(of: model.page, initial: true) {
                            if model.page == .store || model.page == .apps { model.refresh() }
                        }
                }
            }
            .id(language).environment(\.locale, MacLanguage.locale(language))
            .modifier(WorkspaceWindows(model: model))
        }.defaultSize(width: search ? 850 : 1120, height: search ? 540 : 800)
    }

    var body: some Scene {
        window(search: AppRole.isSearch)
        .commands {
            CommandGroup(replacing: .help) {
                Button(tr("Подсказка по разделу", "Section help")) {
                    model.showMain()
                    model.guide.toggle()
                }.keyboardShortcut("/", modifiers: [.command, .shift])
            }
            CommandGroup(after: .newItem) {
                Button(tr("Сканировать папку…", "Scan folder…")) { model.chooseFolder() }
                    .keyboardShortcut("o")
                Button(tr("Поиск файлов", "File search")) {
                    if NSApp.keyWindow?.title.contains("cliknwin Search") == true {
                        NotificationCenter.default.post(name: .focusDiskSearch, object: nil)
                    } else if model.page == .store { model.packages.focusSearch = UUID() }
                    else { model.page = .file; model.showMain() }
                }
                    .keyboardShortcut("f")
                Button(tr("Поиск настроек", "Search settings")) {
                    model.showMain(); model.commandSearch = true
                }.keyboardShortcut("k")
                Divider()
                Button(tr("Импорт программ…", "Import apps…")) { model.load() }
                    .keyboardShortcut("i").disabled(model.installing)
                Button(tr("Экспорт программ…", "Export apps…")) { model.save() }
                    .keyboardShortcut("s").disabled(model.selection.isEmpty)
            }
        }
        window(search: !AppRole.isSearch)
        Window("cliknwin · Music", id: "mini") {
            MiniPlayer(model: model)
                .id(language).environment(\.locale, MacLanguage.locale(language))
        }.defaultSize(width: 380, height: 180).windowResizability(.contentSize)
        MenuBarExtra("cliknwin", systemImage: "square.grid.2x2.fill", isInserted: $showTray) {
            TrayMenu(model: model)
                .id(language).environment(\.locale, MacLanguage.locale(language))
        }
    }
}

private struct WorkspaceWindows: ViewModifier {
    let model: Workspace
    @Environment(\.openWindow) private var openWindow
    func body(content: Content) -> some View {
        content.onAppear {
            let open = openWindow
            model.presentMain = { open(id: "main"); NSApp.activate(ignoringOtherApps: true) }
            if !model.openedMini {
                model.openedMini = true
                if AppPreferences.standard.bool(forKey: "miniOnLaunch") { open(id: "mini") }
            }
            SearchShortcut.shared.configure {
                open(id: "search")
                NSApp.activate(ignoringOtherApps: true)
                NotificationCenter.default.post(name: .focusDiskSearch, object: nil)
            }
        }
    }
}

struct MainView: View {
    @Bindable var model: Workspace
    @AppOption("appearance") private var theme = 0
    @ViewState private var pinned = false

    var body: some View {
        NavigationSplitView {
            Sidebar(model: model)
            .safeAreaInset(edge: .bottom) {
                HStack {
                    Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 38, height: 38)
                    VStack(alignment: .leading) {
                        Text(AppData.portable ? "cliknwin Portable" : "cliknwin").bold().lineLimit(1)
                        Text("macOS · " + MacRelease.installed.description).font(.caption).foregroundStyle(.secondary)
                        if AppData.portable { PortableStatus() }
                    }
                    Spacer()
                }.padding()
            }
        } detail: {
            VStack(alignment: .leading, spacing: 16) {
                MacReleaseBanner(model: model) { model.releaseSheet = true }
                switch model.page {
                case .home: Home(model: model)
                case .store: Store(model: model)
                case .apps: Applications(model: model)
                case .board, .file, .clean: Files(model: model)
                case .tools: Utilities(model: model)
                case .journal: Activity(model: model)
                case .setup: MacSettings(model: model, section: .setup)
                case .appearance: MacSettings(model: model, section: .appearance)
                case .context: MacSettings(model: model, section: .context)
                case .optimization: MacSettings(model: model, section: .optimization)
                case .transfer: MacSettings(model: model, section: .transfer)
                case .device: DiagnosticsPanel(model: model, drivers: false).id(model.reportRequest)
                case .drivers: DriverPanel(model: model).id(model.reportRequest)
                case .components: Components(model: model)
                case .startup: Startup(model: model)
                case .player: PlayerPanel(model: model)
                }
            }
            .padding(22).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .navigationTitle(model.page.title)
            .toolbar {
                MusicToolbar(model: model)
                DiskCleanupReviewLink(model: model)
                if model.installing || model.scanning {
                    ProgressView().controlSize(.small)
                    Button(model.installing ? "Homebrew" : "FreeSpace") {
                        model.page = model.installing ? .store : .board
                    }
                }
                Button { model.releaseSheet = true } label: { Image(systemName: "arrow.down.circle") }
                    .help(tr("Проверить обновления cliknwin", "Check for cliknwin updates"))
                Button { model.guide.toggle() } label: { Image(systemName: "questionmark.circle") }
                    .help(tr("Подсказка по разделу", "Section help"))
                    .popover(isPresented: $model.guide) { PageGuide(model: model) }
                LanguageMenu()
                Toggle(isOn: $pinned) { Image(systemName: pinned ? "pin.fill" : "pin") }
                    .help(tr("Поверх других окон", "Keep above other windows"))
                Picker(tr("Оформление", "Appearance"), selection: $theme) {
                    Image(systemName: "circle.lefthalf.filled").tag(0).help(tr("Системное", "System"))
                    Image(systemName: "sun.max").tag(1).help(tr("Светлое", "Light"))
                    Image(systemName: "moon").tag(2).help(tr("Тёмное", "Dark"))
                }.pickerStyle(.segmented).labelsHidden()
            }
        }
        .sheet(isPresented: $model.releaseSheet) { MacReleases(model: model) }
        .background(WindowStyle(pin: pinned, opacity: 1))
        .sheet(isPresented: $model.commandSearch) { CommandSearch(model: model) }
        .preferredColorScheme(theme == 0 ? nil : theme == 1 ? .light : .dark)
        .alert("cliknwin", isPresented: Binding(get: { model.message != nil },
                                                 set: { if !$0 { model.message = nil } })) {
            Button("OK") { model.message = nil }
        } message: { Text(model.message ?? "") }
    }
}

struct Home: View {
    let model: Workspace
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                HStack(spacing: 16) {
                    art("welcome").resizable().scaledToFit().frame(height: 86)
                    VStack(alignment: .leading, spacing: 6) {
                        Text(tr("Настрой свой Mac", "Set up your Mac")).font(.title2.bold())
                        Text(tr("Выбери программы или загрузи список с другого компьютера.",
                                "Choose apps or load a list from another computer.")).foregroundStyle(.secondary)
                    }
                    Spacer()
                    Button(tr("Выбрать программы", "Choose apps")) { model.page = .store }
                        .buttonStyle(.borderedProminent).controlSize(.large)
                }.padding(16).background(LinearGradient(colors: [.blue.opacity(0.18), .indigo.opacity(0.05)],
                                                      startPoint: .leading, endPoint: .trailing), in: .rect(cornerRadius: 14))
                HStack(spacing: 10) {
                    tile(.setup, tr("Выбрать настройки", "Choose settings"))
                    tile(.transfer, tr("Сохранить или загрузить", "Save or load"))
                }
                Text(tr("Быстрый доступ", "Quick access")).font(.headline)
                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())], spacing: 10) {
                    tile(.board, tr("Размеры папок и файлов", "Folder and file sizes"))
                    tile(.file, tr("По имени или маске", "By name or wildcard"))
                    tile(.clean, tr("Проверить кэши", "Review caches"))
                    tile(.tools, tr("Сон, текст и настройки", "Sleep, text and settings"))
                }
                HStack {
                    Label(tr("Список программ", "App list"), systemImage: "list.bullet").font(.headline)
                    Spacer()
                    Button(tr("Импорт…", "Import…")) { model.load() }.disabled(model.installing)
                    Button(tr("Экспорт…", "Export…")) { model.save() }.disabled(model.selection.isEmpty)
                }.panel()
                HStack {
                    Image(systemName: "desktopcomputer").font(.title)
                    VStack(alignment: .leading) {
                        Text(Host.current().localizedName ?? "Mac").bold()
                        Text(ProcessInfo.processInfo.operatingSystemVersionString).foregroundStyle(.secondary)
                    }
                    Spacer()
                    Text(ByteCountFormatter.string(fromByteCount: Int64(ProcessInfo.processInfo.physicalMemory), countStyle: .memory) + " RAM")
                }.panel()
            }.padding(2)
        }
    }

    private func tile(_ page: Page, _ subtitle: String) -> some View {
        Button { model.page = page } label: {
            HStack(spacing: 12) {
                art(page.rawValue).resizable().frame(width: 32, height: 32)
                VStack(alignment: .leading, spacing: 4) {
                    Text(page.title).bold()
                    Text(subtitle).foregroundStyle(.secondary)
                }
                Spacer()
                Image(systemName: "chevron.right").foregroundStyle(.tertiary)
            }.panel().contentShape(Rectangle())
        }.buttonStyle(.plain)
    }
}

extension View {
    func panel() -> some View {
        padding(15).background(.primary.opacity(0.045), in: .rect(cornerRadius: 10))
            .overlay(RoundedRectangle(cornerRadius: 10).stroke(.primary.opacity(0.08)))
    }
}

func bytes(_ n: Int64) -> String {
    ByteCountFormatter.string(fromByteCount: n, countStyle: .file)
}

// Use the property wrapper even on SDKs whose @State macro needs the full Xcode toolchain.
typealias ViewState<Value> = SwiftUI.State<Value>
