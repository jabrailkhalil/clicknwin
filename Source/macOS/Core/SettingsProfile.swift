import Foundation

/// Local profiles never contain paths, process arguments, domains or preference keys.
/// v2 and v3 use the symbolic identifiers from SetupSet.cs and Transfer.cs.
struct SettingsProfile: Sendable {
    static let maxBytes = 262_144
    var values: [String: String] = [:]
    var programs: [String] = []
    var skipped: [String] = []
    // A Finder change always opens a separate opt-in review. Never pass it
    // through the automatic CFPreferences snapshot or transaction.
    var finderPreviews: FinderPreviews?

    private struct Entry: Codable {
        let id: String
        let value: String
    }
    private struct Document: Codable {
        let clicknwin: Int
        var platform: String?
        var settings: [String]?
        var choices: [String]?
        var preferences: [Entry]?
        var programs: [String]?
        var finderPreviews: FinderPreviews?
    }

    /// Positive and negative mappings are intentionally asymmetric where desktops differ.
    /// Only exact, reversible values are exported to Windows.
    private static let mappings: [(windows: String, mac: String, on: String, off: String)] = [
        ("extensions", "extensions", "on", "off"),
        ("hidden", "hidden", "on", "off"),
        ("seconds", "seconds", "on", "off"),
        ("taskview", "mission-control", "on", "off"),
        ("pc", "start-folder", "PfCm", "PfHm"),
        ("app-theme", "local-theme", "2", "1"),
        ("shell-theme", "system-theme", "Dark", MacSetting.inherited),
        ("taskbar-separate", "dock-group", "off", "on"),
        // Windows TaskbarAl aligns the buttons inside the taskbar. macOS
        // orientation moves the entire Dock, so preserve it as Mac-only.
        ("taskbar-small", "dock-size", "32", "64")
    ]

    // DesktopShortcuts.cs and SearchKey use different raw values.
    private static let searchKeys = ["0", "4", "5", "2", "6"]

    // Mirror SetupSet.cs / Transfer.cs. Recognized but incompatible Windows
    // options are reported as skipped. Invalid commands are never interpreted.
    private static let setup: Set<String> = [
        "extensions", "pc", "hide-tips", "context-path", "hidden", "quality",
        "app-theme", "shell-theme", "endtask", "seconds", "taskview"
    ]
    private static let tray: Set<String> = [
        "bin", "ear", "monitor", "beam", "translate", "everything", "quicklook", "rgb"
    ]
    private static let apps = tray.subtracting(["everything"]).union(["chrome", "firefox", "edge", "cent"])
    private static let switches = setup.union(tray).union([
        "index", "wheel", "music", "login", "glass", "classic-menu", "menu-sizes", "taskbar-small",
        "taskbar-separate", "taskbar-left", "hide-widgets", "hide-search", "start-suggestions",
        "hide-recommended", "web-search", "ad-id", "diagnostics-basic", "hide-onedrive", "copilot-legacy",
        "audio-ducking", "sticky-hotkey", "finish-setup", "recent-folders", "hide-gallery", "hide-network",
        "shadow", "resume-off", "hide-home", "icons-only", "menu-locked", "menu-dupes"
    ])

    // WindowsTools.Builtins. Removal requests are never executed on macOS.
    private static let removables: Set<String> = [
        "Microsoft.549981C3F5F10", "Clipchamp.Clipchamp", "Microsoft.BingNews",
        "Microsoft.BingWeather", "Microsoft.YourPhone", "Microsoft.PowerAutomateDesktop",
        "Microsoft.Todos", "Microsoft.WindowsTerminal", "Microsoft.GamingApp",
        "Microsoft.Windows.DevHome", "Microsoft.GetHelp", "Microsoft.Getstarted",
        "Microsoft.MicrosoftOfficeHub", "Microsoft.MicrosoftSolitaireCollection", "Microsoft.People",
        "Microsoft.WindowsFeedbackHub", "Microsoft.MicrosoftStickyNotes", "MSTeams",
        "MicrosoftTeams", "Microsoft.OutlookForWindows", "Microsoft.ZuneVideo",
        "Microsoft.ZuneMusic", "Microsoft.WindowsMaps", "Microsoft.WindowsSoundRecorder",
        "Microsoft.MixedReality.Portal", "Microsoft.WindowsAlarms", "Microsoft.BingSearch",
        "Microsoft.Copilot",
    ]

