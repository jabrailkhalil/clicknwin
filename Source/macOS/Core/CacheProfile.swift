import Foundation
import Observation

extension Cache {
    enum Age: Int, CaseIterable, Codable, Sendable {
        case week = 7, twoWeeks = 14, month = 30, twoMonths = 60, quarter = 90

        func cutoff(_ now: Date) -> Date { now.addingTimeInterval(-Double(rawValue) * 86_400) }
    }

    enum Frequency: Int, CaseIterable, Codable, Sendable {
        case off = 0, daily = 1, weekly = 7, monthly = 30

        func next(after now: Date) -> Date? {
            self == .off ? nil : now.addingTimeInterval(Double(rawValue) * 86_400)
        }
    }

    // Only whole, recognized cache categories can be replayed. File IDs and paths are
    // specific to one review and must never be treated as future authorizations.
    struct Profile: Codable, Equatable, Sendable {
        let ids: Set<String>
        let age: Age
        let frequency: Frequency
        let next: Date?

        static let empty = Profile(ids: [], age: .week)
        static let key = "disk.cleanup.profile.v1"

        init(ids: Set<String>, age: Age, frequency: Frequency = .off, now: Date = Date()) {
            self.ids = ids.filter { Scope.profile($0) != nil }
            self.age = age
            self.frequency = self.ids.isEmpty ? .off : frequency
            next = self.frequency.next(after: now)
        }

        static func load(_ data: Data?) -> Self {
            guard let data, data.count < 64_000,
                  let decoded = try? JSONDecoder().decode(Self.self, from: data),
                  !decoded.ids.isEmpty,
                  decoded.ids.allSatisfy({ Scope.profile($0) != nil }),
                  (decoded.frequency == .off) == (decoded.next == nil),
                  decoded.next.map({ $0.timeIntervalSince1970.isFinite && $0.timeIntervalSince1970 > 0 }) ?? true
            else { return .empty }
            return decoded
        }

        func scopes(excluding: Set<String>) -> [Scope] {
            ids.subtracting(excluding).sorted().compactMap(Scope.profile)
        }

        func rescheduled(_ frequency: Frequency, now: Date = Date()) -> Self {
            Self(ids: ids, age: age, frequency: frequency, now: now)
        }

        static func eligible(_ review: Review?, selected: Set<String>, choices: [String: Set<Int>],
                             excluded: Set<String>) -> Set<String> {
            guard let review, !review.partial else { return [] }
            return Set(review.groups.compactMap { group in
                guard group.available, selected.contains(group.id), !excluded.contains(group.id),
                      Scope.profile(group.id) != nil, !group.manual, choices[group.id] == nil
                else { return nil }
                return group.id
            })
        }
    }

    struct Offer: Sendable, Equatable {
        let date: Date
        let files: Int
        let bytes: Int64
        let partial: Bool
        let skipped: Int
        let failed: Bool

        init(_ review: Review?, excluding excluded: Set<String> = [], now: Date = Date()) {
            let groups = review?.groups.filter {
                $0.available && !$0.manual && !excluded.contains($0.id) && Scope.profile($0.id) != nil
            } ?? []
            files = groups.reduce(0) { $0 + $1.files.count }
            bytes = groups.reduce(0) { $0 + $1.bytes }
            partial = review?.partial ?? false
            skipped = review?.excluded ?? 0
            failed = review == nil
            date = now
        }
    }
}

// One app-lifetime timer. A scan can produce a summary only; no file queue or
// permission to move files survives it. Opening the summary always starts a new review.
@MainActor @Observable
final class CacheSchedule {
    private(set) var profile: Cache.Profile
    private(set) var pending: Cache.Offer?
    private(set) var running = false
    @ObservationIgnored private var worker: Task<Void, Never>?
    @ObservationIgnored private var ticket = UUID()
    var armed: Bool { worker != nil }

    init(profile: Cache.Profile) { self.profile = profile }

    func dismiss() { pending = nil }

    func replace(_ replacement: Cache.Profile) {
        ticket = UUID()
        worker?.cancel()
        worker = nil
        running = false
        pending = nil
        profile = replacement
    }

    func start(retry: Duration = .seconds(60), idle: @escaping @MainActor () -> Bool,
               scan: @escaping @MainActor (Cache.Profile) async throws -> Cache.Offer,
               persist: @escaping @MainActor (Cache.Profile) -> Void) {
        guard worker == nil, !profile.ids.isEmpty, profile.frequency != .off, profile.next != nil else { return }
        let current = ticket
        worker = Task { [weak self] in
            while !Task.isCancelled, self?.ticket == current, let profile = self?.profile, let due = profile.next {
                let delay = due.timeIntervalSinceNow
                if delay > 0 {
                    // Re-evaluate the wall clock after sleep and on long intervals.
                    try? await Task.sleep(for: .seconds(min(3600, delay)))
                    continue
                }
                guard idle() else {
                    try? await Task.sleep(for: retry)
                    continue
                }
                self?.running = true
                let summary: Cache.Offer
                do { summary = try await scan(profile) }
                catch { summary = Cache.Offer(nil) }
                guard !Task.isCancelled, self?.ticket == current else { return }
                self?.running = false
                self?.pending = summary
                let nextProfile = profile.rescheduled(profile.frequency)
                self?.profile = nextProfile
                persist(nextProfile)
            }
        }
    }
}
