import Foundation

/// A launchd plist describes configuration. Its presence does not mean that a job is active.
/// Do not display arguments or environment values, which may contain secrets.
struct AgentDetails: Identifiable, Sendable {
    let url: URL
    let label: String
    let executable: String?
    let atLogin: Bool
    let interval: Int?
    let calendar: [String]
    let keepAlive: Bool
    var scheduled: Bool { interval != nil || !calendar.isEmpty }
    var id: String { url.path }
    var daemon: Bool { url.deletingLastPathComponent().lastPathComponent == "LaunchDaemons" }
    var service: String? {
        guard !label.isEmpty, label.utf8.count <= 255,
              label.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || "-._".contains($0)) }),
              label != ".", label != ".." else { return nil }
        return (daemon ? "system/" : "gui/\(getuid())/") + label
    }

    static func inventory(system: Bool) -> (items: [Self], skipped: Int) {
        let fm = FileManager.default
        var directories = [fm.homeDirectoryForCurrentUser.path + "/Library/LaunchAgents",
                           "/Library/LaunchAgents", "/Library/LaunchDaemons"]
        if system { directories += ["/System/Library/LaunchAgents", "/System/Library/LaunchDaemons"] }
        var skipped = 0, items = [Self]()
        for path in directories {
            let folder = URL(fileURLWithPath: path, isDirectory: true)
            do {
                for file in try fm.contentsOfDirectory(at: folder, includingPropertiesForKeys: [
                    .isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey
                ]) where file.pathExtension == "plist" {
                    if let entry = Self(file) { items.append(entry) } else { skipped += 1 }
                }
            } catch CocoaError.fileReadNoSuchFile { continue }
            catch { skipped += 1 }
        }
        return (items.sorted { $0.label < $1.label }, skipped)
    }

    init?(_ file: URL) {
        guard let info = try? file.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey]),
              info.isRegularFile == true, info.isSymbolicLink != true, (info.fileSize ?? 0) <= 1_048_576,
              let data = try? Data(contentsOf: file),
              let plist = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String:Any],
              let name = plist["Label"] as? String else { return nil }
        url = file
        label = name
        executable = plist["Program"] as? String ?? (plist["ProgramArguments"] as? [String])?.first
        atLogin = plist["RunAtLoad"] as? Bool == true
        keepAlive = plist["KeepAlive"] as? Bool == true || plist["KeepAlive"] is [String:Any]
        interval = plist["StartInterval"] as? Int
        let single = plist["StartCalendarInterval"] as? [String:Int]
        let times = plist["StartCalendarInterval"] as? [[String:Int]] ?? single.map { [$0] } ?? []
        calendar = times.prefix(100).map { time in
            ["Month", "Day", "Weekday", "Hour", "Minute"].compactMap { key in
                time[key].map { key + "=" + String($0) }
            }.joined(separator: " ")
        }
    }

    var description: String {
        var parts = [url.path, daemon ? "LaunchDaemon" : "LaunchAgent"]
        if let executable { parts.append(executable) }
        if atLogin { parts.append("RunAtLoad") }
        if keepAlive { parts.append("KeepAlive") }
        if let interval { parts.append("StartInterval · \(interval) s") }
        if !calendar.isEmpty { parts.append("StartCalendarInterval"); parts += calendar }
        return parts.joined(separator: "\n")
    }
}

/// Read a single job on demand. Only the small set of non-sensitive status
/// fields below may leave the parser. launchctl also prints process environment.
struct LaunchStatus: Equatable, Sendable {
    let state: String
    let pid: Int32?
    let runs: Int?
    let lastExit: Int32?

    init?(_ output: String) {
        var fields = [String:String]()
        for line in output.split(whereSeparator: \.isNewline) {
            guard line.hasPrefix("\t"), !line.hasPrefix("\t\t") else { continue }
            let parts = line.dropFirst().components(separatedBy: " = ")
            guard parts.count == 2, ["state", "pid", "runs", "last exit code"].contains(parts[0]) else { continue }
            fields[parts[0]] = parts[1]
        }
        guard let state = fields["state"], ["running", "not running", "spawn scheduled", "waiting",
              "exited", "spawned", "starting", "exiting", "stopped", "throttled", "suspended"].contains(state) else { return nil }
        self.state = state
        pid = fields["pid"].flatMap(Int32.init).flatMap { $0 > 0 ? $0 : nil }
        runs = fields["runs"].flatMap(Int.init).flatMap { $0 >= 0 ? $0 : nil }
        lastExit = fields["last exit code"].flatMap(Int32.init)
    }

    var summary: String {
        var values = [state == "running" ? tr("Выполняется", "Running") :
                      (state == "not running" ? tr("Не выполняется", "Not running") : state)]
        if let pid { values.append("PID \(pid)") }
        if let runs { values.append(tr("Запусков", "Launches") + " \(runs)") }
        if let lastExit { values.append(tr("Код выхода", "Exit code") + " \(lastExit)") }
        return values.joined(separator: " · ")
    }

    static func read(_ item: AgentDetails) async throws -> Self? {
        guard let service = item.service else { return nil }
        let result = try await MacCommand.run("/bin/launchctl", ["print", service], timeout: 8, limit: 524_288)
        guard result.status == 0 else { return nil }
        return Self(result.text)
    }
}
