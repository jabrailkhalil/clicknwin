import Foundation

enum MissionControlLauncher {
    static let key = "showMissionControlButton"
    static let application = URL(fileURLWithPath: "/System/Applications/Mission Control.app", isDirectory: true)
    static var available: Bool {
        guard let bundle = Bundle(url: application), bundle.bundleIdentifier == "com.apple.exposelauncher",
              let executable = bundle.executableURL else { return false }
        return FileManager.default.isExecutableFile(atPath: executable.path)
    }
}

/// The only domains and keys accepted by the settings editor and profile reader.
/// Values are symbolic. A missing key is distinct from an explicit false value.
enum SettingsDomain: String, Sendable {
    case finder = "com.apple.finder"
    case dock = "com.apple.dock"
    case clock = "com.apple.menuextra.clock"
    case global = "NSGlobalDomain"
    case local = "ClicknWin"

    var domain: String {
        switch self {
        case .global: return kCFPreferencesAnyApplication as String
        case .local: return Bundle.main.bundleIdentifier ?? "dev.clickn.clicknwin.mac"
        default: return rawValue
        }
    }

    var name: String {
        switch self {
        case .finder: "Finder"
        case .dock: "Dock"
        case .clock: tr("Часы", "Clock")
        case .global: "macOS"
        case .local: "Click’n’Win"
        }
    }
}

enum SettingsGroup: String, CaseIterable, Identifiable, Sendable {
    case icons, finder, desktop, dock, theme, clock, pointer, typing, saving, windows

    var id: String { rawValue }
    var tab: Self {
        switch self {
        case .theme: .desktop
        case .clock: .dock
        default: self
        }
    }

    var symbol: String {
        switch self {
        case .icons: "square.grid.2x2"
        case .finder: "folder"
        case .dock: "dock.rectangle"
        case .desktop: "desktopcomputer"
        case .pointer: "computermouse"
        case .theme: "paintpalette"
        case .clock: "clock"
        case .typing: "keyboard"
        case .saving: "doc"
        case .windows: "rectangle.3.group"
        }
    }

    var title: String {
        switch self {
        case .icons: tr("Значки", "Icons")
        case .pointer: tr("Курсор", "Pointer")
        case .finder: "Finder"
        case .desktop: tr("Рабочий стол", "Desktop")
        case .dock: "Dock"
        case .theme: tr("Тема и цвет", "Theme and color")
        case .clock: tr("Часы", "Clock")
        case .typing: tr("Набор текста", "Typing")
        case .saving: tr("Файлы и печать", "Files and printing")
        case .windows: tr("Окна и Spaces", "Windows and Spaces")
        }
    }
}

struct MacSetting: Identifiable, Sendable {
    static let inherited = "default"

    struct Choice: Sendable, Identifiable {
        let id: String
        let label: String
        init(_ value: String, _ label: String) { self.id = value; self.label = label }
    }

    enum Kind: Sendable {
        case flag
        case number(ClosedRange<Int>)
        case fraction(ClosedRange<Int>, steps: Int)
        case highlight
        case numericList([Choice])
        case textList([Choice])

        var choices: [Choice] {
            switch self {
            case .flag: [Choice("on", tr("Вкл.", "On")), Choice("off", tr("Выкл.", "Off"))]
            case .number(let range): range.map { Choice(String($0), String($0)) }
            case .fraction(let range, let steps): range.map {
                let value = Double($0) / Double(steps)
                return Choice(String(value), value.formatted())
            }
            case .highlight: HighlightColor.palette.map { Choice($0.raw, $0.label) }
            case .numericList(let items), .textList(let items): items
            }
        }
    }

    let id: String
    let group: SettingsGroup
    let domain: SettingsDomain
    let key: String
    let title: String
    let kind: Kind

    init(_ id: String, _ group: SettingsGroup, _ domain: SettingsDomain, _ key: String,
         _ title: String, _ kind: Kind = .flag) {
        self.id = id
        self.group = group
        self.domain = domain
        self.key = key
        self.title = title
        self.kind = kind
    }

