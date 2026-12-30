import Foundation

@main
struct LanguageTests {
    static func main() throws {
        let fm = FileManager.default
        let here = URL(fileURLWithPath: fm.currentDirectoryPath)
        let core = here.appendingPathComponent("Core")
        let texts = MacTranslations(here.deletingLastPathComponent(), extrasAt: core)
        let source = try Data(contentsOf: core.appendingPathComponent("MacLanguages.json"))
        let extra = try JSONDecoder().decode([String: [String]].self, from: source)
        precondition(extra.allSatisfy { !$0.key.isEmpty && $0.value.count == 4 && texts.isTranslated($0.key) })
        precondition(MacLanguage.resolve("system", preferred: "ru-RU") == "ru")
        precondition(MacLanguage.resolve("system", preferred: "zh-Hans-CN") == "zh")
        precondition(MacLanguage.resolve("system", preferred: "ja-JP") == "en")
        precondition(MacLanguage.resolve("de", preferred: "ru") == "de")
        let current = MacLanguage.current
        for code in MacLanguage.names.keys {
            MacLanguage.$overrideCode.withValue(code) {
                precondition(MacLanguage.current == code)
            }
        }
        precondition(MacLanguage.current == current)
        precondition(texts.text("Главная", "Home", code: "fr") == "Accueil")
        precondition(texts.text("Программы", "Applications", code: "zh") == "应用程序")
        precondition(texts.text("Язык", "Language", code: "de") == "Sprache")
        precondition(texts.text("Настрой свой Mac", "Set up your Mac", code: "es") == "Configura tu Mac")
        precondition(texts.text("Пример", "Untranslated example", code: "fr") == "Untranslated example")
        precondition(texts.text("Пример", "Example", code: "ru") == "Пример")

        // Parse literal Russian and English pairs without executing or evaluating any Swift.
        let syntax = try NSRegularExpression(pattern: #"\btr\(\s*"(?:[^"\\]|\\.)*"\s*,\s*("(?:[^"\\]|\\.)*")\s*\)"#)
        var terms: Set<String> = []
        for dir in [core, here.appendingPathComponent("App")] {
            for file in try fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil) where file.pathExtension == "swift" {
                let swift = try String(contentsOf: file, encoding: .utf8)
                for match in syntax.matches(in: swift, range: NSRange(swift.startIndex..., in: swift)) {
                    guard let range = Range(match.range(at: 1), in: swift),
                          let term = try? JSONDecoder().decode(String.self, from: Data(swift[range].utf8)) else { continue }
                    terms.insert(term)
                }
            }
        }
        let missing = terms.filter { !texts.isTranslated($0) }
        let primary = ["Home", "Applications", "File search", "Cleanup", "Utilities", "Appearance", "Context menu",
                       "Optimization", "Drivers", "Components", "Startup", "Player", "Device", "Basic setup",
                       "Transfer to Mac", "Activity", "Language"]
        precondition(primary.allSatisfy(texts.isTranslated))
        precondition(missing.isEmpty, "Missing translations " + missing.sorted().joined(separator: ", "))
        print("PASS language resolution and navigation · \(terms.count - missing.count)/\(terms.count) static terms across six languages")
    }
}
