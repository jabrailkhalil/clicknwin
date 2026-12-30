import Foundation

struct LoginItem: Identifiable, Hashable, Sendable {
    let name: String
    let path: String
    let hidden: Bool
    var id: String { name + "\t" + path }

    static let listing = """
    tell application "System Events"
        set rows to ""
        repeat with itemRef in every login item
            set loc to path of itemRef
            if loc is not missing value then
                set labelText to name of itemRef as text
                set fields to labelText & (loc as text)
                if fields does not contain tab and fields does not contain linefeed and fields does not contain return then
                    set rows to rows & labelText & tab & (loc as text) & tab & (hidden of itemRef as text) & linefeed
                end if
            end if
        end repeat
        return rows
    end tell
    """

    static let add = """
    on run argv
        set appPath to item 1 of argv
        set flag to (item 2 of argv is "1")
        tell application "System Events" to make login item at end with properties {path:appPath, hidden:flag}
    end run
    """

    static let remove = """
    on run argv
        set appPath to item 1 of argv
        set titleText to item 2 of argv
        set flag to (item 3 of argv is "1")
        tell application "System Events"
            considering case
                repeat with itemRef in every login item
                    if path of itemRef is appPath and name of itemRef is titleText and hidden of itemRef is flag then
                        delete itemRef
                        return
                    end if
                end repeat
            end considering
            error "Login item changed"
        end tell
    end run
    """

    static func parse(_ text: String) -> [LoginItem] {
        var seen = Set<String>()
        return text.split(separator: "\n").compactMap {
            let row = $0.split(separator: "\t", omittingEmptySubsequences: false)
            guard row.count == 3, !row[0].isEmpty, row[1].hasPrefix("/"),
                  row[0].rangeOfCharacter(from: .controlCharacters) == nil,
                  row[1].rangeOfCharacter(from: .controlCharacters) == nil,
                  ["true", "false"].contains(row[2]) else { return nil }
            let item = LoginItem(name: String(row[0]), path: String(row[1]), hidden: row[2] == "true")
            return seen.insert(item.id).inserted ? item : nil
        }
    }

    typealias Command = @Sendable ([String]) async throws -> String
    static let run: Command = { arguments in
        try await MacCommand.run("/usr/bin/osascript", ["-e"] + arguments).checked()
    }

    static func read(using command: Command = run) async throws -> [LoginItem] {
        try await parse(command([listing]))
    }

    enum Change: Sendable {
        case insert(LoginCandidate)
        case remove(LoginItem)
        var item: LoginItem {
            switch self {
            case .insert(let candidate): candidate.item
            case .remove(let item): item
            }
        }
        var adding: Bool {
            if case .insert = self { return true }
            return false
        }
    }

    static func change(_ change: Change, using command: Command = run) async throws -> [LoginItem] {
        let item = change.item
        let before = try await read(using: command)
        guard change.adding ? !before.contains(where: { $0.path == item.path }) : before.contains(item) else {
            throw ToolError(tr("Список изменился. Обнови данные.", "Login items changed. Refresh first."))
        }
        let flag = item.hidden ? "1" : "0"
        switch change {
        case .insert(let candidate):
            try candidate.verify()
            _ = try await command([add, item.path, flag])
        case .remove:
            _ = try await command([remove, item.path, item.name, flag])
        }
        let after = try await read(using: command)
        let actual = after.first { $0.path == item.path }
        guard (actual != nil) == change.adding else {
            throw ToolError(tr("Проверь объекты входа в настройках macOS.", "Verify Login Items in System Settings."))
        }
        if let actual, actual.hidden != item.hidden {
            throw ToolError(tr("Приложение добавлено, но macOS не подтвердила режим запуска. Проверь объекты входа.",
                               "The app was added, but macOS did not confirm the requested visibility. Check Login Items."))
        }
        return after
    }
}

/// A profile only selects an installed app by bundle ID. Bind the preview to
/// the actual directory, Info.plist and executable, then recheck after any
/// permission prompts immediately before asking System Events to add it.
struct LoginCandidate: Identifiable, Equatable, Sendable {
    let item: LoginItem
    let bundleID: String
    var id: String { item.path }
    private let files: [Stamp]

    private struct Stamp: Equatable, Sendable {
        let device: UInt64
        let inode: UInt64
        let size: UInt64
        let modified: Date