    func accepts(_ value: String) -> Bool {
        if value == Self.inherited { return true }
        switch kind {
        case .highlight: return HighlightColor(value) != nil
        case .number(let range):
            guard let n = Int(value), String(n) == value else { return false }
            return range.contains(n)
        default: return kind.choices.contains { $0.id == value }
        }
    }

    func label(_ value: String) -> String {
        if value == Self.inherited { return tr("По умолчанию", "Default") }
        if case .highlight = kind, let rgb = HighlightColor(value) { return rgb.label }
        return kind.choices.first { $0.id == value }?.label ?? value
    }

    func propertyListValue(_ value: String) throws -> Any? {
        guard accepts(value) else { throw SettingsError.invalid }
        if value == Self.inherited { return nil }
        switch kind {
        case .flag: return value == "on"
        case .numericList, .number:
            guard let n = Int(value) else { throw SettingsError.invalid }
            return n
        case .fraction:
            guard let number = Double(value) else { throw SettingsError.invalid }
            return number
        case .highlight, .textList: return value
        }
    }

    func symbolicValue(_ raw: Any?) throws -> String {
        guard let raw else { return Self.inherited }
        let value: String
        switch (kind, raw) {
        case (.flag, let n as NSNumber) where n == 1 || n == 0:
            value = n.boolValue ? "on" : "off"
        case (.number, let n as NSNumber), (.numericList, let n as NSNumber):
            guard n.doubleValue == Double(n.intValue) else { throw SettingsError.unsupported(title) }
            value = String(n.intValue)
        case (.fraction, let n as NSNumber): value = String(n.doubleValue)
        case (.highlight, let string as String), (.textList, let string as String): value = string
        default: throw SettingsError.unsupported(title)
        }
        guard accepts(value) else { throw SettingsError.unsupported(title) }
        return value
    }

