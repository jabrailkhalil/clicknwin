import SwiftUI
import Darwin

@MainActor @Observable
final class DiskCleanupState {
    let schedule = CacheSchedule(profile: Cache.Profile.load(AppPreferences.standard.data(forKey: Cache.Profile.key)))
    var age: Cache.Age = .week
    var diagnostics = false
    var edge = false
    var reviewProfile: Cache.Profile?
    var downloads = false
    var extra = false
    var review: Cache.Review?
    var selected = Set<String>()
    var choices: [String: Set<Int>] = [:]
    var excluded = Set(AppPreferences.standard.stringArray(forKey: "disk.exclusions") ?? [])
    var operation = ""
    var detail = ""
    var receipt: Cache.Receipt?
    private var worker: Task<Void, Never>?
    private var ticket = UUID()
    var busy: Bool { worker != nil }

    var groups: [Cache.Category] {
        review?.groups.filter { (extra || $0.kind != .additional) && ($0.bytes > 0 || $0.recent > 0) } ?? []
    }

    var planned: [Cache.Category] {
        guard review?.partial == false else { return [] }
        return groups.compactMap { group in
            guard group.available, selected.contains(group.id), !excluded.contains(group.id) else { return nil }
            if let manual = choices[group.id] {
                var reviewed = group
                reviewed.files = group.files.filter { manual.contains($0.id) }
                reviewed.bytes = reviewed.files.reduce(0) { $0 + $1.size }
                return reviewed.files.isEmpty ? nil : reviewed
            }
            return group.manual ? nil : group
        }
    }

    static func running() -> Set<String> {
        Set(NSWorkspace.shared.runningApplications.flatMap {
            [$0.bundleIdentifier, $0.localizedName, $0.executableURL?.lastPathComponent].compactMap { $0?.lowercased() }
        })
    }

    func choose(_ group: Cache.Category, on: Bool, ids: Set<Int>? = nil) {
        if on && group.available && !excluded.contains(group.id) && (!group.manual || ids != nil) {
            selected.insert(group.id)
            choices[group.id] = ids
        } else {
            selected.remove(group.id)
            choices[group.id] = nil
        }
    }

    func recommend() {
        for group in groups where group.kind == .standard && !selected.contains(group.id) {
            choose(group, on: true)
        }
    }

    func selectAllCaches() {
        guard review?.partial == false, !downloads, !busy else { return }
        for group in groups where !group.manual && group.available && !excluded.contains(group.id) {
            choose(group, on: true)
        }
    }

    func clear() {
        selected.removeAll()
        choices.removeAll()
    }

    func exclude(_ group: Cache.Category, model: Workspace) {
        if excluded.contains(group.id) { excluded.remove(group.id) }
        else { choose(group, on: false); excluded.insert(group.id) }
        AppPreferences.standard.set(Array(excluded), forKey: "disk.exclusions")
        if schedule.profile.ids.contains(group.id) {
            pauseScheduledScan(model)
            schedule.dismiss()
        }
    }

    func reset(downloads: Bool) {
        self.downloads = downloads
        reviewProfile = nil
        receipt = nil
        review = nil
        extra = false
        clear()
    }

    func stop() { worker?.cancel() }

    func inspect(_ model: Workspace, using profile: Cache.Profile? = nil, preserveReceipt: Bool = false) {
        guard !busy else { return }
        pauseScheduledScan(model)
        reviewProfile = profile
        review = nil
        clear()
        if !preserveReceipt { receipt = nil }
        operation = tr("Проверка…", "Scanning…")
        detail = ""
        let current = UUID()
        ticket = current
        let running = Self.running()
        let personal = downloads
        let minAge = age
        let reports = diagnostics
        let updates = edge
        let ignored = excluded
        worker = Task {
            defer { worker = nil; detail = ""; operation = "" }
            do {
                let task = Task.detached(priority: .utility) {
                    try Cache.inspect(downloads: personal, running: running, age: minAge,
                                      diagnostics: reports, edge: updates, profile: profile, excluded: ignored) { path in
                        Task { @MainActor in
                            if current == self.ticket && self.busy { self.detail = path }
                        }
                    }
                }
                let result = try await withTaskCancellationHandler { try await task.value } onCancel: { task.cancel() }
                guard !Task.isCancelled else { return }
                review = result
                if let profile, !preserveReceipt, !result.partial {
                    for group in result.groups where profile.ids.contains(group.id) { choose(group, on: true) }
                    schedule.dismiss()
                }
                model.log((personal ? tr("Проверены загрузки", "Downloads scanned") : tr("Проверены кэши", "Caches scanned"))
                          + " · \(result.groups.count)")
            } catch {
                if !Task.isCancelled { model.report(error.localizedDescription) }
            }
        }
    }

