import Foundation
import CryptoKit
import Darwin

@main
struct PackageCacheTests {
    private static let firefox = BrewPackage(token: "firefox", formula: false)!
    private static let sevenzip = BrewPackage(token: "sevenzip", formula: true)!

    private static func reject(_ action: () throws -> Void, line: UInt = #line) {
        do { try action(); fatalError("Expected refusal at line \(line)") } catch {}
    }

    private static func rejectFetch(root: String, file: String, line: UInt = #line) async {
        do {
            _ = try await PackageCache.fetch(firefox) { args in
                args == ["--cache"] ? root : file
            }
            fatalError("Accepted invalid cache entry at line \(line)")
        } catch {}
    }

    static func main() async throws {
        let fm = FileManager.default
        let temp = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: temp, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: temp) }
        let root = URL(fileURLWithPath: try DiskStamp.canonical(temp), isDirectory: true)
        let cache = root.appendingPathComponent("Homebrew cache", isDirectory: true)
        let downloads = cache.appendingPathComponent("downloads", isDirectory: true)
        try fm.createDirectory(at: downloads, withIntermediateDirectories: true)
        func file(_ prefix: String, _ name: String) -> URL {
            downloads.appendingPathComponent(String(repeating: prefix, count: 64) + "--" + name)
        }
        let browser = file("a", "Firefox 152.dmg")
        let tool = file("b", "sevenzip.arm64.bottle.tar.gz")
        let dependency = file("c", "xz.tar.gz")
        let unrelated = file("d", "unrelated.dmg")
        let link = file("e", "link.dmg")
        let fixture = Data(repeating: 49, count: 2_500_001)
        try fixture.write(to: browser)
        let attribute = "com.apple.quarantine"
        let quarantine = Array("0081;68be8100;Fixture;\(UUID().uuidString)".utf8)
        precondition(setxattr(browser.path, attribute, quarantine, quarantine.count, 0, 0) == 0)
        try Data("formula".utf8).write(to: tool)
        try Data("dependency".utf8).write(to: dependency)
        try Data("other".utf8).write(to: unrelated)
        try fm.createSymbolicLink(at: link, withDestinationURL: unrelated)

        // Exercise the real process runner with a local stub. It rejects every
        // unexpected argument tuple and never calls Homebrew or uses the network.
        let stub = root.appendingPathComponent("stub")
        try """
        #!/bin/sh
        dir=$(cd "${0%/*}" && pwd -P) || exit 1
        case "$*" in
          "--cache") echo "$dir/Homebrew cache" ;;
          "--cache --cask firefox") echo "$dir/Homebrew cache/downloads/\(browser.lastPathComponent)" ;;
          "fetch --verbose --cask firefox") echo "==> Download locations"
            echo "$dir/Homebrew cache/downloads/\(browser.lastPathComponent)" ;;
          "wait") touch "$dir/started"; exec /bin/sleep 15 ;;
          *) echo "Unexpected command" >&2; exit 2 ;;
        esac
        """.write(to: stub, atomically: false, encoding: .utf8)
        try fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: stub.path)
        let cask = try await PackageCache.fetch(firefox) { args in try await PackageCache.command(stub, args) }
        precondition(cask.files.map(\.url) == [browser])
        let formula = try await PackageCache.fetch(sevenzip) { args in
            switch args {
            case ["--cache"]: return cache.path + "\n"
            case ["--cache", "--formula", "sevenzip"]: return tool.path
            case ["fetch", "--verbose", "--deps", "--formula", "sevenzip"]:
                return """
                \(unrelated.path)
                ==> Download locations
                \(tool.path)
                \(dependency.path)
                \(link.path)
                \(dependency.path)
                /etc/hosts
                ==> Done
                \(unrelated.path)
                """
            default: fatalError("Unexpected arguments \(args)")
            }
        }
        precondition(formula.files.map(\.url) == [tool, dependency])
        let files = try PackageCache.files([formula, cask, formula])
        precondition(files.map(\.url) == [browser, tool, dependency])
        for package in Product.all.map(BrewPackage.init) {
            let args = try PackageCache.arguments(package)
            precondition(args.first == "fetch" && args.last == package.token)
            precondition(args.contains("--deps") == package.formula)
            precondition(!args.contains("--force") && !args.contains("install"))
        }
        for token in ["--force", "not-a-store-product", "x/y/z", "/tmp/file", "$(pwd)"] {
            let unknown = BrewPackage(Product(.web, "Unknown", token))
            reject { _ = try PackageCache.arguments(unknown) }
        }
        print("PASS Store cache · allowlist, cask and formula commands, dependency locations, de-duplication")

        let task = Task { try await PackageCache.command(stub, ["wait"]) }
        let started = root.appendingPathComponent("started")
        for _ in 0..<200 {
            if fm.fileExists(atPath: started.path) { break }
            try await Task.sleep(for: .milliseconds(10))
        }
        precondition(fm.fileExists(atPath: started.path))
        let clock = ContinuousClock.now
        task.cancel()
        do { _ = try await task.value; fatalError("Expected cancellation") } catch is CancellationError {}
        precondition(clock.duration(to: .now) < .seconds(5))
        print("PASS Store cache · running stub interrupted, no installation")

        let partial = file("1", "file.dmg.incomplete")
        let hard = file("2", "hard.dmg")
        let empty = file("3", "empty.dmg")
        let directory = file("4", "folder")
        try Data("partial".utf8).write(to: partial)
        try fm.linkItem(at: unrelated, to: hard)
        try Data().write(to: empty)
        try fm.createDirectory(at: directory, withIntermediateDirectories: false)
        let alias = root.appendingPathComponent("alias")
        try fm.createSymbolicLink(at: alias, withDestinationURL: cache)
        do {
            _ = try await PackageCache.fetch(firefox) { args in
                precondition(args == ["--cache"], "Do not fetch into a redirected directory")
                return alias.path
            }
            fatalError("Redirected cache root accepted")
        } catch {}
        for value in [partial.path, hard.path, empty.path, directory.path, link.path, "/etc/hosts",
                      downloads.path + "/../downloads/" + browser.lastPathComponent,
                      browser.path + "\n" + tool.path, file("5", "missing.dmg").path] {
            await rejectFetch(root: cache.path, file: value)
        }
        print("PASS Store cache · rejects links, incomplete, missing, empty and ambiguous paths")

        let id = UUID()
        let folder = try PackageCacheExport.write([cask, formula], into: root, identifier: id)
        let manifest = try Data(contentsOf: folder.appendingPathComponent("Packages.json"))
        var savedAttribute = [UInt8](repeating: 0, count: quarantine.count)
        let exportedCask = folder.appendingPathComponent(cask.primary.exportName)
        precondition(getxattr(exportedCask.path, attribute, &savedAttribute, quarantine.count, 0, 0) == quarantine.count)
        precondition(quarantine == savedAttribute)
        let metadata = try JSONSerialization.jsonObject(with: manifest) as! [String: Any]
        let names = metadata["originalNames"] as! [String: String]
        precondition(Set(names.values) == Set(files.map { $0.url.lastPathComponent }))
        let packages = metadata["packages"] as! [[String: Any]]
        precondition(packages.compactMap { $0["package"] as? String } == [firefox.id, sevenzip.id])
        let sums = try String(contentsOf: folder.appendingPathComponent("SHA256SUMS"), encoding: .utf8)
        precondition(sums.split(separator: "\n").count == 4)
        for line in sums.split(separator: "\n") {
            let row = line.components(separatedBy: "  ")
            let url = folder.appendingPathComponent(row[1])
            let bytes = try Data(contentsOf: url)
            let hash = SHA256.hash(data: bytes).map { String(format: "%02x", $0) }.joined()
            precondition(row[0] == hash && PackageStamp(url)?.executable == false)
            if let original = names[row[1]] {
                let source = try Data(contentsOf: downloads.appendingPathComponent(original))
                precondition(bytes == source && row[1].hasSuffix(".cache"))
            } else { precondition(row[1] == "Packages.json") }
        }
        reject { _ = try PackageCacheExport.write([cask], into: root, identifier: id) }
        reject { _ = try PackageCacheExport.write([cask], into: downloads) }
        reject { _ = try PackageCacheExport.write([cask], into: alias) }
        reject { _ = try PackageCacheExport.write([], into: root) }
        let unchanged = try Data(contentsOf: folder.appendingPathComponent("Packages.json"))
        precondition(manifest == unchanged)
        print("PASS Store cache · SHA-256, streaming copy, quarantine, original names, no overwrites")

        let cancelled = UUID()
        let copy = Task.detached {
            try PackageCacheExport.write([cask], into: root, identifier: cancelled) { _, _ in
                withUnsafeCurrentTask { $0?.cancel() }
            }
        }
        do { _ = try await copy.value; fatalError("Expected cancelled export") } catch is CancellationError {}
        let afterCancel = try fm.contentsOfDirectory(atPath: root.path)
        precondition(!afterCancel.contains { $0.contains(cancelled.uuidString) })

        let redirected = UUID()
        let interruptedFolder = root.appendingPathComponent(".ClicknWin-Cache-\(redirected.uuidString).partial")
        let surprise = interruptedFolder.appendingPathComponent("extra")
        reject {
            _ = try PackageCacheExport.write([cask], into: root, identifier: redirected) { _, _ in
                try! FileManager.default.createSymbolicLink(at: surprise, withDestinationURL: browser)
            }
        }
        let extra = try fm.contentsOfDirectory(atPath: interruptedFolder.path)
        precondition(extra == ["extra"] && cask.primary.unchanged)
        print("PASS Store cache · cancelled export and unexpected links never publish a transfer")

        let aborted = UUID()
        let partialDir = root.appendingPathComponent(".ClicknWin-Cache-\(aborted.uuidString).partial")
        let foreign = partialDir.appendingPathComponent("do-not-remove")
        reject {
            _ = try PackageCacheExport.write([cask, formula], into: root, identifier: aborted) { index, _ in
                if index == 2 {
                    try! Data("existing".utf8).write(to: foreign)
                    try! FileManager.default.moveItem(at: tool, to: root.appendingPathComponent("old"))
                    try! FileManager.default.createSymbolicLink(at: tool, withDestinationURL: browser)
                }
            }
        }
        let leftover = try fm.contentsOfDirectory(atPath: partialDir.path)
        precondition(leftover == [foreign.lastPathComponent])
        precondition(!formula.primary.unchanged && cask.primary.unchanged)
        let retained = try Data(contentsOf: browser)
        precondition(retained == fixture)
        try Data("changed".utf8).write(to: browser)
        reject { _ = try PackageCacheExport.write([cask], into: root) }
        print("PASS Store cache · rejects changed sources and preserves unrelated files on failure")
    }
}
