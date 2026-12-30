import Foundation
import Observation

@MainActor @Observable
final class MacReleaseCenter {
    private static let consentKey = "macRelease.automatic"
    private static let skipKey = "macRelease.skipped"
    private let preferences: AppPreferences?
    private let load: @Sendable () async throws -> MacRelease?
    private let wait: @Sendable () async throws -> Void

    init(preferences: AppPreferences? = .standard, load: @escaping @Sendable () async throws -> MacRelease? = MacRelease.check,
         wait: @escaping @Sendable () async throws -> Void = { try await Task.sleep(for: .seconds(MacRelease.interval)) }) {
        self.preferences = preferences
        self.load = load
        self.wait = wait
        self.automatic = preferences?.bool(forKey: Self.consentKey) ?? false
        self.skipped = preferences?.string(forKey: Self.skipKey) ?? ""
    }

    var automatic: Bool {
        didSet {
            preferences?.set(automatic, forKey: Self.consentKey)
            if automatic { start() }
            else {
                timer?.cancel()
                timer = nil
                if background {
                    // A manual check can start immediately, even while the old
                    // URLSession is still delivering its cancellation.
                    request?.cancel()
                    request = nil
                    busy = false
                    background = false
                }
            }
        }
    }
    var skipped: String {
        didSet { preferences?.set(skipped, forKey: Self.skipKey) }
    }
    private(set) var release: MacRelease?
    private(set) var checked: Date?
    private(set) var errorText: String?
    private(set) var busy = false
    var dismissed: MacVersion?

    @ObservationIgnored private var timer: Task<Void, Never>?
    @ObservationIgnored private var request: Task<Void, Never>?
    @ObservationIgnored private var background = false

    var notice: MacRelease? {
        guard errorText == nil, let release, release.version > MacRelease.installed,
              release.version.description != skipped, release.version != dismissed else { return nil }
        return release
    }

    /// Enabling starts a check immediately. Recreating the main view never starts a second timer.
    func start() {
        guard automatic, timer == nil else { return }
        check(background: true)
        timer = Task { [weak self, wait] in
            while !Task.isCancelled {
                do { try await wait() } catch { break }
                guard let self, self.automatic, !Task.isCancelled else { break }
                self.check(background: true)
            }
        }
    }

    func check(background: Bool = false) {
        guard !busy, !background || automatic else { return }
        self.background = background
        busy = true
        errorText = nil
        request = Task {
            // A cancelled task no longer owns the status of the next check.
            defer {
                if !Task.isCancelled {
                    request = nil
                    busy = false
                    self.background = false
                }
            }
            guard !Task.isCancelled, !background || automatic else { return }
            do {
                let response = try await load()
                guard !Task.isCancelled else { return }
                release = response
                checked = Date()
            } catch {
                if !Task.isCancelled { errorText = error.localizedDescription }
            }
        }
    }
}
