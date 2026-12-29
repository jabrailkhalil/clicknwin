import AppKit
import Carbon.HIToolbox
import ServiceManagement
import WebKit
import UniformTypeIdentifiers

final class Launcher: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}

final class App: NSObject, NSApplicationDelegate, WKScriptMessageHandlerWithReply, WKNavigationDelegate, NSWindowDelegate {
    private let resources = Bundle.main.resourceURL!
    private let backend = Backend()
    private let mainWatch = FileWatch()
    private let quickWatch = FileWatch()
    private var window: NSWindow!
    private var main: WKWebView!
    private var panel: Launcher?
    private var quick: WKWebView?
    private var status: NSStatusItem!
    private var playbackMenu: NSMenuItem!
    private var hotKey: EventHotKeyRef?
    private var pendingPaths = [String]()
    private var loaded = false
    private var launchQuick = false
    private var panelReady = false
    private let ru = Locale.preferredLanguages.first?.hasPrefix("ru") == true

    private func view(_ isQuick: Bool) -> WKWebView {
        let config = WKWebViewConfiguration()
        config.userContentController.addScriptMessageHandler(self, contentWorld: .page, name: "bridge")
        let smoke = CommandLine.arguments.contains("--smoke")
        let script = "window.quickMode = \(isQuick); window.smokeMode = \(smoke);"
        config.userContentController.addUserScript(WKUserScript(source: script, injectionTime: .atDocumentStart, forMainFrameOnly: true))
        let web = WKWebView(frame: .zero, configuration: config)
        web.navigationDelegate = self
        web.allowsBackForwardNavigationGestures = false
        let root = resources.appendingPathComponent("web", isDirectory: true)
        web.loadFileURL(root.appendingPathComponent("index.html"), allowingReadAccessTo: root)
        return web
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let allowed = resources.appendingPathComponent("web/index.html").standardizedFileURL
        guard action.targetFrame?.isMainFrame == true, let url = action.request.url, url.isFileURL,
              url.standardizedFileURL == allowed else { decisionHandler(.cancel); return }
        decisionHandler(.allow)
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        if webView === main {
            loaded = true
            if CommandLine.arguments.contains("--smoke") {
                smokeTest()
            }
            if !pendingPaths.isEmpty { showFiles() }
        } else {
            panelReady = true
            if panel?.isVisible == true { focusSearch() }
        }
    }

    // Exercise the packaged view and the real worker without touching user settings.
    private func smokeTest() {
        let code = """
        const info = await api("tools.summary");
        if (!info.platform || !info.total || !document.querySelector(".hero") || pages.size < 16)
            throw Error("Incomplete application");
        return [info.platform, pages.size, document.querySelector("h1").innerText].join(" · ");
        """
        main.callAsyncJavaScript(code, arguments: [:], in: nil, in: .page) { result in
            switch result {
            case .success(let text):
                print("cliknwin", text)
                guard ProcessInfo.processInfo.environment["GITHUB_ACTIONS"] == "true" else {
                    self.backend.stop()
                    exit(0)
                }
                self.checkScreens(["home", "appearance", "profiles", "store", "updates", "uninstall", "clean", "storage", "space",
                                   "options", "tools", "menu", "music", "search", "quick"])
            case .failure(let error):
                print(error as NSError)
                exit(1)
            }
        }
    }

