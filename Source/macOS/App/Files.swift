import SwiftUI
import QuickLook

struct Files: View {
    @Bindable var model: Workspace

    var body: some View {
        if model.page == .clean {
            DiskCleanup(model: model)
        } else if model.page == .file {
            DiskSearch(model: model, detached: false)
        } else {
            VStack(alignment: .leading, spacing: 12) {
                if model.scanning {
                    DiskScanControls(model: model)
                    Text(tr("Анализ продолжится в фоне, если перейти в другой раздел.",
                            "You can use another section while this scan runs.")).foregroundStyle(.secondary)
                } else if let disk = model.index {
                    DiskBoard(model: model, disk: disk).id(disk.id)
                } else {
                    DiskLocations(model: model)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            .dropDestination(for: URL.self) { urls, _ in
                guard let url = urls.first, url.isFileURL,
                      (try? url.resourceValues(forKeys: [.isDirectoryKey]).isDirectory) == true else { return false }
                model.scan(url)
                return true
            }
        }
    }
}

private struct DiskLocations: View {
    let model: Workspace
    @ViewState private var volumes: [DiskVolume] = []
    var body: some View {
        HStack {
            Button(tr("Выбрать папку…", "Choose folder…")) { model.chooseFolder() }
                .buttonStyle(.borderedProminent)
            DiskLocationMenu(model: model)
            Spacer()
            Button { volumes = DiskVolume.local } label: { Image(systemName: "arrow.clockwise") }
                .help(tr("Обновить список дисков", "Refresh drives"))
        }
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Text(tr("Диски", "Drives")).font(.headline)
                ForEach(volumes) { volume in
                    Button { model.scan(volume.url) } label: {
                        HStack(spacing: 16) {
                            Image(systemName: "internaldrive.fill").font(.largeTitle).foregroundStyle(.blue)
                            VStack(alignment: .leading, spacing: 7) {
                                HStack {
                                    Text(volume.name).bold()
                                    Spacer()
                                    Text(bytes(volume.free) + tr(" свободно из ", " free of ") + bytes(volume.total))
                                }
                                ProgressView(value: max(0, 1 - Double(volume.free) / Double(volume.total)))
                                Text(volume.url.path).foregroundStyle(.secondary).font(.caption)
                            }
                            Image(systemName: "chevron.right")
                        }.panel().contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
                Text(tr("Папки", "Folders")).font(.headline)
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 165))], spacing: 9) {
                    ForEach(DiskLocationMenu.locations, id: \.1) { title, url in
                        Button { model.scan(url) } label: {
                            HStack {
                                Image(systemName: "folder.fill").foregroundStyle(.blue)
                                Text(title).lineLimit(1)
                                Spacer()
                            }.panel().contentShape(Rectangle())
                        }.buttonStyle(.plain)
                    }
                }
                Text(tr("Можно перетащить папку в это окно. Анализ не переходит по ссылкам, не загружает облачные файлы и не пересекает границы тома.",
                        "Drop a folder here to scan it. Scans skip links, offline cloud files and other volumes."))
                    .font(.callout).foregroundStyle(.secondary)
            }.padding(2)
        }.onAppear { volumes = DiskVolume.local }
    }
}

private enum DiskMode: CaseIterable, Sendable {
    case tree, map, rings, files, types, copies
    var title: String {
        switch self {
        case .tree: tr("Дерево", "Tree")
        case .map: tr("Карта", "Map")
        case .rings: tr("Кольца", "Rings")
        case .files: tr("Файлы", "Files")
        case .types: tr("Типы", "Types")
        case .copies: tr("Дубликаты", "Duplicates")
        }
    }
}

private enum DiskOrder: CaseIterable, Sendable {
    case size, name, files, modified
    var title: String {
        switch self {
        case .size: tr("Размер", "Size")
        case .name: tr("Имя", "Name")
        case .files: tr("Число файлов", "Files")
        case .modified: tr("Дата", "Modified")
        }
    }
}