    static var all: [MacSetting] { [
        .init("extensions", .finder, .global, "AppleShowAllExtensions", tr("Показывать расширения файлов", "Show filename extensions")),
        .init("hidden", .finder, .finder, "AppleShowAllFiles", tr("Показывать скрытые файлы", "Show hidden files")),
        .init("path", .finder, .finder, "ShowPathbar", tr("Строка пути", "Path bar")),
        .init("status", .finder, .finder, "ShowStatusBar", tr("Строка состояния", "Status bar")),
        .init("folders-first", .finder, .finder, "_FXSortFoldersFirst", tr("Папки сверху при сортировке по имени", "Keep folders on top when sorting by name")),
        .init("warn-extension", .finder, .finder, "FXEnableExtensionChangeWarning", tr("Предупреждать при смене расширения", "Warn before changing an extension")),
        .init("warn-trash", .finder, .finder, "WarnOnEmptyTrash", tr("Предупреждать перед очисткой Корзины", "Warn before emptying Trash")),
        .init("start-folder", .finder, .finder, "NewWindowTarget", tr("Новое окно Finder", "New Finder window"), .textList([
            .init("PfCm", tr("Компьютер", "Computer")), .init("PfHm", tr("Домой", "Home")),
            .init("PfDe", tr("Рабочий стол", "Desktop")), .init("PfDo", tr("Документы", "Documents")),
            .init("PfAF", tr("Недавние", "Recents"))])),
        .init("search-scope", .finder, .finder, "FXDefaultSearchScope", tr("Область поиска", "Search scope"), .textList([
            .init("SCcf", tr("Текущая папка", "Current folder")), .init("SCev", tr("Этот Mac", "This Mac")),
            .init("SCsp", tr("Как в прошлый раз", "Previous scope"))])),
        .init("view", .finder, .finder, "FXPreferredViewStyle", tr("Вид новых папок", "New folder view"), .textList([
            .init("icnv", tr("Значки", "Icons")), .init("Nlsv", tr("Список", "List")),
            .init("clmv", tr("Колонки", "Columns")), .init("glyv", tr("Галерея", "Gallery"))])),
        .init("desktop-icons", .desktop, .finder, "CreateDesktop", tr("Значки на рабочем столе", "Desktop icons")),
        .init("drives", .desktop, .finder, "ShowHardDrivesOnDesktop", tr("Встроенные диски", "Internal disks")),
        .init("external", .desktop, .finder, "ShowExternalHardDrivesOnDesktop", tr("Внешние диски", "External disks")),
        .init("removable", .desktop, .finder, "ShowRemovableMediaOnDesktop", tr("Съёмные носители", "Removable media")),
        .init("servers", .desktop, .finder, "ShowMountedServersOnDesktop", tr("Подключённые серверы", "Connected servers")),
        .init("dock-side", .dock, .dock, "orientation", tr("Расположение", "Position"), .textList([
            .init("left", tr("Слева", "Left")), .init("bottom", tr("Снизу", "Bottom")), .init("right", tr("Справа", "Right"))])),
        .init("dock-size", .dock, .dock, "tilesize", tr("Размер значков", "Icon size"), .number(16...128)),
        .init("dock-hide", .dock, .dock, "autohide", tr("Автоматически скрывать Dock", "Automatically hide the Dock")),
        .init("dock-zoom", .dock, .dock, "magnification", tr("Увеличение под указателем", "Magnification")),
        .init("dock-zoom-size", .dock, .dock, "largesize", tr("Размер при увеличении", "Magnified size"), .number(16...128)),
        .init("dock-recent", .dock, .dock, "show-recents", tr("Недавние программы", "Recent apps")),
        .init("dock-running", .dock, .dock, "show-process-indicators", tr("Индикаторы открытых программ", "Open app indicators")),
        .init("dock-group", .dock, .dock, "minimize-to-application", tr("Сворачивать окна в значок программы", "Minimize into application icon")),
        .init("dock-effect", .dock, .dock, "mineffect", tr("Эффект сворачивания", "Minimize effect"), .textList([
            .init("genie", tr("Джинн", "Genie")), .init("scale", tr("Простое уменьшение", "Scale"))])),
        .init("local-theme", .theme, .local, "appearance", tr("Тема Click’n’Win", "Click’n’Win theme"), .numericList([
            .init("0", tr("Системная", "System")), .init("1", tr("Светлая", "Light")), .init("2", tr("Тёмная", "Dark"))])),
        .init("system-theme", .theme, .global, "AppleInterfaceStyle", tr("Тёмное оформление macOS", "macOS dark appearance"),
              .textList([.init("Dark", tr("Тёмное", "Dark"))])),
        .init("theme-auto", .theme, .global, "AppleInterfaceStyleSwitchesAutomatically", tr("Менять тему по времени суток", "Automatic appearance")),
        .init("accent", .theme, .global, "AppleAccentColor", tr("Цвет акцента", "Accent color"), .numericList([
            .init("-1", tr("Графит", "Graphite")), .init("0", tr("Красный", "Red")),
            .init("1", tr("Оранжевый", "Orange")), .init("2", tr("Жёлтый", "Yellow")),
            .init("3", tr("Зелёный", "Green")), .init("4", tr("Синий", "Blue")),
            .init("5", tr("Фиолетовый", "Purple")), .init("6", tr("Розовый", "Pink"))])),
        .init("scroll", .theme, .global, "AppleShowScrollBars", tr("Полосы прокрутки", "Scroll bars"), .textList([
            .init("Automatic", tr("Автоматически", "Automatically")), .init("WhenScrolling", tr("При прокрутке", "When scrolling")),
            .init("Always", tr("Всегда", "Always"))])),
        .init("highlight", .theme, .global, "AppleHighlightColor", tr("Цвет выделения", "Highlight color"), .highlight),
        .init("menu-hide", .clock, .global, "_HIHideMenuBar", tr("Скрывать строку меню на рабочем столе", "Hide the menu bar on the desktop")),
        .init("show-tray", .clock, .local, "showTray", tr("Значок Click’n’Win в строке меню", "Click’n’Win in menu bar")),
        .init("mission-control", .dock, .local, MissionControlLauncher.key,
              tr("Кнопка Mission Control в строке меню, пока работает Click’n’Win",
                 "Mission Control button in the menu bar while Click’n’Win runs")),
        .init("mini-pinned", .clock, .local, "miniPinned", tr("Мини-плеер поверх окон", "Keep mini player on top")),
        .init("search-key", .clock, .local, "searchShortcut", tr("Сочетание для поиска файлов", "File search shortcut"), .numericList([
            .init("0", tr("Отключено", "Off")), .init("1", "⌥ Space"), .init("2", "⌃⌥ Space"),
            .init("3", "⌘⇧ Space"), .init("4", "⌃⌥ F"), .init("5", "⌃⌥ S"), .init("6", "⌃⇧ F")])),
        .init("clock-ampm", .clock, .clock, "ShowAMPM", tr("Показывать AM/PM в 12-часовом формате", "Show AM/PM in 12-hour time")),
        .init("natural-scroll", .pointer, .global, "com.apple.swipescrolldirection", tr("Естественная прокрутка", "Natural scrolling")),
        .init("mouse-speed", .pointer, .global, "com.apple.mouse.scaling", tr("Скорость мыши", "Mouse tracking speed"), .fraction(0...24, steps: 8)),
        .init("trackpad-speed", .pointer, .global, "com.apple.trackpad.scaling", tr("Скорость трекпада", "Trackpad tracking speed"), .fraction(0...24, steps: 8)),
        .init("double-click", .pointer, .global, "com.apple.mouse.doubleClickThreshold", tr("Интервал двойного щелчка, с", "Double-click interval, s"), .fraction(2...20, steps: 20)),
        .init("seconds", .clock, .clock, "ShowSeconds", tr("Секунды на часах", "Show seconds")),
        .init("weekday", .clock, .clock, "ShowDayOfWeek", tr("День недели", "Day of week")),
        .init("spelling", .typing, .global, "NSAutomaticSpellingCorrectionEnabled", tr("Автоисправление ошибок", "Correct spelling automatically")),
        .init("capitals", .typing, .global, "NSAutomaticCapitalizationEnabled", tr("Автозаглавные буквы", "Capitalize automatically")),
        .init("quotes", .typing, .global, "NSAutomaticQuoteSubstitutionEnabled", tr("Типографские кавычки", "Smart quotes")),
        .init("dashes", .typing, .global, "NSAutomaticDashSubstitutionEnabled", tr("Заменять дефисы на тире", "Smart dashes")),
        .init("period", .typing, .global, "NSAutomaticPeriodSubstitutionEnabled", tr("Точка двойным пробелом", "Period with double-space")),
        .init("key-repeat", .typing, .global, "KeyRepeat", tr("Повтор клавиш, меньше — быстрее", "Key repeat, lower is faster"), .number(1...120)),
        .init("repeat-delay", .typing, .global, "InitialKeyRepeat", tr("Задержка повтора", "Delay until repeat"), .number(10...120)),
        .init("cloud-save", .saving, .global, "NSDocumentSaveNewDocumentsToCloud", tr("Сохранять новые документы в iCloud", "Default new documents to iCloud")),
        .init("expand-save", .saving, .global, "NSNavPanelExpandedStateForSaveMode", tr("Разворачивать окно сохранения", "Expand Save dialogs")),
        .init("expand-print", .saving, .global, "PMPrintingExpandedStateForPrint", tr("Разворачивать окно печати", "Expand Print dialogs")),
        .init("spaces-reorder", .windows, .dock, "mru-spaces", tr("Переставлять Spaces по частоте использования", "Rearrange Spaces based on recent use")),
        .init("spaces-group", .windows, .dock, "expose-group-apps", tr("Группировать окна в Mission Control", "Group windows in Mission Control")),
        .init("dock-animate", .windows, .dock, "launchanim", tr("Анимация запуска программ", "Animate opening applications")),
        // Changing the app language recreates the root SwiftUI view. Keep it
        // last in the transaction, after all other writes have been verified.
        .init("language", .theme, .local, "language", tr("Язык Click’n’Win", "Click’n’Win language"),
              .textList(MacLanguage.modes.map { Choice($0, MacLanguage.names[$0] ?? tr("Как в системе", "Use system language")) }))
    ] }