    func apply(_ model: Workspace) {
        let plan = planned
        guard !busy, !plan.isEmpty else { return }
        let count = plan.reduce(0) { $0 + $1.files.count }
        let size = plan.reduce(Int64(0)) { $0 + $1.bytes }
        let names = plan.prefix(10).map { $0.name }.joined(separator: ", ") + (plan.count > 10 ? "…" : "")
        let caption = downloads ? tr("Переместить выбранные загрузки в Корзину?", "Move selected downloads to Trash?") :
            tr("Переместить выбранные файлы в Корзину?", "Move selected files to Trash?")
        let summary = names + "\n\(count.formatted()) · " + bytes(size)
            + "\n\n" + tr("Место освободится после очистки Корзины.", "Space is reclaimed after emptying Trash.")
        guard model.confirm(caption, summary, tr("В Корзину", "Move to Trash")) else { return }
        pauseScheduledScan(model)
        operation = tr("Перенос в Корзину…", "Moving to Trash…")
        detail = "0 / \(count)"
        let current = UUID()
        ticket = current
        worker = Task {
            let task = Task.detached(priority: .utility) {
                await Cache.execute(plan, running: { await Self.running() }) { done in
                    Task { @MainActor in
                        if current == self.ticket { self.detail = "\(done) / \(count)" }
                    }
                }
            }
            let result = await withTaskCancellationHandler { await task.value } onCancel: { task.cancel() }
            receipt = result
            model.log(Self.summary(result))
            worker = nil
            detail = ""
            operation = ""
            clear()
            if !result.cancelled { inspect(model, using: reviewProfile, preserveReceipt: true) }
            else { review = nil }
        }
    }

    static func summary(_ receipt: Cache.Receipt) -> String {
        (receipt.cancelled ? tr("Остановлено. ", "Stopped. ") : "") +
        tr("В Корзине", "Trashed") + " · \(receipt.moved) · " + bytes(receipt.bytes) +
        tr("   Пропущено", "   Skipped") + " · \(receipt.errors)"
    }
}

