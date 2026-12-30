import Foundation

/// A snapshot for the package shown in the confirmation sheet. No executable
/// names, arguments or install sources are taken from the receipt.
struct BrewReceipt: Equatable, Sendable {
    let version: String
    let stamp: PackageStamp
    let unsafeLinks: Bool
    private let appStamps: [String: PackageStamp]
    var appPaths: Dictionary<String, PackageStamp>.Keys { appStamps.keys }

    private struct Receipt: Decodable {
        let source: Source
        struct Source: Decodable {
            let tap: String
            let version: String?
        }
    }

    private static func metadata(_ url: URL, tap: String) -> (Receipt, PackageStamp)? {
        guard let stamp = PackageStamp(url),
              let flags = try? url.resourceValues(forKeys: [.fileSizeKey, .isRegularFileKey]),
              flags.isRegularFile == true, (flags.fileSize ?? Int.max) < 4_000_000,
              let data = try? Data(contentsOf: url), let info = try? JSONDecoder().decode(Receipt.self, from: data),
              info.source.tap == tap else { return nil }
        return (info, stamp)
    }

    static func directory(_ item: BrewPackage, prefix: URL) -> URL {
        prefix.appendingPathComponent(item.formula ? "Cellar" : "Caskroom").appendingPathComponent(item.token)
    }

    static func read(_ item: BrewPackage, prefix: URL) -> Self? {
        let fm = FileManager.default
        let folder = directory(item, prefix: prefix)
        guard PackageStamp(folder) != nil else { return nil }
        if item.formula {
            guard let versions = try? fm.contentsOfDirectory(atPath: folder.path) else { return nil }
            for version in versions.sorted(by: { $0.localizedStandardCompare($1) == .orderedDescending }) where !version.hasPrefix(".") {
                let url = folder.appendingPathComponent(version).appendingPathComponent("INSTALL_RECEIPT.json")
                if let (_, stamp) = metadata(url, tap: "homebrew/core") {
                    return Self(version: version, stamp: stamp, unsafeLinks: false, appStamps: [:])
                }
            }
            return nil
        }

        let url = folder.appendingPathComponent(".metadata/INSTALL_RECEIPT.json")
        guard let (info, stamp) = metadata(url, tap: "homebrew/cask"),
              let version = info.source.version, !version.isEmpty, !version.hasPrefix("."),
              !version.contains("/"), version.utf8.count <= 255 else { return nil }
        let directory = folder.appendingPathComponent(version)
        guard PackageStamp(directory) != nil else { return nil }
        var appStamps = [String: PackageStamp]()
        var unsafe = false
        // Homebrew links Caskroom/<token>/<version>/<name>.app to the installed bundle.
        // Use these links only for association; they are never deletion targets.
        guard let children = try? fm.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil) else { return nil }
        let links = children.filter { $0.pathExtension.lowercased() == "app" }
        for child in links {
            guard let dest = try? fm.destinationOfSymbolicLink(atPath: child.path), dest.hasPrefix("/") else {
                unsafe = true
                continue
            }
            let target = URL(fileURLWithPath: dest).standardizedFileURL
            let expected = item.product?.app.lowercased() ?? ""
            let actual = target.lastPathComponent.lowercased()
            guard target.path == dest, target.pathExtension.lowercased() == "app", let appStamp = PackageStamp(target),
                  actual == child.lastPathComponent.lowercased() || actual == expected,
                  links.count != 1 || expected.isEmpty || actual == expected,
                  AppInventory.roots.contains(where: { target.path.hasPrefix($0.path + "/") }),
                  !ApplicationInfo(target).protected else {
                unsafe = true
                continue
            }
            appStamps[target.path] = appStamp
        }
        return Self(version: version, stamp: stamp, unsafeLinks: unsafe, appStamps: appStamps)
    }
}