    static var byID: [String: MacSetting] { Dictionary(uniqueKeysWithValues: all.map { ($0.id, $0) }) }
}

/// RGB on the Windows SelectionColors.cs palette, stored as a global
/// AppleHighlightColor string. Preserve existing labels for exact rollback.
struct HighlightColor: Sendable {
    let red: Double
    let green: Double
    let blue: Double

    init(red: Double, green: Double, blue: Double) {
        self.red = red
        self.green = green
        self.blue = blue
    }

    init?(_ value: String) {
        let parts = value.split(separator: " ", omittingEmptySubsequences: false)
        guard value.count <= 90, (3...4).contains(parts.count),
              parts.prefix(3).allSatisfy({ part in part.allSatisfy { $0.isASCII && ($0.isNumber || $0 == ".") } }),
              parts.count == 3 || ["Blue","Purple","Pink","Red","Orange","Yellow","Green","Graphite","Other"].contains(String(parts[3])),
              let r = Double(parts[0]), let g = Double(parts[1]), let b = Double(parts[2]),
              [r, g, b].allSatisfy({ (0...1).contains($0) }) else { return nil }
        self.init(red: r, green: g, blue: b)
    }

    private var hex: Int {
        (Int((red * 255).rounded()) << 16) | (Int((green * 255).rounded()) << 8) | Int((blue * 255).rounded())
    }

