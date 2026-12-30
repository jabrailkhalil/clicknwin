import SwiftUI

private extension Cache.Frequency {
    var title: String {
        switch self {
        case .off: tr("Выключено", "Off")
        case .daily: tr("Раз в сутки", "Daily")
        case .weekly: tr("Раз в неделю", "Weekly")
        case .monthly: tr("Раз в 30 дней", "Every 30 days")
        }
    }
}

private extension Cache.Profile {
    var summary: String {
        ids.sorted().map { id in
            id.components(separatedBy: "/").dropFirst().joined(separator: " · ")
        }.joined(separator: ", ")
    }
}

extension DiskCleanupState {
    var eligible: Set<String> {
        Cache.Profile.eligible(review, selected: selected, choices: choices, excluded: excluded)
    }

    private static func persist(_ profile: Cache.Profile) {
        if profile.ids.isEmpty {
            AppPreferences.standard.removeObject(forKey: Cache.Profile.key)
        } else if let encoded = try? JSONEncoder().encode(profile) {
            AppPreferences.standard.set(encoded, forKey: Cache.Profile.key)
        }
    }

    func startSchedule(_ model: Workspace) {
        schedule.start(idle: { [weak self, weak model] in
            guard let self, let model else { return false }
            return !self.busy && !model.scanning && !model.installing && !model.diskSession.busy
                && !model.diskSession.refresh.scanning && model.tools.conversion == nil
        }, scan: { [weak self] profile in
            guard let self else { throw CancellationError() }
            let running = Self.running()
            let excluded = self.excluded
            let scan = Task.detached(priority: .background) {
                let review = try Cache.inspect(downloads: false, running: running, profile: profile, excluded: excluded) { _ in }
                try Task.checkCancellation()
                return Cache.Offer(review, excluding: excluded)
            }
            return try await withTaskCancellationHandler { try await scan.value } onCancel: { scan.cancel() }
        }, persist: { profile in Self.persist(profile) })
    }

    func pauseScheduledScan(_ model: Workspace) {
        guard schedule.running else { return }
        schedule.replace(schedule.profile)
        startSchedule(model)
    }

    private func replaceProfile(_ profile: Cache.Profile, _ model: Workspace) {
        schedule.replace(profile)
        Self.persist(profile)
        startSchedule(model)
    }

    func saveProfile(_ model: Workspace) {
        guard !busy, !eligible.isEmpty else { return }
        let profile = Cache.Profile(ids: eligible, age: reviewProfile?.age ?? age)
        let summary = profile.summary + "\n\n" + tr("Возраст в днях", "Minimum age in days") + " · \(profile.age.rawValue)\n"
            + tr("Сохранятся только целиком отмеченные известные кэши. Файлы и пути не сохраняются. Расписание нового профиля выключено.",
                 "Only fully selected known caches will be saved. No files or paths are stored. Scheduling will be off for the new profile.")
        guard model.confirm(schedule.profile.ids.isEmpty ? tr("Сохранить профиль?", "Save profile?") :
                            tr("Заменить профиль?", "Replace profile?"), summary, tr("Сохранить", "Save")),
              !busy, eligible == profile.ids else { return }
        replaceProfile(profile, model)
    }

    func deleteProfile(_ model: Workspace) {
        let detail = tr("Профиль и расписание будут удалены. Файлы останутся на месте.",
                        "The profile and schedule will be removed. Your files will stay in place.")
        guard model.confirm(tr("Удалить профиль?", "Delete profile?"), detail, tr("Удалить", "Delete")) else { return }
        replaceProfile(.empty, model)
    }

