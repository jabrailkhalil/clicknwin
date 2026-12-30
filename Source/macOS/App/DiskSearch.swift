import SwiftUI
import QuickLook

extension Notification.Name {
    static let focusDiskSearch = Self("dev.clickn.search.focus")
}

struct DiskSearchWindow: View {
    @Bindable var model: Workspace
    @ViewState private var pinned = false
    @AppOption("appearance") private var theme = 0
    var body: some View {
        DiskSearch(model: model, detached: true)
            .padding(18).frame(minWidth: 570, minHeight: 370)
            .background(WindowStyle(pin: pinned, opacity: 1))
            .preferredColorScheme(theme == 0 ? nil : theme == 1 ? .light : .dark)
            .toolbar {
                Button {
                    model.page = .board
                    model.showMain()
                } label: { Label("FreeSpace", systemImage: "chart.pie") }
                    .help(tr("Открыть в FreeSpace", "Browse in FreeSpace"))
                Toggle(isOn: $pinned) { Image(systemName: pinned ? "pin.fill" : "pin") }
                    .help(tr("Поверх других окон", "Keep above other windows"))
                    .keyboardShortcut("t")
            }
            .safeAreaInset(edge: .bottom) {
                if let message = model.message {
                    HStack {
                        Image(systemName: "exclamationmark.triangle").foregroundStyle(.orange)
                        Text(message).lineLimit(4).textSelection(.enabled).help(message)
                        Spacer()
                        Button("OK") { model.message = nil }
                    }.padding()
                }
            }
    }
}

private struct DiskHit: Identifiable, Sendable {
    let url: URL
    let size: Int64?
    let directory: Bool
    let app: Bool
    let index: Int?
    var id: String { url.path }
    var name: String { app ? url.deletingPathExtension().lastPathComponent : url.lastPathComponent }
}

/// Live, permission-aware search of local Spotlight indexes. Folder scans use the independent
/// in-memory index and retain their exact counts even when the visible result list is bounded.
@MainActor
private final class DiskSpotlight: NSObject, ObservableObject {
    private var current: NSMetadataQuery?
    private var parsed = DiskQuery("")
    private var folderPrefix: String?
    @Published var hits: [DiskHit] = []
    @Published var total = 0
    @Published var capped = false
    @Published var loading = false
    @Published var failed = false

    func clear() {
        if let current {
            NotificationCenter.default.removeObserver(self, name: nil, object: current)
            current.stop()
        }
        current = nil
        failed = false
        loading = false
        total = 0
        capped = false
        hits = []
    }

