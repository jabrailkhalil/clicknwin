import Foundation

struct DNSProbe: Identifiable, Sendable {
    let name: String
    let address: String
    let latency: Int?
    var id: String { address }

    static func milliseconds(_ output: String) -> Int? {
        guard output.contains("status: NOERROR,"), !output.contains("ANSWER: 0,"),
              let line = output.split(separator: "\n").first(where: { $0.hasPrefix(";; Query time:") }),
              let token = line.split(separator: " ").dropFirst(3).first, let n = Int(token), n >= 0 else { return nil }
        return n
    }

    /// The comparison never submits search history, hostnames typed by the user or a custom server.
    static func measure() async throws -> [Self] {
        var rows: [Self] = []
        for (name, pair) in NetworkService.providers {
            guard let ip = pair.split(separator: " ").first else { continue }
            // The dig bundled with Sonoma and later may not support -r. Use an empty
            // home for this one process so that .digrc cannot change the comparison.
            let arguments = ["-i", "HOME=/var/empty", "LC_ALL=C", "/usr/bin/dig",
                             "@\(ip)", "example.com.", "A", "+tries=1", "+time=2", "+stats"]
            let answer = try await MacCommand.run("/usr/bin/env", arguments, timeout: 8)
            try Task.checkCancellation()
            rows.append(Self(name: name, address: String(ip), latency: answer.status == 0 ? milliseconds(answer.text) : nil))
        }
        return rows
    }
}
