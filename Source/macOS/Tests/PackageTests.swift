import Foundation

@main
struct PackageTests {
    static func main() async throws {
        let fm = FileManager.default
        let temp = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: temp, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: temp) }
        let root = URL(fileURLWithPath: try DiskStamp.canonical(temp), isDirectory: true)
        let catalog = Product.all
        let tokens = ClassicCatalog.products.map { "brew:" + $0.token }
        let classic = try JSONSerialization.data(withJSONObject: ["clicknwin": 3, "choices": tokens + ["brew:unknown", "mac:dock.left"]])
        let shared = try Profile.parse(classic)
        let transfer = try SettingsProfile.decode(classic)
        precondition(shared.skipped == 1 && shared.supported.count == tokens.count)
        precondition(Set(transfer.programs) == shared.supported && transfer.values.isEmpty &&
                     transfer.skipped == ["brew:unknown", "mac:dock.left"])
        precondition(Set(Product.selected(shared.supported).map(\.key)) == Set(ClassicCatalog.products.map(\.key)))
        precondition(Product.selected(["brew:cmake"]).first?.key == "formula:cmake")
        precondition(Product.selected(["package:Kitware.CMake"]).first?.key == "cask:cmake-app")
        precondition(Product.selected(["brew:--force", "brew:tap/app", "brew:shifrus", "brew:../test"]).isEmpty)
        let silicon = MacHost(major: 14, minor: 3, arm: true, rosetta: false)
        let intel = MacHost(major: 15, minor: 0, arm: false, rosetta: false)
        precondition(BrewInstaller.package(for: silicon).version == ClassicCatalog.compat.version)
        precondition(BrewInstaller.package(for: intel).version == ClassicCatalog.compat.version)
        precondition(BrewInstaller.package(for: MacHost(major: 15, minor: 1, arm: true, rosetta: true)).version == ClassicCatalog.modern.version)
        precondition(BrewInstaller.signedByHomebrew(" 1. Developer ID Installer: Homebrew (927JGANW46)"))
        precondition(!BrewInstaller.signedByHomebrew("1. Developer ID Installer: Other (123)\n2. Example (927JGANW46)"))
        let sample = root.appendingPathComponent(ShifrusArchive.filename)
        let fixture = Data("fixture".utf8)
        let pin = MacReleaseDownload.hash(fixture)
        try fixture.write(to: sample)
        try Data((pin + "\n").utf8).write(to: sample.appendingPathExtension("sha256"))
        let installer = BrewInstaller(version: "1.0", bytes: Int64(fixture.count), digest: pin)
        try installer.verifyContents(sample)
        let checked = try ShifrusArchive.verified(sample)
        precondition(checked == fixture)
        try await shifrusExport(sample, bytes: fixture, root: root)
        try Data("changed".utf8).write(to: sample)
        precondition((try? ShifrusArchive.verified(sample)) == nil)
        precondition((try? installer.verifyContents(sample)) == nil)
        try fm.removeItem(at: sample)
        try fm.removeItem(at: sample.appendingPathExtension("sha256"))
        precondition(ClassicCatalog.limits["cask:appcleaner"]?.restriction(on: silicon) == "macOS 15.0+")
        precondition(ClassicCatalog.limits["cask:appcleaner"]?.restriction(on: intel) == nil)
        precondition(ClassicCatalog.limits["formula:podman"]?.restriction(on: intel) == "Apple Silicon")
        precondition(ClassicCatalog.limits["cask:battle-net"]?.restriction(on: silicon) == "Rosetta 2")
        print("PASS Classic import ·", tokens.count, "exact IDs · platform restrictions")
        precondition(Set(catalog.map(\.id)).count == catalog.count && Product.indexed.count == catalog.count)
        precondition(catalog.allSatisfy { BrewPackage(token: $0.token, formula: $0.formula) != nil })
        let tsv = try String(contentsOfFile: "../Libraries/WinUtilApps.tsv", encoding: .utf8)
        let windows = Set(tsv.split(whereSeparator: \.isNewline).compactMap {
            $0.split(separator: "\t").first.map { String($0).replacingOccurrences(of: "\u{FEFF}", with: "") }
        })
        let mapped = Set(catalog.compactMap(\.windows))
        let entries = WindowsStore.parse(tsv)
        let unmapped = entries.filter { windows.contains($0.id) && $0.product == nil }
        precondition(!mapped.isEmpty && mapped.isSubset(of: windows))
        precondition(mapped.count + unmapped.count == windows.count)
        let extras = Set(WindowsStore.extra.map(\.id))
        let shelf = try String(contentsOfFile: "../PackageShelf.cs", encoding: .utf8)
        precondition(extras.count == WindowsStore.extra.count && extras.allSatisfy { shelf.contains("\"\($0)\"") })
        let fixedRows = shelf.split(whereSeparator: \.isNewline).filter {
            $0.trimmingCharacters(in: .whitespaces).hasPrefix("new PackageShelf{Id=")
        }
        precondition(fixedRows.count == extras.count)
        precondition(Set(entries.map(\.id)) == windows.union(extras))
        precondition(entries.count == windows.count + extras.count)
        precondition(entries.first?.id == "app:shifrus" && entries.first?.matchesQuery("Shifrus") == true)
        precondition(Product.selected(["app:shifrus"]).isEmpty)
        precondition(entries.allSatisfy {
            [$0.native != nil, $0.product != nil, $0.alternative != nil].filter { $0 }.count <= 1 &&
                $0.matchesQuery($0.id) && $0.matchesQuery($0.name)
        })
        precondition(entries.first { $0.id == "app:find" }?.native == .search)
        precondition(entries.first { $0.id == "app:translate" }?.matchesQuery("click'n'Translate") == true)
        precondition(entries.first { $0.id == "Microsoft.NuGet" }?.product?.token == "nuget")
        precondition(WindowsStore.recommendation(for: "app:quicklook")?.native == .quickLook)
        precondition(WindowsStore.recommendation(for: "package:WinDirStat.WinDirStat")?.native == .storage)
        precondition(WindowsStore.recommendation(for: "on:ear")?.alternative?.token == "background-music")
        precondition(WindowsStore.recommendation(for: "app:monitor")?.alternative?.token == "monitorcontrol")
        precondition(WindowsStore.recommendation(for: "package:--invalid") == nil)
        let author = try SettingsProfile.read(URL(fileURLWithPath: "../Presets/author.json"))
        precondition(author.programs.compactMap { WindowsStore.recommendation(for: $0)?.native } == [.ocr, .light])
        let suggestedIDs = Set(entries.filter { $0.alternative != nil || $0.native != nil }.map(\.id))
        precondition(Product.selected(suggestedIDs).isEmpty)
        let available = entries.filter { $0.available }.count
        print("PASS Windows Store ·", entries.count, "items ·", mapped.count, "mapped ·",
              entries.filter { $0.native != nil }.count, "built-in ·", entries.filter { $0.alternative != nil }.count,
              "alternatives ·", entries.count - available, "unavailable · no automatic substitutions")
        let exact = CatalogSearch.products(catalog, "Mozilla.Firefox")
        precondition(exact.map(\.token) == ["firefox"])
        precondition(CatalogSearch.products(catalog, "браузеры ашкуащч").contains { $0.token == "firefox" })
        precondition(CatalogSearch.products(catalog, "архивы").contains { $0.token == "keka" })
        precondition(CatalogSearch.products(catalog, "браузеры").allSatisfy { $0.group == .web })
        let controls = Product.featured.filter { $0.control != nil }
        precondition(Product.featured.allSatisfy {
            $0.developerSite?.scheme == "https" && $0.developerSite?.host != nil
        })
        precondition(controls.count == MacControl.allCases.count && controls.allSatisfy { $0.windowsChoice == nil })
        precondition(CatalogSearch.products(controls, "яркость мониторов").contains { $0.token == "monitorcontrol" })
        precondition(CatalogSearch.products(controls, "luminosite ecran").contains { $0.token == "monitorcontrol" })
        precondition(CatalogSearch.products(controls, "per-app volume").contains { $0.token == "background-music" })
        precondition(Product.selected(["monitor", "ear", "rgb", "msstore:9NBLGGH516XP"]).isEmpty)
        print("PASS Store · \(catalog.count) packages · \(mapped.count) Windows IDs · \(unmapped.count) unmapped")

        let groups: [(Int, [Product])] = [
            (1, catalog.filter(\.supportsV1)),
            (3, catalog.filter { $0.windows != nil }),
            (4, catalog)
        ]
        for (version, items) in groups {
            let ids = Set(items.map(\.id))
            let exported = try Profile.export(ids)
            let profile = try Profile.parse(exported)
            precondition(profile.clicknwin == version && profile.supported == ids && profile.skipped == 0)
            let transfer = try SettingsProfile.decode(exported)
            precondition(Set(Product.selected(Set(transfer.programs)).map(\.id)) == ids)
            let combined = try SettingsProfile(values: ["extensions": "on"], programs: items.map(\.id)).encode()
            let fromTransfer = try Profile.parse(combined)
            precondition(fromTransfer.supported == ids && fromTransfer.skipped == 0)
        }
        let legacy = try Profile.parse(Data(#"{"clicknwin":2,"settings":["unknown"],"programs":["firefox"]}"#.utf8))
        precondition(legacy.supported == ["firefox"])
        let winUtil = try Profile.parse(#"{"WPFInstall":["WPFInstallchrome","WPFTweaksExample"]}"#.data(using: .utf16)!)
        precondition(winUtil.supported == ["chrome"] && winUtil.skipped == 1)
        let winUtilArray = try Profile.parse(Data(#"["WPFInstallfirefox","chrome"]"#.utf8))
        precondition(winUtilArray.supported == ["firefox"] && winUtilArray.skipped == 1)
        let single = try Profile.parse(Data(#""WPFInstalledge""#.utf8))
        precondition(single.supported == ["edge"])
        let mixed = try Profile.parse(Data(#"{"clicknwin":3,"choices":["on:theme","package:Google.Chrome","package:Ask.Some","msstore:9NKSQGP7F2NH","app:edge"]}"#.utf8))
        precondition(mixed.supported == ["chrome", "edge", "catalog:msstore:9NKSQGP7F2NH"] && mixed.skipped == 1)
        precondition(Product.selected(["--zap", "mac:cask:unknown", "catalog:unknown", "google-chrome"]).isEmpty)
        print("PASS WinUtil string/array/object, cliknwin v1–4 app selections")

        let cask = BrewPackage(token: "firefox", formula: false)!
        let formula = BrewPackage(token: "sevenzip", formula: true)!
        for token in ["--force", "-f", "foo bar", "foo/bar", "a..b", "foo\n", "a;b", "https://x", "foo$"] {
            precondition(BrewPackage(token: token, formula: false) == nil)
        }
        let caskVersion = root.appendingPathComponent("Caskroom/firefox/1.1")
        let formulaVersion = root.appendingPathComponent("Cellar/sevenzip/3.2")
        try Homebrew.validate(.install, cask, expected: nil, prefix: root)
        let linked = root.appendingPathComponent("linked")
        try fm.createDirectory(at: linked, withIntermediateDirectories: false)
        try fm.createSymbolicLink(at: linked.appendingPathComponent("Caskroom"), withDestinationURL: root)
        precondition((try? Homebrew.validate(.install, cask, expected: nil, prefix: linked)) == nil)
        let unknown = BrewPackage(token: "unknown", formula: false)!
        precondition((try? Homebrew.validate(.install, unknown, expected: nil, prefix: root)) == nil)
        try fm.createDirectory(at: caskVersion, withIntermediateDirectories: true)
        try fm.createDirectory(at: formulaVersion, withIntermediateDirectories: true)
        let caskMeta = root.appendingPathComponent("Caskroom/firefox/.metadata")
        try fm.createDirectory(at: caskMeta, withIntermediateDirectories: true)
        let caskData = Data(#"{"source":{"tap":"homebrew/cask","version":"1.1"}}"#.utf8)
        let caskReceipt = caskMeta.appendingPathComponent("INSTALL_RECEIPT.json")
        try caskData.write(to: caskReceipt)
        try Data(#"{"source":{"tap":"homebrew/core"}}"#.utf8).write(to: formulaVersion.appendingPathComponent("INSTALL_RECEIPT.json"))
        let receipts = Homebrew.receipts(under: root)
        precondition(receipts == [cask: "1.1", formula: "3.2"])
        let old = BrewReceipt.read(cask, prefix: root)
        try Homebrew.validate(.upgrade, cask, expected: old, prefix: root)
        precondition((try? Homebrew.validate(.install, cask, expected: nil, prefix: root)) == nil)
        try caskData.write(to: caskReceipt, options: .atomic)
        precondition(old != BrewReceipt.read(cask, prefix: root))
        precondition((try? Homebrew.validate(.uninstall, cask, expected: old, prefix: root)) == nil)
        try Data(#"{"source":{"tap":"unverified/third-party","version":"1.1"}}"#.utf8).write(to: caskReceipt)
        precondition(BrewReceipt.read(cask, prefix: root) == nil)
        precondition((try? Homebrew.validate(.install, cask, expected: nil, prefix: root)) == nil)
        try fm.removeItem(at: caskReceipt)
        try caskData.write(to: root.appendingPathComponent("real"))
        try fm.createSymbolicLink(at: caskReceipt, withDestinationURL: root.appendingPathComponent("real"))
        precondition(BrewReceipt.read(cask, prefix: root) == nil)
        let json = Data("""
        {"casks":[
        {"name":"firefox","installed_versions":["1.1"],"current_version":"1.2"},
        {"name":"firefox","installed_versions":["1.1"],"current_version":"1.2"},
        {"name":"unknown","installed_versions":["1.0"],"current_version":"2.0"},
        {"name":"--force","installed_versions":["1.0"],"current_version":"2.0"}],
        "formulae":[{"name":"sevenzip","installed_versions":["3.2"],"current_version":"3.3","pinned":true}]}
        """.utf8)
        let updates = try BrewUpdate.parse(json, local: Set(receipts.keys))
        precondition(updates.count == 1 && updates[0].package == cask && updates[0].latest == "1.2")
        precondition(BrewAction.install.arguments(formula) == ["install", "--formula", "sevenzip"])
        precondition(BrewAction.upgrade.arguments(cask) == ["upgrade", "--cask", "--greedy-auto-updates", "firefox"])
        precondition(BrewAction.uninstall.arguments(cask) == ["uninstall", "--cask", "firefox"])
        let (status, data) = try await Task.detached {
            try PackageProcess.run(URL(fileURLWithPath: "/bin/echo"), BrewAction.install.arguments(cask), json: false)
        }.value
        precondition(status == 0 && String(decoding: data, as: UTF8.self) == "install --cask firefox\n")
        // Inspect only the opt-out variable. No real Homebrew, package or network.
        let variable = ["HOMEBREW_NO_ANALYTICS"]
        let printenv = URL(fileURLWithPath: "/usr/bin/printenv")
        let components = try await MacCommand.run(printenv.path, variable)
        precondition(components.status == 0 && components.text == "1")
        for refresh in [false, true] {
            let (code, value) = try PackageProcess.run(printenv, variable, json: true, refresh: refresh)
            precondition(code == 0 && String(decoding: value, as: UTF8.self) == "1\n")
        }
        print("PASS Homebrew analytics disabled for Components, Store and explicit refresh")
        let failed = try? PackageProcess.run(URL(fileURLWithPath: "/usr/bin/false"), [], json: true)
        precondition(failed == nil)
        print("PASS receipt inventory, updates, pins, isolated process runner, typed commands")

        let bundleID = "org.example.ClickTest"
        let list = root.appendingPathComponent("Apps")
        let package = list.appendingPathComponent("Vendor/Test.app")
        let nested = package.appendingPathComponent("Contents/Helpers/Internal.app")
        try fm.createDirectory(at: nested, withIntermediateDirectories: true)
        let plist = try PropertyListSerialization.data(fromPropertyList: ["CFBundleIdentifier": bundleID,
            "CFBundleShortVersionString": "1.0"], format: .xml, options: 0)
        try plist.write(to: package.appendingPathComponent("Contents/Info.plist"))
        let apps = AppInventory.scan([list]).map(ApplicationInfo.init)
        precondition(apps.count == 1 && apps[0].bundleID == bundleID && apps[0].version == "1.0" && apps[0].protected)
        precondition(apps[0].matches(identifier: bundleID.uppercased(), bundle: nil, executable: nil))
        precondition(apps[0].matches(identifier: nil, bundle: nested, executable: nil))
        precondition(!apps[0].matches(identifier: nil, bundle: root, executable: nil))
        let cache = root.appendingPathComponent("Library/Caches/" + bundleID)
        let support = root.appendingPathComponent("Library/Application Support/" + bundleID)
        try fm.createDirectory(at: cache, withIntermediateDirectories: true)
        try fm.createDirectory(at: support.deletingLastPathComponent(), withIntermediateDirectories: true)
        try fm.createSymbolicLink(at: support, withDestinationURL: cache)
        let traces = PackageTrace.review(bundleID, home: root)
        precondition(traces.count == 1 && traces[0].id == cache.path && traces[0].unchanged())
        precondition(PackageTrace.review("../Caches/" + bundleID, home: root).isEmpty)
        precondition(PackageTrace.review("com.apple.Finder", home: root).isEmpty)
        try fm.moveItem(at: cache, to: root.appendingPathComponent("old"))
        try fm.createDirectory(at: cache, withIntermediateDirectories: true)
        precondition(!traces[0].unchanged())
        print("PASS app subfolders, protected locations, exact leftovers, symlinks and changed file identity")
        try releaseTests()
    }

    private static func shifrusExport(_ source: URL, bytes: Data, root: URL) async throws {
        var metadata = ["ShifrusSafari_easy": true, "ShifrusSafari_ru": true]
        precondition(ShifrusArchive.safariFilters(in: [:]).isEmpty)
        precondition(ShifrusArchive.safariFilters(in: metadata) == ["EasyList", "RU AdList"])
        metadata["ShifrusSafari_privacy"] = true
        metadata["ShifrusSafari_away"] = true
        precondition(ShifrusArchive.safariFilters(in: metadata) == ["EasyList", "RU AdList", "EasyPrivacy", "AdAway"])
        let fm = FileManager.default
        let folder = root.appendingPathComponent("Shifrus fixture", isDirectory: true)
        let existing = folder.appendingPathComponent("Applications/Shifrus.app/Contents/Info.plist")
        try fm.createDirectory(at: existing.deletingLastPathComponent(), withIntermediateDirectories: true)
        let keep = Data("previous copy".utf8)
        try keep.write(to: existing)
        let target = folder.appendingPathComponent(ShifrusArchive.filename)
        let cancelled = Task {
            withUnsafeCurrentTask { $0?.cancel() }
            try await ShifrusArchive.export(source, to: target)
        }
        do { try await cancelled.value; preconditionFailure("Cancelled export completed") }
        catch is CancellationError {}
        precondition(!fm.fileExists(atPath: target.path))
        try await ShifrusArchive.export(source, to: target)
        let written = try Data(contentsOf: target)
        let flags = try target.resourceValues(forKeys: [.quarantinePropertiesKey])
        precondition(written == bytes && flags.quarantineProperties != nil)
        let link = folder.appendingPathComponent("link.zip")
        try fm.createSymbolicLink(at: link, withDestinationURL: existing)
        let other = folder.appendingPathComponent("personal.zip")
        try keep.write(to: other)
        for destination in [target, link, other] {
            do {
                try await ShifrusArchive.export(source, to: destination)
                preconditionFailure("Replaced an existing path")
            } catch MacReleaseDownload.Problem.destination {}
        }
        for file in [existing, other, link] {
            let original = try Data(contentsOf: file)
            precondition(original == keep)
        }
        let entries = try fm.contentsOfDirectory(atPath: folder.path)
        precondition(!entries.contains { $0.hasSuffix(".part") })
        print("PASS Shifrus export, quarantine, cancellation, existing ZIPs, links and installed copy preserved")
    }

    private static func releaseTests() throws {
        precondition(MacVersion("0.12.0")! > MacVersion("0.9.9")!)
        for invalid in ["1", "00.1.0", "1.2.3-beta", "1.2.3/../", "1.2.+3", "１.２.３", "1..3"] {
            precondition(MacVersion(invalid) == nil)
        }
        let stable = """
        {"tag_name":"macos-v0.10.0","draft":false,"prerelease":false,
         "assets":[{"name":"ClicknWin-macOS-0.10.0.zip","state":"uploaded","size":1000,
         "browser_download_url":"https://github.com/jabrailkhalil/clicknwin/releases/download/macos-v0.10.0/ClicknWin-macOS-0.10.0.zip",
         "digest":"sha256:\(String(repeating: "a", count: 64))"}]}
        """
        let windows = """
        {"tag_name":"v9.0.0","draft":false,"prerelease":false,"assets":[
         {"name":"clicknwin-portable.zip","state":"uploaded","size":1000,
          "browser_download_url":"https://github.com/jabrailkhalil/clicknwin/releases/download/v9.0.0/clicknwin-portable.zip"}]}
        """
        for invalid in [windows, stable.replacingOccurrences(of: "github.com/", with: "github.com.invalid/"),
                        stable.replacingOccurrences(of: "releases/download/", with: "releases/other/"),
                        stable.replacingOccurrences(of: "false", with: "true"),
                        stable.replacingOccurrences(of: "uploaded", with: "new"),
                        stable.replacingOccurrences(of: "0.10.0.zip", with: "1.10.0.zip")] {
            let item = try MacRelease.latest(in: Data("[\(invalid)]".utf8))
            precondition(item == nil)
        }
        let older = stable.replacingOccurrences(of: "0.10.0", with: "0.9.0")
        let found = try MacRelease.latest(in: Data("[\(windows),\(older),\(stable)]".utf8))
        precondition(found?.version == MacVersion("0.10.0") && found?.digest?.count == 64)
        print("PASS macOS stable release, numerical version, Windows-only, tag mismatch, invalid URL and prerelease filtering")
    }
}
