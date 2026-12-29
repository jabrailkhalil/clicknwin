import Foundation

typealias Reply = (Any?, String?) -> Void

// The two windows share one index, one inventory and one queue of package changes.
// No HTTP server, shell, browser extension or remote JavaScript is involved.
final class Backend {
    private let process = Process()
    private let input = Pipe()
    private let output = Pipe()
    private var replies: [Int: Reply] = [:]
    private var next = 0

    func start(_ resources: URL) throws {
        let fm = FileManager.default
        let paths = [resources.appendingPathComponent("python/bin/python3").path,
                     "/opt/homebrew/bin/python3", "/usr/local/bin/python3", "/usr/bin/python3"]
        guard let python = paths.first(where: { fm.isExecutableFile(atPath: $0) }) else {
            throw NSError(domain: "ClickNWin", code: 1, userInfo: [
                NSLocalizedDescriptionKey: "Install Python 3.9 or newer or Xcode Command Line Tools."])
        }
        process.executableURL = URL(fileURLWithPath: python)
        process.arguments = ["-I", "-B", "-u", resources.appendingPathComponent("backend/worker.py").path]
        var env = ProcessInfo.processInfo.environment
        env["PATH"] = "/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin"
        env["LANG"] = "en_US.UTF-8"
        env["GH_PROMPT_DISABLED"] = "1"
        process.environment = env
        process.currentDirectoryURL = resources
        process.standardInput = input
        process.standardOutput = output
        process.standardError = FileHandle.standardError
        try process.run()
        let pipe = output.fileHandleForReading
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            var buffer = Data()
            while true {
                let part = pipe.availableData
                if part.isEmpty { break }
                buffer.append(part)
                while let end = buffer.firstIndex(of: 10) {
                    let line = Data(buffer[..<end])
                    buffer.removeSubrange(...end)
                    DispatchQueue.main.async { self?.receive(line) }
                }
            }
            DispatchQueue.main.async { self?.lostConnection() }
        }
    }

    private func receive(_ line: Data) {
        guard let message = try? JSONSerialization.jsonObject(with: line) as? [String: Any],
              let id = message["id"] as? Int, let reply = replies.removeValue(forKey: id) else {
            lostConnection()
            return
        }
        reply(message["result"], message["error"] as? String)
    }

    private func lostConnection() {
        let pending = replies
        replies.removeAll()
        for reply in pending.values { reply(nil, "Click’n’Win worker stopped. Check Python 3.9+ and reopen the app.") }
    }

    func send(_ name: String, _ args: [String: Any], _ reply: @escaping Reply) {
        guard process.isRunning else { reply(nil, "Worker unavailable. Check Python 3.9+ and reopen the app."); return }
        next += 1
        let id = next
        do {
            var data = try JSONSerialization.data(withJSONObject: ["id": id, "name": name, "args": args])
            data.append(10)
            replies[id] = reply
            try input.fileHandleForWriting.write(contentsOf: data)
        } catch {
            replies.removeValue(forKey: id)
            reply(nil, error.localizedDescription)
        }
    }

    var busy: Bool { !replies.isEmpty }
    func stop() { try? input.fileHandleForWriting.close() }
}