    func start(_ query: DiskQuery, in folder: URL?) {
        clear()
        guard !query.terms.isEmpty, query.kind != .apps else { return }
        parsed = query
        let live = NSMetadataQuery()
        live.operationQueue = .main
        let path = folder?.resolvingSymlinksInPath().path
        folderPrefix = path.map { $0 == "/" ? $0 : $0 + "/" }
        live.searchScopes = [path ?? NSMetadataQueryLocalComputerScope]
        live.notificationBatchingInterval = 0.4
        live.predicate = query.spotlightPredicate
        current = live
        loading = true
        for event in [Notification.Name.NSMetadataQueryDidFinishGathering, .NSMetadataQueryDidUpdate] {
            NotificationCenter.default.addObserver(self, selector: #selector(update(_:)), name: event, object: live)
        }
        if !live.start() { loading = false; failed = true }
    }

    @objc private func update(_ note: Notification) {
        guard let live = current, note.object as? NSMetadataQuery === live else { return }
        live.disableUpdates()
        defer { live.enableUpdates() }
        var result: [DiskHit] = []
        var count = 0
        let budget = 3000
        for i in 0..<min(live.resultCount, budget) {
            guard let item = live.result(at: i) as? NSMetadataItem,
                  let path = item.value(forAttribute: NSMetadataItemPathKey) as? String,
                  path.hasPrefix(folderPrefix ?? "/") else { continue }
            let types = item.value(forAttribute: "kMDItemContentTypeTree") as? [String] ?? []
            let directory = types.contains("public.folder") || types.contains("public.directory")
            if parsed.kind == .files && directory || parsed.kind == .folders && !directory { continue }
            let url = URL(fileURLWithPath: path, isDirectory: directory)
            guard parsed.matches(name: DiskQuery.fold(url.lastPathComponent), directory: directory,
                                 parent: url.deletingLastPathComponent().path) else { continue }
            count += 1
            if result.count < 500 {
                let bytes = (item.value(forAttribute: NSMetadataItemFSSizeKey) as? NSNumber)?.int64Value
                result.append(DiskHit(url: url, size: directory ? nil : bytes, directory: directory, app: false, index: nil))
            }
        }
        hits = result
        total = count
        capped = live.resultCount > budget
        loading = false
    }
}

private extension DiskQuery.Kind {
    var title: String {
        switch self {
        case .all: tr("Всё", "All")
        case .files: tr("Файлы", "Files")
        case .folders: tr("Папки", "Folders")
        case .apps: tr("Программы", "Apps")
        }
    }
}

struct DiskSearch: View {
    @Bindable var model: Workspace
    let detached: Bool
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismiss) private var dismiss
    @FocusState private var focused: Bool
    @ViewState private var kind = DiskQuery.Kind.all
    @ViewState private var live = false
    @StateObject private var spotlight = DiskSpotlight()
    // The main and detached windows have independent field editors and search lifetimes.
    @ViewState private var queryText = ""
    @ViewState private var compact = false
    @ViewState private var busy = false
    @ViewState private var selected: String?
    @ViewState private var preview: URL?
    @ViewState private var indexedCount = 0
    @ViewState private var indexed: [DiskHit] = []
    @ViewState private var apps: [DiskHit] = []
    @ViewState private var nonce = UUID()
    @ViewState private var displayed: Key?
    private var searchIndex: DiskIndex? { model.diskSession.refresh.searchIndex(for: model.index) }
    private var scope: DiskSearchScope {
        DiskSearchScope(all: live, folder: model.folder, scanning: model.scanning, indexed: model.index != nil)
    }
    private var useSpotlight: Bool { scope.usesSpotlight }
    private var scopeName: String { scope == .all ? "Spotlight" : model.folder?.lastPathComponent ?? "FreeSpace" }
    private var blank: Bool { queryText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && kind != .apps }
    private var results: [DiskHit] {
        let paths = Set(apps.map(\.id))
        let files = useSpotlight ? spotlight.hits : indexed
        let unique = files.filter { !paths.contains($0.id) }
        return Array(apps.prefix(5)) + unique + Array(apps.dropFirst(5))
    }
    private var active: DiskHit? {
        results.first { $0.id == selected } ?? results.first
    }
    private var loading: Bool { busy || useSpotlight && spotlight.loading }

    private struct Key: Equatable {
        let text: String
        let kind: DiskQuery.Kind
        let scope: DiskSearchScope
        let index: UUID?
        let snapshot: UUID?
        let nonce: UUID
        let applicationRevision: Int

        func refreshes(_ previous: Key?) -> Bool {
            guard let previous, scope == previous.scope, snapshot != nil else { return false }
            return snapshot == previous.snapshot && index != previous.index &&
                text == previous.text && kind == previous.kind && nonce == previous.nonce &&
                applicationRevision == previous.applicationRevision
        }
    }
    private var key: Key {
        Key(text: queryText, kind: kind, scope: scope,
            index: useSpotlight ? nil : searchIndex?.id,
            snapshot: useSpotlight ? nil : model.index?.id, nonce: nonce, applicationRevision: model.applicationRevision)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            AnyView(searchField)
            if !compact { AnyView(filters) }
            if model.scanning { DiskScanControls(model: model) }
            else { DiskRefreshStatus(model: model, showStart: !useSpotlight && !compact) }
            if blank {
                AnyView(examples)
            } else {
                AnyView(hits)
            }
            AnyView(footer)
        }
        .toolbar {
            if detached {
                ToolbarItem {
                    DiskLocationMenu(model: model) { selectFolder() }
                }
            }
        }
        .onReceive(NotificationCenter.default.publisher(for: .focusDiskSearch)) { _ in
            if detached { focused = true }
        }
        .onExitCommand {
            if preview != nil { preview = nil }
            else if !queryText.isEmpty { queryText = ""; focused = true }
            else if kind != .all { kind = .all; focused = true }
            else if detached { dismiss() }
        }
        .onAppear {
            if queryText.isEmpty { queryText = model.query }
            focused = true
        }
        .onChange(of: queryText) { _, value in
            if !detached { model.query = value }
        }
        .onDisappear { spotlight.clear(); preview = nil }
        .quickLookPreview($preview)
        .task(id: key) { await update() }
        // A manual scan may also be started by the app's Open Folder command.
        // Watching its start keeps a later switch to all drives intact on completion.
        .onChange(of: model.diskSession.scanID) { _, _ in selectFolder() }
        .dropDestination(for: URL.self) { urls, _ in
            guard let url = urls.first, url.isFileURL,
                  (try? url.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true else { return false }
            selectFolder()
            model.scan(url)
            return true
        }
    }

