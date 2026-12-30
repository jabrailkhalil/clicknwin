import Foundation
import Darwin

// Match the compatibility checks in Mac/backend/store.py. The app can run
// translated on Apple Silicon, so a compile-time architecture check is insufficient.
struct MacHost: Sendable {
    let major: Int
    let minor: Int
    let arm: Bool
    let rosetta: Bool

    static let current: Self = {
        let version = ProcessInfo.processInfo.operatingSystemVersion
        var translated: Int32 = 0
        var length = MemoryLayout.size(ofValue: translated)
        let runningTranslated = sysctlbyname("sysctl.proc_translated", &translated, &length, nil, 0) == 0 && translated == 1
        #if arch(arm64)
        let arm = true
        #else
        let arm = runningTranslated
        #endif
        return Self(major: version.majorVersion, minor: version.minorVersion, arm: arm,
                    rosetta: runningTranslated || FileManager.default.fileExists(atPath: "/Library/Apple/usr/libexec/oah/libRosettaRuntime"))
    }()
}

struct MacRequirement: Sendable {
    var major = 0
    var minor = 0
    var versions: Set<Int> = []
    var armFrom = Int.max
    var rosettaThrough = 0

    func restriction(on host: MacHost) -> String? {
        if (host.major, host.minor) < (major, minor) { return "macOS \(major).\(minor)+" }
        if !versions.isEmpty && !versions.contains(host.major) {
            return "macOS " + versions.sorted().map(String.init).joined(separator: ", ")
        }
        if !host.arm && host.major >= armFrom { return "Apple Silicon" }
        if host.arm && !host.rosetta && host.major <= rosettaThrough { return "Rosetta 2" }
        return nil
    }
}

extension Product {
    var restriction: String? { ClassicCatalog.limits[key]?.restriction(on: .current) }
}