    func changeSchedule(_ frequency: Cache.Frequency, _ model: Workspace) {
        let profile = schedule.profile
        guard !profile.ids.isEmpty, frequency != profile.frequency else { return }
        if frequency != .off {
            let detail = profile.summary + "\n\n" + frequency.title + " · \(profile.age.rawValue) " + tr("дн.", "days") + "\n"
                + tr("Пока приложение работает, оно проверит сохранённые кэши и предложит просмотр. Если срок прошёл, проверка начнётся при следующем запуске. Файлы не перемещаются автоматически.",
                     "While open, the app checks saved caches and offers a review. An overdue check runs next time the app opens. Files never move automatically.")
            guard model.confirm(tr("Включить проверку по расписанию?", "Schedule cache reviews?"), detail,
                                tr("Включить", "Enable")), profile.ids == schedule.profile.ids else { return }
        }
        replaceProfile(profile.rescheduled(frequency), model)
    }

    func inspectProfile(_ model: Workspace) {
        let profile = schedule.profile
        guard !busy, !profile.ids.isEmpty else { return }
        if !selected.isEmpty {
            guard model.confirm(tr("Проверить профиль заново?", "Rescan this profile?"),
                                tr("Текущие отметки будут сброшены. Файлы останутся на месте.",
                                   "This clears the current selection. Files stay in place."),
                                tr("Проверить", "Scan")), !busy else { return }
        }
        reset(downloads: false)
        inspect(model, using: profile)
    }
}

struct DiskCleanupReviewLink: View {
    let model: Workspace

    var body: some View {
        if let offer = model.diskSession.cleanup.schedule.pending {
            Button(tr("Проверка кэшей", "Cache review") + " · " + offer.summary) {
                model.page = .clean
                model.showMain()
            }
        }
    }
}

private extension Cache.Offer {
    var summary: String {
        if failed { return tr("Повторить проверку", "Retry scan") }
        if partial { return tr("Достигнут лимит", "Scan limit reached") }
        return "\(files.formatted()) · " + bytesLabel +
            (skipped > 0 ? " · " + tr("Пропущено", "Skipped") + " \(skipped.formatted())" : "")
    }

    private var bytesLabel: String { ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file) }
}

struct DiskCleanupProfileMenu: View {
    let model: Workspace
    private var state: DiskCleanupState { model.diskSession.cleanup }

    var body: some View {
        let profile = state.schedule.profile
        return Menu {
            if !profile.ids.isEmpty {
                Button(tr("Проверить по профилю", "Scan using profile")) { state.inspectProfile(model) }
                    .disabled(state.busy)
                Menu(tr("Расписание", "Schedule") + " · " + profile.frequency.title) {
                    ForEach(Cache.Frequency.allCases, id: \.self) { frequency in
                        Button(frequency.title) { state.changeSchedule(frequency, model) }
                            .disabled(frequency == profile.frequency)
                    }
                }
                if let date = profile.next {
                    Text(tr("Следующая проверка", "Next check") + " · " + date.formatted(date: .abbreviated, time: .shortened))
                }
                Divider()
            }
            Button(tr("Сохранить выбор в профиль…", "Save selection as profile…")) { state.saveProfile(model) }
                .disabled(state.busy || state.eligible.isEmpty)
            if !profile.ids.isEmpty {
                Button(tr("Удалить профиль…", "Delete profile…"), role: .destructive) { state.deleteProfile(model) }
            }
        } label: {
            Label(tr("Профиль", "Profile") + (profile.ids.isEmpty ? "" : " · \(profile.ids.count)"),
                  systemImage: "list.bullet.clipboard")
        }.fixedSize()
        .help(profile.ids.isEmpty ?
              tr("Отметь целиком известные кэши приложений или пакетов, чтобы сохранить профиль.",
                 "Select whole known app or package caches to save a profile.") : profile.summary)
    }
}

struct DiskCleanupStatus: View {
    let model: Workspace
    private var state: DiskCleanupState { model.diskSession.cleanup }

