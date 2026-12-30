import SwiftUI

@MainActor @Observable
final class FinderPreviewSession {
    private let service = FinderPreviewService()
    private(set) var current: FinderPreviews?
    private(set) var previous: FinderPreviews?
    private(set) var busy = false
    private(set) var error = ""
    var pending: FinderPreviews?

    func review(_ desired: FinderPreviews) {
        pending = desired
        current = nil
        error = ""
    }

    /// Access to Finder can raise a consent dialog. Only call from a button
    /// the user pressed, never on launch, navigation or profile import.
    func read(_ settings: MacSettingsSession) {
        guard settings.progress.isEmpty, settings.finderOptions.busy == nil, !busy else { return }
        busy = true
        error = ""
        current = nil
        previous = nil
        Task {
            defer { busy = false }
            do {
                current = try await service.read()
                if let file = settings.storage.lastFinderBackup {
                    previous = try SettingsProfile.read(file).finderPreviews
                }
            } catch { self.error = error.localizedDescription }
        }
    }

    func apply(_ desired: FinderPreviews, settings: MacSettingsSession, model: Workspace) {
        guard let before = current, before != desired, !busy, settings.finderOptions.busy == nil, settings.progress.isEmpty else { return }
        let detail = before.summary + "\n→ " + desired.summary + "\n\n" +
            tr("Прежние значения сохранятся в резервных копиях. Папки с собственными параметрами могут выглядеть иначе.",
               "The previous values will be backed up. Folders with custom settings may look different.")
        guard model.confirm(FinderPreviews.title, detail, tr("Применить", "Apply")) else { return }
        busy = true
        error = ""
        settings.progress = FinderPreviews.title
        Task {
            defer {
                settings.backups = settings.storage.backups
                settings.progress = ""
                busy = false
            }
            do {
                let file = try await service.apply(from: before, to: desired, storage: settings.storage)
                previous = before
                current = desired
                pending = nil
                if let file {
                    settings.backupNotice = tr("Резервная копия сохранена", "Backup saved") + " · " +
                        SettingsStorage.date(file).formatted()
                }
                model.log(FinderPreviews.title + " · " + before.summary + " → " + desired.summary)
            } catch {
                current = nil
                self.error = error.localizedDescription
                model.log(self.error)
            }
        }
    }
}

struct SettingsFinderPanel: View {
    let model: Workspace
    let session: MacSettingsSession

    var body: some View {
        let finder = session.finder
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Label(FinderPreviews.title, systemImage: "photo.on.rectangle").font(.headline)
                Spacer()
                if finder.busy { ProgressView().controlSize(.small) }
                Button(tr("Считать из Finder", "Read from Finder")) { finder.read(session) }
                    .disabled(finder.busy || session.finderOptions.busy != nil || !session.progress.isEmpty)
            }
            Text(tr("Значения по умолчанию для значков, списка и колонок. У отдельных папок могут быть свои настройки. macOS может запросить доступ к Finder.",
                    "Defaults for icon, list and column views. Individual folders may use custom settings. macOS may request access to Finder."))
                .foregroundStyle(.secondary).font(.callout)
            if let desired = finder.pending {
                HStack {
                    Text(tr("Из профиля", "From profile") + " · " + desired.summary).bold()
                    Spacer()
                    Button(tr("Отмена", "Cancel")) { finder.pending = nil }.disabled(finder.busy)
                }
            }
            if let current = finder.current {
                Text(tr("Сейчас", "Current") + " · " + current.summary)
                HStack {
                    if let desired = finder.pending {
                        if desired == current {
                            Label(tr("Без изменений", "Unchanged"), systemImage: "checkmark.circle")
                        } else {
                            Button(tr("Применить из профиля…", "Apply from profile…")) {
                                finder.apply(desired, settings: session, model: model)
                            }.buttonStyle(.borderedProminent)
                        }
                    } else {
                        Button(tr("Показать эскизы…", "Show previews…")) {
                            finder.apply(.shown, settings: session, model: model)
                        }.disabled(current == .shown)
                        Button(tr("Только значки…", "Icons only…")) {
                            finder.apply(.hidden, settings: session, model: model)
                        }.disabled(current == .hidden)
                        Spacer()
                        if let previous = finder.previous, previous != current {
                            Button(tr("Вернуть прежние…", "Restore previous…")) {
                                finder.apply(previous, settings: session, model: model)
                            }.help(previous.summary)
                        }
                    }
                }.disabled(finder.busy || session.finderOptions.busy != nil || !session.progress.isEmpty)
            }
            if !finder.error.isEmpty {
                Text(finder.error).foregroundStyle(.red).textSelection(.enabled).font(.callout)
                Link(tr("Автоматизация", "Automation"),
                     destination: URL(string: "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_Automation")!)
            }
        }.panel()
    }
}