    private static func validWindowsApp(_ kind: String, _ id: String) -> Bool {
        switch kind {
        case "app": return apps.contains(id) || id == "Xynapse" || id == "XynapseLight"
        case "msstore": return ["9NT1R1C2HH7J", "9NBLGGH516XP", "9NKSQGP7F2NH"].contains(id)
        case "package":
            let parts = id.split(separator: ".", omittingEmptySubsequences: false)
            guard parts.count > 1, let first = id.first, first.isLetter || first.isNumber else { return false }
            return parts.allSatisfy { part in
                !part.isEmpty && part.allSatisfy { $0.isLetter || $0.isNumber || "_+-".contains($0) }
            }
        default: return false
        }
    }

    private static func checkSymbol(_ key: String) throws {
        guard !key.isEmpty, key.utf8.count <= 190,
              key.utf8.allSatisfy({ (65...90).contains($0) || (97...122).contains($0) ||
                                  (48...57).contains($0) || [43, 45, 46, 58, 64, 95].contains($0) })
        else { throw SettingsError.invalid }
    }

    private static func validate(_ entries: [Entry], _ apps: [String], finder: FinderPreviews? = nil) throws -> [String: String] {
        guard !entries.isEmpty || !apps.isEmpty || finder != nil else { throw SettingsError.empty }
        guard entries.count + apps.count + (finder == nil ? 0 : 1) <= 1_000 else { throw SettingsError.invalid }
        var values: [String: String] = [:]
        let catalog = MacSetting.byID
        for entry in entries {
            guard let spec = catalog[entry.id], spec.accepts(entry.value),
                  values.updateValue(entry.value, forKey: entry.id) == nil else { throw SettingsError.invalid }
        }
        try apps.forEach(checkSymbol)
        return values
    }

