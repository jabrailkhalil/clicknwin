import Foundation

/// These are Finder's default view options. Finder may also remember overrides
/// for individual folders. No Apple event is sent when the settings page opens.
struct FinderPreviews: Codable, Equatable, Sendable {
    let icons: Bool
    let list: Bool
    let columns: Bool

    static let shown = Self(icons: true, list: true, columns: true)
    static let hidden = Self(icons: false, list: false, columns: false)
    static var title: String { tr("Эскизы файлов в Finder", "Finder icon previews") }

    var summary: String {
        let names = [tr("Значки", "Icons"), tr("Список", "List"), tr("Колонки", "Columns")]
        return zip(names, flags).map { $0 + " " + ($1 ? tr("Вкл.", "On") : tr("Выкл.", "Off")) }
            .joined(separator: "  ·  ")
    }

    private var flags: [Bool] { [icons, list, columns] }
    var arguments: [String] { flags.map { $0 ? "1" : "0" } }

    static func parse(_ output: String) throws -> Self {
        let parts = output.split(separator: "\t", omittingEmptySubsequences: false)
        guard parts.count == 3, parts.allSatisfy({ $0 == "true" || $0 == "false" }) else {
            throw ToolError(tr("Finder не вернул параметры эскизов для всех трёх видов.",
                               "Finder did not return preview settings for all three views."))
        }
        return Self(icons: parts[0] == "true", list: parts[1] == "true", columns: parts[2] == "true")
    }

    /// The fixed script writes in icon, list, column order. Only roll back a
    /// matching partial update, never unrelated changes made outside the app.
    func isPartialUpdate(from before: Self, to target: Self) -> Bool {
        (1...3).contains { count in
            flags == Array(target.flags.prefix(count)) + Array(before.flags.dropFirst(count))
        }
    }
}

struct FinderPreviewService: Sendable {
    typealias Command = @Sendable ([String]) async throws -> String
    private let command: Command

    init(command: @escaping Command = { arguments in
        try await MacCommand.run("/usr/bin/osascript", arguments, limit: 8192).checked()
    }) {
        self.command = command
    }

    static let readScript = """
    tell application "/System/Library/CoreServices/Finder.app"
        set iconFlag to shows icon preview of icon view options of Finder preferences
        set listFlag to shows icon preview of list view options of Finder preferences
        set columnFlag to shows icon preview of column view options of Finder preferences
        return (iconFlag as text) & tab & (listFlag as text) & tab & (columnFlag as text)
    end tell
    """

    static let writeScript = """
    on run argv
        if (count of argv) is not 6 then error "Invalid preview flags"
        repeat with token in argv
            if (contents of token) is not in {"0", "1"} then error "Invalid preview flag"
        end repeat
        set oldIcons to (item 1 of argv is "1")
        set oldList to (item 2 of argv is "1")
        set oldColumns to (item 3 of argv is "1")
        set newIcons to (item 4 of argv is "1")
        set newList to (item 5 of argv is "1")
        set newColumns to (item 6 of argv is "1")
        tell application "/System/Library/CoreServices/Finder.app"
            if (shows icon preview of icon view options of Finder preferences) is not oldIcons then return "changed"
            if (shows icon preview of list view options of Finder preferences) is not oldList then return "changed"
            if (shows icon preview of column view options of Finder preferences) is not oldColumns then return "changed"
            if newIcons is not oldIcons then set shows icon preview of icon view options of Finder preferences to newIcons
            if newList is not oldList then set shows icon preview of list view options of Finder preferences to newList
            if newColumns is not oldColumns then set shows icon preview of column view options of Finder preferences to newColumns
        end tell
        return "written"
    end run
    """

    private func request(_ arguments: [String]) async throws -> String {
        do { return try await command(arguments) }
        catch {
            throw ToolError(tr("Finder недоступен. Проверьте разрешение на управление Finder в «Конфиденциальность и защита» → «Автоматизация».",
                               "Finder is unavailable. Check permission to control Finder in Privacy & Security → Automation.") +
                "\n" + error.localizedDescription)
        }
    }

    func read() async throws -> FinderPreviews {
        try await FinderPreviews.parse(request(["-e", Self.readScript]))
    }

    private func write(from before: FinderPreviews, to target: FinderPreviews) async throws {
        let response = try await request(["-e", Self.writeScript] + before.arguments + target.arguments)
        if response == "changed" { throw SettingsError.changed(FinderPreviews.title) }
        guard response == "written", try await read() == target else { throw SettingsError.save(FinderPreviews.title) }
    }

    @discardableResult
    func apply(from before: FinderPreviews, to target: FinderPreviews, storage: SettingsStorage) async throws -> URL? {
        guard before != target else { return nil }
        guard try await read() == before else { throw SettingsError.changed(FinderPreviews.title) }
        let backup = try storage.checkpoint(SettingsProfile(finderPreviews: before))
        do {
            try await write(from: before, to: target)
            return backup
        } catch SettingsError.changed(let name) {
            // The script rejected a stale value before writing any property.
            throw SettingsError.changed(name)
        } catch {
            let cause = error
            do {
                let current = try await read()
                if current != before {
                    guard current.isPartialUpdate(from: before, to: target) else { throw SettingsError.changed(FinderPreviews.title) }
                    try await write(from: current, to: before)
                }
            } catch {
                throw SettingsError.rollback(backup.lastPathComponent + "\n" + cause.localizedDescription + "\n" + error.localizedDescription)
            }
            throw cause
        }
    }
}

