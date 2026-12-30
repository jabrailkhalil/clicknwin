import Foundation

/// "Not loaded" alone is normal for an unused driver. Flag explicit loadability
/// and dependency failures and show other system extension states separately.
struct ExtensionReview {
    let count: Int
    let failures: [String]
    let unknown: Int
    let systemStates: [String]
    let systemCount: Int
    let unparsed: Bool

    init(drivers: String, system: String) throws {
        guard let json = try JSONSerialization.jsonObject(with: Data(drivers.utf8)) as? [String:Any],
              let drivers = json["SPExtensionsDataType"] as? [[String:Any]] else {
            throw CocoaError(.fileReadCorruptFile)
        }
        count = drivers.count
        var flagged = [String](), unknown = 0
        for item in drivers {
            let canLoad = item["spext_loadable"] as? String ?? "?"
            let dependencies = item["spext_hasAllDependencies"] as? String ?? "?"
            if ["no", "spext_no"].contains(canLoad) || ["no", "spext_no", "spext_unsatisfied"].contains(dependencies) {
                let name = item["spext_bundleid"] as? String ?? item["_name"] as? String ?? "?"
                flagged.append(name + " · spext_loadable=" + canLoad + " · spext_hasAllDependencies=" + dependencies)
            } else if !["yes", "spext_yes"].contains(canLoad) || !["yes", "spext_yes", "spext_satisfied"].contains(dependencies) {
                unknown += 1
            }
        }
        self.unknown = unknown
        failures = flagged.sorted()
        let rows = system.split(whereSeparator: \.isNewline)
        let expected = rows.first?.split(whereSeparator: \.isWhitespace).first.flatMap { Int($0) }
        var actual = 0, review = [String]()
        for row in rows {
            let line = row.trimmingCharacters(in: .whitespaces)
            guard !line.hasPrefix("---"), line.last == "]", let start = line.lastIndex(of: "[") else { continue }
            let state = line[start...].lowercased()
            guard state != "[state]" else { continue }
            actual += 1
            if state != "[activated enabled]" { review.append(line) }
        }
        systemCount = actual
        systemStates = review
        unparsed = expected != actual
    }

    var report: String {
        var lines = [MacReport.drivers.title + " · \(count)",
                     tr("Проблемы загрузки и зависимостей", "Loading and dependency issues") + " · \(failures.count)",
                     tr("Не удалось оценить", "Could not evaluate") + " · \(unknown)"]
        lines += failures
        lines += ["", MacReport.extensions.title + " · \(systemCount)",
                  tr("Требуют проверки", "For review") + " · \(systemStates.count)"]
        lines += systemStates
        if unparsed { lines.append(tr("Часть состояний не распознана. Открой полный отчёт.", "Some states are unknown. Open the full report.")) }
        lines += ["", tr("Выключенное расширение не обязательно неисправно. Проверка не охватывает все устройства.",
                         "A disabled extension can be healthy. This check covers a subset of devices.")]
        return lines.joined(separator: "\n")
    }
}

enum SnapshotReview {
    static func names(in output: String) -> Set<String> {
        Set(output.split(whereSeparator: \.isNewline).compactMap { row -> String? in
            let name = row.trimmingCharacters(in: .whitespaces)
            guard name.hasPrefix("com.apple.TimeMachine."), name.count <= 200,
                  name.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || "-._".contains($0)) })
            else { return nil }
            return name
        })
    }

    static func create() async throws -> String {
        try await create { args in
            try await MacCommand.run("/usr/bin/tmutil", args, timeout: 300).checked()
        }
    }

    static func create(using run: ([String]) async throws -> String) async throws -> String {
        let list = ["listlocalsnapshots", "/"]
        let before = names(in: try await run(list))
        try Task.checkCancellation()
        let output = try await run(["localsnapshot"])
        let message = tr("Новый снимок на загрузочном томе не подтверждён.", "New startup volume snapshot not confirmed.")
        do {
            let added = names(in: try await run(list)).subtracting(before)
            if !added.isEmpty {
                return ([output, tr("Новые снимки на загрузочном томе", "New startup volume snapshots")] + added.sorted())
                    .joined(separator: "\n")
            }
            return output + "\n" + message
        } catch is CancellationError { throw CancellationError() }
        catch { return [output, message, error.localizedDescription].joined(separator: "\n") }
    }
}
