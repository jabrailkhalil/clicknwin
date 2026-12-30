import Foundation
import CoreGraphics
import CoreText
import ImageIO

@main
struct SystemTests {
    static func main() async throws {
        let v = try NetworkService.parse("1.1.1.1, 2001:4860:4860::8888")
        precondition(v.count == 2)
        let answer = ";; ->>HEADER<<- opcode: QUERY, status: NOERROR, id: 556\n;; ANSWER: 1,\n;; Query time: 23 msec"
        precondition(DNSProbe.milliseconds(answer) == 23)
        precondition(DNSProbe.milliseconds(answer.replacingOccurrences(of: "NOERROR", with: "SERVFAIL")) == nil)
        precondition(DNSProbe.milliseconds(answer.replacingOccurrences(of: "ANSWER: 1", with: "ANSWER: 0")) == nil)
        for invalid in ["", "8.8.8.8; echo", "8.8.8.8\u{0}foo", "example.org", "999.1.1.1", "Empty", "-help"] {
            precondition((try? NetworkService.parse(invalid)) == nil)
        }
        let profile = LoginProfile(version: 1, applications: [.init(bundleID: "com.example.File", hidden: true)])
        let data = try profile.encode()
        let decoded = try LoginProfile.decode(data)
        precondition(profile.applications == decoded.applications)
        precondition((try? LoginProfile(version: 1, applications: [.init(bundleID: "/tmp/evil.app", hidden: false)]).encode()) == nil)
        let items = LoginItem.parse("Example\t/Applications/Foo Bar.app\ttrue\nwrong\nabc\t/Applications/Abc.app\tfalse")
        precondition(items.count == 2 && items[0].hidden && !items[1].hidden)
        let track = NowPlaying("track\tartist\ttrue\t25,5\t300\t40\ttrue\tfalse")
        precondition(track?.position == 25.5 && track?.volume == 0.4 && track?.shuffle == true)
        precondition(NowPlaying("malformed") == nil)
        precondition(Set(MacReport.allCases) == Set(MacReport.hardware + MacReport.device))
        for report in MacReport.allCases { precondition(FileManager.default.isExecutableFile(atPath: report.command.0)) }
        precondition(Set(RuntimeComponent.all.map(\.token)).count == RuntimeComponent.all.count)
        print("PASS DNS validation, login XML, login listing, music metadata, report commands")
        let root = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? FileManager.default.removeItem(at: root) }
        let agent = root.appendingPathComponent("Agent.plist")
        let config: [String: Any] = ["Label": "org.example.Agent", "ProgramArguments": ["/usr/bin/true", "test-token"],
                                     "EnvironmentVariables": ["key": "hidden"], "StartCalendarInterval": [["Hour": 6], ["Hour": 12]],
                                     "RunAtLoad": true, "KeepAlive": false, "StartInterval": 600]
        try PropertyListSerialization.data(fromPropertyList: config, format: .xml, options: 0).write(to: agent)
        let details = AgentDetails(agent)
        precondition(details?.scheduled == true && details?.atLogin == true && details?.keepAlive == false)
        precondition(details?.calendar == ["Hour=6", "Hour=12"] && details?.interval == 600)
        precondition(details?.description.contains("hidden") == false && details?.description.contains("test-token") == false)
        precondition(details?.service == "gui/\(getuid())/org.example.Agent")
        for invalid in [".", "..", "Bad/Label", "bad\nname", "a;ls", String(repeating: "A", count: 256)] {
            try PropertyListSerialization.data(fromPropertyList: ["Label": invalid], format: .xml, options: 0).write(to: agent)
            precondition(AgentDetails(agent)?.service == nil)
        }
        let status = LaunchStatus("job = {\n\tstate = running\n\tpid = 12\n\truns = 3\n\tlast exit code = 0\n\tenvironment = {\n\t\tstate = secret\n\t\tpid = 33\n\t}\n}")
        precondition(status?.state == "running" && status?.pid == 12 && status?.runs == 3 && status?.lastExit == 0)
        precondition(LaunchStatus("\tstate = other-value") == nil && LaunchStatus("\t\tstate = running") == nil)
        print("PASS launchd schedule without arguments or environment values")
        try await review()
        try await trash()
        try journal(in: root)
        try await desktop(in: root)
        try await extensions(in: root)
        try recognition(in: root, live: CommandLine.arguments.contains("--recognition"))
        if CommandLine.arguments.contains("--reports") {
            try await reports()
        }
        // Compile but never execute any Apple event in the test suite.
        if CommandLine.arguments.contains("--compile-apple-events") {
            let controls: [MusicSource.Control] = [.read,.next,.previous,.toggle,.shuffle,.repeatMode,.seek(60),.volume(0.7)]
            let scripts = [LoginItem.listing, LoginItem.add, LoginItem.remove, DesktopRefresh.script,
                           TrashSnapshot.list, TrashSnapshot.open, TrashSnapshot.empty] + controls.map(MusicSource.music.script)
            for source in scripts {
                var error: NSDictionary?
                guard NSAppleScript(source: source)?.compileAndReturnError(&error) == true else {
                    throw ToolError(source + "\n" + String(describing: error))
                }
            }
            print("PASS AppleScript compilation (no execution)")
        }
    }

    static func trash() async throws {
        let empty = try TrashSnapshot("0\t0")
        let item = try TrashSnapshot("1\t14\nfile:///temporary/Example%20file")
        let changed = try TrashSnapshot("1\t14\nfile:///temporary/Replacement")
        let larger = try TrashSnapshot("1\t45\nfile:///temporary/Example%20file")
        let first = try TrashSnapshot("2\t-\nfile:///temporary/A\nfile:///temporary/B")
        let second = try TrashSnapshot("2\t-\nfile:///temporary/B\nfile:///temporary/A")
        precondition(first == second && first.size == nil && first.locations.count == 2)
        for invalid in ["", "1\t-\nhttps://example.invalid", "0\t42\nfile:///tmp/test", "1\t10",
                        "2\t20\nfile:///tmp/test\nfile:///tmp/test", "1\t-\nfile:///"] {
            precondition((try? TrashSnapshot(invalid)) == nil)
        }
        var actions = 0
        for stale in [changed, larger, empty] {
            do {
                _ = try await item.verifiedEmpty(read: { stale }, action: { actions += 1 })
                preconditionFailure("Unreviewed trash accepted")
            } catch { precondition(actions == 0) }
        }
        let result = try await item.verifiedEmpty(read: { actions == 0 ? item : empty }, action: { actions += 1 })
        precondition(actions == 1 && result == empty)
        let remains = try await item.verifiedEmpty(read: { actions == 1 ? item : changed }, action: { actions += 1 })
        precondition(actions == 2 && !remains.locations.isEmpty)
        print("PASS Trash preview, repeated read, changed list, verification and unknown byte count on fixtures")
    }

    static func review() async throws {
        let drivers = """
        {"SPExtensionsDataType":[
          {"spext_loaded":"spext_no","spext_loadable":"yes","spext_hasAllDependencies":"spext_satisfied"},
          {"spext_bundleid":"org.test.Broken","spext_loadable":"no","spext_hasAllDependencies":"spext_unsatisfied"},
          {"_name":"Unknown"}]}
        """
        let system = """
        2 extension(s)
        --- com.apple.system_extension.driver_extension
        enabled active teamID bundleID (version) name [state]
        * * A app (1) normal [activated enabled]
        * - A other (2) disabled [activated waiting for user]
        """
        let review = try ExtensionReview(drivers: drivers, system: system)
        precondition(review.count == 3 && review.failures.count == 1 && review.unknown == 1)
        precondition(review.report.contains("org.test.Broken") && !review.report.contains("normal"))
        precondition(review.systemCount == 2 && review.systemStates.count == 1 && !review.unparsed)
        let unknown = try ExtensionReview(drivers: drivers, system: "unexpected")
        precondition(unknown.unparsed)
        precondition((try? ExtensionReview(drivers: "{}", system: system)) == nil)
        let old = "com.apple.TimeMachine.2026-07-07-140055.local"
        let fresh = "com.apple.TimeMachine.2026-07-07-140315.local"
        var commands = [[String]]()
        let report = try await SnapshotReview.create { args in
            commands.append(args)
            if commands.count == 2 { return "created" }
            return "Snapshots for /:\n" + old + (commands.count == 3 ? "\n" + fresh + "\ncom.apple.other" : "")
        }
        precondition(commands == [["listlocalsnapshots", "/"], ["localsnapshot"], ["listlocalsnapshots", "/"]])
        precondition(report.contains(fresh) && !report.contains(old) && !report.contains("com.apple.other"))
        let unchanged = try await SnapshotReview.create { _ in old }
        precondition(!unchanged.contains(fresh) && unchanged.count > old.count)
        var attempts = 0
        do {
            _ = try await SnapshotReview.create { _ in attempts += 1; throw CocoaError(.fileReadNoPermission) }
            preconditionFailure("create after bad baseline")
        } catch { precondition(attempts == 1) }
        print("PASS extension health, unclear states and Time Machine pre/post verification on fixtures")
    }

    @MainActor static func desktop(in root: URL) async throws {
        let folder = root.appendingPathComponent("Test Desktop")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
        let watcher = DesktopRefresh()
        var count = 0
        try watcher.start(folder: folder, wait: .milliseconds(100)) { count += 1 }
        defer { watcher.stop() }
        for i in 0..<10 { try Data([1]).write(to: folder.appendingPathComponent("\(i).txt")) }
        let deadline = ContinuousClock.now.advanced(by: .seconds(5))
        while count == 0 && ContinuousClock.now < deadline { try await Task.sleep(for: .milliseconds(25)) }
        precondition(watcher.active && count == 1 && watcher.last != nil)
        watcher.stop()
        try Data([2]).write(to: folder.appendingPathComponent("other"))
        try await Task.sleep(for: .milliseconds(180))
        precondition(count == 1 && !watcher.active)
        print("PASS Desktop refresh event coalescing and stop in a disposable folder")
    }

    static func reports() async throws {
        // Report only the status and amount of output. Never print system identifiers.
        let reports: [MacReport] = [.overview, .storage, .memory, .power, .network, .hosts, .disks, .snapshots,
                                    .extensions, .issues, .usb, .audio, .graphics, .packages]
        for report in reports {
            let text = try await report.run()
            guard !text.isEmpty, !text.hasPrefix("Exit ") else { throw ToolError("Report failed \(report.rawValue)") }
            print("PASS read-only report", report.rawValue, text.utf8.count)
        }
        let services = try await NetworkService.services()
        var inspected = 0
        for service in services {
            _ = try await NetworkService.servers(service)
            _ = try await NetworkService.enabled(service)
            inspected += 1
        }
        print("PASS read-only network services and DNS", inspected)
        let inventory = AgentDetails.inventory(system: true)
        guard let daemon = inventory.items.first(where: { $0.service == "system/com.apple.logd" }),
              let status = try await LaunchStatus.read(daemon), status.state == "running", status.pid != nil else {
            throw ToolError("Read-only launchd job query failed")
        }
        print("PASS read-only launchd inventory, status of a system service and PID")
    }

    static func journal(in root: URL) throws {
        let store = ActivityStore(root: root.appendingPathComponent("private"))
        precondition(store.read().isEmpty)
        let records = (0...125).map { ActivityRecord("item \($0)") }
        try store.write(records)
        let read = store.read()
        precondition(read.count == ActivityStore.maximum && read.first?.id == records.first?.id && read[119].text == "item 119")
        precondition(ActivityRecord(String(repeating: "т", count: 5000)).text.count == 4096)
        let attrs = try FileManager.default.attributesOfItem(atPath: store.file.path)
        precondition(attrs[.posixPermissions] as? Int == 0o600)
        try Data("invalid file".utf8).write(to: store.file)
        precondition(store.read().isEmpty)
        try store.write([])
        precondition(store.read().isEmpty)
        print("PASS action history, size limit, local permissions, clear and invalid JSON")
    }

    static func extensions(in root: URL) async throws {
        let fm = FileManager.default
        let library = root.appendingPathComponent("Library")
        let app = root.appendingPathComponent("Test.app")
        let old = library.appendingPathComponent("Extensions/Test.kext")
        let new = app.appendingPathComponent("Contents/Library/SystemExtensions/New.dext")
        let alt = library.appendingPathComponent("SystemExtensions/\(UUID().uuidString)/New.systemextension")
        func write(_ url: URL, version: String) throws {
            let folder = url.appendingPathComponent("Contents")
            try fm.createDirectory(at: folder, withIntermediateDirectories: true)
            let data = try PropertyListSerialization.data(fromPropertyList: [
                "CFBundleIdentifier": "org.example.Driver", "CFBundleVersion": version
            ], format: .xml, options: 0)
            try data.write(to: folder.appendingPathComponent("Info.plist"))
        }
        try write(old, version: "2")
        try write(new, version: "10")
        try write(alt, version: "10")
        try fm.createSymbolicLink(at: library.appendingPathComponent("Extensions/Skipped.kext"), withDestinationURL: old)
        let inventory = DriverBundle.scan(applications: [app], library: library)
        let results = inventory.items
        precondition(inventory.skipped.count == 1 && inventory.skipped[0].hasSuffix("Skipped.kext"))
        precondition(results.filter { $0.matches("10") && $0.build == "10" }.count == 2)
        precondition(results.count == 3 && results.filter { $0.owner == app }.count == 1)
        let prior = results.filter { $0.older(than: results) }
        precondition(prior.count == 1 && prior[0].build == "2")
        let archive = root.appendingPathComponent("Driver.zip")
        try await prior[0].export(to: archive)
        let listing = try await MacCommand.run("/usr/bin/unzip", ["-Z1", archive.path]).checked()
        precondition(listing.contains("Test.kext/Contents/Info.plist"))
        let before = try Data(contentsOf: archive)
        do {
            try await prior[0].export(to: archive)
            preconditionFailure("Replaced previous archive")
        } catch { }
        let after = try Data(contentsOf: archive)
        precondition(before == after)
        let backup = root.appendingPathComponent("backup")
        try await DriverBundle.export(results, to: backup)
        let manifest = try Data(contentsOf: backup.appendingPathComponent("manifest.json"))
        let index = try JSONDecoder().decode([[String: String]].self, from: manifest)
        precondition(index.count == results.count && index.first?["archive"] == "0001.zip")
        do {
            try await prior[0].export(to: old.appendingPathComponent("recursive.zip"))
            preconditionFailure("Archive inside the source")
        } catch { }
        try write(old, version: "3")
        do {
            try await prior[0].export(to: root.appendingPathComponent("bad.zip"))
            preconditionFailure("Archived a changed extension")
        } catch { }
        let packages = root.appendingPathComponent("Packages")
        try fm.createDirectory(at: packages, withIntermediateDirectories: false)
        let fake = packages.appendingPathComponent("not-signed.pkg")
        try Data("fixture".utf8).write(to: fake)
        try fm.createSymbolicLink(at: packages.appendingPathComponent("symlink.pkg"), withDestinationURL: fake)
        let found = try InstallerPackage.find(in: packages)
        precondition(found.items.count == 1 && found.items[0].unchanged)
        let failed = try await found.items[0].inspect()
        precondition(failed.status != 0)
        try Data("replacement file".utf8).write(to: fake, options: .atomic)
        precondition(!found.items[0].unchanged)
        print("PASS unsigned package rejected, symlink skipped and replacement identified")
        print("PASS kext, dext and system extension inventory, version order, ZIP integrity and no overwrite")
    }

    static func recognition(in root: URL, live: Bool) throws {
        precondition((try? ImageText.bytes(Data("corrupt".utf8)).recognize()) == nil)
        precondition((try? ImageText.file(root).recognize()) == nil)
        let preview = CGSize(width: 700, height: 160)
        let region = TextRegion.normalized(from: CGPoint(x: 726, y: 80), to: CGPoint(x: 0, y: -7), size: preview)
        precondition(region == CGRect(x: 0, y: 0, width: 1, height: 0.5))
        precondition(TextRegion.normalized(from: .zero, to: .zero, size: preview) == nil)
        precondition(TextRegion.normalized(from: .zero, to: CGPoint(x: 30, y: 30), size: .zero) == nil)
        precondition(TextRegion.normalized(from: .zero, to: CGPoint(x: CGFloat.nan, y: 10), size: preview) == nil)
        print("PASS OCR region scaling, reverse drags, clamping and invalid coordinates")
        guard live else { return }
        let file = root.appendingPathComponent("Image.png")
        let context = CGContext(data: nil, width: 1400, height: 320, bitsPerComponent: 8, bytesPerRow: 0,
            space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        context.setFillColor(red: 1, green: 1, blue: 1, alpha: 1)
        context.fill(CGRect(x: 0, y: 0, width: 1400, height: 320))
        let attributes: [NSAttributedString.Key: Any] = [
            .init(kCTFontAttributeName as String): CTFontCreateWithName("Helvetica" as CFString, 78, nil)
        ]
        for (i, text) in ["Welcome to the Mac", "Привет мир"].enumerated() {
            context.textPosition = CGPoint(x: 25, y: 200 - 130 * i)
            CTLineDraw(CTLineCreateWithAttributedString(NSAttributedString(string: text, attributes: attributes)), context)
        }
        let dest = CGImageDestinationCreateWithURL(file as CFURL, "public.png" as CFString, 1, nil)!
        CGImageDestinationAddImage(dest, context.makeImage()!, nil)
        precondition(CGImageDestinationFinalize(dest))
        let text = try ImageText.file(file).recognize().lowercased()
        let fromData = try ImageText.bytes(Data(contentsOf: file)).recognize().lowercased()
        guard text.contains("welcome"), text.contains("привет"), fromData == text else { throw ToolError("OCR result \(text)") }
        let image = context.makeImage()!
        guard let upper = TextRegion.crop(image, to: region), upper.width == 1400, upper.height == 160,
              let lower = TextRegion.crop(image, to: CGRect(x: 0, y: 0.5, width: 1, height: 0.5)) else {
            throw ToolError("Invalid OCR crop")
        }
        precondition(TextRegion.crop(image, to: CGRect(x: 2, y: 1, width: 1, height: 1)) == nil)
        precondition(TextRegion.crop(image, to: nil)?.height == 320)
        let top = try ImageText.pixels(upper).recognize().lowercased()
        let bottom = try ImageText.pixels(lower).recognize().lowercased()
        precondition(top.contains("welcome") && !top.contains("привет") && bottom.contains("привет") && !bottom.contains("welcome"))
        print("PASS live Vision OCR, English and Russian, file, memory and separate screen regions on a synthetic bitmap")
    }
}
