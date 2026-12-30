import Foundation
#if CLICKNWIN_TESTING
import Carbon
import UniformTypeIdentifiers
#endif

/// No real networksetup, System Events, hot key registration or power activity.
private actor CommandFixture {
    var steps: [([String], String?)]
    init(_ steps: [([String], String?)]) { self.steps = steps }

    func answer(_ arguments: [String]) throws -> String {
        precondition(!steps.isEmpty, "Unexpected command \(arguments)")
        let (expected, answer) = steps.removeFirst()
        precondition(arguments == expected, "Expected \(expected), got \(arguments)")
        guard let answer else { throw ToolError("Simulated failure") }
        return answer
    }

    func verify() { precondition(steps.isEmpty, "Missing commands \(steps)") }
}

#if !CLICKNWIN_TESTING
@main
#endif
@MainActor
struct ControlTests {
    enum Failure: Error { case expectedFailure(Int) }

    static func rejects(line: Int = #line, _ body: () async throws -> Void) async throws {
        do { try await body() } catch { return }
        throw Failure.expectedFailure(line)
    }

    static func main() async throws {
        try await network()
        try await login()
    }

    static func network() async throws {
        let expanded = "2001:0DB8:0000:0000:0000:0000:0000:00F0"
        let compact = "2001:db8::f0"
        let parsed = try NetworkService.parse("8.8.8.8, \(expanded)")
        precondition(parsed == ["8.8.8.8", compact])
        for bad in ["", "-help", "8.8.8.8\u{0}foo", "a::b::c", "127.1", "fe80::1%en0", "1.1.1.1;"] {
            try await rejects { _ = try NetworkService.parse(bad) }
        }
        let list = ["-listallnetworkservices"]
        let services = "An asterisk denotes a disabled service.\nWi-Fi\n*USB LAN"
        let read = ["-getdnsservers", "Wi-Fi"]
        let set = ["-setdnsservers", "Wi-Fi"]
        let automatic = "There aren't any DNS Servers set on Wi-Fi."
        let flag = ["-getnetworkserviceenabled", "USB LAN"]
        let enable = ["-setnetworkserviceenabled", "USB LAN", "on"]
        let fixture = CommandFixture([
            (list, services), (read, automatic), (set + [compact], ""), (read, expanded),
            (list, services), (read, compact), (set + ["Empty"], ""), (read, automatic),
            (list, services), (read, compact), // stale input, no write
            (list, services), (read, automatic), (set + [compact], ""), (read, nil), // failed readback
            (list, services), (read, automatic), (set + [compact], nil), // failed write
            (list, services), (flag, "Disabled"), (enable, ""), (flag, "Enabled"),
            (list, services), (flag, "Enabled"), // changed elsewhere
            (list, services), (flag, "Disabled"), (enable, ""), (flag, "Disabled")
        ])
        let command: NetworkService.Command = { try await fixture.answer($0) }
        var writes = 0
        try await NetworkService.update("Wi-Fi", from: [], to: [expanded], using: command) { writes += 1 }
        try await NetworkService.update("Wi-Fi", from: [expanded], to: [], using: command) { writes += 1 }
        try await NetworkService.update("Wi-Fi", from: [expanded], to: [compact], using: command) { writes += 1 }
        precondition(writes == 2)
        for expected in [2, 3, 3] {
            try await rejects {
                try await NetworkService.update("Wi-Fi", from: [], to: [compact], using: command) { writes += 1 }
            }
            precondition(writes == expected)
        }
        try await NetworkService.toggle("USB LAN", from: false, using: command)
        try await rejects { try await NetworkService.toggle("USB LAN", from: false, using: command) }
        try await rejects { try await NetworkService.toggle("USB LAN", from: false, using: command) }
        try await rejects { _ = try await NetworkService.enabled("-help", using: command) }
        await fixture.verify()
        print("PASS normalized DNS, undo after failed readback, stale network state and service verification")
    }