private struct DiskKey: Equatable, Sendable {
    let parent: Int
    let mode: DiskMode
    let onDisk: Bool
    let nested: Bool
    let order: DiskOrder
    let reverse: Bool
    let filter: DiskFilter
    let expanded: Set<Int>
    let duplicateScan: UUID?
}

private struct DiskResults: Sendable {
    var report = DiskReport()
    var depths: [Int: Int] = [:]
    var diagram: DiskDiagram?

    init(disk: DiskIndex, key: DiskKey, copies: DiskReport?) throws {
        let folder = disk.entries[key.parent]
        func before(_ a: DiskIndex.Entry, _ b: DiskIndex.Entry) -> Bool {
            let lhs = key.reverse ? b : a
            let rhs = key.reverse ? a : b
            switch key.order {
            case .size: return lhs.measure(key.onDisk) > rhs.measure(key.onDisk)
            case .name: return lhs.folded < rhs.folded
            case .files: return lhs.files > rhs.files
            case .modified: return lhs.stamp.seconds > rhs.stamp.seconds
            }
        }
        switch key.mode {
        case .tree:
            var queue = [(folder, -1)]
            while let (item, depth) = queue.popLast() {
                try Task.checkCancellation()
                if depth >= 0 {
                    report.items.append(item)
                    if depth > 0 { depths[item.id] = depth }
                }
                if depth < 0 || key.expanded.contains(item.id) {
                    var children = disk.children(item.id, onDisk: key.onDisk)
                    if key.order != .size || key.reverse { children.sort(by: before) }
                    for child in children.reversed() { queue.append((child, depth + 1)) }
                }
            }
            report.count = report.items.count
            report.bytes = folder.measure(key.onDisk)
        case .map, .rings:
            diagram = try DiskDiagram(disk: disk, root: folder, onDisk: key.onDisk,
                                      nested: key.mode == .rings && key.nested)
        case .files:
            report = try disk.fileReport(folder, filter: key.filter, onDisk: key.onDisk)
            report.items.sort(by: before)
        case .types:
            report = try disk.typeReport(folder, onDisk: key.onDisk)
        case .copies:
            report = copies ?? DiskReport()
            if key.order != .size || key.reverse { report.items.sort(by: before) }
        }
    }
}

private struct DiskBoard: View {
    @Bindable var model: Workspace
    let disk: DiskIndex
    @ViewState private var mode = DiskMode.tree
    @ViewState private var filter = DiskFilter()
    @ViewState private var onDisk = false
    @ViewState private var nested = true
    @ViewState private var expanded = Set<Int>()
    @ViewState private var order = DiskOrder.size
    @ViewState private var reverse = false
    @ViewState private var result: DiskResults?
    @ViewState private var rendered: DiskKey?
    @ViewState private var showSkipped = false
    @ViewState private var selected: Int?
    @ViewState private var preview: URL?
    private var session: DiskSession { model.diskSession }
    private var folder: DiskIndex.Entry { disk.entries.indices.contains(model.parent) ? disk.entries[model.parent] : disk.root }
    private var physical: Bool { onDisk && mode != .copies }
    private var key: DiskKey {
        DiskKey(parent: folder.id, mode: mode, onDisk: physical, nested: nested, order: order,
                reverse: reverse, filter: filter, expanded: expanded, duplicateScan: session.duplicateScan)
    }

