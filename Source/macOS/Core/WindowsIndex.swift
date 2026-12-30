import Foundation

/// A read-only crosswalk to the source catalog. Commands are never interpreted
/// as executable names or arguments. Tests check all names and support levels.
struct WindowsCommand: Identifiable, Sendable {
    enum Support: String, Sendable {
        case full, native, partial, windows
        var title: String {
            switch self {
            case .full: tr("Есть", "Available")
            case .native: tr("Аналог macOS", "macOS equivalent")
            case .partial: tr("Частично", "Partial")
            case .windows: tr("Только Windows", "Windows only")
            }
        }
        var symbol: String {
            switch self {
            case .full: "checkmark.circle.fill"
            case .native: "arrow.left.arrow.right.circle"
            case .partial: "circle.lefthalf.filled"
            case .windows: "minus.circle"
            }
        }
    }

    let id: String
    let support: Support
    let name: String
    let aliases: String
    var title: String { MacTranslations.bundled.windowsTitle(name, code: MacLanguage.current) }

    static let all: [Self] = {
        guard let source = Bundle.main.url(forResource: "WindowsCommands", withExtension: "tsv"),
              let data = try? String(contentsOf: source, encoding: .utf8) else { return [] }
        return read(data, table: .bundled)
    }()

    static func read(_ tableText: String, table: MacTranslations) -> [Self] {
        var seen = Set<String>()
        return tableText.split(whereSeparator: \.isNewline).compactMap { line in
            let values = line.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            guard values.count == 3, let status = Support(rawValue: values[1]), !values[2].isEmpty,
                  !values[0].isEmpty, seen.insert(values[0]).inserted else { return nil }
            let titles = MacLanguage.names.keys.map { table.windowsTitle(values[2], code: $0) }
            let aliases = ([values[0]] + titles).joined(separator: " ").lowercased()
            return Self(id: values[0], support: status, name: values[2], aliases: aliases)
        }
    }

    func matches(_ terms: [Substring]) -> Bool {
        terms.allSatisfy { aliases.contains($0) || aliases.contains(CatalogSearch.swapLayout(String($0))) }
    }
}
