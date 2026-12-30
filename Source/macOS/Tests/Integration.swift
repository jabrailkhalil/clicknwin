import AppKit
import SwiftUI
import UniformTypeIdentifiers
import AVFoundation

@main
struct Integration {
    @MainActor static func main() async throws {
        if CommandLine.arguments.dropFirst().first == "--edition" {
            try edition()
            return
        }
        try await ControlTests.appMocks()
        let pages = Page.allCases, utilities = Utility.allCases
        let aliases = CommandSearch.aliases
        precondition(Set(pages.map(\.id)).count == pages.count)
        precondition(Set(utilities.map(\.id)).count == utilities.count)
        for page in pages {
            precondition(!page.tip.isEmpty && aliases["page/" + page.id]?.contains(page.title) == true)
        }
        for item in utilities {
            precondition(aliases["tool/" + item.id]?.contains(item.title) == true)
        }
        precondition(aliases["page/file"]?.contains("Поиск файлов") == true)
        precondition(aliases["page/file"]?.contains("File search") == true)
        for spec in MacSetting.all { precondition(aliases["key/" + spec.id] != nil) }
        for option in FinderViewOption.allCases { precondition(aliases["finder/" + option.id] != nil) }
        for guide in SettingsGuide.allCases { precondition(aliases["guide/" + guide.id] != nil) }
        for report in MacReport.allCases { precondition(aliases["report/" + report.id] != nil) }
        for action in ContextAction.allCases { precondition(aliases["action/" + action.id] != nil) }
        let selector = NSSelectorFromString("clicknwinService:userData:error:")
        precondition(MacServices.instancesRespond(to: selector))
        print("PASS", pages.count, "pages,", utilities.count, "utilities,", aliases.count, "command aliases and Services entry point")
        guard !WindowsCommand.all.isEmpty else { throw ToolError("Missing Windows command index") }
        var routed = 0
        let prefs = MacSetting.all
        for command in WindowsCommand.all {
            let destination = WindowsDestination(command)
            if command.support == .windows { precondition(destination == nil); continue }
            guard let destination, !destination.title.isEmpty else { throw ToolError("Missing route for \(command.id)") }
            switch destination {
            case .settings(let group, let filter) where !filter.isEmpty:
                guard prefs.contains(where: { $0.group.tab == group.tab && $0.id == filter }) ||
                    SettingsGuide.allCases.contains(where: { $0.group == group && $0.id == filter }) else {
                    throw ToolError("Missing preference in \(group) for \(command.id)")
                }
            case .store(let query):
                guard CatalogSearch.products(Product.all, query).contains(where: { $0.windows == query }) else {
                    throw ToolError("Missing Store entry for \(command.id)")
                }
            default: break
            }
            routed += 1
        }
        print("PASS", routed, "Mac destinations,", WindowsCommand.all.count - routed, "Windows-only commands without actions")
        guard !WindowsStore.all.isEmpty else { throw ToolError("Missing Windows Store catalog") }
        for entry in WindowsStore.all {
            precondition(entry.available == (entry.destination != nil) && !entry.macTitle.isEmpty)
            if case .store(let query) = entry.destination {
                let items = CatalogSearch.products(Product.all, query)
                guard items.count == 1, items.first?.id == (entry.product ?? entry.alternative)?.id else {
                    throw ToolError("Invalid Store link for " + entry.id)
                }
            }
        }
        print("PASS Windows Store destinations and Mac alternatives for", WindowsStore.all.count, "items")
        let size = WindowPreview.dimensions(CGSize(width: 3500, height: 1900), scale: 2)!
        precondition(size.width == 1920 && size.height <= 1200 && size.height.truncatingRemainder(dividingBy: 2) == 0)
        precondition(WindowPreview.dimensions(.zero, scale: 2) == nil)
        let still = WindowPreview.dimensions(CGSize(width: 3000, height: 2000), scale: 2, still: true)!
        precondition(still.width == 5120 && still.height < 3840)
        precondition(WindowPreview.dimensions(CGSize(width: 100, height: 200), scale: .nan) == nil)
        let current = MusicSession()
        precondition(!current.connected && current.source == .local)
        try cleanupSelection()
        try await privateSession()
        current.load([URL(string: "https://example.invalid/audio.mp3")!])
        precondition(!current.connected && current.files.isEmpty)
        let fm = FileManager.default
        let dir = URL(fileURLWithPath: "/System/Library/ExtensionKit/Extensions")
        let ids = Set(((try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil)) ?? [])
            .compactMap { Bundle(url: $0)?.bundleIdentifier })
        let missing = SystemLinks.links.filter { _, value in
            value.hasPrefix("/") ? !fm.fileExists(atPath: value) : !ids.contains(value)
        }
        print("PASS", SystemLinks.links.count - missing.count, "system links found on this Mac, unavailable", missing.map(\.1))
        if CommandLine.arguments.contains("--player") { try await player() }
        if CommandLine.arguments.contains("--services") { try await services() }
        if CommandLine.arguments.contains("--archives") { try await archives() }
    }

    @MainActor private static func privateSession() async throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }
        let journal = ActivityStore(root: root)
        let model = Workspace(journal: journal)
        model.storeEvents = true
        model.log("old")
        precondition(journal.read().map(\.text) == ["old"])
        model.storeEvents = false
        model.saveEvents()
        model.log("session only")
        precondition(journal.read().isEmpty)
        model.storeEvents = true
        model.saveEvents()
        model.log("new")
        precondition(model.events.map(\.text) == ["new", "session only", "old"])
        precondition(journal.read().map(\.text) == ["new"])
        let fixture = root.appendingPathComponent("Example.app")
        let first = await model.applicationsForSearch { [fixture] }
        let cached = await model.applicationsForSearch { preconditionFailure("Repeated app scan") }
        precondition(first == [fixture] && first == cached && model.packages.apps.isEmpty)
        model.invalidateSearchApplications()
        let refreshed = await model.applicationsForSearch { [] }
        precondition(refreshed.isEmpty)
        print("PASS private activity stays in memory and Search reuses its own lazy app list")
    }

    @MainActor private static func cleanupSelection() throws {
        let fm = FileManager.default
        let folder = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: folder, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: folder) }
        try Data([1]).write(to: folder.appendingPathComponent("file"))
        let disk = try DiskIndex.scan(folder)
        func group(_ id: String, _ kind: Cache.Category.Kind, busy: Bool = false) -> Cache.Category {
            Cache.Category(id: id, name: id, scope: .caches, kind: kind, tokens: [],
                           files: [disk.entries[1]], bytes: 1, busy: busy)
        }
        let state = DiskCleanupState()
        state.excluded = ["skip"]
        state.extra = true
        state.review = Cache.Review(groups: [group("safe", .standard), group("package", .package),
            group("running", .standard, busy: true), group("skip", .standard), group("extra", .additional),
            group("downloads", .downloads), group("diagnostics", .diagnostics)])
        state.selectAllCaches()
        precondition(state.selected == ["safe", "package"] && state.planned.count == 2)
        state.clear()
        state.review?.partial = true
        state.selectAllCaches()
        precondition(state.selected.isEmpty)
        print("PASS cache selection excludes running, protected, manual and incomplete groups")
    }

    @MainActor private static func edition() throws {
        let role = CommandLine.arguments[2]
        guard AppData.identifier == "dev.clickn.clicknwin.mac.integration." + role,
              MacReleaseTarget.current.rawValue == role,
              MacReleaseTarget.current.executable == Bundle.main.executableURL?.lastPathComponent else {
            throw ToolError("Invalid fixture edition")
        }
        if role == "search" {
            precondition(AppRole.isSearch && !AppData.portable)
            precondition(!AppPreferences.standard.portable && AppData.directory.lastPathComponent == AppData.identifier)
            precondition(ActivityStore().file.deletingLastPathComponent().path == AppData.directory.path)
            precondition(SettingsStorage().custom.path.hasPrefix(AppData.directory.path + "/Settings/"))
            print("PASS standalone Search bundle role, first scene and local data paths")
            return
        }
        // Foundation can spell the same parent as /tmp or /private/tmp.
        // Resolve only the parents so a link at the data folder is still rejected.
        let parent = try DiskStamp.canonical(Bundle.main.bundleURL.deletingLastPathComponent())
        guard role == "portable", AppData.portable, !AppRole.isSearch,
              AppData.directory.lastPathComponent == "ClicknWin Portable Data",
              try DiskStamp.canonical(AppData.directory.deletingLastPathComponent()) == parent
        else { throw ToolError("Unexpected portable data folder") }
        if let problem = AppPreferences.standard.problem { throw ToolError(problem) }
        let journal = ActivityStore()
        let packages = PackageCenter()
        let option = AppOption(wrappedValue: "system", "language")
        let store = SettingsStorage()
        guard CommandLine.arguments.contains("--reopen") else {
            precondition(journal.read().isEmpty && option.wrappedValue == "system")
            option.projectedValue.wrappedValue = "de"
            packages.favorites.insert("cask:firefox")
            try journal.write([ActivityRecord("Portable Test")])
            try store.saveCustom(SettingsProfile(values: ["local-theme": "2"]))
            try store.checkpoint(SettingsProfile(values: ["local-theme": "default"]))
            return
        }
        precondition(option.wrappedValue == "de" && MacLanguage.current == "de")
        precondition(packages.favorites.contains("cask:firefox") && journal.read().first?.text == "Portable Test")
        let profile = try SettingsProfile.read(store.custom)
        precondition(profile.values["local-theme"] == "2" && store.backups.count == 1)
        let defaults = UserDefaults.standard.persistentDomain(forName: AppData.identifier)
        precondition(defaults?["language"] == nil && defaults?["store.favoriteIDs"] == nil)
        print("PASS Portable role across two launches, UI binding, localization, favorites, journal and rollback files")
    }

    @MainActor static func services() async throws {
        // Use an unnamed pasteboard. Never touch the general clipboard, Finder or a real user's files.
        let board = NSPasteboard.withUniqueName()
        defer { board.releaseGlobally() }
        board.clearContents()
        precondition(board.setString("ordinary", forType: .string))
        let copiedAt = board.changeCount
        precondition(ToolSession.historyText(board, change: copiedAt) == "ordinary")
        board.clearContents()
        precondition(board.setString("other", forType: .string))
        precondition(ToolSession.historyText(board, change: copiedAt) == nil)
        for marker in ["org.nspasteboard.ConcealedType", "org.nspasteboard.TransientType",
                       "org.nspasteboard.AutoGeneratedType", "com.agilebits.onepassword"] {
            board.clearContents()
            let item = NSPasteboardItem()
            precondition(item.setString("sensitive", forType: .string))
            precondition(item.setData(Data([1]), forType: NSPasteboard.PasteboardType(marker)))
            precondition(board.writeObjects([item]))
            precondition(ToolSession.historyText(board, change: board.changeCount) == nil)
        }
        print("PASS transient, concealed, stale and generated clipboard entries rejected")
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }
        let model = Workspace(journal: ActivityStore(root: root.appendingPathComponent("private")))
        var requests = 0
        model.presentMain = { requests += 1 }
        let provider = MacServices(model: model)
        func send(_ urls: [URL]) {
            board.clearContents()
            precondition(board.writeObjects(urls.map { $0 as NSURL }))
        }
        let photo = root.appendingPathComponent("Example 你好.png")
        let track = root.appendingPathComponent("Пример.m4a")
        try Data([0]).write(to: photo)
        try Data([1]).write(to: track)
        let routes: [(ContextAction, Utility, [URL])] = [
            (.media, .media, [track]), (.image, .image, [photo]), (.ocr, .ocr, [photo]),
            (.rename, .rename, [photo,track]), (.download, .download, [root]),
            (.diskImage, .diskImage, [root]), (.locks, .locks, [track])
        ]
        for (action, tool, urls) in routes {
            send(urls)
            var problem: NSString?
            let id = model.toolRequest
            provider.service(board, userData: action.rawValue, error: &problem)
            guard problem == nil else { throw ToolError("Service \(action) rejected valid input") }
            let deadline = ContinuousClock.now.advanced(by: .seconds(2))
            while model.toolRequest == id && ContinuousClock.now < deadline { try await Task.sleep(for: .milliseconds(5)) }
            guard model.page == .tools, model.tool == tool, model.toolURLs.map(\.path) == urls.map(\.path),
                  model.message == nil, model.toolRequest != id else { throw ToolError("Service route \(action) failed") }
        }
        let previous = requests
        var invalid: NSString?
        provider.service(board, userData: "unknown", error: &invalid)
        precondition(invalid != nil)
        invalid = nil
        provider.service(board, userData: ContextAction.diskImage.rawValue, error: &invalid)
        precondition(invalid != nil && previous == requests && requests >= routes.count)
        send([root])
        var error: NSString?
        provider.service(board, userData: ContextAction.freeSpace.rawValue, error: &error)
        let deadline = ContinuousClock.now.advanced(by: .seconds(5))
        while model.index == nil && ContinuousClock.now < deadline { try await Task.sleep(for: .milliseconds(10)) }
        precondition(error == nil && model.page == .board && model.index != nil)
        print("PASS private Services pasteboard, eight real request routes, Unicode paths, FreeSpace scan and invalid input")
    }

    @MainActor static func player() async throws {
        // Silent, generated WAV. No access to the user's media library or system volume.
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: root) }
        let first = root.appendingPathComponent("first.wav")
        let second = root.appendingPathComponent("second.wav")
        let format = AVAudioFormat(standardFormatWithSampleRate: 22050, channels: 1)!
        let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: 88200)!
        buffer.frameLength = buffer.frameCapacity
        buffer.floatChannelData![0].update(repeating: 0, count: Int(buffer.frameLength))
        do {
            let file = try AVAudioFile(forWriting: first, settings: format.settings)
            try file.write(from: buffer)
        }
        try fm.copyItem(at: first, to: second)
        let session = MusicSession()
        defer { session.choose(.local) }
        session.volume = 0
        session.load([first, second])
        guard session.connected && session.playing && session.duration > 3.9 else {
            throw ToolError("AVAudioPlayer: " + session.message)
        }
        try await Task.sleep(for: .milliseconds(650))
        precondition(session.position > 0)
        session.control(.toggle)
        precondition(!session.playing)
        session.control(.seek(1))
        precondition(session.position == 1)
        session.control(.repeatMode)
        session.control(.shuffle)
        session.control(.next)
        precondition(session.current == 1 && session.playing && session.repeating && session.shuffled)
        session.adjustVolume(1)
        precondition(session.volume == 0.02)
        session.control(.previous)
        precondition(session.current == 0)
        session.control(.toggle)
        precondition(!session.playing)
        print("PASS AVAudioPlayer silent WAV, seek, progress, pause, next, previous, wheel, repeat and shuffle")
    }

    static func archives() async throws {
        let plist = try Data(contentsOf: URL(fileURLWithPath: "Info.plist"))
        let info = try PropertyListSerialization.propertyList(from: plist, format: nil) as! [String:Any]
        let version = MacVersion(info["CFBundleShortVersionString"] as! String)!
        for target in MacReleaseTarget.allCases {
            let filename = target.filename(version)
            let companion = URL(fileURLWithPath: "dist").appendingPathComponent(target.bundle)
                .appendingPathComponent("Contents/Resources/Extras").appendingPathComponent(ShifrusArchive.filename)
            if target == .search {
                precondition(!FileManager.default.fileExists(atPath: companion.path))
            } else if ProcessInfo.processInfo.environment["SHIFRUS_ARCHIVE"] != nil ||
                        FileManager.default.fileExists(atPath: companion.path) {
                let bytes = try ShifrusArchive.verified(companion)
                let fm = FileManager.default
                let temp = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
                try fm.createDirectory(at: temp, withIntermediateDirectories: false)
                defer { try? fm.removeItem(at: temp) }
                let saved = temp.appendingPathComponent(ShifrusArchive.filename)
                try await ShifrusArchive.export(companion, to: saved)
                let written = try Data(contentsOf: saved)
                precondition(bytes == written)
                let list = try await MacCommand.run("/usr/bin/unzip", ["-Z1", saved.path]).checked()
                let paths = Set(list.split(whereSeparator: \.isNewline).map(String.init))
                let prefix = "Shifrus.app/Contents/PlugIns/Shifrus-"
                let names = ShifrusArchive.modules.filter {
                    paths.contains(prefix + $0.key + ".appex/Contents/Resources/blockerList.json")
                }.map(\.name)
                let metadata = try Data(contentsOf: URL(fileURLWithPath: "dist").appendingPathComponent(target.bundle)
                    .appendingPathComponent("Contents/Info.plist"))
                let fields = try PropertyListSerialization.propertyList(from: metadata, format: nil) as! [String: Any]
                precondition(ShifrusArchive.safariFilters(in: fields) == names)
                print("PASS", target.title, "Shifrus ZIP export", bytes.count, "Safari", names)
            }
            let path = URL(fileURLWithPath: "dist").appendingPathComponent(filename)
            let archive = try Data(contentsOf: path)
            let digest = MacReleaseDownload.hash(archive)
            let checksum = try Data(contentsOf: path.appendingPathExtension("sha256"))
            let tag = "macos-v\(version)"
            let base = "https://github.com/jabrailkhalil/clicknwin/releases/download/\(tag)/"
            let metadata = """
            [{"tag_name":"\(tag)","draft":false,"prerelease":false,
              "assets":[{"name":"\(filename)","state":"uploaded","size":\(archive.count),
                "browser_download_url":"\(base)\(filename)","digest":"sha256:\(digest)"},
              {"name":"\(filename).sha256","state":"uploaded","size":\(checksum.count),
                "browser_download_url":"\(base)\(filename).sha256","digest":"sha256:\(MacReleaseDownload.hash(checksum))"}]}]
            """
            guard let release = try MacRelease.latest(in: Data(metadata.utf8), target: target) else { throw MacRelease.Problem.malformed }
            let result = try MacReleaseDownload.verify(archive, release: release, checksum: checksum)
            print("PASS", filename, "SHA-256", result.digest, "signature", result.signature)
        }
    }
}