struct DiskCleanup: View {
    @Bindable var model: Workspace
    @ViewState private var details: Cache.Category?
    @ViewState private var memory = false
    @ViewState private var settings = false
    private var state: DiskCleanupState { model.diskSession.cleanup }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Picker("", selection: Binding(get: { state.downloads }, set: { state.reset(downloads: $0) })) {
                    Text(tr("Кэш и временные файлы", "Caches and temporary files")).tag(false)
                    Text(tr("Загрузки", "Downloads")).tag(true)
                }.pickerStyle(.segmented).labelsHidden().fixedSize().disabled(state.busy)
                Spacer()
                if !state.downloads {
                    DiskCleanupProfileMenu(model: model)
                    Button { settings = true } label: { Image(systemName: "slider.horizontal.3") }
                        .help(tr("Параметры проверки", "Scan settings")).disabled(state.busy)
                }
                Button(state.downloads ? tr("Проверить загрузки", "Scan downloads") : tr("Проверить кэши", "Scan caches")) {
                    state.inspect(model)
                }.buttonStyle(.borderedProminent).disabled(state.busy)
            }
            DiskCleanupStatus(model: model)
            if let receipt = state.receipt {
                Text(DiskCleanupState.summary(receipt)).font(.callout)
                    .help(receipt.examples.joined(separator: "\n"))
            }
            if state.busy {
                HStack {
                    ProgressView().controlSize(.small)
                    Text(state.operation)
                    Text(state.detail).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                    Spacer()
                    Button(tr("Остановить", "Stop")) { state.stop() }
                }
                Spacer()
            } else if let review = state.review {
                controls(review)
                List(state.groups) { group in row(group) }
                    .listStyle(.inset)
                    .overlay {
                        if state.groups.isEmpty {
                            Text(tr("Нет доступных файлов", "No eligible files")).foregroundStyle(.secondary)
                        }
                    }
                HStack {
                    Text(tr("Занято программами", "Running apps") + " · " + bytes(review.running))
                    if !state.downloads { Text(tr("Свежие", "Recent") + " · " + bytes(review.recent)) }
                    Text(tr("Пропущено", "Skipped") + " · \(review.excluded.formatted())")
                }.font(.caption).foregroundStyle(.secondary)
            } else {
                ContentUnavailableView(state.downloads ? tr("Проверь загрузки", "Review downloads") :
                                        tr("Проверь кэши", "Review app caches"),
                                        systemImage: state.downloads ? "arrow.down.circle" : "externaldrive.badge.checkmark",
                                        description: Text(tr("Файлы перемещаются в Корзину только после подтверждения.",
                                                             "Files move to Trash only after confirmation.")))
            }
            Divider()
            HStack {
                Button(tr("Оперативная память…", "Memory…")) { memory = true }
                Link(tr("Хранилище", "Storage"), destination: URL(string: "x-apple.systempreferences:com.apple.settings.Storage")!)
                Spacer()
                Menu {
                    TrashReviewButton(model: model)
                    Button(tr("Показать в Finder", "Show in Finder")) { model.finderTrash(empty: false) }
                    Button(tr("Очистить Корзину…", "Empty Trash…"), role: .destructive) { model.finderTrash(empty: true) }
                } label: { Label(tr("Корзина", "Trash"), systemImage: "trash") }.fixedSize().disabled(state.busy || model.trashBusy)
            }
        }
        .sheet(item: $details) { group in
            DiskCacheReview(state: state, group: group)
        }
        .sheet(isPresented: $memory) { DiskMemory(model: model) }
        .sheet(isPresented: $settings) { DiskCleanupSettings(model: model) }
    }

    private func controls(_ review: Cache.Review) -> some View {
        let chosen = state.planned
        let amount = chosen.reduce(Int64(0)) { $0 + $1.bytes }
        return VStack(alignment: .leading, spacing: 8) {
            if review.partial {
                Text(tr("Достигнут лимит. Очистка недоступна для неполного анализа.",
                        "Limit reached. Cleanup is disabled for partial scans.")).foregroundStyle(.orange)
            }
            if !state.downloads && state.reviewProfile == nil {
                Toggle(tr("Дополнительный кэш приложений", "Additional app caches"),
                       isOn: Binding(get: { state.extra }, set: { enabled in
                           if !enabled {
                               for group in state.groups where group.kind == .additional { state.choose(group, on: false) }
                           }
                           state.extra = enabled
                       }))
                    .help(tr("Неизвестные папки в ~/Library/Caches. Проверь каждую вручную.",
                             "Unrecognized folders in ~/Library/Caches. Review each one manually."))
            }
            HStack {
                if !state.downloads {
                    Button(tr("Рекомендуемые", "Recommended")) { state.recommend() }
                        .help(tr("Без архивов пакетов, дополнительных кэшей и загрузок.",
                                 "Excludes package caches, additional caches and downloads."))
                    Button(tr("Выбрать все кэши", "Select all caches")) { state.selectAllCaches() }
                        .disabled(review.partial || state.busy)
                        .help(tr("Включая кэш пакетов. Папки с ручным выбором останутся без изменений.",
                                 "Includes package caches. Folders that require manual review stay unchanged."))
                }
                Button(tr("Снять отметки", "Clear selection")) { state.clear() }
                    .disabled(state.selected.isEmpty)
                Spacer()
                Text("\(chosen.reduce(0) { $0 + $1.files.count }) · " + bytes(amount)).monospacedDigit()
                Button(tr("В Корзину…", "Move to Trash…")) { state.apply(model) }
                    .buttonStyle(.borderedProminent).disabled(chosen.isEmpty)
            }
        }
    }

    private func row(_ group: Cache.Category) -> some View {
        let blocked = state.excluded.contains(group.id)
        let manual = group.manual
        return HStack {
            if !manual {
                Toggle(group.name, isOn: Binding(get: { state.selected.contains(group.id) },
                                                set: { state.choose(group, on: $0) }))
                    .labelsHidden().disabled(!group.available || blocked)
            } else {
                Image(systemName: state.selected.contains(group.id) ? "checkmark.circle.fill" : "hand.raised")
                    .foregroundStyle(.secondary)
            }
            VStack(alignment: .leading, spacing: 3) {
                Text(group.name).lineLimit(1).truncationMode(.middle).bold().help(group.scope.url?.path ?? "")
                HStack(spacing: 7) {
                    if blocked { Text(tr("Исключено", "Excluded")) }
                    else if group.busy { Text(tr("Закрой программу", "Quit the app")).foregroundStyle(.orange) }
                    else if group.files.isEmpty { Text(tr("Слишком новые", "Too recent")) }
                    else {
                        if group.kind == .package { Text(tr("Пакеты", "Packages")) }
                        if manual { Text(tr("Вручную", "Manual")) }
                        if let ids = state.choices[group.id] { Text("\(ids.count) / \(group.files.count)") }
                        else { Text(tr("Файлов", "Files") + " · \(group.files.count)") }
                    }
                }.font(.caption).foregroundStyle(.secondary)
            }
            Spacer()
            Text(bytes(group.bytes)).monospacedDigit()
            Button(tr("Файлы…", "Files…")) { details = group }.disabled(group.files.isEmpty)
            if !state.downloads {
                Button { state.exclude(group, model: model) } label: { Image(systemName: blocked ? "plus.circle" : "minus.circle") }
                    .help(blocked ? tr("Вернуть в список", "Include again") : tr("Исключить из очистки", "Exclude from cleanup"))
            }
        }.padding(.vertical, 4)
    }

}