    // Screenshots are taken only on the hosted test machine, never at normal launch.
    private func checkScreens(_ names: [String]) {
        guard let name = names.first else {
            backend.stop()
            exit(0)
        }
        let isQuick = name == "quick"
        let sample = URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
            .appendingPathComponent("build/Example").resolvingSymlinksInPath()
        if isQuick && !panelReady {
            if panel == nil { showQuick() }
            DispatchQueue.main.asyncAfter(deadline: .now()+0.2) { self.checkScreens(names) }
            return
        }
        let web: WKWebView = isQuick ? quick! : main
        let script = """
        localStorage.setItem("language", "ru");
        if (!quickMode && name === "home") {
          document.querySelector("#lang").value = "ru";
          document.querySelector("#lang").dispatchEvent(new Event("change"));
        }
        if (quickMode) document.documentElement.classList.add("dark");
        const search = name === "search" || quickMode;
        const params = name === "space" ? {path:sample} : name === "profiles" ? {mode:"basic"} : {};
        await go(search ? "search" : name, search ? {path: sample, query: "Design", quick: quickMode} : params);
        const selector = search ? ".cf-hit" : {home:".hero", appearance:".pref-switch", profiles:"#prefs .item",
          store:".store-list", updates:".store-tabs [data-store-page=updates][aria-current=page]",
          uninstall:".uninstall-list[data-ready=true]", clean:"#cf-clean-all", storage:"[data-volume]", space:".cf-chart", options:"[data-option]",
          tools:".timer-status", menu:".selected", music:".menu-player"}[name];
        for(let i=0; i<60 && !document.querySelector(selector); i++) await new Promise(resolve=>setTimeout(resolve,100));
        if(!document.querySelector(selector)) throw Error(name+" "+document.querySelector("#view").innerText.slice(0,200));
        if (name === "home" && !document.querySelector("#player-controls [data-player-command=play]")) throw Error("missing player");
        if (name === "clean" && !document.querySelector("#cf-clean-all").disabled) throw Error("unexpected cleanup scan");
        if (name === "uninstall") {
            const icons = document.querySelectorAll(".uninstall-row img.uninstall-icon");
            await Promise.all([...icons].map(i=>i.decode().catch(()=>{})));
            if (document.querySelector(".uninstall-row") && ![...icons].some(i=>i.naturalWidth>0)) throw Error("missing app icons");
        }
        if (search) {
            const field = document.querySelector(".cf-ask input");
            field.dispatchEvent(new KeyboardEvent("keydown",{key:"ArrowDown",bubbles:true}));
            if (document.querySelector(".cf-hit[aria-selected=true]")?.id !== "cf-hit-1") throw Error("ArrowDown");
        }
        return document.querySelectorAll(selector).length;
        """
        web.callAsyncJavaScript(script, arguments: ["name": name, "sample": sample.path], in: nil, in: .page) { result in
            do { print(name, try result.get()) }
            catch { print(error as NSError, (error as NSError).userInfo); exit(1) }
            DispatchQueue.main.asyncAfter(deadline: .now()+0.4) {
                web.takeSnapshot(with: nil) { image, error in
                    guard let data = image?.tiffRepresentation,
                          let png = NSBitmapImageRep(data: data)?.representation(using: .png, properties: [:]) else {
                        print("Cannot capture", name, String(describing: error)); exit(1)
                    }
                    do { try png.write(to: URL(fileURLWithPath: "build/" + name + ".png")) }
                    catch { print(error); exit(1) }
                    self.checkScreens(Array(names.dropFirst()))
                }
            }
        }
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        if webView === main { loaded = false } else { panelReady = false }
        webView.reload()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if CommandLine.arguments.contains("--smoke") {
            DispatchQueue.main.asyncAfter(deadline: .now() + 100) { print("WebKit timeout"); exit(2) }
        }
        do { try backend.start(resources) } catch {
            NSAlert(error: error).runModal()
            NSApp.terminate(nil)
            return
        }
        let menu = NSMenu()
        let appMenu = NSMenu()
        let appItem = menu.addItem(withTitle: "cliknwin", action: nil, keyEquivalent: "")
        appItem.submenu = appMenu
        appMenu.addItem(withTitle: ru ? "О программе" : "About cliknwin", action: #selector(NSApplication.orderFrontStandardAboutPanel(_:)), keyEquivalent: "")
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: ru ? "Скрыть" : "Hide cliknwin", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
        appMenu.addItem(withTitle: ru ? "Выйти" : "Quit cliknwin", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let edit = NSMenu(title: ru ? "Правка" : "Edit")
        menu.addItem(withTitle: edit.title, action: nil, keyEquivalent: "").submenu = edit
        for (en, russian, verb, key) in [("Undo","Отменить","undo:","z"), ("Redo","Повторить","redo:","Z"),
            ("Cut","Вырезать","cut:","x"), ("Copy","Копировать","copy:","c"), ("Paste","Вставить","paste:","v"),
            ("Select All","Выбрать всё","selectAll:","a")] {
            edit.addItem(withTitle: ru ? russian : en, action: Selector(verb), keyEquivalent: key)
        }
        let windows = NSMenu(title: ru ? "Окно" : "Window")
        menu.addItem(withTitle: windows.title, action: nil, keyEquivalent: "").submenu = windows
        windows.addItem(withTitle: ru ? "Закрыть" : "Close", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        windows.addItem(withTitle: "cliknwin", action: #selector(showMain), keyEquivalent: "1").target = self
        windows.addItem(withTitle: ru ? "Быстрый поиск" : "Quick Search", action: #selector(showQuick), keyEquivalent: "2").target = self
        NSApp.mainMenu = menu
        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        status.button?.image = NSImage(systemSymbolName: "magnifyingglass.circle", accessibilityDescription: "cliknwin")
        let tray = NSMenu()
        tray.addItem(withTitle: ru ? "Быстрый поиск" : "Quick Search", action: #selector(showQuick), keyEquivalent: "").target = self
        tray.addItem(withTitle: "cliknwin", action: #selector(showMain), keyEquivalent: "").target = self
        for (id, name) in [("space","FreeSpace"), ("clean",ru ? "Очистка" : "Cleanup"),
                           ("music",ru ? "Плеер" : "Player"), ("tools",ru ? "Таймеры" : "Timers")] {
            let item = tray.addItem(withTitle: name, action: #selector(jump(_:)), keyEquivalent: "")
            item.representedObject = id
            item.target = self
        }
        playbackMenu = tray.addItem(withTitle: "", action: nil, keyEquivalent: "")
        configurePlayback()
        tray.addItem(withTitle: ru ? "Открыть Корзину" : "Open Trash", action: #selector(showTrash), keyEquivalent: "").target = self
        tray.addItem(.separator())
        tray.addItem(withTitle: ru ? "Выйти" : "Quit", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        status.menu = tray

        let size = NSSize(width: 1050, height: 738)
        window = NSWindow(contentRect: NSRect(origin: .zero, size: size),
                          styleMask: [.titled, .closable, .resizable, .miniaturizable],
                          backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.title = "cliknwin"
        window.minSize = NSSize(width: 830, height: 530)
        window.center()
        window.setFrameAutosaveName("cliknwinMain")
        main = view(false)
        window.contentView = main
        NSApp.servicesProvider = self
        NSUpdateDynamicServices()
        installKeyHandler()
        if UserDefaults.standard.bool(forKey: "quickKey") { _ = setHotKey(true) }
        warmSearch()
        if !CommandLine.arguments.contains("--smoke") && !CommandLine.arguments.contains("--background") {
            if prepareSpace { warmSpace() }
        }
        launchQuick = launchQuick || CommandLine.arguments.contains("--search")
        if launchQuick { showQuick() }
        else if !CommandLine.arguments.contains("--background") { showMain() }
    }

    private var prepareSpace: Bool {
        UserDefaults.standard.object(forKey: "prepareSpace") as? Bool ?? true
    }

    private func warmSpace() {
        backend.send("files.prepare", ["enabled":prepareSpace]) { _, _ in }
    }

    private func warmSearch() {
        if UserDefaults.standard.bool(forKey: "indexAtLaunch") {
            backend.send("files.start", ["mode":"search", "quick":true, "reuse":true]) { _, _ in }
        }
    }

    private func configurePlayback() {
        let player = UserDefaults.standard.string(forKey: "menuPlayer") ?? ""
        playbackMenu.isHidden = player.isEmpty
        playbackMenu.title = player
        let controls = NSMenu()
        for (command, label) in [("play",ru ? "Воспроизвести / пауза" : "Play / Pause"),
                                 ("previous",ru ? "Предыдущий трек" : "Previous Track"),
                                 ("next",ru ? "Следующий трек" : "Next Track")] {
            let item = controls.addItem(withTitle: label, action: #selector(playback(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = command
        }
        playbackMenu.submenu = controls
    }

    @objc func playback(_ item: NSMenuItem) {
        guard let command = item.representedObject as? String else { return }
        backend.send("tools.player", ["player":playbackMenu.title, "command":command]) { _, error in
            if let error = error {
                let alert = NSAlert()
                alert.messageText = error
                alert.runModal()
            }
        }
    }

    private func installKeyHandler() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, context -> OSStatus in
            guard let context = context, let event = event else { return OSStatus(eventNotHandledErr) }
            var key = EventHotKeyID(signature: 0, id: 0)
            let result = GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                                           nil, MemoryLayout<EventHotKeyID>.size, nil, &key)
            guard result == noErr, key.signature == 0x434e5753, key.id == 1 else { return OSStatus(eventNotHandledErr) }
            let app = Unmanaged<App>.fromOpaque(context).takeUnretainedValue()
            DispatchQueue.main.async { app.toggleQuick() }
            return noErr
        }, 1, &spec, Unmanaged.passUnretained(self).toOpaque(), nil)
    }

    private func setHotKey(_ enabled: Bool) -> Bool {
        if let key = hotKey { UnregisterEventHotKey(key); hotKey = nil }
        if enabled {
            let id = EventHotKeyID(signature: 0x434e5753, id: 1)
            if RegisterEventHotKey(UInt32(kVK_Space), UInt32(controlKey | optionKey), id,
                                   GetApplicationEventTarget(), 0, &hotKey) != noErr { return false }
        }
        UserDefaults.standard.set(enabled, forKey: "quickKey")
        return true
    }

    @objc func showMain() {
        panel?.orderOut(nil)
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
    }

    @objc func showTrash() {
        if let url = URL(string: "trash:") { NSWorkspace.shared.open(url) }
    }

    @objc func jump(_ item: NSMenuItem) {
        showMain()
        if let name = item.representedObject as? String {
            main.callAsyncJavaScript("go(name)", arguments: ["name": name], in: nil, in: .page, completionHandler: nil)
        }
    }

    private func toggleQuick() {
        if panel?.isVisible == true { hideQuick() } else { showQuick() }
    }

    private func focusSearch() {
        guard panelReady, let quick = quick else { return }
        panel?.makeFirstResponder(quick)
        quick.evaluateJavaScript("go('search',{quick:true});void 0")
    }

    @objc func showQuick() {
        if panel == nil {
            let p = Launcher(contentRect: NSRect(x: 0, y: 0, width: 730, height: 112),
                             styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.isFloatingPanel = true
            p.isReleasedWhenClosed = false
            p.hidesOnDeactivate = false
            p.level = .floating
            p.hasShadow = true
            p.isOpaque = false
            p.backgroundColor = .clear
            p.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]
            p.delegate = self
            let web = view(true)
            web.wantsLayer = true
            web.layer?.cornerRadius = 16
            web.layer?.masksToBounds = true
            quick = web
            p.contentView = web
            panel = p
        }
        guard let p = panel else { return }
        if let area = (NSScreen.screens.first { NSMouseInRect(NSEvent.mouseLocation, $0.frame, false) } ?? NSScreen.main)?.visibleFrame {
            let top = max(area.minY + min(area.height, 510), area.maxY - area.height * 0.21)
            p.setFrameTopLeftPoint(NSPoint(x: area.midX - p.frame.width / 2, y: top))
        }
        NSApp.activate(ignoringOtherApps: true)
        p.makeKeyAndOrderFront(nil)
        focusSearch()
    }

    private func hideQuick() {
        panel?.orderOut(nil)
        quick?.evaluateJavaScript("document.getElementById('view').replaceChildren(); void 0")
    }

    func windowDidResignKey(_ notification: Notification) {
        DispatchQueue.main.async { [weak self] in
            guard let self = self, let p = self.panel, p.attachedSheet == nil, !p.isKeyWindow,
                  p.isVisible && !UserDefaults.standard.bool(forKey: "keepQuick") else { return }
            self.hideQuick()
        }
    }

    @objc func finderTools(_ board: NSPasteboard, userData: String?, error: AutoreleasingUnsafeMutablePointer<NSString?>) {
        let urls = board.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] ?? []
        pendingPaths = Array(urls.prefix(1000).map(\.path))
        if loaded { showFiles() }
    }

    private func showFiles() {
        showMain()
        main.callAsyncJavaScript("go('menu',{paths})", arguments: ["paths": pendingPaths], in: nil, in: .page, completionHandler: nil)
        pendingPaths.removeAll()
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showMain()
        return true
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        guard urls.contains(where: { ["cliknwin://search", "clicknwin://search"].contains($0.absoluteString) }) else { return }
        if main == nil { launchQuick = true } else { showQuick() }
    }

    private func saveShortcut(_ reply: @escaping Reply) {
        let panel = NSSavePanel()
        panel.nameFieldStringValue = "cliknwin Search.webloc"
        panel.directoryURL = FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask).first
        panel.beginSheetModal(for: window) { answer in
            guard answer == .OK, let url = panel.url else { reply(NSNull(), nil); return }
            guard url.pathExtension.lowercased() == "webloc" else { reply(nil, "Save as .webloc"); return }
            do {
                let bytes = try PropertyListSerialization.data(fromPropertyList: ["URL": "cliknwin://search"],
                                                               format: .xml, options: 0)
                try bytes.write(to: url, options: .atomic)
                reply(url.path, nil)
            } catch { reply(nil, error.localizedDescription) }
        }
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if backend.busy {
            let alert = NSAlert()
            alert.messageText = ru ? "Операция ещё выполняется" : "An operation is still in progress"
            alert.informativeText = ru ? "Дождитесь завершения операции перед выходом." : "Wait until the operation finishes before quitting."
            alert.runModal()
            return .terminateCancel
        }
        return .terminateNow
    }

    func applicationWillTerminate(_ notification: Notification) {
        if let key = hotKey { UnregisterEventHotKey(key) }
        mainWatch.stop()
        quickWatch.stop()
        backend.stop()
    }

    private func choose(_ args: [String: Any], in web: WKWebView, reply: @escaping Reply) {
        guard let host = web.window, let mode = args["mode"] as? String else { reply(nil, "No active window"); return }
        if mode == "save" {
            let save = NSSavePanel()
            save.nameFieldStringValue = args["name"] as? String ?? ""
            save.beginSheetModal(for: host) { answer in
                reply(answer == .OK ? save.url?.path : nil, nil)
            }
        } else {
            let picker = NSOpenPanel()
            let folder = mode == "folder" || mode == "folders"
            picker.canChooseFiles = !folder
            picker.canChooseDirectories = folder
            picker.allowsMultipleSelection = mode == "files" || mode == "folders"
            picker.resolvesAliases = false
            if mode == "app" { picker.allowedContentTypes = [.applicationBundle] }
            picker.beginSheetModal(for: host) { answer in
                guard answer == .OK else { reply(NSNull(), nil); return }
                if picker.allowsMultipleSelection { reply(picker.urls.map(\.path), nil) }
                else { reply(picker.url?.path, nil) }
            }
        }
    }

    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage,
                               replyHandler reply: @escaping Reply) {
        guard message.frameInfo.isMainFrame, let web = message.webView, let body = message.body as? [String: Any],
              let name = body["name"] as? String, let args = body["args"] as? [String: Any] else {
            reply(nil, "Invalid request")
            return
        }
        switch name {
        case "native.watchFiles", "native.fileChanges":
            guard let path = args["path"] as? String else { reply(nil, "Missing folder"); return }
            let watcher = web === quick ? quickWatch : mainWatch
            if name == "native.watchFiles" { reply(watcher.start(path), nil) }
            else { reply(watcher.take(path), nil) }
        case "native.pick": choose(args, in: web, reply: reply)
        case "native.shortcut": saveShortcut(reply)
        case "native.quick": showQuick(); reply(true, nil)
        case "native.hide": hideQuick(); reply(true, nil)
        case "native.height":
            if web === quick, let height = args["height"] as? CGFloat, let p = panel {
                var rect = p.frame
                let top = rect.maxY
                rect.size.height = max(76, min(510, ceil(height)))
                rect.origin.y = top - rect.height
                p.setFrame(rect, display: true)
            }
            reply(true, nil)
        case "native.icons":
            let paths = args["paths"] as? [String] ?? []
            let size = args["large"] as? Bool == true ? 192 : 64
            reply(paths.prefix(12).map { Icons.preview($0, size: size) }, nil)
        case "native.folder": Icons.folder(args, reply)
        case "native.copy":
            let board = NSPasteboard.general
            board.clearContents()
            reply(board.setString(args["text"] as? String ?? "", forType: .string), nil)
        case "native.paste": reply(NSPasteboard.general.string(forType: .string) ?? "", nil)
        case "native.options":
            reply(["hotkey": hotKey != nil, "login": SMAppService.mainApp.status == .enabled,
                   "index": UserDefaults.standard.bool(forKey: "indexAtLaunch"), "warmSpace": prepareSpace,
                   "player": UserDefaults.standard.string(forKey: "menuPlayer") ?? "",
                   "keep": UserDefaults.standard.bool(forKey: "keepQuick"), "pinned": window.level == .floating] as [String:Any], nil)
        case "native.option":
            let on = args["on"] as? Bool == true
            switch args["key"] as? String {
            case "hotkey":
                if !setHotKey(on) { reply(nil, "⌃⌥Space is already in use"); return }
            case "login":
                do {
                    if on { try SMAppService.mainApp.register() }
                    else { try SMAppService.mainApp.unregister() }
                    if SMAppService.mainApp.status == .requiresApproval { SMAppService.openSystemSettingsLoginItems() }
                } catch { reply(nil, error.localizedDescription); return }
            case "keep": UserDefaults.standard.set(on, forKey: "keepQuick")
            case "warmSpace":
                UserDefaults.standard.set(on, forKey: "prepareSpace")
                warmSpace()
            case "index":
                UserDefaults.standard.set(on, forKey: "indexAtLaunch")
                warmSearch()
            case "player":
                guard let player = args["value"] as? String, ["", "Music", "Spotify"].contains(player) else {
                    reply(nil, "Unsupported music player"); return
                }
                UserDefaults.standard.set(player, forKey: "menuPlayer")
                configurePlayback()
            case "pinned": window.level = on ? .floating : .normal
            default: reply(nil, "Unknown option"); return
            }
            reply(true, nil)
        case "native.lens":
            reply(NSWorkspace.shared.open(URL(string: "https://images.google.com/")!), nil)
        default: backend.send(name, args, reply)
        }
    }
}

let application = NSApplication.shared
let delegate = App()
application.delegate = delegate
application.setActivationPolicy(.regular)
application.run()
