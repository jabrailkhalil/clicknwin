import Foundation

@main
struct DiskRefreshTests {
    @MainActor private final class Observer {
        var signals: [DiskRefresh.Event] = []
        var idle = true
    }

    @MainActor private static func waitUntil(_ condition: () -> Bool) async throws {
        let deadline = ContinuousClock.now.advanced(by: .seconds(8))
        while !condition() {
            if ContinuousClock.now >= deadline { throw POSIXError(.ETIMEDOUT) }
            try await Task.sleep(for: .milliseconds(10))
        }
    }

    // Set CLICKNWIN_TEST_FSEVENTS=1 where the test runner can talk to fseventsd.
    // The regular suite uses synthetic events and also runs inside a restricted sandbox.
    @MainActor private static func checkEvents(_ folder: URL) async throws {
        let fm = FileManager.default
        let child = folder.appendingPathComponent("nested")
        try fm.createDirectory(at: child, withIntermediateDirectories: false)
        let source = try DiskIndex.scan(folder)
        let refresh = DiskRefresh(settle: .milliseconds(100), spacing: .milliseconds(200))
        try refresh.start(source) { true }
        defer { refresh.stop() }
        try await waitUntil { refresh.index != nil }
        let file = child.appendingPathComponent("fixture")
        try Data(count: 12).write(to: file)
        try await waitUntil { refresh.index?.root.size == 12 }
        try Data(count: 37).write(to: file)
        try await waitUntil { refresh.index?.root.size == 37 }
        try fm.removeItem(at: file)
        try await waitUntil { refresh.index?.root.files == 0 }
        print("PASS native FSEvents create, resize and remove in a nested temporary folder")
    }

    @MainActor static func main() async throws {
        let fm = FileManager.default
        let box = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        let root = box.appendingPathComponent("watched")
        let other = box.appendingPathComponent("other")
        try fm.createDirectory(at: root, withIntermediateDirectories: true)
        try fm.createDirectory(at: other, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: box) }
        let source = try DiskIndex.scan(root)
        let unrelated = try DiskIndex.scan(other)
        let observer = Observer()
        let live = DiskRefresh(settle: .milliseconds(10), spacing: .milliseconds(250)) { _, signal in
            observer.signals.append(signal)
            return NSObject()
        }
        precondition(observer.signals.isEmpty && !live.active)
        let started = ContinuousClock.now
        try live.start(source) { observer.idle }
        try await waitUntil { live.index != nil }
        precondition(live.active && observer.signals.count == 1)
        let initial = live.index?.id
        try Data(count: 12).write(to: root.appendingPathComponent("first.txt"))
        // A loaded runner can take longer than the entire scan interval to
        // schedule us again. Hold the scan until the event queue is observable.
        observer.idle = false
        for _ in 0..<100 { observer.signals[0]() }
        try await waitUntil { live.queued }
        precondition(!live.scanning && live.index?.id == initial)
        observer.idle = true
        try await waitUntil { live.index?.root.files == 1 }
        precondition(ContinuousClock.now >= started.advanced(by: .milliseconds(250)))
        precondition(source.root.files == 0 && live.searchIndex(for: source)?.root.size == 12)
        precondition(live.searchIndex(for: unrelated)?.id == unrelated.id)
        let published = live.index?.id
        try await Task.sleep(for: .milliseconds(300))
        precondition(published == live.index?.id)
        print("PASS opt-in only, coalescing, rate limiting, independent search and FreeSpace snapshots")

        observer.idle = false
        try Data(count: 15).write(to: root.appendingPathComponent("second.txt"))
        observer.signals[0]()
        try await waitUntil { live.queued }
        precondition(live.queued && !live.scanning && live.index?.id == published)
        observer.idle = true
        try await waitUntil { live.index?.root.files == 2 }
        live.stop()
        precondition(!live.active && live.index == nil && live.searchIndex(for: source)?.id == source.id)
        try live.start(unrelated) { observer.idle }
        try await waitUntil { live.index != nil }
        observer.signals[0]()
        try await Task.sleep(for: .milliseconds(60))
        precondition(!live.queued && live.index?.root.path == unrelated.root.path)
        observer.signals[1]()
        live.stop()
        try await Task.sleep(for: .milliseconds(60))
        precondition(!live.active && live.index == nil)
        print("PASS busy deferral, stop and stale watcher callbacks after switching folders")

        try fm.moveItem(at: root, to: box.appendingPathComponent("old"))
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        try live.start(source) { true }
        try await waitUntil { !live.active }
        precondition(!live.warning.isEmpty && live.index == nil)
        let stale = try? DiskIndex.scan(root, expectedRoot: source.root)
        precondition(stale == nil)
        print("PASS a new directory at the same path cannot inherit the previous search scope")
        if ProcessInfo.processInfo.environment["CLICKNWIN_TEST_FSEVENTS"] == "1" {
            try await checkEvents(other)
        }
    }
}
