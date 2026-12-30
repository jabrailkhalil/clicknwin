import Foundation

@main
struct PackageReleaseTests {
    private static let version = MacVersion("0.2.0")!
    private static let name = "ClicknWin-macOS-0.2.0.zip"

    @MainActor static func main() async throws {
        precondition(MacRelease.interval == 21_600)
        let fm = FileManager.default
        let temp = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: temp, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: temp) }
        let app = temp.appendingPathComponent("ClicknWin.app")
        let contents = app.appendingPathComponent("Contents")
        let executable = contents.appendingPathComponent("MacOS/ClicknWin")
        let resources = contents.appendingPathComponent("Resources")
        try fm.createDirectory(at: executable.deletingLastPathComponent(), withIntermediateDirectories: true)
        try fm.createDirectory(at: resources, withIntermediateDirectories: true)
        let resource = resources.appendingPathComponent("fixture.txt")
        try Data("fixture".utf8).write(to: resource)
        try Data("Guide".utf8).write(to: resources.appendingPathComponent("README.md"))
        let services = resources.appendingPathComponent("de.lproj/ServicesMenu.strings")
        try fm.createDirectory(at: services.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(#""Fixture" = "Test";"#.utf8).write(to: services)
        let info = try PropertyListSerialization.data(fromPropertyList: [
            "CFBundleIdentifier": "dev.clickn.clicknwin.mac", "CFBundleExecutable": "ClicknWin",
            "CFBundleName": "ClicknWin", "CFBundlePackageType": "APPL", "CFBundleShortVersionString": version.description,
            "CFBundleVersion": "2"
        ], format: .xml, options: 0)
        try info.write(to: contents.appendingPathComponent("Info.plist"))
        // Sign a disposable copy of this test itself. Neither the copy nor the ZIP is launched.
        try fm.copyItem(at: URL(fileURLWithPath: CommandLine.arguments[0]), to: executable)
        try run("/usr/bin/codesign", ["--force", "--sign", "-", app.path])
        let archive = temp.appendingPathComponent("fixture.zip")
        try run("/usr/bin/ditto", ["-c", "-k", "--norsrc", "--keepParent", app.path, archive.path])
        let data = try Data(contentsOf: archive)
        let hash = MacReleaseDownload.hash(data)
        let manifest = Data((hash + "  " + name + "\n").utf8)
        let origin = "https://github.com/jabrailkhalil/clicknwin/releases/download/macos-v0.2.0/"
        let json = """
        [{"tag_name":"macos-v0.2.0","draft":false,"prerelease":false,
          "assets":[{"name":"\(name)","state":"uploaded","size":\(data.count),
            "browser_download_url":"\(origin)\(name)","digest":"sha256:\(hash)"},
          {"name":"\(name).sha256","state":"uploaded","size":\(manifest.count),
            "browser_download_url":"\(origin)\(name).sha256","digest":"sha256:\(MacReleaseDownload.hash(manifest))"}]}]
        """
        guard let release = try MacRelease.latest(in: Data(json.utf8)) else { fatalError("Missing release") }
        let searchOnly = json.replacingOccurrences(of: name, with: MacReleaseTarget.search.filename(version))
        let otherApp = try MacRelease.latest(in: Data(searchOnly.utf8), target: .main)
        let search = try MacRelease.latest(in: Data(searchOnly.utf8), target: .search)
        precondition(otherApp == nil && search?.target == .search)
        precondition((try? MacReleaseArchive.verify(data, version: version, target: .search)) == nil)
        let searchApp = temp.appendingPathComponent(MacReleaseTarget.search.bundle)
        try fm.copyItem(at: app, to: searchApp)
        let searchPlist = searchApp.appendingPathComponent("Contents/Info.plist")
        var metadata = try PropertyListSerialization.propertyList(from: info, format: nil) as! [String: Any]
        metadata["CFBundleIdentifier"] = MacReleaseTarget.search.identifier
        metadata["CFBundleExecutable"] = MacReleaseTarget.search.executable
        try fm.moveItem(at: searchApp.appendingPathComponent("Contents/MacOS/ClicknWin"),
                        to: searchApp.appendingPathComponent("Contents/MacOS/" + MacReleaseTarget.search.executable))
        try PropertyListSerialization.data(fromPropertyList: metadata, format: .xml, options: 0).write(to: searchPlist)
        try run("/usr/bin/codesign", ["--force", "--sign", "-", searchApp.path])
        let searchZip = temp.appendingPathComponent("search.zip")
        try run("/usr/bin/ditto", ["-c", "-k", "--norsrc", "--keepParent", searchApp.path, searchZip.path])
        let searchBytes = try Data(contentsOf: searchZip)
        let searchSignature = try MacReleaseArchive.verify(searchBytes, version: version, target: .search)
        precondition(searchSignature == .adHoc && (try? MacReleaseArchive.verify(searchBytes, version: version, target: .main)) == nil)
        precondition((try? MacReleaseArchive.verify(searchBytes, version: version, target: .portable)) == nil)
        let newer = json.replacingOccurrences(of: "0.2.0", with: "999.0.0")
        try await schedule(Data(newer.utf8))
        await consentChanges(Data(newer.utf8), folder: temp.appendingPathComponent("preferences"))
        let verified = try MacReleaseDownload.verify(data, release: release, checksum: manifest)
        precondition(verified.signature == .adHoc && verified.digest == hash)
        let saved = temp.appendingPathComponent("saved.zip")
        try await verified.save(to: saved)
        let flags = try saved.resourceValues(forKeys: [.quarantinePropertiesKey])
        let overwritten: Void? = try? await verified.save(to: saved)
        precondition(flags.quarantineProperties != nil && overwritten == nil)
        let savedBytes = try Data(contentsOf: saved)
        precondition(savedBytes == data)
        precondition((try? MacReleaseArchive.verify(data, version: MacVersion("0.2.1")!)) == nil)
        var broken = data
        broken[0] ^= 1
        precondition((try? MacReleaseDownload.verify(broken, release: release, checksum: manifest)) == nil)
        var wrongHash = manifest
        wrongHash[0] = wrongHash[0] == 97 ? 98 : 97
        precondition((try? MacReleaseDownload.verify(data, release: release, checksum: wrongHash)) == nil)
        var unsafe = data
        for _ in 0..<2 {
            guard let marker = unsafe.range(of: Data("Resources/fixture.txt".utf8)) else { fatalError("Missing header") }
            unsafe.replaceSubrange(marker, with: Data("Resources/../evil.txt".utf8))
        }
        do {
            _ = try MacReleaseArchive.verify(unsafe, version: version)
            fatalError("Parent directory traversal accepted")
        } catch MacReleaseArchive.Problem.archive {}
        let other = json.replacingOccurrences(of: origin + name + ".sha256", with: "https://example.com/sha256")
        let untrusted = try MacRelease.latest(in: Data(other.utf8))
        precondition(untrusted?.checksum == nil)
        let suffix = "  " + name
        for line in [hash + " " + name, hash + suffix + "\nextra", hash + suffix + ".bak", hash + "  ../" + name] {
            precondition((try? MacReleaseDownload.parse(Data(line.utf8), filename: name)) == nil)
        }
        let cdn = "release-assets.githubusercontent.com/github-production-release-asset/1/2"
        precondition(MacReleaseDownload.redirectedAsset(URL(string: "https://" + cdn)!))
        for url in ["http://" + cdn, "https://bad." + cdn, "https://user@" + cdn, "https://github.com/other"] {
            precondition(!MacReleaseDownload.redirectedAsset(URL(string: url)!))
        }
        for length in [0, 1, 21, 22, data.count - 1] {
            precondition((try? MacReleaseArchive.verify(Data(data.prefix(length)), version: version)) == nil)
        }
        try Data("altered resource".utf8).write(to: resource)
        let damaged = temp.appendingPathComponent("damaged.zip")
        try run("/usr/bin/ditto", ["-c", "-k", "--norsrc", "--keepParent", app.path, damaged.path])
        do {
            _ = try MacReleaseArchive.verify(Data(contentsOf: damaged), version: version)
            fatalError("Modified resource accepted")
        } catch MacReleaseArchive.Problem.signature {}
        let link = resources.appendingPathComponent("link.txt")
        try fm.createSymbolicLink(at: link, withDestinationURL: resource)
        let linked = temp.appendingPathComponent("link.zip")
        try run("/usr/bin/ditto", ["-c", "-k", "--norsrc", "--keepParent", app.path, linked.path])
        do {
            _ = try MacReleaseArchive.verify(Data(contentsOf: linked), version: version)
            fatalError("Symbolic link accepted")
        } catch MacReleaseArchive.Problem.archive {}
        print("PASS main + Search ZIPs, checksum, quarantine, no overwrite, CDNs, versions, truncation, changed resources, traversal and links")
    }

    private actor Feed {
        var calls = 0
        func read(_ json: Data) throws -> MacRelease? {
            calls += 1
            return try MacRelease.latest(in: json)
        }
    }

    @MainActor private static func consentChanges(_ data: Data, folder: URL) async {
        let feed = Feed()
        let preferences = AppPreferences(portableAt: folder)
        let center = MacReleaseCenter(preferences: preferences, load: { try await feed.read(data) })
        center.start()
        center.check(background: true)
        precondition(!center.busy && !center.automatic && preferences.problem == nil)

        // No suspension between these assignments. The queued request must
        // recheck consent before it ever invokes the loader.
        center.automatic = true
        precondition(center.busy)
        center.automatic = false
        precondition(!center.busy)
        center.check()
        center.automatic = true
        center.automatic = false
        precondition(center.busy, "Stopping reminders must not cancel a manual check")
        for _ in 0..<1000 where center.busy { await Task.yield() }
        let calls = await feed.calls
        precondition(calls == 1 && center.notice != nil && !center.busy && center.errorText == nil)

        center.skipped = "999.0.0"
        center.automatic = true
        for _ in 0..<1000 where center.busy { await Task.yield() }
        let saved = MacReleaseCenter(preferences: AppPreferences(portableAt: folder),
                                     load: { try await feed.read(data) })
        precondition(saved.automatic && saved.skipped == center.skipped && saved.checked == nil)
        center.automatic = false
        let reopened = MacReleaseCenter(preferences: AppPreferences(portableAt: folder),
                                        load: { try await feed.read(data) })
        reopened.start()
        precondition(!reopened.automatic && !reopened.busy && reopened.skipped == center.skipped)
        let total = await feed.calls
        precondition(total == 2 && preferences.problem == nil)
        print("PASS revoke before dispatch, manual check and persisted reminder choices with a local feed")
    }

    @MainActor private static func schedule(_ data: Data) async throws {
        let clock = AsyncStream<Void>.makeStream()
        defer { clock.continuation.finish() }
        let feed = Feed()
        let center = MacReleaseCenter(preferences: nil, load: {
            try await feed.read(data)
        }, wait: {
            var iterator = clock.stream.makeAsyncIterator()
            guard await iterator.next() != nil else { throw CancellationError() }
        })
        center.start()
        precondition(!center.automatic && !center.busy && center.checked == nil)
        center.automatic = true
        center.start()
        for _ in 0..<1000 where center.busy { await Task.yield() }
        let initial = await feed.calls
        precondition(initial == 1 && center.notice != nil && center.checked != nil)
        center.skipped = "999.0.0"
        precondition(center.notice == nil)
        center.skipped = ""
        precondition(center.notice != nil)
        clock.continuation.yield()
        for _ in 0..<1000 {
            if await feed.calls == 2, !center.busy { break }
            await Task.yield()
        }
        center.automatic = false
        clock.continuation.yield()
        await Task.yield()
        let final = await feed.calls
        precondition(final == 2 && !center.busy)
        print("PASS opt-in, startup, simulated six-hour check, skip, restore and stop without network or saved preferences")
    }

    private static func run(_ path: String, _ arguments: [String]) throws {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: path)
        process.arguments = arguments
        process.standardOutput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice
        try process.run()
        process.waitUntilExit()
        precondition(process.terminationStatus == 0, "Fixture creation failed: \(path)")
    }
}