enum FinderViewOption: String, CaseIterable, Identifiable, Codable, Sendable {
    case newTabs, itemInfo, folderSizes, relativeDates, columnIcons, previewColumn

    var id: String { rawValue }
    var title: String {
        switch self {
        case .newTabs: tr("Открывать папки во вкладках", "Open folders in tabs")
        case .itemInfo: tr("Значки · сведения об объектах", "Icons · show item info")
        case .folderSizes: tr("Список · вычислять размеры папок", "List · calculate folder sizes")
        case .relativeDates: tr("Список · относительные даты", "List · use relative dates")
        case .columnIcons: tr("Колонки · значки рядом с именами", "Columns · icons next to file names")
        case .previewColumn: tr("Колонки · столбец просмотра", "Columns · show preview column")
        }
    }

    var note: String {
        switch self {
        case .folderSizes:
            tr("В больших папках подсчёт размеров может замедлить Finder.",
               "Calculating sizes in large folders may slow down Finder.")
        case .newTabs:
            tr("Для папок, которые Finder открывает в отдельном окне.",
               "For folders that Finder would open in a separate window.")
        default:
            tr("У отдельных папок могут быть свои настройки.", "Individual folders may use custom settings.")
        }
    }
}

extension FinderPreviewService {
    // All six properties are documented by Finder.sdef. Keep user data out
    // of the script, and let an unsupported property fail in isolation.
    static let optionScript = """
    on run argv
        if (count of argv) is not in {1, 3} then error "Invalid arguments"
        set settingName to item 1 of argv
        if (count of argv) is 3 then
            if (item 2 of argv) is not in {"0", "1"} then error "Invalid previous flag"
            if (item 3 of argv) is not in {"0", "1"} then error "Invalid new flag"
            set oldFlag to (item 2 of argv is "1")
            set newFlag to (item 3 of argv is "1")
        end if
        tell application "/System/Library/CoreServices/Finder.app"
            if settingName is "newTabs" then
                set currentFlag to folders open in new tabs of Finder preferences
            else if settingName is "itemInfo" then
                set currentFlag to shows item info of icon view options of Finder preferences
            else if settingName is "folderSizes" then
                set currentFlag to calculates folder sizes of list view options of Finder preferences
            else if settingName is "relativeDates" then
                set currentFlag to uses relative dates of list view options of Finder preferences
            else if settingName is "columnIcons" then
                set currentFlag to shows icon of column view options of Finder preferences
            else if settingName is "previewColumn" then
                set currentFlag to shows preview column of column view options of Finder preferences
            else
                error "Invalid Finder option"
            end if
            if (count of argv) is 1 then return currentFlag as text
            if currentFlag is not oldFlag then return "changed"
            if settingName is "newTabs" then
                set folders open in new tabs of Finder preferences to newFlag
            else if settingName is "itemInfo" then
                set shows item info of icon view options of Finder preferences to newFlag
            else if settingName is "folderSizes" then
                set calculates folder sizes of list view options of Finder preferences to newFlag
            else if settingName is "relativeDates" then
                set uses relative dates of list view options of Finder preferences to newFlag
            else if settingName is "columnIcons" then
                set shows icon of column view options of Finder preferences to newFlag
            else if settingName is "previewColumn" then
                set shows preview column of column view options of Finder preferences to newFlag
            end if
        end tell
        return "written"
    end run
    """

    func read(_ option: FinderViewOption) async throws -> Bool {
        let response = try await request(["-e", Self.optionScript, option.rawValue])
        guard let value = Bool(response) else { throw SettingsError.unsupported(option.title) }
        return value
    }

    private func write(_ option: FinderViewOption, from before: Bool, to target: Bool) async throws {
        let response = try await request(["-e", Self.optionScript, option.rawValue,
                                          before ? "1" : "0", target ? "1" : "0"])
        if response == "changed" { throw SettingsError.changed(option.title) }
        guard response == "written", try await read(option) == target else { throw SettingsError.save(option.title) }
    }

    func apply(_ option: FinderViewOption, from before: Bool, to target: Bool, storage: SettingsStorage) async throws {
        guard target != before else { return }
        guard try await read(option) == before else { throw SettingsError.changed(option.title) }
        let checkpoint = try storage.checkpoint(option, before: before)
        do {
            try await write(option, from: before, to: target)
        } catch SettingsError.changed(let name) {
            try storage.discard(checkpoint)
            throw SettingsError.changed(name)
        } catch {
            let cause = error
            do {
                if try await read(option) == target {
                    try await write(option, from: target, to: before)
                }
                try storage.discard(checkpoint)
            } catch {
                throw SettingsError.rollback(option.title + "\n" + cause.localizedDescription + "\n" + error.localizedDescription)
            }
            throw cause
        }
    }
}
