import Foundation

struct SettingsSnapshot {
    var values: [String: String] = [:]
    var unavailable: [String: String] = [:]
}

struct SettingsChange: Identifiable {
    let spec: MacSetting
    let before: String
    let after: String
    var id: String { spec.id }
}

/// Read one exact domain, not the merged defaults search list. Removing a key
/// restores inheritance, including when a preference was never set on this Mac.
struct SettingsPreferences {
    var read: (MacSetting) throws -> String
    var write: (MacSetting, String) throws -> Void

    static func system(local: AppPreferences = .standard) -> Self {
        Self(read: { spec in
            let domain = spec.domain.domain as CFString
            let key = spec.key as CFString
            if CFPreferencesAppValueIsForced(key, domain) { throw SettingsError.unsupported(spec.title) }
            if spec.domain == .local && local.portable {
                return try spec.symbolicValue(local.object(forKey: spec.key))
            }
            let original = CFPreferencesCopyValue(key, domain, kCFPreferencesCurrentUser, kCFPreferencesAnyHost)
            return try spec.symbolicValue(original)
        }, write: { spec, value in
            let domain = spec.domain.domain as CFString
            let key = spec.key as CFString
            guard !CFPreferencesAppValueIsForced(key, domain) else { throw SettingsError.unsupported(spec.title) }
            let raw = try spec.propertyListValue(value)
            if spec.domain == .local {
                try local.store(raw, forKey: spec.key)
                if local.portable { return }
            } else {
                CFPreferencesSetValue(key, raw.map { $0 as CFPropertyList }, domain,
                                      kCFPreferencesCurrentUser, kCFPreferencesAnyHost)
            }
            guard CFPreferencesSynchronize(domain, kCFPreferencesCurrentUser, kCFPreferencesAnyHost) else {
                throw SettingsError.save(spec.title)
            }
        })
    }

    func snapshot() -> SettingsSnapshot {
        var result = SettingsSnapshot()
        for spec in MacSetting.all {
            do { result.values[spec.id] = try read(spec) }
            catch { result.unavailable[spec.id] = error.localizedDescription }
        }
        return result
    }

    static func plan(_ values: [String: String], against baseline: SettingsSnapshot) throws -> [SettingsChange] {
        let catalog = MacSetting.byID
        guard values.keys.allSatisfy({ catalog[$0] != nil }) else { throw SettingsError.invalid }
        var changes = [SettingsChange]()
        for spec in MacSetting.all {
            guard let desired = values[spec.id] else { continue }
            guard let before = baseline.values[spec.id] else { throw SettingsError.unsupported(spec.title) }
            guard spec.accepts(desired), spec.accepts(before) else { throw SettingsError.invalid }
            if before != desired {
                changes.append(SettingsChange(spec: spec, before: before, after: desired))
            }
        }
        return changes
    }

    /// The caller previews exactly these changes. Validate all keys first, then
    /// checkpoint and recheck each value before writing to avoid stale edits.
    func apply(_ changes: [SettingsChange], checkpoint: (SettingsProfile) throws -> Void) throws {
        if changes.isEmpty { return }
        var saved: [String: String] = [:]
        for change in changes {
            guard change.spec.accepts(change.before), change.spec.accepts(change.after),
                  saved.updateValue(change.before, forKey: change.id) == nil else { throw SettingsError.invalid }
            guard try read(change.spec) == change.before else { throw SettingsError.changed(change.spec.title) }
        }
        try checkpoint(SettingsProfile(values: saved))
        var touched = [SettingsChange]()
        do {
            for change in changes {
                guard try read(change.spec) == change.before else { throw SettingsError.changed(change.spec.title) }
                touched.append(change)
                try write(change.spec, change.after)
                guard try read(change.spec) == change.after else { throw SettingsError.save(change.spec.title) }
            }
        } catch {
            var failed = [String]()
            for change in touched.reversed() {
                do {
                    let current = try read(change.spec)
                    if current == change.before { continue }
                    // Do not undo external changes made while this transaction ran.
                    guard current == change.after else { throw SettingsError.changed(change.spec.title) }
                    try write(change.spec, change.before)
                    guard try read(change.spec) == change.before else { throw SettingsError.save(change.spec.title) }
                } catch { failed.append(change.spec.title) }
            }
            if !failed.isEmpty { throw SettingsError.rollback(failed.joined(separator: ", ")) }
            throw error
        }
    }
}

