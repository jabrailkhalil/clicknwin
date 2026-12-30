import Foundation
import CoreServices
import Observation

/// FSEvents retains the callback box until the stream's last queued delivery has drained.
/// We only need a dirty signal, never paths from the event payload.
private final class DiskEventSignal: Sendable {
    let handler: @Sendable () -> Void
    init(_ handler: @escaping @Sendable () -> Void) { self.handler = handler }
}

private final class DiskEventSource {
    private let stream: FSEventStreamRef

    init(_ path: String, event: @escaping @Sendable () -> Void) throws {
        let signal = DiskEventSignal(event)
        var context = FSEventStreamContext(
            version: 0,
            info: Unmanaged.passUnretained(signal).toOpaque(),
            retain: { info in
                guard let info else { return nil }
                _ = Unmanaged<DiskEventSignal>.fromOpaque(info).retain()
                return info
            },
            release: { info in
                if let info { Unmanaged<DiskEventSignal>.fromOpaque(info).release() }
            }, copyDescription: nil)
        let flags = FSEventStreamCreateFlags(kFSEventStreamCreateFlagWatchRoot | kFSEventStreamCreateFlagFileEvents)
        let created = withExtendedLifetime(signal) {
            FSEventStreamCreate(nil, { _, info, count, _, _, _ in
                guard let info, count > 0 else { return }
                Unmanaged<DiskEventSignal>.fromOpaque(info).takeUnretainedValue().handler()
            }, &context, [path] as CFArray, FSEventStreamEventId(kFSEventStreamEventIdSinceNow), 1.5, flags)
        }
        guard let created else { throw POSIXError(.ENOTSUP) }
        FSEventStreamSetDispatchQueue(created, DispatchQueue(label: "dev.clickn.search.events", qos: .utility))
        guard FSEventStreamStart(created) else {
            FSEventStreamInvalidate(created)
            FSEventStreamRelease(created)
            throw POSIXError(.EACCES)
        }
        stream = created
    }

    deinit {
        FSEventStreamStop(stream)
        FSEventStreamInvalidate(stream)
        FSEventStreamRelease(stream)
    }
}

/// Search-only overlay. The original FreeSpace snapshot, selections and reviews are immutable.
/// A new explicit scan or Stop invalidates the ticket before any in-flight result can publish.
@MainActor @Observable
final class DiskRefresh {
    typealias Event = @Sendable () -> Void
    typealias Observe = @MainActor (_ path: String, _ dirty: @escaping Event) throws -> AnyObject
    nonisolated static let limit = 500_000
    private let observe: Observe
    private let settle: Duration
    private let spacing: Duration
    private var watcher: AnyObject?
    private var job: Task<Void, Never>?
    private var idle: (@MainActor () -> Bool)?
    private var folder: DiskIndex.Entry?
    private var ticket = UUID()
    private var nextScan = ContinuousClock.now
    private var pending = false
    private var sourceID: UUID?
    private(set) var index: DiskIndex?
    private(set) var warning = ""
    private(set) var scanning = false
    var active: Bool { watcher != nil }
    var path: String { folder?.path ?? "" }
    var queued: Bool { pending && !scanning }

    init(settle: Duration = .seconds(2), spacing: Duration = .seconds(30),
         observe: @escaping Observe = { try DiskEventSource($0, event: $1) }) {
        self.settle = settle
        self.spacing = spacing
        self.observe = observe
    }

    func available(_ source: DiskIndex) -> Bool {
        !source.limited && source.entries.count - 1 <= Self.limit
    }

    func searchIndex(for snapshot: DiskIndex?) -> DiskIndex? {
        guard let snapshot, snapshot.id == sourceID, let index else { return snapshot }
        return index
    }

    func start(_ source: DiskIndex, whenIdle: @escaping @MainActor () -> Bool) throws {
        stop()
        guard available(source) else { throw POSIXError(.EFBIG) }
        let current = ticket
        let observation = try observe(source.root.path) { [weak self] in
            Task { @MainActor [weak self] in self?.changed(current) }
        }
        watcher = observation
        sourceID = source.id
        folder = source.root
        idle = whenIdle
        // Cover edits made between the initial scan and enabling the event stream.
        changed(current)
    }

    func stop() {
        ticket = UUID()
        watcher = nil
        job?.cancel()
        job = nil
        sourceID = nil
        index = nil
        folder = nil
        idle = nil
        scanning = false
        pending = false
        nextScan = .now
        warning = ""
    }

    private func changed(_ current: UUID) {
        guard current == ticket, active, let root = folder else { return }
        pending = true
        guard job == nil else { return }
        job = Task {
            defer { if current == ticket { job = nil; scanning = false } }
            do {
                while pending && current == ticket {
                    let earliest = max(ContinuousClock.now.advanced(by: settle), nextScan)
                    try await Task.sleep(until: earliest, clock: .continuous)
                    while idle?() != true {
                        try await Task.sleep(for: .seconds(1))
                    }
                    guard current == ticket else { return }
                    scanning = true
                    pending = false
                    let worker = Task.detached(priority: .utility) {
                        try DiskIndex.scan(root.url, limit: DiskRefresh.limit, expectedRoot: root)
                    }
                    let result = try await withTaskCancellationHandler { try await worker.value } onCancel: { worker.cancel() }
                    guard current == ticket, !Task.isCancelled else { return }
                    nextScan = ContinuousClock.now.advanced(by: spacing)
                    scanning = false
                    guard !result.limited else { throw POSIXError(.EFBIG) }
                    if idle?() == true { index = result }
                    else { pending = true }
                }
            } catch {
                guard current == ticket && !Task.isCancelled else { return }
                stop()
                warning = error.localizedDescription
            }
        }
    }
}