        init(_ file: URL, type: FileAttributeType) throws {
            let attributes = try FileManager.default.attributesOfItem(atPath: file.path)
            guard attributes[.type] as? FileAttributeType == type,
                  let dev = attributes[.systemNumber] as? NSNumber, let ino = attributes[.systemFileNumber] as? NSNumber,
                  let length = attributes[.size] as? NSNumber, let date = attributes[.modificationDate] as? Date else {
                throw LoginCandidate.invalid
            }
            device = dev.uint64Value
            inode = ino.uint64Value
            size = length.uint64Value
            modified = date
        }
    }

    private static var invalid: ToolError {
        ToolError(tr("Приложение изменилось или недоступно. Проверь выбор ещё раз.",
                     "The app changed or is unavailable. Review the selection again."))
    }

    init(_ url: URL, hidden: Bool, expectedID: String? = nil) throws {
        guard url.isFileURL, [nil, "", "localhost"].contains(url.host) else { throw Self.invalid }
        let app = url.resolvingSymlinksInPath()
        guard app.pathExtension.lowercased() == "app", app.path.rangeOfCharacter(from: .controlCharacters) == nil,
              try app.resourceValues(forKeys: [.volumeIsLocalKey]).volumeIsLocal == true else { throw Self.invalid }
        let directory = try Stamp(app, type: .typeDirectory)
        let info = app.appendingPathComponent("Contents/Info.plist").resolvingSymlinksInPath()
        guard info.path.hasPrefix(app.path + "/") else { throw Self.invalid }
        let metadata = try Stamp(info, type: .typeRegular)
        guard metadata.size <= 8 * 1024 * 1024,
              let plist = try PropertyListSerialization.propertyList(from: Data(contentsOf: info), format: nil) as? [String: Any],
              let identifier = plist["CFBundleIdentifier"] as? String, LoginProfile.validID(identifier),
              expectedID == nil || identifier == expectedID, identifier != Bundle.main.bundleIdentifier,
              let name = plist["CFBundleExecutable"] as? String, !name.isEmpty, !name.contains("/"),
              name.rangeOfCharacter(from: .controlCharacters) == nil else { throw Self.invalid }
        let executable = app.appendingPathComponent("Contents/MacOS").appendingPathComponent(name).resolvingSymlinksInPath()
        guard executable.path.hasPrefix(app.path + "/"), FileManager.default.isExecutableFile(atPath: executable.path) else {
            throw Self.invalid
        }
        files = [directory, metadata, try Stamp(executable, type: .typeRegular)]
        bundleID = identifier
        item = LoginItem(name: app.deletingPathExtension().lastPathComponent, path: app.path, hidden: hidden)
    }

    func verify() throws {
        guard try Self(URL(fileURLWithPath: item.path), hidden: item.hidden, expectedID: bundleID) == self else {
            throw Self.invalid
        }
    }
}

struct LoginProfile: Codable {
    private static let maxBytes = 131_072
    struct Choice: Codable, Hashable {
        let bundleID: String
        let hidden: Bool
    }
    let version: Int
    let applications: [Choice]

    static func validID(_ value: String) -> Bool {
        (1...240).contains(value.utf8.count) && value.utf8.allSatisfy {
            (65...90).contains($0) || (97...122).contains($0) || (48...57).contains($0) || [45, 46, 95].contains($0)
        }
    }

    static func read(_ url: URL) throws -> LoginProfile {
        guard url.isFileURL,
              let info = try? url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey]),
              info.isRegularFile == true, info.isSymbolicLink != true else { throw CocoaError(.fileReadUnsupportedScheme) }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        return try decode(file.read(upToCount: maxBytes + 1) ?? Data())
    }

    static func decode(_ data: Data) throws -> LoginProfile {
        guard data.count <= maxBytes, let doc = try? PropertyListDecoder().decode(Self.self, from: data),
              doc.version == 1, doc.applications.count <= 256,
              Set(doc.applications.map(\.bundleID)).count == doc.applications.count,
              doc.applications.allSatisfy({ validID($0.bundleID) }) else {
            throw ToolError(tr("Некорректный профиль автозагрузки.", "Invalid startup profile."))
        }
        return doc
    }

    func encode() throws -> Data {
        let encoder = PropertyListEncoder()
        encoder.outputFormat = .xml
        let data = try encoder.encode(self)
        _ = try Self.decode(data)
        return data
    }
}