private struct DiskCacheReview: View {
    let state: DiskCleanupState
    let group: Cache.Category
    @Environment(\.dismiss) private var dismiss
    @ViewState private var ids = Set<Int>()
    @ViewState private var filter = ""
    @ViewState private var page = 0

    var body: some View {
        let matches = filter.isEmpty ? group.files : group.files.filter { $0.path.localizedCaseInsensitiveContains(filter) }
        let pages = max(1, (matches.count + 99) / 100)
        let editable = group.available && !state.excluded.contains(group.id)
        VStack(alignment: .leading, spacing: 12) {
            Text(group.name).font(.title2.bold())
            Text(tr("Проверь пути. В Корзину попадут только отмеченные файлы.",
                    "Review the paths. Only selected files will move to Trash.")).foregroundStyle(.secondary)
            TextField(tr("Фильтр по пути", "Filter by path"), text: $filter)
                .textFieldStyle(.roundedBorder).onChange(of: filter) { _, _ in page = 0 }
            HStack {
                Button(tr("Выбрать видимые", "Select visible")) {
                    ids.formUnion(matches.dropFirst(page * 100).prefix(100).map(\.id))
                }
                Button(tr("Выбрать все", "Select all") + " · \(matches.count)") {
                    ids.formUnion(matches.map(\.id))
                }
                Button(tr("Сбросить", "Reset")) { ids.removeAll() }
                Spacer()
                Text("\(ids.count) / \(group.files.count)")
            }.disabled(!editable)
            List(Array(matches.dropFirst(page * 100).prefix(100))) { entry in
                HStack {
                    Toggle(entry.name, isOn: Binding(get: { ids.contains(entry.id) }, set: { on in
                        if on { ids.insert(entry.id) } else { ids.remove(entry.id) }
                    })).labelsHidden().disabled(!editable)
                    VStack(alignment: .leading) {
                        Text(entry.name).lineLimit(1).truncationMode(.middle)
                        Text(entry.parentPath).lineLimit(1).truncationMode(.middle).font(.caption).foregroundStyle(.secondary)
                    }.help(entry.path)
                    Spacer()
                    Text(entry.stamp.modified.formatted(date: .numeric, time: .omitted)).foregroundStyle(.secondary)
                    Text(bytes(entry.size)).monospacedDigit()
                    Button("Finder") { reveal(entry.url) }
                }
            }
            HStack {
                Button { page -= 1 } label: { Image(systemName: "chevron.left") }.disabled(page == 0)
                Text("\(page + 1) / \(pages)")
                Button { page += 1 } label: { Image(systemName: "chevron.right") }.disabled(page + 1 >= pages)
                Spacer()
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Button(tr("Применить выбор", "Apply selection")) {
                    state.choose(group, on: !ids.isEmpty, ids: ids)
                    dismiss()
                }.disabled(!editable).keyboardShortcut(.defaultAction)
            }
        }.padding(20).frame(width: 710, height: 515)
            .onAppear {
                if state.selected.contains(group.id) { ids = state.choices[group.id] ?? Set(group.files.map(\.id)) }
            }
    }
}