    static func login() async throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent("LoginFixture-" + UUID().uuidString)
        let app = root.appendingPathComponent("Example App.app")
        let contents = app.appendingPathComponent("Contents")
        let file = contents.appendingPathComponent("MacOS/Example")
        let id = "org.example.App"
        try fm.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: root) }
        func metadata(_ identifier: String) throws {
            let info = try PropertyListSerialization.data(fromPropertyList: [
                "CFBundleIdentifier": identifier, "CFBundleExecutable": "Example", "CFBundlePackageType": "APPL"
            ], format: .xml, options: 0)
            try info.write(to: contents.appendingPathComponent("Info.plist"), options: .atomic)
        }
        func executable() throws {
            // Non-program fixture with the execute bit. It is never launched.
            try Data("fixture".utf8).write(to: file, options: .atomic)
            try fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: file.path)
        }
        try metadata(id)
        try await rejects { _ = try LoginCandidate(app, hidden: true) }
        try executable()
        let candidate = try LoginCandidate(app, hidden: true, expectedID: id)
        try candidate.verify()
        let profileURL = root.appendingPathComponent("Login.plist")
        let profile = LoginProfile(version: 1, applications: [.init(bundleID: id, hidden: true)])
        try profile.encode().write(to: profileURL)
        let decoded = try LoginProfile.read(profileURL)
        precondition(decoded.applications == profile.applications)
        let link = root.appendingPathComponent("link.plist")
        try fm.createSymbolicLink(at: link, withDestinationURL: profileURL)
        try await rejects { _ = try LoginProfile.read(link) }
        try Data(count: 131_073).write(to: profileURL)
        try await rejects { _ = try LoginProfile.read(profileURL) }
        try await rejects { _ = try LoginCandidate(app, hidden: false, expectedID: "different.id") }
        try await rejects { _ = try LoginCandidate(URL(string: "https://example.com/App.app")!, hidden: false) }
        try await rejects { _ = try LoginProfile(version: 1, applications: [.init(bundleID: id + "\n", hidden: true)]).encode() }
        precondition(LoginItem.parse("Bad\t/Applications/Foo\rBar.app\ttrue").isEmpty)
        let item = candidate.item
        let row = "\(item.name)\t\(item.path)\ttrue"
        let list = [LoginItem.listing]
        let add = [LoginItem.add, item.path, "1"]
        let remove = [LoginItem.remove, item.path, item.name, "1"]
        let fixture = CommandFixture([
            (list, ""), (add, ""), (list, row),
            (list, row), // duplicate
            (list, row), (remove, ""), (list, ""),
            (list, ""), (add, ""), (list, "\(item.name)\t\(item.path)\tfalse"),
            (list, "") // changed executable
        ])
        let command: LoginItem.Command = { try await fixture.answer($0) }
        let added = try await LoginItem.change(.insert(candidate), using: command)
        precondition(added == [item])
        try await rejects { _ = try await LoginItem.change(.insert(candidate), using: command) }
        let removed = try await LoginItem.change(.remove(item), using: command)
        precondition(removed.isEmpty)
        try await rejects { _ = try await LoginItem.change(.insert(candidate), using: command) }
        try executable()
        try await rejects { _ = try await LoginItem.change(.insert(candidate), using: command) }
        let updated = try LoginCandidate(app, hidden: true, expectedID: id)
        try metadata("org.example.Other")
        try await rejects { try updated.verify() }
        await fixture.verify()
        print("PASS login review identity, executable replacement, hidden state and duplicate checks")
    }
}

#if CLICKNWIN_TESTING
extension ControlTests {
    static func appMocks() async throws {
        power()
        shortcuts()
        try await associations()
        try await networkHistory()
    }

    private static func power() {
        var active: [ObjectIdentifier: ProcessInfo.ActivityOptions] = [:]
        let session = PowerSession(activities: .init(begin: { options, _ in
            let token = NSObject()
            active[ObjectIdentifier(token)] = options
            return token
        }, end: { token in
            precondition(active.removeValue(forKey: ObjectIdentifier(token)) != nil)
        }))
        session.setDisplay(true)
        var clock = Date(timeIntervalSinceReferenceDate: 1_000)
        let due = session.prepare(.endAwake, minutes: 1, confirm: {
            clock.addTimeInterval(95)
            return true
        }, now: { clock })
        precondition(due == clock.addingTimeInterval(60) && active.count == 2)
        precondition(session.prepare(.sleep, minutes: 10, confirm: { false }) == nil)
        precondition(session.deadline == due && active.count == 2)
        session.cancel()
        precondition(session.deadline == nil && session.preventDisplaySleep && active.count == 1)
        precondition(active.values.first == .idleDisplaySleepDisabled)
        session.setDisplay(false)
        precondition(active.isEmpty)
        print("PASS timer starts after confirmation and releases only its own activity")
    }

