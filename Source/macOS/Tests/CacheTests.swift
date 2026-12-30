import Foundation

@main
struct CacheTests {
    @MainActor static func main() async throws {
        try profileBoundaries()
        let offer = try fixtures()
        try await scheduleChecks(offer)
    }

    private static func profileBoundaries() throws {
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        let allowed: Set<String> = ["cache/Google", "cache/Homebrew", "web/Code/Code Cache"]
        let invalid: Set<String> = [
            "downloads", "tmp", "diagnostics", "edge/EdgeUpdater", "edge/Homebrew", "cache/Example",
            "cache/com.microsoft.EdgeUpdater", "cache/../Documents", "cache/Google/../../Downloads",
            "web/Code/../Cache", "web/Code/Documents", "/Users/guest", "", "cache/", "web/Example/Cache"
        ]
        for key in invalid { precondition(Cache.Scope.profile(key) == nil) }
        precondition(Cache.Scope.namedCache("../Downloads").url == nil)
        let empty = Cache.Profile(ids: invalid, age: .quarter, frequency: .daily)
        precondition(empty.frequency == .off && empty.next == nil && empty.ids.isEmpty)
        let profile = Cache.Profile(ids: allowed.union(invalid), age: .month, frequency: .weekly, now: now)
        precondition(profile.ids == allowed && profile.next == now.addingTimeInterval(7 * 86_400))
        precondition(profile.scopes(excluding: ["cache/Homebrew"]) == [.namedCache("Google"), .web(app: "Code", directory: "Code Cache")])
        let data = try JSONEncoder().encode(profile)
        precondition(Cache.Profile.load(data) == profile)
        precondition(Cache.Profile.load(nil) == .empty)
        precondition(Cache.Profile.load(Data("[]".utf8)) == .empty)
        let encoded = String(decoding: data, as: UTF8.self)
        precondition(!encoded.contains("/Users") && !encoded.contains("Library") && !encoded.contains("Downloads"))
        let unsafe = encoded.replacingOccurrences(of: "Google", with: "Example")
        precondition(Cache.Profile.load(Data(unsafe.utf8)) == .empty)
        let inconsistent = Data(#"{"ids":["cache/Google"],"age":30,"frequency":7}"#.utf8)
        precondition(Cache.Profile.load(inconsistent) == .empty)
        let disabled = profile.rescheduled(.off)
        precondition(disabled.next == nil && disabled.age == .month && disabled.ids == allowed)
        // No root in this profile can be opened; an accidental fallback to the ordinary
        // cache scan would invoke progress and fail the test.
        let none = try Cache.inspect(downloads: false, running: [], diagnostics: true, edge: true,
                                     profile: profile, excluded: allowed) { _ in preconditionFailure("Unexpected scope") }
        precondition(none.groups.isEmpty)
        print("PASS allowlisted cache profile, exclusions, fail-closed decoding, no personal or optional roots")
    }

    private static func fixtures() throws -> Cache.Offer {
        let fm = FileManager.default
        let box = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        try fm.createDirectory(at: box, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: box) }

        func write(_ relative: String, days: Int = 95) throws {
            let item = box.appendingPathComponent(relative)
            try fm.createDirectory(at: item.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(count: 12).write(to: item)
            try fm.setAttributes([.modificationDate: now.addingTimeInterval(-Double(days) * 86_400)], ofItemAtPath: item.path)
        }
        func review(_ relative: String, _ scope: Cache.Scope, age: Cache.Age = .month, running: Set<String> = []) throws -> Cache.Review {
            let disk = try DiskIndex.scan(box.appendingPathComponent(relative))
            return try Cache.review(disk, scope: scope, running: running, excluding: [], age: age, now: now)
        }

        try write("Caches/Google/old.data")
        try write("Caches/Google/14d", days: 14)
        try write("Caches/Google/30d", days: 30)
        try write("Caches/Google/7d", days: 7)
        try write("Caches/Google/db.sqlite")
        for name in ["db.sqlite-wal", "db.sqlite-shm", "db.sqlite-journal", "lookup.DB-WAL", "History-wal",
                     "Draft.pages/Data/image.png", "Backup.sparsebundle/bands/0"] {
            try write("Caches/Google/" + name)
        }
        try write("Caches/Google/.hidden")
        try write("Caches/Homebrew/package.zip")
        try write("Caches/Unknown/private")
        let installer = "MicrosoftEdge-147.0.100.55.dmg"
        let brewed = String(repeating: "a", count: 64) + "--" + installer
        let updater = "Caches/com.microsoft.EdgeUpdater"
        let homebrew = "Caches/Homebrew/downloads"
        for name in [installer, "Downloads/MicrosoftEdge-146.1.2.3.pkg", "Profiles/" + installer,
                     "MicrosoftEdge-1.0.dmg", "other.dmg", installer + ".part", "state.json"] {
            try write(updater + "/" + name)
        }
        try write(updater + "/Download/" + installer, days: 14)
        try write(homebrew + "/" + brewed)
        try write(homebrew + "/nested/" + brewed)
        try write(homebrew + "/abc--" + installer)
        try write(homebrew + "/other.pkg")
        for name in ["app.ips", "app.crash", "test.spin", "test.diag", "test.dpsub", "hang.hang",
                     "App/child.ips", "unrelated.log", "secret.pdf", "cache.txt"] {
            try write("DiagnosticReports/" + name)
        }
        try write("DiagnosticReports/recent.ips", days: 20)
        try fm.createSymbolicLink(at: box.appendingPathComponent("DiagnosticReports/linked.ips"),
                                  withDestinationURL: box.appendingPathComponent("Caches/Google/old.data"))

        let ordinary = try review("Caches", .caches)
        precondition(ordinary.groups.count == 3)
        precondition(!ordinary.groups.flatMap(\.files).contains { $0.name == brewed || $0.name == installer })
        let named = try review("Caches/Google", .namedCache("Google"))
        let group = named.groups[0]
        precondition(group.id == "cache/Google" && group.age == .month && group.recent == 36)
        precondition(group.files.map(\.name) == ["old.data"] && group.omitted == 9)
        let weekly = try review("Caches/Google", .namedCache("Google"), age: .week)
        precondition(weekly.groups[0].files.count == 3 && weekly.recent == 12)
        let active = try review("Caches/Google", .namedCache("Google"), running: ["com.google.chrome.helper"])
        precondition(active.groups[0].busy && Cache.Offer(active).files == 0)
        let package = try review("Caches/Homebrew", .namedCache("Homebrew"))
        precondition(!package.groups[0].files.contains { $0.name.contains("MicrosoftEdge") })

        let reports = try review("DiagnosticReports", .diagnostics)
        precondition(reports.groups[0].manual && reports.groups[0].files.count == 6 && reports.recent == 12)
        precondition(Cache.Scope.diagnostics.shallow && Cache.Scope.edgeHomebrew.shallow)
        let edge = try review(updater, .edgeUpdates)
        precondition(edge.groups[0].manual && edge.groups[0].files.count == 2 && edge.recent == 12)
        let activeEdge = try review(updater, .edgeUpdates, running: ["com.microsoft.edgeupdater.helper"])
        precondition(activeEdge.groups[0].busy)
        let brewedEdge = try review(homebrew, .edgeHomebrew)
        precondition(brewedEdge.groups[0].manual && brewedEdge.groups[0].files.map(\.name) == [brewed])

        var all = Cache.Review(groups: ordinary.groups + reports.groups + edge.groups + brewedEdge.groups)
        let selected = Set(all.groups.map(\.id))
        let eligible = Cache.Profile.eligible(all, selected: selected, choices: [:], excluded: [])
        precondition(eligible == ["cache/Google", "cache/Homebrew"])
        let filtered = Cache.Profile.eligible(all, selected: selected, choices: [group.id: [group.files[0].id]],
                                              excluded: ["cache/Homebrew"])
        precondition(filtered.isEmpty)
        let offer = Cache.Offer(all, excluding: ["cache/Homebrew"], now: now)
        precondition(offer.files == 1 && offer.bytes == 12 && !offer.partial && !offer.failed)
        all.partial = true
        precondition(Cache.Profile.eligible(all, selected: selected, choices: [:], excluded: []).isEmpty)
        precondition(Cache.Offer(all).partial)
        print("PASS cache age bounds, stale data, manual diagnostics and Edge installers, whole categories only")
        return offer
    }

    @MainActor private final class Probe {
        var idle = true
        var checks = 0
        var scans = 0
        var writes = [Cache.Profile]()
        var delay = false
        var fail = false

        func attach(_ schedule: CacheSchedule, offer: Cache.Offer) {
            schedule.start(retry: .milliseconds(5), idle: {
                self.checks += 1
                return self.idle
            }, scan: { profile in
                self.scans += 1
                precondition(profile.ids == ["cache/Google"])
                if self.delay { try? await Task.sleep(for: .seconds(5)) }
                if self.fail { throw POSIXError(.EIO) }
                return offer
            }, persist: { profile in self.writes.append(profile) })
        }

        func wait(_ condition: () -> Bool) async throws {
            for _ in 0..<500 {
                if condition() { return }
                try await Task.sleep(for: .milliseconds(5))
            }
            preconditionFailure("Scheduler timeout")
        }
    }

    @MainActor private static func scheduleChecks(_ offer: Cache.Offer) async throws {
        let off = Cache.Profile(ids: ["cache/Google"], age: .month)
        let schedule = CacheSchedule(profile: .empty)
        let probe = Probe()
        probe.attach(schedule, offer: offer)
        precondition(!schedule.armed)
        schedule.replace(off)
        probe.attach(schedule, offer: offer)
        precondition(!schedule.armed && probe.scans == 0 && probe.checks == 0 && probe.writes.isEmpty)
        schedule.replace(off.rescheduled(.weekly))
        probe.attach(schedule, offer: offer)
        try await Task.sleep(for: .milliseconds(15))
        precondition(schedule.armed && !schedule.running && probe.checks == 0 && probe.writes.isEmpty)

        let overdue = off.rescheduled(.daily, now: Date(timeIntervalSinceNow: -90_000))
        schedule.replace(overdue)
        probe.idle = false
        probe.attach(schedule, offer: offer)
        probe.attach(schedule, offer: offer)
        try await probe.wait { probe.checks > 1 }
        precondition(!schedule.running && probe.writes.isEmpty && probe.scans == 0)
        probe.idle = true
        try await probe.wait { schedule.pending != nil }
        precondition(schedule.pending == offer && probe.scans == 1 && probe.writes.count == 1)
        precondition(schedule.profile == probe.writes[0] && schedule.profile.next!.timeIntervalSinceNow > 86_300)
        schedule.dismiss()
        precondition(schedule.pending == nil)
        schedule.replace(overdue)
        probe.delay = true
        probe.attach(schedule, offer: offer)
        try await probe.wait { schedule.running && probe.scans == 2 }
        schedule.replace(off)
        try await Task.sleep(for: .milliseconds(20))
        precondition(!schedule.armed && !schedule.running && schedule.pending == nil && probe.writes.count == 1)
        probe.delay = false
        probe.fail = true
        schedule.replace(overdue)
        probe.attach(schedule, offer: offer)
        try await probe.wait { schedule.pending?.failed == true }
        precondition(!schedule.running && probe.writes.count == 2 && probe.scans == 3)
        schedule.replace(.empty)
        precondition(!schedule.armed && schedule.pending == nil)
        print("PASS schedule off by default, busy deferral, single summary, cancellation race, retry and failure")
    }
}