struct SettingsStorage {
    private let folder: URL
    init(folder: URL? = nil) {
        self.folder = folder ?? AppData.directory.appendingPathComponent("Settings", isDirectory: true)
    }

    private func prepare() throws {
        let fm = FileManager.default
        try fm.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let info = try folder.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
        guard info.isDirectory == true, info.isSymbolicLink != true else { throw SettingsError.invalid }
    }

    var custom: URL { folder.appendingPathComponent("MySettings.json") }

    func saveCustom(_ profile: SettingsProfile) throws {
        try prepare()
        try profile.encode().write(to: custom, options: .atomic)
    }

    @discardableResult
    func checkpoint(_ profile: SettingsProfile) throws -> URL {
        try prepare()
        let prefix = profile.finderPreviews == nil ? "Before-" : "Before-Finder-"
        let url = folder.appendingPathComponent(prefix + UUID().uuidString + ".json")
        let bytes = try profile.encode()
        try bytes.write(to: url, options: .atomic)
        let saved = try SettingsProfile.read(url)
        guard saved.values == profile.values, saved.finderPreviews == profile.finderPreviews,
              saved.programs == profile.programs else { throw SettingsError.save(url.lastPathComponent) }
        return url
    }

    var backups: [URL] {
        let files = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.contentModificationDateKey])) ?? []
        return files.filter { $0.lastPathComponent.hasPrefix("Before-") && $0.pathExtension == "json" }
            .sorted { Self.date($0) > Self.date($1) }
    }

    var lastFinderBackup: URL? { backups.first { $0.lastPathComponent.hasPrefix("Before-Finder-") } }

    static func date(_ url: URL) -> Date {
        (try? url.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate) ?? .distantPast
    }
}

// Finder-only options are restored from the Finder panel. A single verified
// record per option survives relaunches without being offered as a v4 profile.
extension SettingsStorage {
    struct FinderRecord: Codable, Equatable {
        fileprivate let option: FinderViewOption
        fileprivate let previous: Bool
        fileprivate let id: UUID
    }

    private func recordURL(_ option: FinderViewOption) -> URL {
        folder.appendingPathComponent("Finder-" + option.rawValue + ".json")
    }

    func previous(_ option: FinderViewOption) throws -> Bool? {
        try record(option)?.previous
    }

    private func record(_ option: FinderViewOption) throws -> FinderRecord? {
        let url = recordURL(option)
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        let info = try url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey])
        guard info.isRegularFile == true, info.isSymbolicLink != true, let size = info.fileSize, size <= 1024 else {
            throw SettingsError.invalid
        }
        let saved = try JSONDecoder().decode(FinderRecord.self, from: Data(contentsOf: url))
        guard saved.option == option else { throw SettingsError.invalid }
        return saved
    }

    func checkpoint(_ option: FinderViewOption, before: Bool) throws -> (current: FinderRecord, old: FinderRecord?) {
        try prepare()
        let old = try record(option)
        let current = FinderRecord(option: option, previous: before, id: UUID())
        try JSONEncoder().encode(current).write(to: recordURL(option), options: .atomic)
        guard try record(option) == current else { throw SettingsError.save(option.title) }
        return (current, old)
    }

    // A stale request or a verified rollback must preserve the previous
    // restore point. Never replace a newer checkpoint.
    func discard(_ checkpoint: (current: FinderRecord, old: FinderRecord?)) throws {
        let option = checkpoint.current.option
        guard try record(option) == checkpoint.current else { throw SettingsError.changed(option.title) }
        if let old = checkpoint.old {
            try JSONEncoder().encode(old).write(to: recordURL(option), options: .atomic)
        } else {
            try FileManager.default.removeItem(at: recordURL(option))
        }
        guard try record(option) == checkpoint.old else { throw SettingsError.save(option.title) }
    }
}