    private static func shortcuts() {
        var saved = SearchKey.controlOptionF.rawValue
        var installs = 0, registrations = 0, writes = 0
        var allowInstall = false, allowRegistration = false
        var active = Set<OpaquePointer>()
        let shortcut = SearchShortcut(backend: .init(install: {
            installs += 1
            guard allowInstall else { throw ToolError("Simulated handler failure") }
            return OpaquePointer(bitPattern: 99)!
        }, register: { key in
            registrations += 1
            guard allowRegistration else { throw ToolError("Simulated key conflict") }
            let ref = OpaquePointer(bitPattern: key.rawValue)!
            precondition(active.insert(ref).inserted)
            return ref
        }, unregister: { key in
            precondition(active.remove(key) != nil)
            return noErr
        }, read: { saved }, save: { value in saved = value; writes += 1 }))
        shortcut.configure {}
        precondition(installs == 1 && registrations == 0 && writes == 0 && shortcut.storedConflict)
        shortcut.set(.none)
        precondition(saved == 0 && writes == 1 && !shortcut.storedConflict)
        allowInstall = true
        shortcut.set(.controlOptionF)
        precondition(installs == 2 && registrations == 1 && saved == 0 && active.isEmpty)
        allowRegistration = true
        shortcut.set(.controlOptionS)
        precondition(installs == 2 && saved == SearchKey.controlOptionS.rawValue && active.count == 1)
        allowRegistration = false
        shortcut.set(.controlShiftF)
        precondition(shortcut.choice == .controlOptionS && saved == SearchKey.controlOptionS.rawValue && active.count == 1)
        shortcut.set(.none)
        precondition(saved == 0 && active.isEmpty && shortcut.error.isEmpty)
        print("PASS hot key handler failure, explicit reset, retry and preserving the previous binding")
    }

    private static func associations() async throws {
        let one = URL(fileURLWithPath: "/Fixture-A.app")
        let two = URL(fileURLWithPath: "/Fixture-B.app")
        var handlers: [UTType: URL] = [.pdf: one, .png: one]
        var writes = 0
        let session = DefaultApplicationSession(registry: .init(current: { handlers[$0] },
            candidates: { _ in [one, two] }, set: { app, type in
                writes += 1
                handlers[type] = app
            }), preferences: nil)
        session.refresh()
        session.toggleMenu(one)
        precondition(session.hiddenInMenu(one) && !session.hiddenInMenu(two) && handlers[.pdf] == one)
        session.toggleMenu(URL(fileURLWithPath: "/Unknown.app"))
        precondition(session.hidden.count == 1)
        session.toggleMenu(one)
        precondition(session.hidden.isEmpty)
        session.toggleMenu(two)
        session.showAll()
        precondition(session.hidden.isEmpty && handlers[.pdf] == one && writes == 0)
        try await session.change(.pdf, from: one, to: two)
        precondition(session.previous == one && session.current == two)
        session.content = .png
        session.refresh()
        precondition(session.previous == nil && session.current == one)
        session.content = .pdf
        session.refresh()
        precondition(session.previous == one && session.current == two)
        try await session.change(.pdf, from: two, to: one)
        precondition(session.previous == two && session.current == one)
        handlers[.pdf] = two
        try await rejects { try await session.change(.pdf, from: one, to: two) }
        precondition(session.current == two && writes == 2 && !session.busy)
        print("PASS file-handler undo per type, navigation and stale Launch Services data")
    }

    private static func networkHistory() async throws {
        let list = ["-listallnetworkservices"]
        let services = "Header\nWi-Fi\nUSB"
        let wifi = ["-getnetworkserviceenabled", "Wi-Fi"]
        let read = ["-getdnsservers", "Wi-Fi"]
        let set = ["-setdnsservers", "Wi-Fi"]
        let automatic = "There aren't any DNS Servers set on Wi-Fi."
        let fixture = CommandFixture([
            (list, services), (wifi, "Enabled"), (read, automatic),
            (list, services), (read, automatic), (set + ["1.1.1.1"], ""), (read, nil),
            (list, services), (wifi, "Enabled"), (read, "1.1.1.1"),
            (list, services), (["-getnetworkserviceenabled", "USB"], "Enabled"), (["-getdnsservers", "USB"], "8.8.8.8"),
            (list, services), (wifi, "Enabled"), (read, "1.1.1.1"),
            (list, services), (read, "1.1.1.1"), (set + ["Empty"], ""), (read, automatic),
            (list, services), (wifi, "Enabled"), (read, automatic)
        ])
        let session = NetworkSession(command: { try await fixture.answer($0) })
        func finishRead() async {
            let timeLimit = ContinuousClock.now.advanced(by: .seconds(5))
            while session.loading && ContinuousClock.now < timeLimit { await Task.yield() }
            precondition(!session.busy && session.state.isEmpty)
        }
        session.reload()
        await finishRead()
        try await rejects { try await session.changeDNS(["1.1.1.1"], for: "Wi-Fi", from: []) }
        await finishRead()
        precondition(session.current == ["1.1.1.1"] && session.previous == [])
        session.reload("USB")
        await finishRead()
        precondition(session.previous == nil && session.current == ["8.8.8.8"])
        session.reload("Wi-Fi")
        await finishRead()
        precondition(session.previous == [])
        try await session.changeDNS([], for: "Wi-Fi", from: ["1.1.1.1"])
        await finishRead()
        precondition(session.previous == ["1.1.1.1"] && session.current == [])
        await fixture.verify()
        print("PASS DNS undo across service changes after a failed verification")
    }
}
#endif