    var label: String { String(format: "#%06X", hex) }
    var raw: String { String(format: "%.6f %.6f %.6f Other", locale: Locale(identifier: "en_US_POSIX"), red, green, blue) }
    var windowsIndex: Int? { Self.palette.firstIndex { $0.hex == hex } }

    static let palette = [
        0x0078D7, 0x000000, 0x333B48, 0x25407B, 0x116859, 0x6B41A8, 0xA02D54,
        0x313131, 0x505050, 0x686868, 0x808080, 0x989898, 0xB34513, 0x006B7A
    ].map { hex in
        HighlightColor(red: Double((hex >> 16) & 255) / 255, green: Double((hex >> 8) & 255) / 255,
                       blue: Double(hex & 255) / 255)
    }
}

enum SettingsError: LocalizedError {
    case invalid, empty, source, unsupported(String), changed(String), save(String), rollback(String)
    var errorDescription: String? {
        switch self {
        case .invalid: tr("Формат, размер или значения профиля не поддерживаются.", "Unsupported profile format, size or values.")
        case .empty: tr("Выберите хотя бы один параметр или программу.", "Select at least one setting or app.")
        case .source: tr("Укажите публичный HTTPS-адрес файла .json на GitHub.", "Use a public HTTPS URL for a .json file on GitHub.")
        case .unsupported(let key): tr("Параметр недоступен или управляется системой", "Unsupported or managed setting") + " · " + key
        case .changed(let key): tr("Значение изменилось после проверки. Обновите список", "Value changed since review. Refresh the list") + " · " + key
        case .save(let key): tr("Не удалось подтвердить запись", "Could not verify the write") + " · " + key
        case .rollback(let detail): tr("Не всё удалось вернуть. Откройте резервную копию", "Rollback incomplete. Open the backup") + " · " + detail
        }
    }
}