    var body: some View {
        let schedule = state.schedule
        VStack(alignment: .leading, spacing: 6) {
            if state.downloads {
                Text(tr("Выбери отдельные файлы. Содержимое вложенных папок не сканируется.",
                        "Select individual files. Subfolders are not scanned."))
            } else {
                HStack {
                    Text(scanSummary)
                    Spacer()
                    if schedule.running {
                        ProgressView().controlSize(.small)
                        Text(tr("Проверка по расписанию…", "Scheduled scan…"))
                    } else if let date = schedule.profile.next {
                        Text(tr("Проверка", "Scan") + " · " + date.formatted(date: .abbreviated, time: .shortened))
                    }
                }
            }
            if let offer = schedule.pending {
                HStack {
                    Image(systemName: "calendar.badge.clock")
                    Text(offer.date.formatted(date: .abbreviated, time: .shortened) + " · " + offer.summary)
                        .lineLimit(1).help(offer.summary)
                    Spacer()
                    Button(tr("Проверить по профилю", "Scan using profile")) { state.inspectProfile(model) }
                        .disabled(state.busy)
                    Button { schedule.dismiss() } label: { Image(systemName: "xmark.circle") }
                        .buttonStyle(.plain).help(tr("Скрыть", "Dismiss"))
                }
            }
        }.font(.callout).foregroundStyle(.secondary)
    }

    private var scanSummary: String {
        let days = (state.reviewProfile?.age ?? state.age).rawValue
        let age = tr("Старше", "Older than") + " \(days) " + tr("дн.", "days")
        if state.reviewProfile != nil { return tr("Профиль", "Profile") + " · " + age }
        var labels = [age]
        if state.diagnostics { labels.append(tr("Диагностика", "Diagnostics")) }
        if state.edge { labels.append("Edge") }
        if labels.count == 1 { labels.append(tr("Закрой приложения перед очисткой.", "Quit apps before cleanup.")) }
        return labels.joined(separator: " · ")
    }
}

struct DiskCleanupSettings: View {
    let model: Workspace
    private var state: DiskCleanupState { model.diskSession.cleanup }
    @Environment(\.dismiss) private var dismiss
    @ViewState private var age: Cache.Age = .week
    @ViewState private var diagnostics = false
    @ViewState private var edge = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(tr("Параметры проверки", "Scan settings")).font(.title2.bold())
            Picker(tr("Возраст в днях", "Minimum age in days"), selection: $age) {
                ForEach(Cache.Age.allCases, id: \.self) { age in Text("\(age.rawValue)").tag(age) }
            }.pickerStyle(.segmented)
            Text(tr("Дополнительно, только вручную", "Optional, manual review only")).font(.headline)
            Toggle(tr("Отчёты о сбоях и диагностике", "Crash and diagnostic reports"), isOn: $diagnostics)
            Text("~/Library/Logs/DiagnosticReports").font(.caption).foregroundStyle(.secondary)
            Toggle(tr("Старые установщики Microsoft Edge", "Old Microsoft Edge installers"), isOn: $edge)
            Text(tr("Только версионные DMG и PKG в кэшах EdgeUpdater и Homebrew.",
                    "Only versioned DMGs and PKGs in the EdgeUpdater and Homebrew caches."))
                .font(.caption).foregroundStyle(.secondary)
            Text(tr("Эти параметры действуют до выхода. Для повторной проверки сохрани отмеченные кэши и возраст в меню профиля. Отчёты и установщики в профиль не входят.",
                    "These settings last until quit. Use the profile menu to save selected caches and age for later. Reports and installers are excluded from profiles."))
                .fixedSize(horizontal: false, vertical: true).foregroundStyle(.secondary)
            Divider()
            HStack {
                Spacer()
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Button(tr("Применить и проверить", "Apply and scan")) {
                    if !state.selected.isEmpty {
                        guard model.confirm(tr("Начать новую проверку?", "Start a new scan?"),
                                            tr("Текущие отметки будут сброшены. Файлы останутся на месте.",
                                               "This clears the current selection. Files stay in place."),
                                            tr("Проверить", "Scan")) else { return }
                    }
                    guard !state.busy else { return }
                    state.age = age
                    state.diagnostics = diagnostics
                    state.edge = edge
                    dismiss()
                    state.inspect(model)
                }.keyboardShortcut(.defaultAction).disabled(state.busy)
            }
        }.padding(20).frame(width: 520).onAppear {
            age = state.age
            diagnostics = state.diagnostics
            edge = state.edge
        }
    }
}