    var body: some View {
        header
        DiskRefreshStatus(model: model, showStart: false)
        if session.busy {
            HStack {
                ProgressView().controlSize(.small)
                Text(session.operation)
                Text(session.progressPath).lineLimit(1).truncationMode(.middle).foregroundStyle(.secondary)
                Spacer()
                Button(tr("Остановить", "Stop")) { session.cancelJob() }
            }
        } else {
            navigation
            HStack {
                Picker("", selection: $mode) {
                    ForEach(DiskMode.allCases, id: \.self) { Text($0.title).tag($0) }
                }.pickerStyle(.segmented).labelsHidden()
                if mode == .rings {
                    Toggle(tr("3 уровня", "3 levels"), isOn: $nested)
                } else if mode == .tree || mode == .files || mode == .copies { sortMenu }
            }
            if mode == .files { filters }
            if mode == .copies && (session.copies == nil || session.duplicateFolder != folder.id) {
                ContentUnavailableView {
                    Label(tr("Сравнить содержимое файлов", "Compare file contents"), systemImage: "doc.on.doc")
                } description: {
                    Text(tr("Проверяются непустые файлы одинакового размера. Одна копия в каждой группе остаётся вне списка.",
                            "Checks nonempty files with matching sizes and leaves one copy per group off the list."))
                } actions: {
                    Button(tr("Найти дубликаты…", "Find duplicates…"), action: findCopies).buttonStyle(.borderedProminent)
                }
            } else if rendered == key, let result {
                content(result)
            } else { ProgressView().frame(maxWidth: .infinity, maxHeight: .infinity) }
        }
        Color.clear.frame(height: 0)
            .task(id: key) { await update() }
            .task {
                if session.requestCopies {
                    session.requestCopies = false
                    mode = .copies
                    findCopies()
                }
            }
            .sheet(isPresented: $showSkipped) { DiskSkipped(disk: disk) }
            .sheet(item: Binding(get: { session.difference }, set: { session.difference = $0 })) { change in
                DiskChanges(change: change)
            }
    }

    private var header: some View {
        HStack {
            DiskLocationMenu(model: model).disabled(session.busy)
            Button { model.scan(disk.root.url) } label: { Image(systemName: "arrow.clockwise") }
                .keyboardShortcut("r").help(tr("Повторить анализ", "Rescan")).disabled(session.busy)
            Text(disk.root.path).lineLimit(1).truncationMode(.middle).help(disk.root.path)
            Spacer()
            Picker("", selection: $onDisk) {
                Text(tr("Размер", "Size")).tag(false)
                Text(tr("На диске", "On disk")).tag(true)
            }.labelsHidden().pickerStyle(.segmented).fixedSize().disabled(mode == .copies)
                .help(tr("На диске учитывается первый путь каждой жёсткой ссылки. Клоны APFS могут делить блоки.",
                         "Allocated sizes count a hard link only once. APFS clones can share blocks."))
            Menu {
                Button(tr("Найти дубликаты…", "Find duplicates…"), action: findCopies)
                Button(tr("Экспорт папки в CSV…", "Export folder to CSV…")) {
                    session.export(disk, folder: folder, snapshot: false, model: model)
                }
                Button(tr("Сохранить снимок анализа…", "Save scan snapshot…")) {
                    session.export(disk, folder: disk.root, snapshot: true, model: model)
                }.disabled(disk.limited)
                Button(tr("Сравнить со снимком…", "Compare with snapshot…")) {
                    session.compare(disk, previous: false, model: model)
                }.disabled(disk.limited)
                if session.hasBaseline {
                    Button(tr("С прошлого анализа", "Since last scan")) {
                        session.compare(disk, previous: true, model: model)
                    }.disabled(disk.limited)
                }
                Divider()
                Button(tr("Закрыть результаты", "Close results")) {
                    model.stopScan()
                    model.index = nil
                    model.folder = nil
                    model.parent = 0
                }
            } label: { Image(systemName: "ellipsis.circle") }
            .fixedSize().disabled(session.busy).help(tr("Отчёты и действия", "Reports and actions"))
        }
    }

