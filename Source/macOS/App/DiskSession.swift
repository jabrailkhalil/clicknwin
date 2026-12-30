import SwiftUI
import UniformTypeIdentifiers

@MainActor @Observable
final class DiskSession {
    let cleanup = DiskCleanupState()
    let refresh = DiskRefresh()
    private var pause: DiskPause?
    private var job: Task<Void, Never>?
    private var generation = UUID()
    private var baseline: Task<DiskSnapshot, Error>?
    private(set) var scanID = UUID()
    private(set) var back: [Int] = []
    private(set) var forward: [Int] = []
    private(set) var operation = ""
    var paused = false
    var requestCopies = false
    var copies: DiskReport?
    var duplicateScan: UUID?
    var duplicateFolder: Int?
    var progressPath = ""
    var difference: DiskSnapshot.Difference?
    var hasBaseline: Bool { baseline != nil }
    var busy: Bool { !operation.isEmpty }

    func begin(previous: DiskIndex?, folder: URL) -> DiskPause {
        scanID = UUID()
        let token = DiskPause()
        pause = token
        back = []
        forward = []
        difference = nil
        baseline?.cancel()
        if let previous, !previous.limited, previous.root.path == (try? DiskStamp.canonical(folder)) {
            baseline = Task.detached(priority: .utility) { try DiskSnapshot(previous) }
        } else { baseline = nil }
        return token
    }

    func stop() {
        refresh.stop()
        pause?.stop()
        pause = nil
        paused = false
        requestCopies = false
        copies = nil
        duplicateScan = nil
        duplicateFolder = nil
        baseline?.cancel()
        baseline = nil
        cancelJob()
    }

    func togglePause() {
        paused.toggle()
        pause?.setPaused(paused)
    }

    func go(_ destination: Int, model: Workspace, history: Bool = false) {
        guard destination != model.parent, let disk = model.index,
              disk.entries.indices.contains(destination), disk.entries[destination].directory else { return }
        if !history {
            back.append(model.parent)
            forward = []
        }
        model.parent = destination
    }

    func history(_ previous: Bool, model: Workspace) {
        if previous, let target = back.popLast() {
            forward.append(model.parent)
            go(target, model: model, history: true)
        } else if !previous, let target = forward.popLast() {
            back.append(model.parent)
            go(target, model: model, history: true)
        }
    }

    func cancelJob() {
        generation = UUID()
        job?.cancel()
        job = nil
        operation = ""
        progressPath = ""
    }

    func findCopies(_ disk: DiskIndex, scope: DiskIndex.Entry, model: Workspace, done: @escaping @MainActor () -> Void) {
        let requestID = UUID()
        duplicateScan = requestID
        copies = nil
        duplicateFolder = nil
        run(tr("Сравнение файлов…", "Comparing files…"), model: model) {
            try disk.duplicates(scope) { path in
                Task { @MainActor in
                    if self.duplicateScan == requestID && self.busy { self.progressPath = path }
                }
            }
        } done: { result in
            self.copies = result
            self.duplicateFolder = scope.id
            self.duplicateScan = UUID()
            done()
        }
    }

    func run<T: Sendable>(_ title: String, model: Workspace,
                          work: @escaping @Sendable () async throws -> T,
                          done: @escaping @MainActor (T) -> Void) {
        guard !busy else { return }
        let ticket = UUID()
        generation = ticket
        operation = title
        progressPath = ""
        job = Task {
            defer {
                if ticket == generation { operation = ""; job = nil }
            }
            do {
                let worker = Task.detached(priority: .userInitiated, operation: work)
                let value = try await withTaskCancellationHandler {
                    try await worker.value
                } onCancel: { worker.cancel() }
                guard ticket == generation && !Task.isCancelled else { return }
                done(value)
            } catch {
                if ticket == generation && !Task.isCancelled { model.report(error.localizedDescription) }
            }
        }
    }

    func export(_ disk: DiskIndex, folder: DiskIndex.Entry, snapshot: Bool, model: Workspace) {
        let panel = NSSavePanel()
        panel.allowedContentTypes = snapshot ? [UTType(filenameExtension: "cnwspace") ?? .data] : [.commaSeparatedText]
        panel.nameFieldStringValue = snapshot ? "FreeSpace.cnwspace" : "FreeSpace.csv"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        run(tr("Сохранение…", "Saving…"), model: model) {
            if snapshot { try DiskSnapshot(disk).save(to: url) }
            else { try disk.exportCSV(folder, to: url) }
        } done: { model.log(tr("Отчёт сохранён", "Report saved") + " · " + url.lastPathComponent) }
    }