@MainActor @Observable
final class FinderOptionSession {
    private let service = FinderPreviewService()
    private(set) var current = [FinderViewOption: Bool]()
    private(set) var previous = [FinderViewOption: Bool]()
    private(set) var busy: FinderViewOption?
    private(set) var error = ""

    func label(_ value: Bool) -> String { value ? tr("Вкл.", "On") : tr("Выкл.", "Off") }

    func read(_ option: FinderViewOption, settings: MacSettingsSession) {
        guard busy == nil, !settings.finder.busy, settings.progress.isEmpty else { return }
        busy = option
        current[option] = nil
        previous[option] = nil
        error = ""
        Task {
            defer { busy = nil }
            do {
                previous[option] = try settings.storage.previous(option)
                current[option] = try await service.read(option)
            } catch { self.error = option.title + "\n" + error.localizedDescription }
        }
    }

    func toggle(_ option: FinderViewOption, settings: MacSettingsSession, model: Workspace) {
        guard let before = current[option], busy == nil, !settings.finder.busy, settings.progress.isEmpty else { return }
        let target = !before
        let details = label(before) + " → " + label(target) + "\n\n" + option.note + "\n" +
            tr("Предыдущее значение можно вернуть здесь после перезапуска.",
               "You can restore the previous value here, even after relaunching.")
        guard model.confirm(option.title, details, tr("Применить", "Apply")) else { return }
        busy = option
        error = ""
        settings.progress = option.title
        Task {
            defer {
                settings.progress = ""
                busy = nil
            }
            do {
                try await service.apply(option, from: before, to: target, storage: settings.storage)
                previous[option] = before
                current[option] = target
                model.log(option.title + " · " + label(before) + " → " + label(target))
            } catch {
                current[option] = nil
                self.error = option.title + "\n" + error.localizedDescription
                model.log(self.error)
            }
        }
    }
}

struct SettingsFinderOptions: View {
    let model: Workspace
    let session: MacSettingsSession
    let options: [FinderViewOption]
    @ViewState private var expanded = false

    var body: some View {
        let state = session.finderOptions
        VStack(alignment: .leading, spacing: 8) {
            if session.search.isEmpty {
                DisclosureGroup(isExpanded: $expanded) {
                    rows(state)
                } label: {
                    Label(tr("Вкладки и режимы просмотра Finder", "Finder tabs and views"),
                          systemImage: "rectangle.split.3x1").font(.headline)
                }
            } else {
                rows(state)
            }
            if !state.error.isEmpty {
                Text(state.error).foregroundStyle(.red).textSelection(.enabled).font(.callout)
            }
        }.panel()
    }

    private func rows(_ state: FinderOptionSession) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(tr("Чтение выбранного параметра может потребовать доступа к Finder. Изменения подтверждаются отдельно.",
                    "Reading the selected setting may require access to Finder. Each change needs separate confirmation."))
                .foregroundStyle(.secondary).font(.callout)
            ForEach(options) { option in
                HStack {
                    Text(option.title)
                    Spacer()
                    if state.busy == option { ProgressView().controlSize(.small) }
                    if let current = state.current[option] {
                        Text(state.label(current)).foregroundStyle(.secondary)
                        Button { state.read(option, settings: session) } label: {
                            Label(tr("Считать из Finder", "Read from Finder"), systemImage: "arrow.clockwise")
                                .labelStyle(.iconOnly)
                        }
                        Button {
                            state.toggle(option, settings: session, model: model)
                        } label: {
                            if state.previous[option] == !current {
                                Text(tr("Вернуть", "Restore") + " · " + state.label(!current) + "…")
                            } else {
                                Text(current ? tr("Выключить…", "Turn off…") : tr("Включить…", "Turn on…"))
                            }
                        }
                    } else {
                        Button(tr("Считать из Finder", "Read from Finder")) { state.read(option, settings: session) }
                    }
                }
                if option != options.last { Divider() }
            }
        }
        .padding(.top, 6)
        .disabled(state.busy != nil || session.finder.busy || session.finderOptions.busy != nil || !session.progress.isEmpty)
    }
}
