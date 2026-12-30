import SwiftUI

enum TimerAction: String, CaseIterable, Identifiable {
    case sleep, restart, shutdown, endAwake
    var id: String { rawValue }
    var title: String {
        switch self {
        case .sleep: tr("Сон", "Sleep")
        case .restart: tr("Перезагрузка", "Restart")
        case .shutdown: tr("Выключение", "Shut down")
        case .endAwake: tr("Не давать Mac уснуть до конца таймера", "Prevent sleep until the timer ends")
        }
    }
}

@MainActor @Observable
final class PowerSession {
    private(set) var deadline: Date?
    private(set) var pending = TimerAction.sleep
    private var timer: Task<Void, Never>?
    private var display: NSObjectProtocol?
    private var timedActivity: NSObjectProtocol?
    var preventDisplaySleep: Bool { display != nil }

    @MainActor
    struct Activities {
        var begin: (ProcessInfo.ActivityOptions, String) -> NSObjectProtocol
        var end: (NSObjectProtocol) -> Void
        static var system: Self {
            Self(begin: { ProcessInfo.processInfo.beginActivity(options: $0, reason: $1) },
                 end: { ProcessInfo.processInfo.endActivity($0) })
        }
    }

    private let activities: Activities
    init(activities: Activities = .system) { self.activities = activities }

    func setDisplay(_ enabled: Bool) {
        guard enabled != preventDisplaySleep else { return }
        if let display { activities.end(display) }
        display = enabled ? activities.begin([.idleDisplaySleepDisabled], "cliknwin display") : nil
    }

    func cancel() {
        timer?.cancel()
        clearDeadline()
    }

    private func clearDeadline() {
        deadline = nil
        timer = nil
        if let timedActivity { activities.end(timedActivity); self.timedActivity = nil }
    }

    func start(_ action: TimerAction, minutes: Int, model: Workspace) {
        let detail = "\(minutes) " + tr("мин.", "min") + "\n" +
            tr("Сохрани работу. Отсчёт начнётся после подтверждения. При выходе из cliknwin или опоздании более чем на минуту действие отменится.",
               "Save your work. The countdown starts after confirmation. Quitting cliknwin or a delay of over a minute cancels the action.")
        guard let date = prepare(action, minutes: minutes, confirm: {
            model.confirm(action.title, detail, tr("Запустить таймер", "Start timer"))
        }) else { return }
        model.log(action.title + " · " + date.formatted())
        timer = Task { [weak model, weak self] in
            do {
                try await Task.sleep(for: .seconds(max(0, date.timeIntervalSinceNow)))
                try Task.checkCancellation()
                guard let self, self.deadline == date else { return }
                self.clearDeadline()
                guard let model else { return }
                if action != .endAwake && -date.timeIntervalSinceNow > 60 {
                    model.log(tr("Просроченный таймер отменён", "Expired timer cancelled")); return
                }
                switch action {
                case .sleep: _ = try await MacCommand.run("/usr/bin/pmset", ["sleepnow"]).checked()
                case .restart, .shutdown:
                    let cmd = action == .restart ? "restart" : "shut down"
                    _ = try await MacCommand.run("/usr/bin/osascript", ["-e", "tell application \"System Events\" to " + cmd]).checked()
                case .endAwake:
                    model.log(tr("Таймер запрета сна завершён.", "Sleep prevention timer finished."))
                    return
                }
                model.log(action.title)
            } catch is CancellationError {} catch { model?.report(error.localizedDescription) }
        }
    }

    /// The timer owns its own assertion independently of the manual system,
    /// display and disk controls. Cancelling never changes those controls.
    func prepare(_ action: TimerAction, minutes: Int, confirm: () -> Bool, now: () -> Date = Date.init) -> Date? {
        guard (1...1440).contains(minutes), confirm() else { return nil }
        cancel()
        let date = now().addingTimeInterval(Double(minutes) * 60)
        if action == .endAwake {
            timedActivity = activities.begin([.idleSystemSleepDisabled], "cliknwin timed wake")
        }
        pending = action
        deadline = date
        return date
    }
}

struct PowerView: View {
    let model: Workspace
    @ViewState private var action = TimerAction.sleep
    @ViewState private var minutes = 30
    @ViewState private var status = ""
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                Toggle(tr("Не давать Mac уснуть при простое", "Prevent idle system sleep"),
                       isOn: Binding(get: { model.awake }, set: { model.setAwake($0) }))
                Toggle(tr("Не выключать экран при простое", "Prevent idle display sleep"),
                       isOn: Binding(get: { model.power.preventDisplaySleep }, set: { model.power.setDisplay($0) }))
                Text(tr("Оба режима действуют до выхода из приложения.", "Both modes last until quit.")).foregroundStyle(.secondary)
                Divider()
                if let date = model.power.deadline {
                    HStack {
                        Text(model.power.pending.title).bold()
                        Text(date, style: .timer).monospacedDigit()
                        Spacer()
                        Button(tr("Отменить таймер", "Cancel timer")) { model.power.cancel() }
                    }.panel()
                } else {
                    Picker(tr("Таймер", "Timer"), selection: $action) {
                        ForEach(TimerAction.allCases) { Text($0.title).tag($0) }
                    }
                    HStack {
                        TextField(tr("Минуты", "Minutes"), value: $minutes, format: .number).frame(width: 80)
                        Stepper(tr("мин.", "min"), value: $minutes, in: 1...1440)
                        Spacer()
                        Button(tr("Запустить…", "Start…")) { model.power.start(action, minutes: minutes, model: model) }
                            .disabled(!(1...1440).contains(minutes)).buttonStyle(.borderedProminent)
                    }
                }
                Divider()
                Text("pmset").font(.headline)
                Text(status).font(.system(.caption, design: .monospaced)).textSelection(.enabled)
            }.frame(maxWidth: .infinity, alignment: .leading).padding(2)
        }
        .task {
            do {
                let current = try await MacCommand.run("/usr/bin/pmset", ["-g","batt"]).checked()
                status = try await current + "\n" + MacCommand.run("/usr/bin/pmset", ["-g", "custom"]).checked()
            } catch { status = error.localizedDescription }
        }
    }
}

