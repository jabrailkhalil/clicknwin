import Foundation

enum MacLanguage {
    static let modes = ["system", "en", "ru", "de", "fr", "es", "zh"]
    static let names = ["en": "English", "ru": "Русский", "de": "Deutsch", "fr": "Français", "es": "Español", "zh": "简体中文"]

    static func resolve(_ mode: String, preferred: String?) -> String {
        if mode != "system", names[mode] != nil { return mode }
        let base = preferred?.prefix(2).lowercased() ?? "en"
        return names[base] != nil ? base : "en"
    }

    @TaskLocal static var overrideCode: String?

    static var current: String {
        if let overrideCode { return overrideCode }
        return resolve(AppPreferences.standard.string(forKey: "language") ?? "system", preferred: Locale.preferredLanguages.first)
    }

    static func locale(_ mode: String) -> Locale {
        guard mode != "system", names[mode] != nil else { return .autoupdatingCurrent }
        return Locale(identifier: mode == "zh" ? "zh-Hans" : mode)
    }
}

struct MacTranslations: Sendable {
    private let messages: [String: [String]]
    private let europe: [String: [String]]
    private let extra: [String: [String]]
    private let chineseByEnglish: [String: String]

    init(_ directory: URL, extrasAt: URL? = nil) {
        func read(_ name: String) -> [String: [String]] {
            let root = name == "MacLanguages" ? extrasAt ?? directory : directory
            let url = root.appendingPathComponent(name + ".json")
            guard let data = try? Data(contentsOf: url),
                  let table = try? JSONDecoder().decode([String: [String]].self, from: data) else { return [:] }
            return table
        }
        messages = read("messages")
        europe = read("europe")
        extra = read("MacLanguages")
        var translated: [String: String] = [:]
        for pair in messages.values where pair.count == 2 {
            let en = pair[0]
            // Where one English term has multiple meanings, prefer an exact Russian match below.
            translated[en] = translated[en].map { $0 == pair[1] ? $0 : "" } ?? pair[1]
        }
        chineseByEnglish = translated.filter { !$0.value.isEmpty }
    }

    static let bundled = MacTranslations(Bundle.main.resourceURL ?? Bundle.main.bundleURL)

    func windowsTitle(_ original: String, code: String) -> String {
        text(original, messages[original]?.first ?? original, code: code)
    }

    func isTranslated(_ en: String) -> Bool {
        let own = extra[en]
        let eu = europe[en]
        let western = (own?.count == 4 && own?.prefix(3).allSatisfy { !$0.isEmpty } == true)
            || (eu?.count == 3 && eu?.allSatisfy { !$0.isEmpty } == true)
        let chinese = (own?.count == 4 && own?.last?.isEmpty == false) || chineseByEnglish[en] != nil
        return western && chinese
    }

    func text(_ ru: String, _ en: String, code: String) -> String {
        let index: Int
        switch code {
        case "ru": return ru
        case "de": index = 0
        case "fr": index = 1
        case "es": index = 2
        case "zh": index = 3
        default: return en
        }
        if let values = extra[en], values.count == 4, !values[index].isEmpty { return values[index] }
        if code == "zh" {
            if let pair = messages[ru], pair.count == 2, pair[0] == en { return pair[1] }
            return chineseByEnglish[en] ?? en
        }
        if let values = europe[en], values.count == 3 { return values[index] }
        return en
    }
}

func tr(_ ru: String, _ en: String) -> String {
    let code = MacLanguage.current
    if code == "ru" { return ru }
    if code == "en" { return en }
    return MacTranslations.bundled.text(ru, en, code: code)
}
