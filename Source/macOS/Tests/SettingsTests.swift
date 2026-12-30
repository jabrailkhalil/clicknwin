import AppKit
import ImageIO
import UniformTypeIdentifiers

@main
struct SettingsTests {
    enum Failure: Error { case expectedFailure, simulatedWrite }

    static func rejects(_ body: () throws -> Void) throws {
        do { try body() }
        catch { return }
        throw Failure.expectedFailure
    }

    @MainActor static func main() async throws {
        let fm = FileManager.default
        let root = URL(fileURLWithPath: fm.currentDirectoryPath)
            .appendingPathComponent("dist/SettingsTests-" + UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: root) }
        try catalog()
        try profiles(root)
        try transactions(root)
        try context(root)
        try finderServices()
        try await finderPreviews(root)
        try await finderOptions(root)
        if CommandLine.arguments.contains("--compile-apple-events") {
            for source in [FinderPreviewService.readScript, FinderPreviewService.writeScript, FinderPreviewService.optionScript] {
                var issue: NSDictionary?
                guard NSAppleScript(source: source)?.compileAndReturnError(&issue) == true else {
                    throw ToolError(String(describing: issue))
                }
            }
            print("PASS Finder preference scripts compiled without executing Apple events")
        }
        try images(root)
        if ProcessInfo.processInfo.environment["CLICKNWIN_TEST_FINDER"] == "1" {
            try folderIcons(root)
            try aliasIcons(root)
        }
    }

    static func catalog() throws {
        let all = MacSetting.all
        precondition(all.count == Set(all.map(\.id)).count)
        precondition(all.count == Set(all.map { $0.domain.domain + "." + $0.key }).count)
        for setting in all {
            for value in [MacSetting.inherited] + setting.kind.choices.map(\.id) {
                let bridged = try setting.propertyListValue(value)
                let decoded = try setting.symbolicValue(bridged)
                precondition(decoded == value)
            }
            try rejects { _ = try setting.propertyListValue("invalid") }
            try rejects { _ = try setting.symbolicValue(["object": true]) }
        }
        let launcher = MacSetting.byID["mission-control"]
        precondition(launcher?.domain == .local && launcher?.key == MissionControlLauncher.key)
        if FileManager.default.fileExists(atPath: MissionControlLauncher.application.path) {
            precondition(MissionControlLauncher.available)
        }
        let current = SettingsPreferences.system().snapshot()
        precondition(current.values.count + current.unavailable.count == all.count)
        precondition(!current.values.isEmpty)
        print("PASS \(all.count) settings, symbolic values and read-only system snapshot")
    }

    static func profiles(_ root: URL) throws {
        let classic = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["on:finder-path","off:taskbar-small","on:app-theme","mac:finder-view.list","mac:dock-position.left","mac:accent.green","mac:highlight.blue","off:dock-magnify","on:finder-quit","brew:tree"]}"#.utf8))
        precondition(classic.values["path"] == "on" && classic.values["dock-size"] == "48")
        precondition(classic.values["view"] == "Nlsv" && classic.values["dock-side"] == "left")
        precondition(classic.values["accent"] == "3" && classic.values["dock-zoom"] == "off")
        precondition(classic.values["system-theme"] == "Dark" && classic.values["local-theme"] == nil)
        precondition(classic.skipped == ["on:finder-quit"] && classic.programs == ["mac:formula:tree"])
        let migrated = try SettingsProfile.decode(classic.encode())
        precondition(migrated.values == classic.values && migrated.programs == classic.programs)
        try rejects { _ = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["on:dock-hide","off:dock-hide"]}"#.utf8)) }
        try rejects { _ = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["brew:tree","remove:app"]}"#.utf8)) }
        print("PASS Classic preferences, selection, skipped settings, conflicts and v4 round trip")
        let profile = SettingsProfile(values: ["extensions": "off", "hidden": "on", "dock-size": "42", "path": "default"],
                                      programs: ["mac:cask:dotnet-sdk@10", "firefox"])
        let data = try profile.encode()
        let read = try SettingsProfile.decode(data)
        precondition(read.values == profile.values && read.programs == profile.programs)
        let pc = try profile.windowsExport(apps: ["app:firefox", "package:Valve.Steam", "msstore:9NKSQGP7F2NH"])
        let transferred = try SettingsProfile.decode(pc.data)
        precondition(pc.settings == 2 && transferred.values == ["extensions": "off", "hidden": "on"])
        precondition(transferred.programs.count == 3)
        let sourcePresets = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
            .deletingLastPathComponent().appendingPathComponent("Presets")
        for file in ["author", "basic", "night", "work"] {
            _ = try SettingsProfile.read(sourcePresets.appendingPathComponent(file + ".json"))
        }
        let appList = try SettingsProfile.decode(Data(#"{"clicknwin":1,"programs":["chrome"]}"#.utf8))
        precondition(appList.programs == ["chrome"] && appList.values.isEmpty)
        for json in [#""WPFInstallchrome""#, #"["WPFInstallchrome"]"#, #"{"WPFInstall":["WPFInstallchrome"]}"#] {
            let list = try SettingsProfile.decode(Data(json.utf8))
            precondition(list.programs == ["chrome"] && list.values.isEmpty)
        }
        let winUtil = try SettingsProfile.decode(Data(#"["WPFInstallfirefox","WPFInstallUnknown"]"#.utf8))
        precondition(winUtil.programs == ["firefox"] && winUtil.skipped.count == 1)
        let language = try SettingsProfile.decode(SettingsProfile(values: ["language": "zh"]).encode())
        precondition(language.values["language"] == "zh")
        let work = try SettingsProfile.decode(Data(#"{"clicknwin":2,"settings":["extensions","pc","hidden","context-path"],"programs":["find","quicklook"]}"#.utf8))
        precondition(work.values["hidden"] == "on" && work.values["start-folder"] == "PfCm")
        precondition(work.skipped == ["on:context-path"] && work.programs.count == 2)
        let legacy = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["on:shell-theme","off:taskbar-separate","remove:Microsoft.Copilot","on:classic-menu"]}"#.utf8))
        precondition(legacy.values["theme-auto"] == "off" && legacy.values["dock-group"] == "on")
        precondition(legacy.skipped.count == 2)
        let task = try SettingsProfile.decode(Data(#"{"clicknwin":2,"settings":["taskview"],"programs":[]}"#.utf8))
        precondition(task.values == ["mission-control": "on"] && task.skipped.isEmpty)
        for flag in ["on", "off"] {
            let input = Data("{\"clicknwin\":3,\"choices\":[\"\(flag):taskview\"]}".utf8)
            let imported = try SettingsProfile.decode(input)
            precondition(imported.values == ["mission-control": flag] && imported.skipped.isEmpty)
            let native = try SettingsProfile.decode(imported.encode())
            let exported = try native.windowsExport(apps: [])
            let decoded = try SettingsProfile.decode(exported.data)
            precondition(exported.settings == 1 && decoded.values == imported.values)
        }
        let manual = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["on:recent-folders","off:hide-search","on:hide-widgets","off:hide-tips","on:sticky-hotkey"]}"#.utf8))
        let guides = manual.skipped.compactMap(SettingsGuide.forSkipped)
        precondition(manual.values.isEmpty && guides == [.recents, .spotlight, .widgets, .tips, .stickyKeys])
        precondition(SettingsGuide.forSkipped("open:hide-search") == nil)
        precondition(SettingsGuide.forSkipped("on:hide-search:extra") == nil)
        precondition(SettingsGuide.forSkipped("off:unknown") == nil)
        for guide in SettingsGuide.allCases {
            precondition(!guide.title.isEmpty && !guide.detail.isEmpty)
            if guide == .recents {
                precondition(guide.destination.path == "/System/Library/CoreServices/Finder.app")
            } else {
                precondition(guide.destination.scheme == "x-apple.systempreferences")
            }
        }
        // Catalog.cs has hide-lang, but it is not a valid Transfer.cs token.
        try rejects { _ = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["on:hide-lang"]}"#.utf8)) }
        let aligned = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["on:taskbar-left"]}"#.utf8))
        precondition(aligned.values.isEmpty && aligned.skipped == ["on:taskbar-left"])
        try rejects { _ = try SettingsProfile(values: ["dock-side": "left"]).windowsExport(apps: []) }
        let light = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["off:shell-theme"]}"#.utf8))
        let restoredLight = try SettingsProfile.decode(light.windowsExport(apps: []).data)
        precondition(light.values == restoredLight.values)
        for (verb, expected) in [("on", FinderPreviews.hidden), ("off", FinderPreviews.shown)] {
            let windows = Data("{\"clicknwin\":3,\"choices\":[\"\(verb):icons-only\"]}".utf8)
            let request = try SettingsProfile.decode(windows)
            precondition(request.finderPreviews == expected && request.values.isEmpty && request.skipped.isEmpty)
            let export = try request.windowsExport(apps: [])
            let returned = try SettingsProfile.decode(export.data)
            precondition(export.settings == 1 && returned.finderPreviews == expected)
        }
        let mixed = FinderPreviews(icons: false, list: true, columns: false)
        let mixedProfile = SettingsProfile(finderPreviews: mixed)
        let roundTrip = try SettingsProfile.decode(mixedProfile.encode())
        precondition(roundTrip.finderPreviews == mixed)
        try rejects { _ = try mixedProfile.windowsExport(apps: []) }
        for bad in ["{}", "[]", "false",
                    #"{"clicknwin":2,"settings":[],"programs":[]}"#,
                    #"{"clicknwin":3,"choices":["on:hidden","off:hidden"]}"#,
                    #"{"clicknwin":3,"choices":["on:icons-only","off:icons-only"]}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[],"programs":[],"finderPreviews":{"icons":"true","list":false,"columns":true}}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[],"programs":[],"finderPreviews":{"list":true}}"#,
                    #"{"clicknwin":3,"choices":["exec:run"]}"#,
                    #"{"clicknwin":3,"choices":["remove:Microsoft.WindowsStore"]}"#,
                    #"{"clicknwin":3,"choices":["on:unknown"]}"#,
                    #"{"clicknwin":3,"choices":["key:5"]}"#,
                    #"{"clicknwin":3,"choices":["app:cmd.exe"]}"#,
                    #"{"clicknwin":3,"choices":["package:invalid"]}"#,
                    #"{"clicknwin":3,"choices":["msstore:ZZZZZZZZZZZZ"]}"#,
                    #"{"clicknwin":3,"choices":["package:one --arg"]}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[{"id":"shell","value":"on"}],"programs":[]}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[{"id":"language","value":"unknown"}],"programs":[]}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[{"id":"dock-size","value":"00033"}],"programs":[]}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[{"id":"dock-size","value":"4096"}],"programs":[]}"#,
                    #"{"clicknwin":4,"platform":"macOS","preferences":[{"id":"path","value":"on"},{"id":"path","value":"off"}],"programs":[]}"#] {
            try rejects { _ = try SettingsProfile.decode(Data(bad.utf8)) }
        }
        for i in 0...4 {
            let code = Data("{\"clicknwin\":3,\"choices\":[\"key:\(i)\"]}".utf8)
            let fromWindows = try SettingsProfile.decode(code)
            let exported = try fromWindows.windowsExport(apps: [])
            let decoded = try SettingsProfile.decode(exported.data)
            precondition(decoded.values["search-key"] == ["0","4","5","2","6"][i])
        }
        for i in HighlightColor.palette.indices {
            let code = Data("{\"clicknwin\":3,\"choices\":[\"color:\(i)\"]}".utf8)
            let fromWindows = try SettingsProfile.decode(code)
            let exported = try fromWindows.windowsExport(apps: [])
            let decodedColor = try SettingsProfile.decode(exported.data)
            precondition(decodedColor.values["highlight"] == HighlightColor.palette[i].raw)
        }
        try rejects { _ = try SettingsProfile.decode(Data(#"{"clicknwin":3,"choices":["color:14"]}"#.utf8)) }
        try rejects { _ = try SettingsProfile(values: ["highlight": "9 0 0 Other"]).encode() }
        let source = root.appendingPathComponent("data.json")
        try Data(count: SettingsProfile.maxBytes + 1).write(to: source)
        try rejects { _ = try SettingsProfile.read(source) }
        try data.write(to: source)
        let link = root.appendingPathComponent("link.json")
        try FileManager.default.createSymbolicLink(at: link, withDestinationURL: source)
        try rejects { _ = try SettingsProfile.read(link) }
        let target = try SettingsProfile.githubURL("https://github.com/jabrailkhalil/clicknwin/blob/main/Source/Presets/basic.json")
        precondition(target.absoluteString == "https://raw.githubusercontent.com/jabrailkhalil/clicknwin/main/Source/Presets/basic.json")
        for bad in ["http://github.com/a/b/blob/main/c.json", "https://github.com/a/b/blob/main/..%2Fc.json",
                    "https://github.com.evil.example/a/b/blob/main/c.json", "https://user@github.com/a/b/blob/main/c.json",
                    "https://github.com/a/b/blob/main/c.json?x=3", "https://github.com/a/b/tree/main/c.json",
                    "https://raw.githubusercontent.com/a/b/main/settings.sh"] {
            try rejects { _ = try SettingsProfile.githubURL(bad) }
        }
        print("PASS macOS v4 / Windows v1, v2, v3 bridge, size cap, unsupported values, GitHub URL allowlist")
    }

    static func transactions(_ root: URL) throws {
        let storage = SettingsStorage(folder: root.appendingPathComponent("Storage"))
        var state = ["hidden": "default", "extensions": "off", "path": "on"]
        let original = state
        var fail: String?
        var ignore: String?
        var writes = 0
        let fixture = SettingsPreferences(read: { state[$0.id] ?? MacSetting.inherited }, write: { spec, value in
            writes += 1
            if spec.id == ignore { return }
            state[spec.id] = value
            if spec.id == fail {
                fail = nil
                throw Failure.simulatedWrite
            }
        })
        let target = ["hidden": "on", "extensions": "on", "path": "on"]
        let plan = try SettingsPreferences.plan(target, against: fixture.snapshot())
        precondition(plan.map(\.id) == ["extensions", "hidden"])
        let translated = try SettingsPreferences.plan(target.merging(["language": "fr"]) { _, rhs in rhs }, against: fixture.snapshot())
        precondition(translated.last?.id == "language")
        try rejects { try fixture.apply(plan) { _ in throw Failure.simulatedWrite } }
        precondition(writes == 0)
        state["hidden"] = "off"
        try rejects { try fixture.apply(plan) { _ in fatalError("stale edit should not run") } }
        precondition(writes == 0 && state["hidden"] == "off")
        state = original
        fail = "hidden"
        try rejects { try fixture.apply(plan) { _ in } }
        precondition(state == original)
        ignore = "hidden"
        try rejects { try fixture.apply(plan) { _ in } }
        precondition(state == original)
        ignore = nil
        try fixture.apply(plan) { _ = try storage.checkpoint($0) }
        precondition(state == target && storage.backups.count == 1)
        let old = try SettingsProfile.read(storage.backups[0])
        precondition(old.values == ["hidden": "default", "extensions": "off"])
        let restore = try SettingsPreferences.plan(old.values, against: fixture.snapshot())
        try fixture.apply(restore) { _ = try storage.checkpoint($0) }
        precondition(state == original && storage.backups.count == 2)
        try storage.saveCustom(old)
        let mine = try SettingsProfile.read(storage.custom)
        precondition(mine.values == old.values)
        let launcher = try SettingsPreferences.plan(["mission-control": "on"], against: fixture.snapshot())
        fail = "mission-control"
        try rejects { try fixture.apply(launcher) { _ = try storage.checkpoint($0) } }
        precondition(state["mission-control"] == MacSetting.inherited && storage.backups.count == 3)
        print("PASS mock preference transaction, backup verification, stale edits, rollback and restore")
    }

    /// Optional Finder integration test, always confined to disposable test folders.
    @MainActor static func folderIcons(_ root: URL) throws {
        let fm = FileManager.default
        let first = root.appendingPathComponent("Default")
        let second = root.appendingPathComponent("Custom")
        let backups = root.appendingPathComponent("IconBackups")
        try fm.createDirectory(at: first, withIntermediateDirectories: false)
        try fm.createDirectory(at: second, withIntermediateDirectories: false)
        let blue = FolderArt.render(color: .systemBlue, badge: "star.fill")
        let orange = FolderArt.render(color: .systemOrange, badge: "heart.fill")
        guard NSWorkspace.shared.setIcon(blue, forFile: second.path, options: []) else {
            throw SettingsError.save("Fixture")
        }
        let initial = try FolderArt.snapshot(second)
        precondition(initial.tiff != nil)
        try FolderArt.apply([first, second], image: orange, backupDirectory: backups)
        let saved = try FolderArt.snapshot(first)
        precondition(saved.tiff != nil)
        try FolderArt.apply([first, second], image: nil, restore: true, backupDirectory: backups)
        let a = try FolderArt.snapshot(first), b = try FolderArt.snapshot(second)
        precondition(a.tiff == nil && b.tiff != nil)
        let files = try fm.contentsOfDirectory(atPath: backups.path)
        precondition(files.count == 2)
        print("PASS AppKit custom icon application, verified backup and restoration for custom and standard folders")
    }

    @MainActor static func aliasIcons(_ root: URL) throws {
        let fm = FileManager.default
        let app = root.appendingPathComponent("Sample.app")
        let contents = app.appendingPathComponent("Contents")
        try fm.createDirectory(at: contents, withIntermediateDirectories: true)
        let plist = try PropertyListSerialization.data(fromPropertyList: [
            "CFBundleIdentifier": "dev.clickn.settings.alias.fixture", "CFBundleName": "Sample",
            "CFBundleVersion": "1", "CFBundlePackageType": "APPL"
        ], format: .xml, options: 0)
        let info = contents.appendingPathComponent("Info.plist")
        try plist.write(to: info)
        let backup = root.appendingPathComponent("AliasIcons")
        let alias = root.appendingPathComponent("Sample alias")
        let plan = try FinderAlias.new(app: app, destination: alias)
        precondition(plan.creating && !fm.fileExists(atPath: alias.path))
        try rejects { _ = try FinderAlias.existing(app) }
        try rejects { _ = try FinderAlias.existing(info) }
        try rejects { _ = try FinderAlias.new(app: app, destination: contents.appendingPathComponent("invalid")) }
        try rejects { _ = try FinderAlias.new(app: app, destination: info) }
        try rejects { _ = try FinderAlias.iconResource(Data(repeating: 255, count: 32)) }
        try rejects { _ = try FinderAlias.iconResource(Data(count: 2)) }
        let red = plan.render(color: .systemRed, badge: "heart.fill")
        let blue = plan.render(color: .systemBlue)
        try plan.apply(image: red, backupDirectory: backup)
        try rejects { try plan.apply(image: blue, backupDirectory: backup) }
        let item = try FinderAlias.existing(alias)
        let bookmark = try Data(contentsOf: alias)
        let custom = try FinderAlias.customIcon(alias)
        precondition(!item.creating && custom != nil)
        try item.apply(image: blue, backupDirectory: backup)
        try item.apply(image: nil, restore: true, backupDirectory: backup)
        let restored = try FinderAlias.customIcon(alias)
        precondition(restored == nil)
        let previous = root.appendingPathComponent("Preexisting alias")
        try ContextFiles.alias(app, to: previous)
        precondition(NSWorkspace.shared.setIcon(red, forFile: previous.path, options: []))
        let other = try FinderAlias.existing(previous)
        try other.apply(image: blue, backupDirectory: backup)
        try other.apply(image: nil, restore: true, backupDirectory: backup)
        let original = try FinderAlias.customIcon(previous)
        precondition(original != nil)
        let final = try Data(contentsOf: alias)
        let resolved = try URL(resolvingAliasFileAt: alias, options: [.withoutUI, .withoutMounting])
        precondition(final == bookmark && resolved.resolvingSymlinksInPath().path == app.resolvingSymlinksInPath().path)
        let source = try Data(contentsOf: info)
        let appFiles = try fm.subpathsOfDirectory(atPath: app.path)
        let sourceIcon = try FolderArt.snapshot(app)
        precondition(sourceIcon.tiff == nil && source == plist && Set(appFiles) == ["Contents", "Contents/Info.plist"])
        print("PASS Finder alias icons, restoring both custom and default styles, unchanged app and bookmark")
    }

    static func context(_ root: URL) throws {
        let fm = FileManager.default
        let folder = root.appendingPathComponent("Test folder", isDirectory: true)
        try fm.createDirectory(at: folder, withIntermediateDirectories: false)
        let child = folder.appendingPathComponent("hello.txt")
        let bytes = Data("Hello".utf8)
        try bytes.write(to: child)
        let alias = root.appendingPathComponent("Hello alias")
        try ContextFiles.alias(child, to: alias)
        let resolved = try URL(resolvingAliasFileAt: alias, options: [.withoutUI, .withoutMounting])
        precondition(resolved.resolvingSymlinksInPath().path == child.resolvingSymlinksInPath().path)
        try rejects { try ContextFiles.alias(folder, to: alias) }
        try rejects { try ContextFiles.alias(folder, to: child) }
        let archive = try ContextFiles.archive(folder)
        precondition(ContextAction.unarchive.supports([archive]))
        precondition(!ContextAction.unarchive.supports([folder]))
        precondition(!ContextAction.unarchive.supports([child]))
        precondition(!ContextAction.unarchive.supports([archive, archive]))
        precondition(ContextAction.allCases.allSatisfy { !$0.supports([URL(string: "https://example.com/image.jpg")!]) })
        let signature = try Data(contentsOf: archive).prefix(2)
        precondition(signature == Data("PK".utf8))
        try rejects { _ = try ContextFiles.archive(folder) }
        let link = root.appendingPathComponent("loop")
        try fm.createSymbolicLink(at: link, withDestinationURL: folder)
        try rejects { _ = try ContextFiles.archive(link) }
        let background = ContextAction.allCases.filter(\.folderBackground)
        precondition(background == [.clear, .restart])
        for action in background {
            precondition(action.supports([folder]))
            precondition(!action.supports([]) && !action.supports([folder, folder]))
            precondition(!action.supports([child]) && !action.supports([link]))
            precondition(!action.supports([URL(string: "https://example.com/folder/")!]))
        }
        let children = try fm.contentsOfDirectory(atPath: folder.path)
        let original = try Data(contentsOf: child)
        precondition(children == [child.lastPathComponent] && original == bytes)
        print("PASS Finder background commands for one ordinary folder only")
        if folder.path.hasPrefix(fm.homeDirectoryForCurrentUser.path + "/") && !folder.pathComponents.contains(where: { $0.hasPrefix(".") }) {
            let plan = try ContextFiles.planMove(folder)
            let collision = root.appendingPathComponent("hello.txt")
            try bytes.write(to: collision)
            try rejects { _ = try ContextFiles.planMove(folder) }
            try rejects { try ContextFiles.moveIfVacant(child, to: collision) }
            precondition(fm.fileExists(atPath: child.path))
            try fm.removeItem(at: collision)
            let held = root.appendingPathComponent("previous.txt")
            try fm.moveItem(at: child, to: held)
            try bytes.write(to: child)
            try rejects { try ContextFiles.moveUp(plan) { _ in fatalError("stale selection") } }
            try fm.removeItem(at: child)
            try fm.moveItem(at: held, to: child)
            try rejects { try ContextFiles.moveUp(plan) { _ in throw Failure.simulatedWrite } }
            precondition(fm.fileExists(atPath: child.path) && !fm.fileExists(atPath: collision.path))
            let simulatedTrash = root.appendingPathComponent("simulatedTrash")
            try ContextFiles.moveUp(plan) { try fm.moveItem(at: $0, to: simulatedTrash) }
            let moved = try Data(contentsOf: collision)
            precondition(moved == bytes && !fm.fileExists(atPath: folder.path))
            print("PASS folder extraction, collision prevention and rollback using simulated Trash")
        }
        print("PASS native alias, ZIP creation, no overwrite and symlink rejection")
    }

    static func finderServices() throws {
        let core = URL(fileURLWithPath: FileManager.default.currentDirectoryPath).appendingPathComponent("Core")
        let plist = try Data(contentsOf: core.appendingPathComponent("SettingsServices.plist"))
        let records = try PropertyListSerialization.propertyList(from: plist, format: nil) as! [[String: Any]]
        let actions = records.compactMap { $0["NSUserData"] as? String }
        precondition(records.count == ContextAction.allCases.count)
        precondition(Set(actions) == Set(ContextAction.allCases.map(\.rawValue)))
        var names = Set<String>()
        for record in records {
            precondition(record["NSMessage"] as? String == "clicknwinService")
            precondition(record["NSPortName"] as? String == "ClicknWin")
            let context = record["NSRequiredContext"] as! [String: String]
            precondition(context["NSApplicationIdentifier"] == "com.apple.finder")
            precondition((record["NSSendFileTypes"] as? [String])?.isEmpty == false)
            if let key = record["NSUserData"] as? String, ContextAction(rawValue: key)?.folderBackground == true {
                precondition(record["NSSendFileTypes"] as? [String] == ["public.folder"])
                precondition(record["NSSendTypes"] == nil && record["NSReturnTypes"] == nil)
            }
            let title = (record["NSMenuItem"] as! [String: String])["default"]!
            precondition(!title.contains("/") && names.insert(title).inserted)
        }
        for language in ["ru", "de", "fr", "es", "zh-Hans"] {
            let file = core.appendingPathComponent("SettingsServices/\(language).lproj/ServicesMenu.strings")
            let local = try PropertyListSerialization.propertyList(from: Data(contentsOf: file), format: nil) as! [String: String]
            precondition(Set(local.keys) == names && Set(local.values).count == names.count)
        }
        print("PASS \(records.count) Finder service definitions, file type filters and menu translations")
    }

    private actor FinderFixture {
        private var steps: [([String], String?)]
        init(_ steps: [([String], String?)]) { self.steps = steps }

        func run(_ args: [String]) throws -> String {
            precondition(!steps.isEmpty)
            let (expected, output) = steps.removeFirst()
            precondition(args == expected)
            guard let output else { throw Failure.simulatedWrite }
            return output
        }

        func verify() { precondition(steps.isEmpty) }
    }

    static func finderPreviews(_ root: URL) async throws {
        for bad in ["", "false", "true\tunknown\tfalse", "true\tfalse\ttrue\t", "true\tfalse\tfalse\nrun"] {
            try rejects { _ = try FinderPreviews.parse(bad) }
        }
        let original = FinderPreviews(icons: true, list: false, columns: true)
        let partial = FinderPreviews(icons: false, list: false, columns: true)
        let read = ["-e", FinderPreviewService.readScript]
        let write = ["-e", FinderPreviewService.writeScript]
        let hide = write + ["1", "0", "1", "0", "0", "0"]
        let restore = write + ["0", "0", "0", "1", "0", "1"]
        let undoPartial = write + ["0", "0", "1", "1", "0", "1"]
        let before = "true\tfalse\ttrue", hidden = "false\tfalse\tfalse", external = "false\ttrue\ttrue"
        let fixture = FinderFixture([
            (read, before), // explicit read
            (read, before), (hide, "written"), (read, hidden),
            (read, hidden), (restore, "written"), (read, before),
            (read, hidden), // changed before checkpoint
            (read, before), (hide, "changed"), // changed just before first setter
            (read, before), (hide, nil), (read, "false\tfalse\ttrue"), (undoPartial, "written"), (read, before),
            (read, before), (hide, "written"), (read, external), (read, external), // external change must survive
            (read, nil) // permission denied
        ])
        let service = FinderPreviewService { try await fixture.run($0) }
        let storage = SettingsStorage(folder: root.appendingPathComponent("FinderProfiles"))
        let initial = try await service.read()
        precondition(initial == original && partial.isPartialUpdate(from: original, to: .hidden))
        let noChange = try await service.apply(from: original, to: original, storage: storage)
        precondition(noChange == nil && storage.backups.isEmpty)
        let backup = try await service.apply(from: original, to: .hidden, storage: storage)
        precondition(storage.lastFinderBackup == backup)
        let saved = try SettingsProfile.read(backup!)
        precondition(saved.finderPreviews == original && saved.values.isEmpty)
        try await service.apply(from: .hidden, to: saved.finderPreviews!, storage: storage)
        precondition(storage.backups.count == 2)
        for expected in [2, 3, 4, 5] {
            do {
                try await service.apply(from: original, to: .hidden, storage: storage)
                throw Failure.expectedFailure
            } catch SettingsError.changed { precondition(expected == 2 || expected == 3) }
            catch SettingsError.rollback { precondition(expected == 5) }
            catch is ToolError { precondition(expected == 4) }
            precondition(storage.backups.count == expected)
        }
        do {
            _ = try await service.read()
            throw Failure.expectedFailure
        } catch let error as ToolError { precondition(error.localizedDescription.contains("Finder")) }
        await fixture.verify()
        print("PASS Finder preview consent path, verified backup, mixed-state restore, rollback and stale views")
    }

    static func finderOptions(_ root: URL) async throws {
        let folder = root.appendingPathComponent("FinderOptions")
        let storage = SettingsStorage(folder: folder)
        let script = ["-e", FinderPreviewService.optionScript]
        for (index, option) in FinderViewOption.allCases.enumerated() {
            let before = index.isMultiple(of: 2)
            let read = script + [option.rawValue]
            let change = read + (before ? ["1", "0"] : ["0", "1"])
            let restore = read + (before ? ["0", "1"] : ["1", "0"])
            let fixture = FinderFixture([
                (read, String(before)),
                (read, String(before)), (change, "written"), (read, String(!before)),
                (read, String(!before)), (restore, "written"), (read, String(before))
            ])
            let service = FinderPreviewService { try await fixture.run($0) }
            let initial = try await service.read(option)
            let previous = try storage.previous(option)
            precondition(initial == before && previous == nil)
            try await service.apply(option, from: before, to: before, storage: storage)
            try await service.apply(option, from: before, to: !before, storage: storage)
            let reloaded = try SettingsStorage(folder: folder).previous(option)
            precondition(reloaded == before && storage.backups.isEmpty)
            try await service.apply(option, from: !before, to: reloaded!, storage: storage)
            await fixture.verify()
        }
        for (index, option) in FinderViewOption.allCases.enumerated() {
            let saved = try storage.previous(option)
            precondition(saved == !index.isMultiple(of: 2))
        }
        let read = script + ["itemInfo"], enable = read + ["0", "1"], disable = read + ["1", "0"]
        let fixture = FinderFixture([
            (read, nil), (read, "true\nfalse"), // denied or malformed read
            (read, "true"), // changed externally before checkpoint
            (read, "false"), (enable, "changed"), // changed between read and write
            (read, "false"), (enable, "written"), (read, "false"), (read, "false"), // no effect
            (read, "false"), (enable, nil), (read, "true"), (disable, "written"), (read, "false"),
            (read, "false"), (enable, nil), (read, "true"), (disable, "changed") // cannot verify rollback
        ])
        let service = FinderPreviewService { try await fixture.run($0) }
        do { _ = try await service.read(.itemInfo); throw Failure.expectedFailure }
        catch is ToolError {}
        do { _ = try await service.read(.itemInfo); throw Failure.expectedFailure }
        catch SettingsError.unsupported {}
        for step in 0...4 {
            do {
                try await service.apply(.itemInfo, from: false, to: true, storage: storage)
                throw Failure.expectedFailure
            } catch SettingsError.changed { precondition(step <= 1) }
            catch SettingsError.save { precondition(step == 2) }
            catch is ToolError { precondition(step == 3) }
            catch SettingsError.rollback { precondition(step == 4) }
            let saved = try storage.previous(.itemInfo)
            precondition(saved == (step != 4))
        }
        await fixture.verify()
        let earlier = try storage.checkpoint(.itemInfo, before: true)
        let later = try storage.checkpoint(.itemInfo, before: false)
        try rejects { try storage.discard(earlier) }
        try storage.discard(later)
        let preserved = try storage.previous(.itemInfo)
        precondition(preserved == true)
        let record = folder.appendingPathComponent("Finder-itemInfo.json")
        try Data(#"{"previous":true,"option":"newTabs","id":"7947147F-11AA-4CBA-8FC8-7A3119F3F4A8"}"#.utf8).write(to: record)
        try rejects { _ = try storage.previous(.itemInfo) }
        try Data(repeating: 0, count: 1025).write(to: record)
        try rejects { _ = try storage.previous(.itemInfo) }
        print("PASS \(FinderViewOption.allCases.count) Finder view options, isolated backups, restored flags, stale values and failed writes")
    }

    @MainActor static func images(_ root: URL) throws {
        // A 2:1 frame with a red left half and a transparent right half tests
        // both centering in the square icons and white JPEG compositing.
        let input = root.appendingPathComponent("image.png")
        let context = CGContext(data: nil, width: 160, height: 80, bitsPerComponent: 8, bytesPerRow: 0,
                                space: CGColorSpace(name: CGColorSpace.sRGB)!,
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        context.setFillColor(red: 0.9, green: 0.3, blue: 0.2, alpha: 1)
        context.fill(CGRect(x: 0, y: 0, width: 80, height: 80))
        let writer = CGImageDestinationCreateWithURL(input as CFURL, UTType.png.identifier as CFString, 1, nil)!
        CGImageDestinationAddImage(writer, context.makeImage()!, nil)
        precondition(CGImageDestinationFinalize(writer))
        let original = try Data(contentsOf: input)
        precondition(ContextAction.ocr.supports([input]) && !ContextAction.ocr.supports([input, input]))
        let expected: [(ContextImageFormat, String, [Int])] = [
            (.jpg, "public.jpeg", [160]),
            (.ico, "com.microsoft.ico", [16, 24, 32, 48, 64, 128, 256]),
            (.icns, "com.apple.icns", [16, 32, 32, 64, 128, 256, 256, 512, 512, 1024])
        ]
        for (format, type, widths) in expected {
            let action = ContextAction(rawValue: format.rawValue)!
            precondition(action.supports([input]) && !action.supports([input, input]) && !action.supports([root]))
            let job = try ContextImageExport.prepare(input, as: format)
            precondition(job.destination.lastPathComponent == "image." + format.rawValue)
            precondition(CGImageSourceCreateWithData(job.preview as CFData, nil) != nil)
            try job.write(to: job.destination)
            try rejects { try job.write(to: job.destination) }
            try rejects { try job.write(to: input) }
            let output = CGImageSourceCreateWithURL(job.destination as CFURL, nil)!
            precondition(CGImageSourceGetType(output) as String? == type)
            precondition(CGImageSourceGetCount(output) == widths.count)
            var actual: [Int] = []
            for index in widths.indices {
                let frame = CGImageSourceCreateImageAtIndex(output, index, nil)!
                actual.append(frame.width)
                precondition(frame.height == (format == .jpg ? 80 : frame.width))
                let rep = NSBitmapImageRep(cgImage: frame)
                let center = rep.colorAt(x: frame.width / 4, y: frame.height / 2)!.usingColorSpace(.sRGB)!
                precondition(center.redComponent > 0.8 && center.blueComponent < 0.3)
                let right = rep.colorAt(x: frame.width * 3 / 4, y: frame.height / 2)!.usingColorSpace(.sRGB)!
                if format == .jpg {
                    precondition(min(right.redComponent, right.greenComponent, right.blueComponent) > 0.98)
                } else {
                    precondition(right.alphaComponent < 0.01)
                    precondition(rep.colorAt(x: frame.width / 4, y: 0)!.alphaComponent < 0.01)
                }
            }
            precondition(actual.sorted() == widths)
            let second = try ContextImageExport.prepare(input, as: format)
            precondition(second.destination.lastPathComponent == "image (2)." + format.rawValue)
        }
        let untouched = try Data(contentsOf: input)
        precondition(untouched == original)
        let bad = root.appendingPathComponent("invalid.png")
        try Data("invalid".utf8).write(to: bad)
        try rejects { _ = try ContextImageExport.prepare(bad, as: .ico) }
        print("PASS JPEG white background, seven ICO and ten ICNS frames, transparent margins and unique filenames")
    }
}