    static func decode(_ data: Data) throws -> Self {
        guard !data.isEmpty, data.count <= maxBytes else { throw SettingsError.invalid }
        guard let doc = try? JSONDecoder().decode(Document.self, from: data), doc.clicknwin != 0 else {
            // Share the Store parser for legacy WinUtil arrays, single IDs or
            // WPFInstall objects. Each selection still requires a review.
            guard data.count <= Profile.limit, let list = try? Profile.parse(data),
                  list.clicknwin == 0, list.programs.count <= 1_000 else { throw SettingsError.invalid }
            let skipped = list.programs.filter { Product.canonical($0) == nil }
            try skipped.forEach(checkSymbol)
            return Self(programs: list.supported.sorted(), skipped: skipped)
        }
        var result = Self()
        var choices = [String]()
        guard doc.clicknwin == 4 || doc.finderPreviews == nil else { throw SettingsError.invalid }
        switch doc.clicknwin {
        case 4:
            guard doc.platform == "macOS", let entries = doc.preferences, let programs = doc.programs,
                  doc.settings == nil, doc.choices == nil else { throw SettingsError.invalid }
            result.values = try validate(entries, programs, finder: doc.finderPreviews)
            result.programs = programs
            result.finderPreviews = doc.finderPreviews
            return result
        case 1:
            guard data.count <= 65_536, let apps = doc.programs, doc.settings == nil,
                  doc.choices == nil, doc.preferences == nil else { throw SettingsError.invalid }
            _ = try validate([], apps)
            let classic = Self.apps.union([
                "ttb", "everything", "find", "Xynapse", "XynapseLight", "catalog:Valve.Steam",
                "catalog:EpicGames.EpicGamesLauncher", "catalog:msstore:9NKSQGP7F2NH", "catalog:Telegram.TelegramDesktop",
                "catalog:Spotify.Spotify", "catalog:chen08209.FlClash", "catalog:2dust.v2rayN", "catalog:zed.rainxch.githubstore"
            ])
            guard apps.allSatisfy(classic.contains) else { throw SettingsError.invalid }
            result.programs = apps
            return result
        case 2:
            guard data.count <= 65_536, let settings = doc.settings, let apps = doc.programs,
                  doc.choices == nil, doc.preferences == nil else { throw SettingsError.invalid }
            guard settings.allSatisfy(setup.contains),
                  apps.allSatisfy({ Self.apps.contains($0) || ["ttb", "everything", "find"].contains($0) }) else {
                throw SettingsError.invalid
            }
            choices = settings.map { "on:" + $0 }
            result.programs = apps
        case 3:
            guard let tokens = doc.choices, doc.settings == nil, doc.preferences == nil,
                  doc.programs == nil else { throw SettingsError.invalid }
            choices = tokens
        default: throw SettingsError.invalid
        }
        let count = choices.count + result.programs.count
        guard count > 0, count <= 1_000 else { throw SettingsError.invalid }
        try result.programs.forEach(checkSymbol)
        var used = Set<String>()
        for choice in choices {
            try checkSymbol(choice)
            let parts = choice.split(separator: ":", omittingEmptySubsequences: false)
            guard parts.count == 2, !parts[1].isEmpty else { throw SettingsError.invalid }
            let kind = String(parts[0]), id = String(parts[1])
            let slot: String
            switch kind {
            case "brew":
                slot = choice
                if let known = Product.canonical(choice) { result.programs.append(known) }
                else { result.skipped.append(choice) }
            case "mac":
                // Classic uses different preference IDs and value semantics.
                // Keep them visible in the review, never write them as native settings.
                slot = choice
                result.skipped.append(choice)
            case "on", "off":
                guard switches.contains(id) else { throw SettingsError.invalid }
                slot = "value:" + id
                if id == "icons-only" {
                    result.finderPreviews = kind == "on" ? .hidden : .shown
                } else if let mapping = mappings.first(where: { $0.windows == id }) {
                    result.values[mapping.mac] = kind == "on" ? mapping.on : mapping.off
                    if id == "shell-theme" { result.values["theme-auto"] = "off" }
                } else { result.skipped.append(choice) }
            case "app", "msstore", "package":
                guard validWindowsApp(kind, id) else { throw SettingsError.invalid }
                slot = choice
                result.programs.append(choice)
            case "color":
                slot = kind
                guard let index = Int(id), String(index) == id, HighlightColor.palette.indices.contains(index)
                else { throw SettingsError.invalid }
                result.values["highlight"] = HighlightColor.palette[index].raw
            case "key":
                slot = kind
                guard let index = Int(id), String(index) == id, searchKeys.indices.contains(index)
                else { throw SettingsError.invalid }
                result.values["search-key"] = searchKeys[index]
            case "remove":
                guard removables.contains(id) else { throw SettingsError.invalid }
                slot = choice
                result.skipped.append(choice)
            default: throw SettingsError.invalid
            }
            guard used.insert(slot.lowercased()).inserted else { throw SettingsError.invalid }
        }
        return result
    }

    func encode() throws -> Data {
        let entries = values.keys.sorted().map { Entry(id: $0, value: values[$0]!) }
        _ = try Self.validate(entries, programs, finder: finderPreviews)
        return try Self.encodeDocument(Document(clicknwin: 4, platform: "macOS", preferences: entries,
                                                programs: programs, finderPreviews: finderPreviews))
    }