private struct DiskMemory: View {
    let model: Workspace
    @Environment(\.dismiss) private var dismiss
    @ViewState private var running: [Running] = []
    @ViewState private var selected = Set<pid_t>()
    @ViewState private var status = ""

    private struct Running: Identifiable {
        let app: NSRunningApplication
        let memory: Int64
        var id: pid_t { app.processIdentifier }
        var name: String { app.localizedName ?? app.bundleIdentifier ?? "\(id)" }
    }

    private func refresh() {
        selected.removeAll()
        running = NSWorkspace.shared.runningApplications.compactMap { app in
            guard app.activationPolicy == .regular, app.processIdentifier != getpid(),
                  app.bundleIdentifier != "com.apple.finder", !app.isTerminated else { return nil }
            var info = proc_taskinfo()
            let size = MemoryLayout.size(ofValue: info)
            let read = proc_pidinfo(app.processIdentifier, PROC_PIDTASKINFO, 0, &info, Int32(size))
            return Running(app: app, memory: read == size ? Int64(info.pti_resident_size) : 0)
        }.sorted { $0.memory > $1.memory }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(tr("Оперативная память", "Memory")).font(.title2.bold())
            Text(tr("Показана резидентная память основного процесса. Выбранные программы получат обычный запрос на выход и смогут предложить сохранить документы.",
                    "Shows resident memory for the main process. Selected apps receive a normal Quit request and may prompt to save documents."))
                .foregroundStyle(.secondary)
            List(running) { item in
                HStack {
                    Toggle(item.name, isOn: Binding(get: { selected.contains(item.id) }, set: { on in
                        if on { selected.insert(item.id) } else { selected.remove(item.id) }
                    }))
                    Spacer()
                    Text(item.memory > 0 ? ByteCountFormatter.string(fromByteCount: item.memory, countStyle: .memory) : "—")
                }.padding(.vertical, 4)
            }
            if !status.isEmpty { Text(status).foregroundStyle(.secondary) }
            HStack {
                Button(tr("Обновить", "Refresh")) { refresh() }
                Button(tr("Мониторинг системы", "Activity Monitor")) {
                    NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/Utilities/Activity Monitor.app"))
                }
                Spacer()
                Button(tr("Закрыть", "Close")) { dismiss() }.keyboardShortcut(.cancelAction)
                Button(tr("Запросить выход…", "Request Quit…")) {
                    let apps = running.filter { selected.contains($0.id) && !$0.app.isTerminated }
                    guard !apps.isEmpty, model.confirm(tr("Запросить выход из программ?", "Ask these apps to quit?"),
                                                       apps.map(\.name).joined(separator: "\n"),
                                                       tr("Запросить выход", "Request Quit")) else { return }
                    let sent = apps.filter { $0.app.terminate() }.count
                    status = tr("Принято запросов на выход", "Quit requests accepted") + " · \(sent) / \(apps.count)"
                    model.log(status)
                    refresh()
                }.disabled(selected.isEmpty)
            }
        }.padding(20).frame(width: 630, height: 480).onAppear { refresh() }
    }
}
