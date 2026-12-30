import Foundation

/// Human-operated controls. The IDs are search aliases, never executable
/// profile commands. Keep unsupported entries in the importer's skipped list.
enum SettingsGuide: String, CaseIterable, Identifiable {
    case recents = "recent-folders"
    case spotlight = "hide-search"
    case input = "hide-lang"
    case widgets = "hide-widgets"
    case stageManager = "stage-manager"
    case stickyKeys = "sticky-hotkey"
    case tips = "hide-tips"

    var id: String { rawValue }
    var group: SettingsGroup {
        switch self {
        case .recents: .finder
        case .spotlight, .input: .dock
        case .widgets, .stageManager: .desktop
        case .stickyKeys: .typing
        case .tips: .windows
        }
    }

    var title: String {
        switch self {
        case .recents: tr("«Недавние» в боковом меню Finder", "Recents in the Finder sidebar")
        case .spotlight: tr("Значок Spotlight в строке меню", "Spotlight icon in the menu bar")
        case .input: tr("Индикатор раскладки", "Input menu")
        case .widgets: tr("Виджеты рабочего стола", "Desktop widgets")
        case .stageManager: tr("Постановщик", "Stage Manager")
        case .stickyKeys: tr("Залипание клавиш по пяти нажатиям Shift", "Press Shift five times for Sticky Keys")
        case .tips: tr("Уведомления приложения «Советы»", "Tips notifications")
        }
    }

    var detail: String {
        switch self {
        case .recents:
            tr("В Finder нажмите ⌘, и выберите «Боковое меню» → «Недавние». Папка новых окон меняется на вкладке «Основные». История сохранится.",
               "In Finder, press ⌘, then choose Sidebar → Recents. Choose a folder for new windows under General. History is preserved.")
        case .spotlight:
            tr("Строка меню или Пункт управления → Spotlight. Можно убрать значок и сохранить сочетание клавиш.",
               "Menu Bar or Control Center → Spotlight. Hiding the icon keeps the keyboard shortcut available.")
        case .input:
            tr("Клавиатура → Ввод текста → Изменить → Показывать меню ввода в строке меню.",
               "Keyboard → Text Input → Edit → Show Input menu in menu bar.")
        case .widgets:
            tr("Рабочий стол и Dock → Виджеты. Видимость на рабочем столе и в Постановщике настраивается отдельно для текущего пользователя.",
               "Desktop & Dock → Widgets. Choose desktop and Stage Manager visibility separately for this user.")
        case .stageManager:
            tr("Рабочий стол и Dock → Постановщик. Здесь же можно скрыть недавние приложения Постановщика.",
               "Desktop & Dock → Stage Manager. You can also hide recent apps in Stage Manager here.")
        case .stickyKeys:
            tr("Универсальный доступ → Клавиатура → ⓘ рядом с «Залипание клавиш» → включение по пяти нажатиям Shift.",
               "Accessibility → Keyboard → ⓘ next to Sticky Keys → Press the Shift key five times to toggle Sticky Keys.")
        case .tips:
            tr("Уведомления → Советы → Допуск уведомлений. Пункт доступен, если приложение есть в списке.",
               "Notifications → Tips → Allow notifications. Available if the app appears in the list.")
        }
    }

    var destination: URL {
        let pane: String
        switch self {
        case .recents: return URL(fileURLWithPath: "/System/Library/CoreServices/Finder.app", isDirectory: true)
        case .spotlight: pane = "ControlCenter"
        case .input: pane = "Keyboard"
        case .widgets, .stageManager: pane = "Desktop"
        case .stickyKeys: pane = "Accessibility"
        case .tips: pane = "Notifications"
        }
        let anchor = self == .stickyKeys ? "?Keyboard" : ""
        return URL(string: "x-apple.systempreferences:com.apple." + pane + "-Settings.extension" + anchor)!
    }

    static func forSkipped(_ choice: String) -> Self? {
        let parts = choice.split(separator: ":", omittingEmptySubsequences: false)
        guard parts.count == 2, ["on", "off"].contains(parts[0]) else { return nil }
        return Self(rawValue: String(parts[1]))
    }
}