    private var searchField: some View {
        HStack {
            Image(systemName: "magnifyingglass").foregroundStyle(.secondary)
            TextField(tr("Файл, папка или программа", "File, folder or app"), text: $queryText)
                .textFieldStyle(.plain).font(.title3).focused($focused)
                .onSubmit { if let active { launch(active) } }
                .onKeyPress(.downArrow) { step(1); return .handled }
                .onKeyPress(.upArrow) { step(-1); return .handled }
            if !queryText.isEmpty {
                Button { queryText = ""; focused = true } label: { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.plain).foregroundStyle(.secondary).help(tr("Очистить запрос", "Clear query"))
            }
            if compact { refreshButton }
            Button { compact.toggle() } label: { Image(systemName: "line.3.horizontal.decrease.circle") }
                .help(tr("Показать или скрыть фильтры", "Show or hide filters"))
                .keyboardShortcut("f", modifiers: [.command, .shift])
            if !detached {
                Button { openWindow(id: "search") } label: { Image(systemName: "macwindow.badge.plus") }
                    .help(tr("В отдельном окне", "Open a separate window"))
            }
        }.panel()
    }

    private var filters: some View {
        HStack {
            Picker("", selection: $kind) {
                ForEach(DiskQuery.Kind.allCases, id: \.self) { Text($0.title).tag($0) }
            }.pickerStyle(.segmented).labelsHidden()
            Menu {
                Button(tr("Все локальные диски · Spotlight", "All local drives · Spotlight")) { live = true }
                if let disk = model.index { Button(disk.root.path) { selectFolder() } }
                Divider()
                DiskLocationMenu(model: model) { selectFolder() }
            } label: {
                Label(scopeName, systemImage: "externaldrive")
            }.frame(maxWidth: 158)
            refreshButton
        }
    }

    private var refreshButton: some View {
        Button {
            model.invalidateSearchApplications()
            if !live, kind != .apps, let folder = model.folder { model.scan(folder) }
            else { nonce = UUID() }
        } label: { Image(systemName: "arrow.clockwise") }
        .help(tr("Обновить индекс", "Refresh index") + " · F5").disabled(model.scanning)
        .keyboardShortcut(KeyEquivalent(Character(UnicodeScalar(NSF5FunctionKey)!)), modifiers: [])
    }