    private var navigation: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Button { session.history(true, model: model) } label: { Image(systemName: "chevron.left") }
                    .keyboardShortcut(.leftArrow, modifiers: .option).disabled(session.back.isEmpty)
                Button { session.history(false, model: model) } label: { Image(systemName: "chevron.right") }
                    .keyboardShortcut(.rightArrow, modifiers: .option).disabled(session.forward.isEmpty)
                Button { go(folder.parent) } label: { Image(systemName: "arrow.up") }
                    .keyboardShortcut(.upArrow, modifiers: .option).disabled(folder.parent < 0)
                Menu {
                    ForEach(ancestors, id: \.id) { item in Button(item.path) { go(item.id) } }
                } label: { Image(systemName: "folder.fill") }.fixedSize()
                Text(folder.path).lineLimit(1).truncationMode(.middle).textSelection(.enabled).help(folder.path)
                Spacer()
                Text(bytes(folder.measure(physical))).font(.headline).monospacedDigit()
            }
            HStack {
                Text(tr("Файлов", "Files") + " · \(folder.files.formatted())")
                Text(tr("Папок", "Folders") + " · \(folder.folders.formatted())")
                if disk.skipped > 0 {
                    Button(tr("Пропущено", "Skipped") + " · \(disk.skipped)") { showSkipped = true }
                        .buttonStyle(.link)
                }
                Spacer()
                if disk.limited {
                    Text(tr("Достигнут лимит. Итоги неполные.", "Limit reached. Partial results.")).foregroundStyle(.orange)
                } else {
                    Text(disk.started.formatted(date: .abbreviated, time: .shortened))
                }
            }.font(.callout).foregroundStyle(.secondary)
        }
    }

    private var ancestors: [DiskIndex.Entry] {
        var items: [DiskIndex.Entry] = []
        var item = folder
        while item.parent >= 0 {
            item = disk.entries[item.parent]
            items.append(item)
        }
        return items.isEmpty ? [disk.root] : items
    }

    private var sortMenu: some View {
        Menu {
            Picker(tr("Сортировка", "Sort"), selection: $order) {
                ForEach(DiskOrder.allCases, id: \.self) { Text($0.title).tag($0) }
            }
            Toggle(tr("Обратный порядок", "Reverse"), isOn: $reverse)
        } label: { Image(systemName: "arrow.up.arrow.down") }
        .fixedSize().help(tr("Сортировка", "Sort"))
    }

    private var filters: some View {
        HStack {
            TextField(tr("Имя или часть пути", "Name or path"), text: $filter.text).textFieldStyle(.roundedBorder)
            if let suffix = filter.suffix {
                Button(suffix.isEmpty ? tr("Без расширения", "No extension") : "." + suffix) { filter.suffix = nil }
            }
            Menu {
                Button(tr("Все файлы", "All files")) { filter = DiskFilter() }
                Toggle(tr("Пустые папки", "Empty folders"), isOn: $filter.empty).disabled(disk.limited)
                Divider()
                Picker(tr("Размер", "Size"), selection: $filter.minimum) {
                    Text(tr("Любой размер", "Any size")).tag(Int64(0))
                    ForEach([Int64(1_048_576), 104_857_600, 1_073_741_824], id: \.self) {
                        Text("≥ " + ByteCountFormatter.string(fromByteCount: $0, countStyle: .binary)).tag($0)
                    }
                }.disabled(filter.empty)
                Picker(tr("Изменено", "Modified"), selection: $filter.age) {
                    Text(tr("Любая дата", "Any date")).tag(0)
                    ForEach([30, 180, 365], id: \.self) {
                        Text(tr("Старше \($0) дн.", "Older than \($0) days")).tag($0)
                    }
                }.disabled(filter.empty)
            } label: {
                Label(filter.empty ? tr("Пустые папки", "Empty folders") : tr("Фильтры", "Filters"),
                      systemImage: filter == DiskFilter() ? "line.3.horizontal.decrease.circle" : "line.3.horizontal.decrease.circle.fill")
            }.fixedSize()
            Button { filter = DiskFilter() } label: { Image(systemName: "xmark") }
        }
    }

    @ViewBuilder private func content(_ value: DiskResults) -> some View {
        let report = value.report
        if let diagram = value.diagram {
            if diagram.parts.isEmpty {
                ContentUnavailableView(tr("Нет файлов с ненулевым размером", "No files larger than zero bytes"), systemImage: "folder")
            } else if mode == .map {
                DiskTiles(diagram: diagram, choose: selectPart)
            } else {
                DiskRings(diagram: diagram, nested: nested, total: folder.measure(physical), choose: selectPart)
            }
        } else if mode == .types {
            List(report.types) { group in
                Button {
                    filter = DiskFilter(suffix: group.id)
                    mode = .files
                } label: {
                    HStack {
                        Text(group.id.isEmpty ? tr("Без расширения", "No extension") : "." + group.id).lineLimit(1)
                        Spacer()
                        Text("\(group.count)").foregroundStyle(.secondary)
                        share(group.bytes, total: report.bytes)
                        Text(bytes(group.bytes)).frame(width: 84, alignment: .trailing)
                        Image(systemName: "chevron.right")
                    }.contentShape(Rectangle()).padding(.vertical, 4)
                }.buttonStyle(.plain)
            }.listStyle(.inset)
            summary(report)
        } else {
            List(report.items, selection: $selected) { item in
                row(item, depth: value.depths[item.id] ?? 0, copy: report.copies[item.id]).tag(item.id)
            }.listStyle(.inset)
                .quickLookPreview($preview)
                .onKeyPress(.space) {
                    guard let selected, let entry = report.items.first(where: { $0.id == selected }) else { return .ignored }
                    preview = entry.url
                    return .handled
                }
                .overlay {
                    if report.items.isEmpty {
                        Text(tr("Нет результатов", "No results")).foregroundStyle(.secondary)
                    }
                }
            if mode != .tree { summary(report) }
        }
    }

    private func summary(_ report: DiskReport) -> some View {
        HStack {
            Text("\(report.count.formatted()) · " + bytes(report.bytes))
            if mode == .files && report.count > report.items.count {
                Text(filter.empty ? tr("Первые 1 000", "First 1,000") : tr("Крупнейшие 1 000", "Largest 1,000"))
            }
            if report.unavailable > 0 { Text(tr("Пропущено", "Skipped") + " · \(report.unavailable)") }
            Spacer()
            if mode == .copies { Text(tr("По одной копии вне списка", "One original per group excluded")) }
        }.font(.caption).foregroundStyle(.secondary)
    }

    private func share(_ size: Int64, total: Int64) -> some View {
        let fraction = total > 0 ? Double(size) / Double(total) : 0
        return HStack {
            ProgressView(value: min(1, fraction)).frame(width: 60)
            Text(fraction.formatted(.percent.precision(.fractionLength(1)))).frame(width: 54, alignment: .trailing)
        }.font(.caption).monospacedDigit()
    }

    private func row(_ item: DiskIndex.Entry, depth: Int, copy: DiskCopy?) -> some View {
        HStack(spacing: 8) {
            if mode == .tree {
                Button {
                    if expanded.contains(item.id) { expanded.remove(item.id) } else { expanded.insert(item.id) }
                } label: {
                    Image(systemName: expanded.contains(item.id) ? "chevron.down" : "chevron.right").frame(width: 12)
                }.buttonStyle(.plain).opacity(item.directory && !item.isEmptyFolder ? 1 : 0)
                    .disabled(!item.directory || item.isEmptyFolder)
                    .padding(.leading, CGFloat(min(6, depth)) * 12)
            }
            Image(systemName: item.directory ? "folder.fill" : "doc").foregroundStyle(.blue)
            Button {
                if item.directory { go(item.id) } else { reveal(item.url) }
            } label: {
                VStack(alignment: .leading, spacing: 3) {
                    Text(item.name).lineLimit(1).truncationMode(.middle)
                    if mode != .tree {
                        Text(item.parentPath).lineLimit(1).truncationMode(.middle).font(.caption).foregroundStyle(.secondary)
                    }
                }.frame(maxWidth: .infinity, alignment: .leading).contentShape(Rectangle())
            }.buttonStyle(.plain).help(item.path)
            if item.skipped > 0 { Image(systemName: "exclamationmark.triangle").foregroundStyle(.orange) }
            if item.directory {
                Text(item.files.formatted()).font(.caption).foregroundStyle(.secondary)
            }
            share(item.measure(physical), total: mode == .tree ? disk.entries[item.parent].measure(physical) : folder.measure(physical))
            Text(bytes(item.measure(physical))).monospacedDigit().frame(width: 86, alignment: .trailing)
                .help(tr("Размер", "Size") + " · " + bytes(item.size) + "\n" +
                      tr("На диске", "On disk") + " · " + bytes(item.allocated) + "\n" + item.stamp.modified.formatted())
            Button { preview = item.url } label: { Image(systemName: "eye") }.help(tr("Быстрый просмотр", "Quick Look"))
            Button { reveal(item.url) } label: { Image(systemName: "magnifyingglass") }.help("Finder")
            Menu { actions(item, copy: copy) } label: { Image(systemName: "ellipsis") }.fixedSize()
        }.padding(.vertical, 3).contextMenu { actions(item, copy: copy) }
    }

    @ViewBuilder private func actions(_ item: DiskIndex.Entry, copy: DiskCopy?) -> some View {
        Button(tr("Быстрый просмотр", "Quick Look")) { preview = item.url }
        Button(tr("Показать в Finder", "Reveal in Finder")) { reveal(item.url) }
        Button(tr("Копировать путь", "Copy path")) { copyDiskPath(item.path) }
        Button(tr("Открыть в дереве", "Show in tree")) { go(item.directory ? item.id : item.parent) }
        if let copy {
            Button(tr("Показать оригинал", "Show original")) { reveal(copy.kept.url) }
        }
        Button(tr("Создать ZIP…", "Create ZIP…")) { MacServices.perform(.archive, urls: [item.url], model: model) }
        if !item.directory {
            if ContextFiles.archiveExtensions.contains(item.suffix) {
                Button(ContextAction.unarchive.title) { MacServices.perform(.unarchive, urls: [item.url], model: model) }
            }
            Divider()
            Button(tr("В Корзину…", "Move to Trash…"), role: .destructive) {
                session.trash(item, copy: copy, disk: disk, model: model)
            }.disabled(!item.canMove || disk.limited)
        }
    }

    private func selectPart(_ part: DiskDiagram.Part) {
        if part.other { go(part.item.id) }
        else if part.item.directory { session.go(part.item.id, model: model) }
        else { reveal(part.item.url) }
    }

    private func go(_ destination: Int) {
        session.go(destination, model: model)
        mode = .tree
    }

    private func findCopies() {
        let scope = folder
        guard model.confirm(tr("Найти дубликаты?", "Find duplicates?"),
                            scope.path + "\n\n" + tr("Будут прочитаны доступные файлы одинакового размера и сравнены их SHA-256. Удаление выполняется отдельно.",
                                                      "Read accessible matching-size files and compare SHA-256. Moving duplicates to Trash requires a separate action."),
                            tr("Сравнить", "Compare")) else { return }
        session.findCopies(disk, scope: scope, model: model) { mode = .copies }
    }

    private func update() async {
        let request = key
        let source = disk
        let requests = session.copies
        let task = Task.detached(priority: .userInitiated) {
            if request.mode == .files { try await Task.sleep(for: .milliseconds(130)) }
            return try DiskResults(disk: source, key: request, copies: requests)
        }
        let value = try? await withTaskCancellationHandler { try await task.value } onCancel: { task.cancel() }
        guard !Task.isCancelled, request == key, let value else { return }
        result = value
        rendered = request
    }
}

func copyDiskPath(_ path: String) {
    NSPasteboard.general.clearContents()
    NSPasteboard.general.setString(path, forType: .string)
}
