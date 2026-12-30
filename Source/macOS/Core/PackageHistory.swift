import Foundation
import Security
import CryptoKit
import Darwin

/// Only descriptive fields are persisted. A decoded record can never authorize a file move.
struct PackageEvent: Codable, Sendable {
    let action: BrewAction
    let name: String
    let packageID: String?
    let bundleID: String?
    let previous: String?
    let version: String?
    private(set) var evidence: PackageEvidence? = nil

    private enum CodingKeys: String, CodingKey { case action, name, packageID, bundleID, previous, version }

    init(_ action: BrewAction, name: String, package: BrewPackage?, bundleID: String?,
         previous: String?, version: String?, evidence: PackageEvidence? = nil) {
        self.action = action
        self.name = Self.label(name)
        self.packageID = package?.id
        self.bundleID = bundleID.flatMap { PackageTrace.accepts($0) ? $0 : nil }
        self.previous = previous.map(Self.label)
        self.version = version.map(Self.label)
        if action == .uninstall, let evidence, evidence.app.bundleID == self.bundleID,
           evidence.item == package { self.evidence = evidence }
    }

    private static func label(_ value: String) -> String {
        String(value.unicodeScalars.filter { !CharacterSet.controlCharacters.contains($0) && $0 != "/" }.prefix(190))
    }

    var valid: Bool {
        guard !name.isEmpty, [name, packageID, previous, version].compactMap({ $0 }).allSatisfy({ Self.label($0) == $0 }),
              bundleID.map(PackageTrace.accepts) ?? true else { return false }
        if let packageID {
            let parts = packageID.split(separator: ":", omittingEmptySubsequences: false)
            return parts.count == 2 && ["cask", "formula"].contains(parts[0]) &&
                BrewPackage(token: String(parts[1]), formula: parts[0] == "formula") != nil
        }
        return action == .uninstall
    }

    var summary: String {
        let verb: String
        switch action {
        case .install: verb = tr("Установка", "Installation")
        case .upgrade: verb = tr("Обновление", "Update")
        case .uninstall: verb = tr("Удаление", "Removal")
        }
        let versions = [previous, version].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " → ")
        return [verb, versions, packageID, bundleID].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " · ")
    }

    static func component(_ token: String, name: String, before: [BrewPackage: String],
                          after: [BrewPackage: String]) -> Self? {
        guard let item = BrewPackage(token: token, formula: true), let version = after[item],
              !version.isEmpty, before[item] != version else { return nil }
        return Self(before[item] == nil ? .install : .upgrade, name: name, package: item,
                    bundleID: nil, previous: before[item], version: version)
    }

    static func latestRemoval(_ id: UUID, in entries: [ActivityRecord]) -> PackageEvidence? {
        guard let index = entries.firstIndex(where: { $0.id == id }), let event = entries[index].package,
              event.action == .uninstall, let bundle = event.bundleID, let evidence = event.evidence else { return nil }
        for earlier in entries.prefix(index) {
            guard let change = earlier.package else { continue }
            if change.bundleID?.lowercased() == bundle.lowercased() ||
                (change.packageID != nil && change.packageID == event.packageID) { return nil }
        }
        return evidence
    }
}

extension ApplicationInfo {
    /// A bundle ID in an arbitrary Info.plist is not authority over a user's data.
    /// Require a matching signed identifier, a trusted Apple chain and a developer team.
    func verifiedIdentifier() -> Bool {
        guard unchanged(), let bundleID, PackageTrace.accepts(bundleID) else { return false }
        var code: SecStaticCode?
        var rule: SecRequirement?
        var info: CFDictionary?
        let flags = SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSDoNotValidateResources)
            .union([.checkTrustedAnchors, .noNetworkAccess])
        guard SecStaticCodeCreateWithPath(url as CFURL, [], &code) == errSecSuccess, let code,
              SecRequirementCreateWithString("anchor apple generic" as CFString, [], &rule) == errSecSuccess, let rule,
              SecStaticCodeCheckValidity(code, flags, rule) == errSecSuccess,
              SecCodeCopySigningInformation(code, SecCSFlags(rawValue: kSecCSSigningInformation), &info) == errSecSuccess,
              let fields = info as? [String: Any],
              fields[kSecCodeInfoIdentifier as String] as? String == bundleID,
              let team = fields[kSecCodeInfoTeamIdentifier as String] as? String, !team.isEmpty else { return false }
        return unchanged()
    }
}

struct PackageEvidence: Sendable {
    let app: ApplicationInfo
    let item: BrewPackage?
    private let marks: [String: Data]

    init?(app: ApplicationInfo, item: BrewPackage?, traces: [PackageTrace]) {
        guard !traces.isEmpty, app.verifiedIdentifier() else { return nil }
        self.app = app
        self.item = item
        var results = [String: Data]()
        for trace in traces { results[trace.id] = trace.fingerprint() }
        guard !results.isEmpty, app.unchanged() else { return nil }
        marks = results
    }

    var removed: Bool {
        guard PackageStamp.missing(app.url) else { return false }
        if let item { return Homebrew.uninstalled(item) }
        return true
    }

    func known(_ trace: PackageTrace) -> Bool { marks[trace.id] != nil }

    func matches(_ trace: PackageTrace) -> Bool {
        guard let initial = marks[trace.id] else { return false }
        return trace.fingerprint() == initial
    }
}

extension PackageTrace {
    /// Keep a bounded, in-memory fingerprint of filesystem identities and change times.
    /// Inaccessible trees, links, foreign owners, nested software and volumes are view-only.
    func fingerprint() -> Data? {
        guard unchanged(), let original = PackageStamp(url),
              original.directory == (url.deletingLastPathComponent().lastPathComponent != "Preferences") else { return nil }
        var queue = [url], count = 0
        var digest = SHA256()
        while let current = queue.popLast() {
            count += 1
            guard count <= 4096, !Task.isCancelled, let stamp = PackageStamp(current), stamp.user == geteuid(),
                  stamp.device == original.device, stamp.directory || !stamp.executable,
                  !["app", "pkg", "framework", "kext", "xpc", "bundle"].contains(current.pathExtension.lowercased()) else {
                return nil
            }
            let identity = "\(stamp.device):\(stamp.inode):\(stamp.bytes):\(stamp.mtime):\(stamp.nanoseconds):\(stamp.ctime):\(stamp.ctimeNanoseconds)"
            digest.update(data: Data((current.path + "\0" + identity + "\0").utf8))
            if stamp.directory {
                guard let names = try? FileManager.default.contentsOfDirectory(atPath: current.path),
                      count + queue.count + names.count <= 4096 else { return nil }
                for name in names.sorted() { queue.append(current.appendingPathComponent(name)) }
            }
        }
        return unchanged() ? Data(digest.finalize()) : nil
    }
}