    private var examples: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text(tr("Поиск по типу файла", "Search by file type")).font(.headline)
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 146))], spacing: 8) {
                    ForEach(["*.pdf", "ext:docx;xlsx;pptx", "ext:jpg;png;heic", "ext:mov;mp4;mkv",
                             "ext:mp3;flac;wav", "*.zip"], id: \.self) { example in
                        Button(example) { queryText = example; kind = .files; focused = true }
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
                Text(tr("Кавычки объединяют слова, ! исключает совпадения, ? заменяет один символ.",
                        "Quote phrases, use ! to exclude matches and ? for one character.")).foregroundStyle(.secondary)
                Button(tr("Пример · \"мой отчёт\" ext:pdf;docx !черновик", "Example · \"my report\" ext:pdf;docx !draft")) {
                    queryText = tr("\"мой отчёт\" ext:pdf;docx !черновик", "\"my report\" ext:pdf;docx !draft")
                    kind = .files
                    focused = true
                }.buttonStyle(.link)
                Divider()
                HStack {
                    Text(tr("Сканировать папку", "Scan a folder")).font(.headline)
                    Spacer()
                    DiskLocationMenu(model: model) { selectFolder() }
                }
                Text(tr("Spotlight автоматически обновляет результаты для проиндексированных файлов. Для полного обхода доступных файлов выбери папку или перетащи её сюда.",
                        "Spotlight updates indexed matches live. To scan accessible files directly, select a folder or drag it here."))
                    .foregroundStyle(.secondary)
            }.padding(.vertical, 8).frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private var hits: some View {
        let items = results
        return ScrollViewReader { scroll in
            List(items, selection: $selected) { hit in
                HStack {
                    if hit.app {
                        Image(nsImage: NSWorkspace.shared.icon(forFile: hit.id)).resizable().frame(width: 24, height: 24)
                    } else {
                        Image(systemName: hit.directory ? "folder.fill" : "doc").foregroundStyle(.blue)
                    }
                    VStack(alignment: .leading) {
                        Text(hit.name).lineLimit(1).truncationMode(.middle)
                        Text(hit.url.deletingLastPathComponent().path).foregroundStyle(.secondary)
                            .font(.caption).lineLimit(1).truncationMode(.middle)
                    }
                    Spacer()
                    if let size = hit.size { Text(bytes(size)).monospacedDigit().foregroundStyle(.secondary) }
                    Button { preview = hit.url } label: { Image(systemName: "eye") }.help(tr("Быстрый просмотр", "Quick Look"))
                    Button { reveal(hit.url) } label: { Image(systemName: "magnifyingglass") }.help("Finder")
                    Button { copyDiskPath(hit.id) } label: { Image(systemName: "doc.on.doc") }
                        .help(tr("Копировать путь", "Copy path"))
                }.padding(.vertical, 3).tag(hit.id).contentShape(Rectangle()).help(hit.id)
                    .onTapGesture(count: 2) { launch(hit) }
                    .contextMenu {
                        Button(tr("Быстрый просмотр", "Quick Look")) { preview = hit.url }
                        Button(tr("Открыть", "Open")) { NSWorkspace.shared.open(hit.url) }
                        Button(tr("Показать в Finder", "Reveal in Finder")) { reveal(hit.url) }
                        Button(tr("Копировать путь", "Copy path")) { copyDiskPath(hit.id) }
                        if let index = hit.index, let snapshot = displayed?.snapshot, snapshot == model.index?.id {
                            Button(tr("Открыть в FreeSpace", "Browse in FreeSpace")) {
                                guard snapshot == model.index?.id else { return }
                                model.diskSession.go(index, model: model)
                                model.page = .board
                                model.showMain()
                            }
                        }
                    }
            }
            .listStyle(.inset)
            .onKeyPress(.return) {
                guard !focused, let active else { return .ignored }
                launch(active)
                return .handled
            }
            .onKeyPress(keys: ["c"]) { key in
                guard key.modifiers == .command, !focused, let active else { return .ignored }
                copyDiskPath(active.id)
                return .handled
            }
            .onKeyPress(.space) {
                guard !focused, let active else { return .ignored }
                preview = active.url
                return .handled
            }
            .onChange(of: selected) { _, path in if let path { scroll.scrollTo(path) } }
            .overlay {
                if items.isEmpty {
                    if loading || model.scanning && !live && kind != .apps { ProgressView().controlSize(.small) }
                    else if case .stopped = scope, kind != .apps {
                        Text(tr("Остановлено", "Stopped") + " · F5").foregroundStyle(.secondary)
                    } else { Text(tr("Ничего не найдено", "No matches")).foregroundStyle(.secondary) }
                }
            }
        }
    }

    private var footer: some View {
        HStack {
            if kind == .apps {
                Text(DiskQuery.Kind.apps.title)
            } else if spotlight.failed && useSpotlight {
                Text(tr("Spotlight недоступен. Выбери папку.", "Spotlight unavailable. Choose a folder."))
            } else if useSpotlight {
                Text("Spotlight · " + (scope.previewFolder?.lastPathComponent ?? tr("Автообновление", "Live updates")))
                if spotlight.capped {
                    Text(tr("Проверены первые 3 000. Уточни запрос.", "First 3,000 checked. Refine the query."))
                }
            } else if case .stopped = scope {
                Text(tr("Остановлено", "Stopped") + " · F5")
            } else if let disk = searchIndex {
                Text(tr("В индексе", "Indexed") + " · \((disk.entries.count - 1).formatted())")
                if disk.skipped > 0 { Text(tr("Пропущено", "Skipped") + " · \(disk.skipped)") }
                if disk.limited { Text(tr("Частично", "Partial")).foregroundStyle(.orange) }
            }
            Spacer()
            if loading { ProgressView().controlSize(.small) }
            else if !blank {
                let matches = useSpotlight ? spotlight.hits : indexed
                let duplicatePaths = Set(matches.map(\.id)).intersection(apps.map(\.id))
                let matched = (useSpotlight ? spotlight.total : indexedCount) + apps.count - duplicatePaths.count
                Text(tr("Показано", "Showing") + " \(results.count) / \(matched.formatted())")
            }
        }.font(.caption).foregroundStyle(.secondary).lineLimit(1)
    }

    private func selectFolder() {
        live = false
        if kind == .apps { kind = .all }
    }

    private func step(_ delta: Int) {
        let items = results
        guard !items.isEmpty else { return }
        let current = items.firstIndex(where: { $0.id == selected }) ?? (delta > 0 ? -1 : items.count)
        selected = items[max(0, min(items.count - 1, current + delta))].id
    }

    private func launch(_ hit: DiskHit) {
        if hit.app { NSWorkspace.shared.open(hit.url) }
        else { reveal(hit.url) }
    }

    private func update() async {
        let request = key
        let disk = searchIndex
        spotlight.clear()
        // Leave the previous list in place while a watcher refreshes the same request.
        // Selection is keyed by path, not by a row ID from a particular scan.
        if !request.refreshes(displayed) {
            displayed = nil
            selected = nil
            indexedCount = 0
            indexed = []
            apps = []
        }
        busy = true
        defer { if !Task.isCancelled { busy = false } }
        let query = DiskQuery(String(request.text.prefix(2048)), kind: request.kind)
        guard !query.terms.isEmpty || request.kind == .apps else { return }
        do {
            try await Task.sleep(for: .milliseconds(95))
            guard !Task.isCancelled, request == key else { return }
            if query.includesApplications(in: request.scope) {
                let urls = await model.applicationsForSearch()
                guard !Task.isCancelled, request == key else { return }
                apps = urls.compactMap { url -> DiskHit? in
                    guard query.matchesApplication(url) else { return nil }
                    return DiskHit(url: url, size: nil, directory: false, app: true, index: nil)
                }.sorted { query.rank(DiskQuery.fold($0.name)) < query.rank(DiskQuery.fold($1.name)) }
            }
            if request.scope.usesSpotlight { spotlight.start(query, in: request.scope.previewFolder) }
            else if let disk, request.kind != .apps {
                let task = Task.detached(priority: .userInitiated) { try disk.matches(query) }
                let found = try await withTaskCancellationHandler { try await task.value } onCancel: { task.cancel() }
                guard !Task.isCancelled, request == key else { return }
                // Numeric entry IDs are valid only in the scan that produced them.
                let sameSnapshot = disk.id == model.index?.id
                indexed = found.hits.map {
                    DiskHit(url: $0.url, size: $0.size, directory: $0.directory, app: false,
                            index: sameSnapshot ? ($0.directory ? $0.id : $0.parent) : nil)
                }
                indexedCount = found.total
                #if CLICKNWIN_LAUNCH_TEST
                LaunchCheck.searchResult = results.map(\.name)
                #endif
            }
            displayed = request
            if let selected, !results.contains(where: { $0.id == selected }) { self.selected = nil }
        } catch { return }
    }
}
