import SwiftUI
import UniformTypeIdentifiers

@MainActor @Observable
final class Workspace {
    var page = Page.home
    var message: String?
    var events: [ActivityRecord] = []
    var storeEvents: Bool
    var journalError = ""
    private let journal: ActivityStore
    @ObservationIgnored private var sessionOnly = Set<UUID>()

    init(journal: ActivityStore = ActivityStore()) {
        self.journal = journal
        storeEvents = AppPreferences.standard.object(forKey: "saveActivity") as? Bool ?? true
        if storeEvents { events = journal.read() }
    }

    func saveEvents() {
        // Turning saving back on must not republish cleared or private activity.
        if !storeEvents { sessionOnly = Set(events.map(\.id)) }
        else { sessionOnly.formIntersection(events.map(\.id)) }
        do { try journal.write(events.filter { !sessionOnly.contains($0.id) }); journalError = "" }
        catch { journalError = error.localizedDescription }
    }

    var selection: Set<String> = []
    private(set) var applicationRevision = 0
    @ObservationIgnored private var applicationList: Task<[URL], Never>?
    var installing = false
    var installOutput = ""
    let diskSession = DiskSession()
    var tool: Utility?
    var toolURLs: [URL] = []
    var toolRequest = UUID()
    var presentMain: (() -> Void)?
    var commandSearch = false
    var guide = false
    var releaseSheet = false
    var reportTarget: MacReport?
    var driverTarget: Int?
    var agentTarget: Bool?
    var driverExport = false
    var trashBusy = false
    var trashStatus: String?
    var openedMini = false
    var reportRequest = UUID()
    func showReport(_ target: MacReport) {
        driverTarget = nil
        reportTarget = target
        reportRequest = UUID()
        page = MacReport.hardware.contains(target) ? .drivers : .device
        showMain()
    }
    var startupCandidate: URL?

    func showMain() {
        if let presentMain { presentMain(); return }
        NSApp.windows.first(where: { $0.canBecomeMain })?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    func showTool(_ utility: Utility, urls: [URL] = []) {
        tool = utility
        toolURLs = urls
        toolRequest = UUID()
        page = .tools
        showMain()
    }

    var index: DiskIndex?
    var parent = 0
    var query = ""
    var scanning = false
    var progress = 0
    var folder: URL?
    private var scanTask: Task<Void, Never>?
    private var generation = 0
    private var activity: NSObjectProtocol?
    var awake: Bool { activity != nil }

    func log(_ text: String, package: PackageEvent? = nil) {
        let record = ActivityRecord(text, package: package)
        if !storeEvents { sessionOnly.insert(record.id) }
        events.insert(record, at: 0)
        if events.count > ActivityStore.maximum { sessionOnly.remove(events.removeLast().id) }
        if storeEvents { saveEvents() }
    }

    func report(_ text: String) {
        log(text)
        message = text
    }

    func confirm(_ title: String, _ detail: String, _ action: String) -> Bool {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = detail
        alert.addButton(withTitle: action)
        alert.addButton(withTitle: tr("Отмена", "Cancel")).keyEquivalent = "\u{1b}"
        return alert.runModal() == .alertFirstButtonReturn
    }

    let packages = PackageCenter()
    let releases = MacReleaseCenter()
    let tools = ToolSession()
    let power = PowerSession()
    let network = NetworkSession()
    let defaultApps = DefaultApplicationSession()
    var updatingLoginItems = false
    let light = LightSession()
    let desktop = DesktopRefresh()
    let windowPreview = WindowPreview()
    let music = MusicSession()

    // Search needs bundle names only. Share one directory walk across keystrokes
    // and windows, without reading Info.plists, package receipts or ownership.
    func applicationsForSearch(using list: @escaping @Sendable () -> [URL] = { AppInventory.list() }) async -> [URL] {
        if let applicationList { return await applicationList.value }
        let task = Task.detached(priority: .userInitiated) { list() }
        applicationList = task
        return await task.value
    }

    func invalidateSearchApplications() {
        applicationList = nil
        applicationRevision += 1
    }

    func refresh() {
        let urls = AppInventory.list()
        packages.reload(urls)
        applicationList = Task { urls }
        applicationRevision += 1
    }

    func location(_ product: Product) -> URL? { packages.location(product) }
    var missing: [Product] { Product.selected(selection).filter { $0.restriction == nil && !packages.present($0) } }

    func save() {
        let dialog = NSSavePanel()
        dialog.allowedContentTypes = [.json]
        dialog.nameFieldStringValue = "clicknwin-apps.json"
        guard dialog.runModal() == .OK, let url = dialog.url else { return }
        do {
            try Profile.export(selection).write(to: url, options: .atomic)
            log(tr("Список сохранён", "List saved") + " · \(selection.count)")
        } catch { report(error.localizedDescription) }
    }

    func load() {
        let dialog = NSOpenPanel()
        dialog.allowedContentTypes = [.json]
        guard dialog.runModal() == .OK, let url = dialog.url else { return }
        do {
            let profile = try Profile.read(url)
            let selected = Product.selected(profile.supported)
            let names = selected.prefix(15).map(\.name).joined(separator: ", ") + (selected.count > 15 ? " … (\(selected.count))" : "")
            let detail = names + "\n\n" + tr("Пропущено", "Skipped") + " · \(profile.skipped)"
            guard confirm(tr("Заменить текущий выбор?", "Replace selection?"), detail, tr("Выбрать", "Select")) else { return }
            selection = profile.supported
            page = .store
            log(tr("Импортировано", "Imported") + " · \(selection.count)")
        } catch { report(error.localizedDescription) }
    }

    func install() { packages.installSelection(self) }

    func chooseFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.prompt = tr("Сканировать", "Scan")
        guard panel.runModal() == .OK, let url = panel.url else { return }
        if page != .file { page = .board }
        scan(url)
    }

    func stopScan() {
        diskSession.stop()
        generation += 1
        scanTask?.cancel()
        scanTask = nil
        scanning = false
    }

    func scan(_ url: URL) {
        stopScan()
        let pause = diskSession.begin(previous: index, folder: url)
        let token = generation
        index = nil
        parent = 0
        folder = url
        progress = 0
        scanning = true
        scanTask = Task.detached(priority: .userInitiated) { [self] in
            do {
                let result = try DiskIndex.scan(url, pause: pause) { count in
                    Task { @MainActor in
                        if token == self.generation && self.scanning { self.progress = count }
                    }
                }
                await MainActor.run {
                    guard token == generation else { return }
                    index = result
                    scanning = false
                    log(tr("Сканирование", "Scan") + " · \(url.lastPathComponent) · \(result.entries.count - 1)")
                }
            } catch {
                await MainActor.run {
                    guard token == generation else { return }
                    scanning = false
                    report(error.localizedDescription)
                }
            }
        }
    }

    func setAwake(_ on: Bool) {
        guard on != awake else { return }
        if let activity { ProcessInfo.processInfo.endActivity(activity) }
        activity = on ? ProcessInfo.processInfo.beginActivity(options: [.idleSystemSleepDisabled],
                                                             reason: "cliknwin") : nil
        log(on ? tr("Сон при простое отключён", "Idle sleep prevented") : tr("Ограничение сна снято", "Idle sleep restored"))
    }
}