    func compare(_ disk: DiskIndex, previous: Bool, model: Workspace) {
        let captured = baseline
        let url: URL?
        if previous { url = nil }
        else {
            let panel = NSOpenPanel()
            panel.allowedContentTypes = [UTType(filenameExtension: "cnwspace") ?? .data]
            guard panel.runModal() == .OK, let chosen = panel.url else { return }
            url = chosen
        }
        run(tr("Сравнение…", "Comparing…"), model: model) {
            let snapshot: DiskSnapshot
            if let url { snapshot = try DiskSnapshot(reading: url, root: disk.root.path) }
            else if let captured { snapshot = try await captured.value }
            else { throw DiskIssue.invalidSnapshot }
            return try snapshot.compare(to: disk)
        } done: { self.difference = $0 }
    }

    func trash(_ item: DiskIndex.Entry, copy: DiskCopy?, disk: DiskIndex, model: Workspace) {
        let title = tr("Переместить в Корзину?", "Move to Trash?")
        let detail = item.path + "\n" + bytes(item.size)
            + (copy.map { "\n\n" + tr("Останется", "Keeping") + "\n" + $0.kept.path } ?? "")
            + "\n\n" + tr("Место освободится после очистки Корзины.", "Space is reclaimed after emptying Trash.")
        guard item.canMove, model.confirm(title, detail, tr("В Корзину", "Move to Trash")) else { return }
        run(tr("Повторная проверка…", "Verifying…"), model: model) {
            try item.moveToTrash(copy: copy)
        } done: {
            model.log(tr("В Корзине", "Trashed") + " · " + item.name)
            model.scan(disk.root.url)
        }
    }
}

extension Workspace {
    func scanDuplicates(at url: URL) {
        page = .board
        scan(url)
        diskSession.requestCopies = true
    }
}

struct DiskScanControls: View {
    @Bindable var model: Workspace
    var body: some View {
        HStack {
            ProgressView().controlSize(.small)
            Text(model.diskSession.paused ? tr("Пауза", "Paused") : tr("Сканирование", "Scanning"))
            Text("\(model.progress)+").monospacedDigit()
            Spacer()
            Button(model.diskSession.paused ? tr("Продолжить", "Resume") : tr("Пауза", "Pause")) {
                model.diskSession.togglePause()
            }
            Button(tr("Остановить", "Stop")) { model.stopScan() }.keyboardShortcut(".")
        }
        Text(model.folder?.path ?? "").foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
        ProgressView().progressViewStyle(.linear)
    }
}

struct DiskLocationMenu: View {
    let model: Workspace
    var onScan: () -> Void = {}
    @ViewState private var path = ""
    @ViewState private var showPath = false
    static var locations: [(String, URL)] {
        let fm = FileManager.default
        let places: [(String, FileManager.SearchPathDirectory)] = [
            (tr("Рабочий стол", "Desktop"), .desktopDirectory), (tr("Документы", "Documents"), .documentDirectory),
            (tr("Загрузки", "Downloads"), .downloadsDirectory), (tr("Изображения", "Pictures"), .picturesDirectory),
            (tr("Музыка", "Music"), .musicDirectory), (tr("Видео", "Movies"), .moviesDirectory)
        ]
        return [(tr("Домашняя папка", "Home folder"), fm.homeDirectoryForCurrentUser)] + places.compactMap { name, location in
            fm.urls(for: location, in: .userDomainMask).first.map { (name, $0) }
        }
    }
    var body: some View {
        Menu {
            Button(tr("Выбрать папку…", "Choose folder…")) {
                let panel = NSOpenPanel()
                panel.canChooseDirectories = true
                panel.canChooseFiles = false
                if panel.runModal() == .OK, let url = panel.url { scan(url) }
            }
            Button(tr("Ввести путь…", "Enter path…")) { path = model.folder?.path ?? ""; showPath = true }
            Divider()
            ForEach(Self.locations, id: \.1) { title, url in Button(title) { scan(url) } }
            Divider()
            ForEach(DiskVolume.local) { volume in Button(volume.title) { scan(volume.url) } }
        } label: { Label(tr("Диски и папки", "Drives and folders"), systemImage: "externaldrive") }
        .fixedSize()
        .alert(tr("Путь к папке", "Folder path"), isPresented: $showPath) {
            TextField("~/Downloads", text: $path)
            Button(tr("Сканировать", "Scan")) {
                let value = (path as NSString).expandingTildeInPath
                if value.hasPrefix("/") { scan(URL(fileURLWithPath: value, isDirectory: true)) }
                else { model.report(tr("Нужен абсолютный путь.", "Enter an absolute path.")) }
            }
            Button(tr("Отмена", "Cancel"), role: .cancel) {}
        }
    }
    private func scan(_ url: URL) { onScan(); model.scan(url) }
}