    /// Caller supplies catalog-approved Transfer.cs tokens only.
    func windowsExport(apps: [String]) throws -> (data: Data, settings: Int) {
        var tokens: [String] = Self.mappings.compactMap { link in
            guard let current = values[link.mac] else { return nil }
            if link.windows == "shell-theme" {
                if values["theme-auto"] == "on" { return nil }
                if current == MacSetting.inherited, values["theme-auto"] == "off" { return "off:shell-theme" }
            }
            guard current != MacSetting.inherited else { return nil }
            if current == link.on { return "on:" + link.windows }
            if current == link.off { return "off:" + link.windows }
            return nil
        }
        if let value = values["highlight"], let index = HighlightColor(value)?.windowsIndex {
            tokens.append("color:" + String(index))
        }
        if let key = values["search-key"], let index = Self.searchKeys.firstIndex(of: key) {
            tokens.append("key:" + String(index))
        }
        if finderPreviews == .hidden { tokens.append("on:icons-only") }
        if finderPreviews == .shown { tokens.append("off:icons-only") }
        let choices = tokens + apps
        guard !choices.isEmpty else { throw SettingsError.empty }
        guard choices.count <= 1_000 else { throw SettingsError.invalid }
        for item in apps {
            try Self.checkSymbol(item)
            guard ["app:", "package:", "msstore:"].contains(where: item.hasPrefix) else { throw SettingsError.invalid }
        }
        let data = try Self.encodeDocument(Document(clicknwin: 3, choices: choices))
        _ = try Self.decode(data)
        return (data, tokens.count)
    }

    private static func encodeDocument(_ document: Document) throws -> Data {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys, .prettyPrinted]
        let bytes = try encoder.encode(document)
        guard bytes.count <= maxBytes else { throw SettingsError.invalid }
        return bytes
    }

    static func read(_ url: URL) throws -> Self {
        let info = try url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey])
        guard info.isRegularFile == true, info.isSymbolicLink != true else { throw SettingsError.invalid }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        return try decode(file.read(upToCount: maxBytes + 1) ?? Data())
    }

    static func githubURL(_ input: String) throws -> URL {
        guard let source = URLComponents(string: input.trimmingCharacters(in: .whitespacesAndNewlines)),
              source.scheme?.lowercased() == "https", source.port == nil,
              source.user == nil, source.password == nil, source.query == nil, source.fragment == nil,
              let host = source.host?.lowercased(), ["github.com", "raw.githubusercontent.com"].contains(host)
        else { throw SettingsError.source }
        var parts = source.percentEncodedPath.dropFirst().split(separator: "/", omittingEmptySubsequences: false).map(String.init)
        if host == "github.com" {
            guard parts.count >= 5, parts[2] == "blob" else { throw SettingsError.source }
            parts.remove(at: 2)
        }
        let allowed = CharacterSet.alphanumerics.union(CharacterSet(charactersIn: "-_. "))
        guard parts.count >= 4, input.utf8.count <= 2048 else { throw SettingsError.source }
        var target = URLComponents()
        target.scheme = "https"
        target.host = "raw.githubusercontent.com"
        for part in parts {
            guard let name = part.removingPercentEncoding, !name.isEmpty, name != ".", name != "..",
                  name.unicodeScalars.allSatisfy(allowed.contains) else { throw SettingsError.source }
            target.path += "/" + name
        }
        guard target.path.lowercased().hasSuffix(".json"), let url = target.url else { throw SettingsError.source }
        return url
    }

    private final class NoRedirect: NSObject, URLSessionTaskDelegate {
        func urlSession(_ session: URLSession, task: URLSessionTask,
                        willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                        completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
            completionHandler(nil)
        }
    }

    static func fetch(_ input: String) async throws -> Self {
        let url = try githubURL(input)
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpCookieStorage = nil
        configuration.urlCredentialStorage = nil
        configuration.timeoutIntervalForResource = 30
        let session = URLSession(configuration: configuration, delegate: NoRedirect(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        let (bytes, response) = try await session.bytes(from: url)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200,
              http.expectedContentLength <= maxBytes else { throw SettingsError.source }
        var data = Data()
        for try await byte in bytes {
            guard data.count < maxBytes else { throw SettingsError.invalid }
            data.append(byte)
        }
        return try decode(data)
    }
}
