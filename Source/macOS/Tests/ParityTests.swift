import Foundation

@main
struct ParityTests {
    static func main() throws {
        func matches(_ expression: String, _ text: String) throws -> [String] {
            let regex = try NSRegularExpression(pattern: expression)
            return regex.matches(in: text, range: NSRange(text.startIndex..., in: text)).compactMap { match in
                guard let range = Range(match.range(at: 1), in: text) else { return nil }
                return String(text[range])
            }
        }
        let catalog = try String(contentsOfFile: "../Catalog.cs", encoding: .utf8)
        let shell = try String(contentsOfFile: "../ShellCommands.cs", encoding: .utf8)
        let document = try String(contentsOfFile: "PARITY.ru.md", encoding: .utf8)
        let ids = try matches(#"\b(?:Add|Link|Reg|Switch|Tweak|Tool|Console|Ms|Install)\("([^"]+)"#, catalog)
            .filter { $0 != "menu-" }
        guard let start = shell.range(of: "Titles=new"), let end = shell[start.upperBound...].range(of: "};") else {
            throw ToolError("ShellCommands.Titles changed")
        }
        let commands = try matches(#"\{"([^"]+)","#, String(shell[start.upperBound..<end.lowerBound])).map { "menu-" + $0 }
        let expected = Set(ids + commands)
        var covered: Set<String> = []
        var counts: [String:Int] = [:]
        var status = [String:String]()
        let flags = ["Есть":"full", "Аналог":"native", "Частично":"partial", "Windows":"windows"]
        for line in document.split(separator: "\n") where line.hasPrefix("| `") {
            let cells = line.split(separator: "|").map { $0.trimmingCharacters(in: .whitespaces) }
            guard cells.count == 3, ["Есть", "Аналог", "Частично", "Windows"].contains(cells[1]), !cells[2].isEmpty
                else { throw ToolError("Incomplete matrix row \(line)") }
            for id in try matches(#"`([a-z0-9-]+)`"#, cells[0]) {
                guard covered.insert(id).inserted else { throw ToolError("Duplicate command: \(id)") }
                counts[cells[1], default: 0] += 1
                status[id] = flags[cells[1]]
            }
        }
        guard expected == covered else {
            throw ToolError("Missing: \(expected.subtracting(covered).sorted()); stale: \(covered.subtracting(expected).sorted())")
        }
        print("PASS parity inventory", ids.count, "catalog +", commands.count, "generated =", expected.count, counts)

        let directory = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
        let terms = MacTranslations(directory.deletingLastPathComponent(), extrasAt: directory.appendingPathComponent("Core"))
        let table = try String(contentsOfFile: "Core/WindowsCommands.tsv", encoding: .utf8)
        let entries = WindowsCommand.read(table, table: terms)
        guard Set(entries.map(\.id)) == expected, table.split(whereSeparator: \.isNewline).count == expected.count else {
            throw ToolError("Windows command names out of sync")
        }
        let normalized = catalog.replacingOccurrences(of: "Platform.Windows.IsWindows10?", with: "")
        for item in entries {
            let token = commands.contains(item.id) ? String(item.id.dropFirst(5)) : item.id
            let source = commands.contains(item.id) ? shell : normalized
            guard source.contains("\"\(token)\",\"\(item.name)\""), item.support.rawValue == status[item.id],
                  item.matches([item.id[...]]), item.matches([item.name.lowercased()[...]]) else {
                throw ToolError("Stale name, status or keyword for Windows command \(item.id)")
            }
        }
        let command = entries.first(where: { $0.id == "scheduler" })!
        precondition(command.matches(["планировщик"]) && command.matches(["gkfybhjdobr"]))
        precondition(!command.matches(["планировщик", "no-match"]))
        print("PASS localized Windows search index, source titles, identifiers, support levels and keyboard layouts")
    }
}