struct SystemLinks: View {
    let model: Workspace
    static var links: [(String,String)] {
        [
            (tr("Мониторинг системы", "Activity Monitor"), "/System/Applications/Utilities/Activity Monitor.app"),
            (tr("Цифровой колориметр", "Digital Color Meter"), "/System/Applications/Utilities/Digital Color Meter.app"),
            (tr("Быстрые команды", "Shortcuts"), "/System/Applications/Shortcuts.app"),
            (tr("Календарь", "Calendar"), "/System/Applications/Calendar.app"),
            (tr("Снимок экрана", "Screenshot"), "/System/Applications/Utilities/Screenshot.app"),
            (tr("Дисковая утилита", "Disk Utility"), "/System/Applications/Utilities/Disk Utility.app"),
            (tr("Консоль", "Console"), "/System/Applications/Utilities/Console.app"),
            (tr("Информация о системе", "System Information"), "/System/Applications/Utilities/System Information.app"),
            (tr("Аудио-MIDI", "Audio MIDI Setup"), "/System/Applications/Utilities/Audio MIDI Setup.app"),
            (tr("Общий экран", "Screen Sharing"), "/System/Applications/Utilities/Screen Sharing.app"),
            ("Terminal", "/System/Applications/Utilities/Terminal.app"),
            ("App Store", "/System/Applications/App Store.app"),
            ("Time Machine", "com.apple.Time-Machine-Settings.extension"),
            (tr("Экран блокировки", "Lock Screen"), "com.apple.Lock-Screen-Settings.extension"),
            (tr("Дата и время", "Date & Time"), "com.apple.Date-Time-Settings.extension"),
            (tr("Рабочий стол и Dock", "Desktop & Dock"), "com.apple.Desktop-Settings.extension"),
            (tr("Дисплеи", "Displays"), "com.apple.Displays-Settings.extension"),
            (tr("Обои", "Wallpaper"), "com.apple.Wallpaper-Settings.extension"),
            (tr("Пункт управления", "Control Center"), "com.apple.ControlCenter-Settings.extension"),
            (tr("Клавиатура", "Keyboard"), "com.apple.Keyboard-Settings.extension"),
            ("Spotlight", "com.apple.Spotlight-Settings.extension"),
            (tr("Общий доступ", "Sharing"), "com.apple.Sharing-Settings.extension"),
            (tr("Расширения системы", "System extensions"), "com.apple.SystemExtensions-Settings.extension"),
            (tr("Перенос или сброс", "Transfer or Reset"), "com.apple.Transfer-Reset-Settings.extension"),
            (tr("Принтеры и сканеры", "Printers & Scanners"), "com.apple.Print-Scan-Settings.extension"),
            (tr("Мышь", "Mouse"), "com.apple.Mouse-Settings.extension"),
            (tr("Трекпад", "Trackpad"), "com.apple.Trackpad-Settings.extension"),
            (tr("Универсальный доступ", "Accessibility"), "com.apple.Accessibility-Settings.extension"),
            (tr("Хранилище", "Storage"), "com.apple.settings.Storage"),
            (tr("Уведомления", "Notifications"), "com.apple.Notifications-Settings.extension"),
            (tr("Обновление ПО", "Software Update"), "com.apple.Software-Update-Settings.extension"),
            (tr("Объекты входа", "Login Items"), "com.apple.LoginItems-Settings.extension"),
            (tr("Конфиденциальность и защита", "Privacy & Security"), "com.apple.settings.PrivacySecurity.extension"),
            (tr("Загрузочный диск", "Startup Disk"), "com.apple.Startup-Disk-Settings.extension"),
            (tr("Пользователи и группы", "Users & Groups"), "com.apple.Users-Groups-Settings.extension"),
            (tr("Звук", "Sound"), "com.apple.Sound-Settings.extension"),
            (tr("Язык и регион", "Language & Region"), "com.apple.Localization-Settings.extension"),
            (tr("Батарея", "Battery"), "com.apple.Battery-Settings.extension"),
            ("DNS", "com.apple.Network-Settings.extension"),
            ("hosts", "/etc/hosts")
        ]
    }
    static func open(_ title: String, _ value: String, model: Workspace) {
        if value == "/etc/hosts" { model.showReport(.hosts); return }
        let url = value.hasPrefix("/") ? URL(fileURLWithPath: value) : URL(string: "x-apple.systempreferences:" + value)!
        if !NSWorkspace.shared.open(url) { model.report(tr("Не удалось открыть", "Unable to open") + " · " + title) }
    }

    @ViewState private var filter = ""
    var body: some View {
        TextField(tr("Фильтр", "Filter"), text: $filter).textFieldStyle(.roundedBorder)
        ScrollView {
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 248))], spacing: 10) {
                ForEach(Self.links.filter { filter.isEmpty || $0.0.localizedCaseInsensitiveContains(filter) },
                        id: \.1) { title, value in
                    Button { Self.open(title, value, model: model) } label: {
                        HStack { Text(title); Spacer(); Image(systemName: "arrow.up.right") }.panel().contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
            }.padding(2)
        }
    }
}