struct DiskVolume: Identifiable {
    let url: URL
    let name: String
    let total: Int64
    let free: Int64
    var id: String { url.path }
    var title: String { name + " · " + bytes(free) + tr(" свободно", " free") }
    static var local: [Self] {
        let keys: Set<URLResourceKey> = [.volumeNameKey, .volumeIsLocalKey, .volumeTotalCapacityKey,
                                        .volumeAvailableCapacityKey, .volumeIsBrowsableKey]
        let volumes = FileManager.default.mountedVolumeURLs(includingResourceValuesForKeys: Array(keys),
                                                            options: .skipHiddenVolumes) ?? []
        return volumes.compactMap { url in
            guard let info = try? url.resourceValues(forKeys: keys), info.volumeIsLocal == true,
                  info.volumeIsBrowsable != false, let capacity = info.volumeTotalCapacity, capacity > 0 else { return nil }
            // The read-only system volume and the writable Data volume share an APFS container.
            let scope = url.path == "/" && FileManager.default.fileExists(atPath: "/System/Volumes/Data")
                ? URL(fileURLWithPath: "/System/Volumes/Data", isDirectory: true) : url
            return Self(url: scope, name: info.volumeName ?? url.path,
                        total: Int64(capacity), free: Int64(info.volumeAvailableCapacity ?? 0))
        }
    }
}

struct DiskSkipped: View {
    let disk: DiskIndex
    @Environment(\.dismiss) private var dismiss
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(tr("Пропущенные объекты", "Skipped items") + " · \(disk.skipped)").font(.title2.bold())
            ForEach(disk.reasons.keys.sorted { $0.rawValue < $1.rawValue }, id: \.self) { cause in
                HStack { Text(label(cause)); Spacer(); Text("\(disk.reasons[cause] ?? 0)") }
            }
            Text(tr("Примеры путей, до 60", "Sample paths, up to 60")).foregroundStyle(.secondary)
            List(disk.examples.indices, id: \.self) { i in
                let miss = disk.examples[i]
                Text(miss.path).textSelection(.enabled).help(label(miss.cause))
            }
            HStack { Spacer(); Button("OK") { dismiss() }.keyboardShortcut(.defaultAction) }
        }.padding(20).frame(width: 600, height: 440)
    }
    private func label(_ cause: DiskIndex.Miss.Cause) -> String {
        switch cause {
        case .denied: tr("Нет доступа", "Access denied")
        case .link: tr("Ссылки и циклы", "Links and cycles")
        case .offline: tr("Требуют загрузки", "Require download")
        case .volume: tr("Другой том", "Other volume")
        case .gone: tr("Путь исчез при сканировании", "Path disappeared during scan")
        case .other: tr("Особые файлы или ошибка чтения", "Special files or read error")
        }
    }
}

struct DiskChanges: View {
    let change: DiskSnapshot.Difference
    @Environment(\.dismiss) private var dismiss
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(tr("Изменения размеров папок", "Folder size changes")).font(.title2.bold())
            HStack {
                Text(change.from.formatted() + " → " + change.to.formatted())
                Spacer()
                Text(delta(change.total)).bold()
            }
            Text(tr("Включая вложенные папки. Пропущенные объекты могут влиять на итоги. Показано",
                    "Includes nested folders. Skipped entries can affect totals. Showing") +
                 " \(change.changes.count) / \(change.count)").font(.callout).foregroundStyle(.secondary)
            List(change.changes) { row in
                HStack {
                    Text(row.id).lineLimit(2).truncationMode(.middle).textSelection(.enabled).help(row.id)
                    Spacer()
                    Text(delta(row.delta)).monospacedDigit().foregroundStyle(row.delta > 0 ? Color.orange : Color.green)
                }
            }
            HStack { Spacer(); Button("OK") { dismiss() }.keyboardShortcut(.defaultAction) }
        }.padding(20).frame(width: 600, height: 440)
    }
    private func delta(_ value: Int64) -> String {
        (value < 0 ? "−" : value > 0 ? "+" : "") + bytes(abs(value))
    }
}
