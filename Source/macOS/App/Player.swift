import SwiftUI
import UniformTypeIdentifiers
@preconcurrency import AVFoundation

@MainActor @Observable
final class MusicSession {
    var source = MusicSource.local
    var files: [URL] = []
    var current = 0
    var title = ""
    var artist = ""
    var artwork: NSImage?
    var playing = false
    var connected = false
    var volume = 0.6
    var position = 0.0
    var duration = 0.0
    var shuffled = false
    var repeating = false
    var message = ""
    var busy = false
    private var audio: AVAudioPlayer?
    private var monitor: Task<Void, Never>?
    private var metadata: Task<Void, Never>?
    private var wheel: Task<Void, Never>?
    private var pendingVolume: Double?
    private(set) var excluded = Set(AppPreferences.standard.stringArray(forKey: "playerExcluded") ?? [])

    func exclude(_ item: MusicSource, hidden: Bool) {
        guard item != .local else { return }
        if hidden {
            if source == item { choose(.local) }
            excluded.insert(item.id)
        } else { excluded.remove(item.id) }
        AppPreferences.standard.set(excluded.sorted(), forKey: "playerExcluded")
    }

    /// Keep wheel events scoped to the speaker in this app. Never change device volume.
    func adjustVolume(_ steps: Double) {
        guard connected else { return }
        let target = min(1, max(0, (pendingVolume ?? volume) + steps * 0.02))
        if source == .local { control(.volume(target)); return }
        pendingVolume = target
        wheel?.cancel()
        wheel = Task { [weak self] in
            do {
                try await Task.sleep(for: .milliseconds(130))
                while self?.busy == true { try await Task.sleep(for: .milliseconds(50)) }
                try Task.checkCancellation()
                guard let self, self.connected else { return }
                self.pendingVolume = nil
                self.control(.volume(target))
            } catch {}
        }
    }

    func choose(_ item: MusicSource) {
        guard item == .local || !excluded.contains(item.id) else { return }
        monitor?.cancel()
        metadata?.cancel()
        wheel?.cancel()
        pendingVolume = nil
        audio?.stop()
        audio = nil
        connected = false
        playing = false
        shuffled = false; repeating = false
        artwork = nil; title = ""; artist = ""; message = ""
        duration = 0; position = 0; source = item
    }

    func load(_ urls: [URL]) {
        let audioFiles = urls.filter { url in
            guard url.isFileURL, let facts = try? url.resourceValues(forKeys: [.isRegularFileKey, .contentTypeKey])
            else { return false }
            return facts.isRegularFile == true && facts.contentType?.conforms(to: .audio) == true
        }
        guard !audioFiles.isEmpty else { message = tr("Выбери аудиофайл.", "Choose an audio file."); return }
        files = audioFiles
        select(0)
    }

    func select(_ index: Int) {
        guard files.indices.contains(index) else { return }
        let priorShuffle = shuffled, priorRepeat = repeating
        choose(.local)
        shuffled = priorShuffle; repeating = priorRepeat
        current = index
        let url = files[index]
        do {
            let player = try AVAudioPlayer(contentsOf: url)
            player.volume = Float(volume)
            guard player.play() else { throw ToolError(tr("Ошибка воспроизведения", "Playback failed")) }
            audio = player
            playing = true; connected = true; duration = player.duration
            title = url.deletingPathExtension().lastPathComponent
            metadata = Task {
                let asset = AVURLAsset(url: url)
                guard let entries = try? await asset.load(.commonMetadata) else { return }
                for entry in entries {
                    if Task.isCancelled { return }
                    switch entry.commonKey {
                    case .commonKeyArtwork:
                        if let data = try? await entry.load(.dataValue), !Task.isCancelled { artwork = NSImage(data: data) }
                    case .commonKeyTitle:
                        if let name = try? await entry.load(.stringValue), !Task.isCancelled { title = name }
                    case .commonKeyArtist:
                        if let name = try? await entry.load(.stringValue), !Task.isCancelled { artist = name }
                    default: break
                    }
                }
            }
            monitor = Task { [weak self] in
                while !Task.isCancelled {
                    try? await Task.sleep(for: .milliseconds(350))
                    if Task.isCancelled { return }
                    self?.tick()
                }
            }
        } catch { message = error.localizedDescription }
    }

    private func tick() {
        guard let audio else { return }
        position = audio.currentTime
        if playing && !audio.isPlaying {
            if current + 1 < files.count || shuffled || repeating { change(1) }
            else { playing = false; position = 0 }
        }
    }
    private func change(_ direction: Int) {
        guard !files.isEmpty else { return }
        let next = shuffled && files.count > 1 ? (current + Int.random(in: 1..<files.count)) % files.count :
            (current + direction + files.count) % files.count
        select(next)
    }

    func control(_ op: MusicSource.Control) {
        if source != .local { send(op); return }
        guard let audio else {
            if !files.isEmpty { select(current) }
            return
        }
        switch op {
        case .previous: change(-1)
        case .next: change(1)
        case .toggle:
            if audio.isPlaying { audio.pause() } else { audio.play() }
            playing = audio.isPlaying
        case .volume(let n): volume = max(0, min(1, n)); audio.volume = Float(volume)
        case .seek(let p): position = max(0, min(audio.duration, p)); audio.currentTime = position
        case .shuffle: shuffled.toggle()
        case .repeatMode: repeating.toggle()
        case .read: break
        }
    }

    func connect() {
        guard source != .local, !busy else { return }
        guard let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: source.bundleID) else {
            message = tr("Программа не установлена.", "App is not installed."); return
        }
        if NSRunningApplication.runningApplications(withBundleIdentifier: source.bundleID).isEmpty {
            NSWorkspace.shared.open(url)
        }
        connected = true
        monitor?.cancel()
        monitor = Task { [weak self] in
            while !Task.isCancelled {
                self?.send(.read)
                try? await Task.sleep(for: .seconds(3))
            }
        }
    }

    private func send(_ op: MusicSource.Control) {
        guard !busy, connected else { return }
        let selected = source
        busy = true
        Task {
            defer { busy = false }
            do {
                if case .read = op {} else {
                    _ = try await MacCommand.run("/usr/bin/osascript", ["-e", selected.script(op)], timeout: 20).checked()
                }
                let line = try await MacCommand.run("/usr/bin/osascript", ["-e", selected.script(.read)], timeout: 20).checked()
                guard source == selected && connected else { return }
                guard let track = NowPlaying(line) else {
                    title = ""; artist = ""; playing = false; duration = 0; position = 0
                    message = tr("Нет активного трека", "No active track"); return
                }
                title = track.title; artist = track.artist
                playing = track.playing; duration = track.duration; position = track.position
                volume = track.volume; shuffled = track.shuffle; repeating = track.repeating
                message = ""
            } catch {
                if source == selected {
                    monitor?.cancel(); connected = false; playing = false
                    message = error.localizedDescription
                }
            }
        }
    }
}

struct PlayerPanel: View {
    let model: Workspace
    @Environment(\.openWindow) private var openWindow
    @AppOption("miniOnLaunch") private var onLaunch = false
    var body: some View {
        let session = model.music
        HStack {
            Picker(tr("Источник", "Source"), selection: Binding(get: { session.source }, set: { session.choose($0) })) {
                ForEach(MusicSource.allCases.filter { $0 == .local || !session.excluded.contains($0.id) }) {
                    Text($0.title).tag($0)
                }
            }.pickerStyle(.segmented).disabled(session.busy)
            Menu {
                Toggle(tr("Мини-плеер при запуске", "Mini player at launch"), isOn: $onLaunch)
                Divider()
                ForEach([MusicSource.music, .spotify]) { item in
                    Toggle(tr("Скрыть", "Hide") + " " + item.title, isOn: Binding(
                        get: { session.excluded.contains(item.id) },
                        set: { session.exclude(item, hidden: $0) }
                    )).disabled(session.busy)
                }
            } label: { Image(systemName: "gearshape") }.fixedSize()
            Spacer()
            Button(tr("Мини-плеер", "Mini player")) { openWindow(id: "mini") }
        }
        if session.source == .local {
            Button(tr("Выбрать аудиофайлы…", "Select audio files…")) { session.load(chooseFiles(multiple: true, types: [.audio])) }
        } else {
            HStack {
                Text(tr("Управление через Apple Events после подключения.", "Connect to control playback using Apple Events."))
                    .foregroundStyle(.secondary)
                Spacer()
                Button(session.connected ? tr("Отключить", "Disconnect") : tr("Подключить", "Connect")) {
                    if session.connected { session.choose(session.source) } else { session.connect() }
                }.disabled(session.busy)
            }
        }
        TransportBar(session: session).panel()
        if !session.message.isEmpty { Text(session.message).foregroundStyle(.secondary).textSelection(.enabled) }
        if session.source == .local {
            List(session.files.indices, id: \.self) { i in
                Button { session.select(i) } label: {
                    HStack {
                        Image(systemName: i == session.current && session.playing ? "speaker.wave.2.fill" : "music.note")
                        Text(session.files[i].lastPathComponent)
                        Spacer()
                    }.padding(4).contentShape(Rectangle())
                }.buttonStyle(.plain)
            }.dropDestination(for: URL.self) { urls, _ in session.load(urls); return true }
        }
    }
}

struct MiniPlayer: View {
    let model: Workspace
    @AppOption("miniOpacity") private var opacity = 1.0
    @AppOption("miniPinned") private var pinned = true
    @AppOption("miniPosition") private var anchor = -1
    var body: some View {
        VStack {
            TransportBar(session: model.music)
            HStack {
                Toggle(tr("Поверх окон", "Always on top"), isOn: $pinned)
                Slider(value: $opacity, in: 0...1).frame(width: 70).help(tr("Непрозрачность фона", "Background opacity"))
                Menu {
                    Picker(tr("Положение", "Position"), selection: $anchor) {
                        Text(tr("Свободно", "Free")).tag(-1)
                        Text(tr("Слева", "Left")).tag(0)
                        Text(tr("По центру", "Center")).tag(1)
                        Text(tr("Справа", "Right")).tag(2)
                    }
                    Button(tr("Сбросить вид плеера", "Reset player layout")) {
                        anchor = -1; opacity = 1; pinned = true
                    }
                } label: { Image(systemName: "rectangle.dashed") }.fixedSize()
                Spacer()
                Button(tr("Источник", "Source")) { model.page = .player; model.showMain() }
            }
        }.padding(14).frame(width: 415)
            .background(MiniWindowStyle(pin: pinned, opacity: opacity, anchor: anchor))
    }
}

private struct MiniWindowStyle: NSViewRepresentable {
    let pin: Bool
    let opacity: Double
    let anchor: Int

    final class Holder: NSView {
        var pin = false
        var opacity = 1.0
        var anchor = -1
        var placed: Int?

        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            placed = nil
            apply()
        }

        func apply() {
            guard let window else { return }
            window.level = pin ? .floating : .normal
            window.isOpaque = false
            window.titlebarAppearsTransparent = true
            window.isMovableByWindowBackground = true
            window.backgroundColor = NSColor.windowBackgroundColor.withAlphaComponent(min(1, max(0, opacity)))
            guard anchor != placed, let screen = window.screen ?? NSScreen.main else { return }
            placed = anchor
            guard (0...2).contains(anchor) else { return }
            let frame = screen.visibleFrame.insetBy(dx: 10, dy: 10)
            let x = frame.minX + max(0, frame.width - window.frame.width) * Double(anchor) / 2
            window.setFrameOrigin(NSPoint(x: x, y: frame.minY))
        }
    }

    func makeNSView(context: Context) -> Holder { Holder() }
    func updateNSView(_ view: Holder, context: Context) {
        view.pin = pin
        view.opacity = opacity
        view.anchor = anchor
        view.apply()
    }
}

/// A shortcut until a source is connected. No player discovery or Apple
/// Events happen when the toolbar appears.
struct MusicToolbar: View {
    let model: Workspace
    private var session: MusicSession { model.music }

    var body: some View {
        HStack(spacing: 8) {
            if session.connected {
                control("backward.fill", tr("Назад", "Previous"), .previous)
                control(session.playing ? "pause.fill" : "play.fill",
                        session.playing ? tr("Пауза", "Pause") : tr("Воспроизвести", "Play"), .toggle)
                control("forward.fill", tr("Вперёд", "Next"), .next)
            }
            Button { model.page = .player } label: { Image(systemName: "music.note.list") }
                .accessibilityLabel(Page.player.title)
                .help(session.connected && !session.title.isEmpty ? session.title : Page.player.title)
        }.buttonStyle(.borderless)
    }

    private func control(_ symbol: String, _ label: String, _ operation: MusicSource.Control) -> some View {
        Button { session.control(operation) } label: {
            Image(systemName: symbol).frame(width: 20, height: 22).contentShape(Rectangle())
        }.accessibilityLabel(label).help(label).disabled(session.busy)
    }
}

struct TransportBar: View {
    let session: MusicSession
    @ViewState private var seeking: Double?
    @ViewState private var volume: Double?
    var body: some View {
        VStack(spacing: 10) {
            HStack {
                if let artwork = session.artwork {
                    Image(nsImage: artwork).resizable().scaledToFit().frame(width: 44, height: 44).clipShape(.rect(cornerRadius: 6))
                } else { art("media").resizable().frame(width: 42, height: 42) }
                VStack(alignment: .leading) {
                    Text(session.title.isEmpty ? session.source.title : session.title).bold().lineLimit(1)
                    if !session.artist.isEmpty { Text(session.artist).lineLimit(1).foregroundStyle(.secondary) }
                }
                Spacer()
                Image(systemName: session.volume == 0 ? "speaker.slash" : "speaker.wave.2")
                    .frame(width: 28, height: 26).overlay(VolumeWheel(session: session))
                    .help(tr("Прокрути для изменения громкости плеера", "Scroll to adjust player volume"))
                Slider(value: Binding(get: { volume ?? session.volume }, set: { volume = $0 }), in: 0...1) { editing in
                    if !editing, let n = volume { volume = nil; session.control(.volume(n)) }
                }.frame(width: 80)
            }
            HStack {
                Text(time(seeking ?? session.position))
                Slider(value: Binding(get: { seeking ?? session.position }, set: { seeking = $0 }),
                       in: 0...max(1, session.duration)) { editing in
                    if !editing, let n = seeking { seeking = nil; session.control(.seek(n)) }
                }
                Text(time(session.duration))
            }.monospacedDigit().font(.caption)
            HStack(spacing: 20) {
                control("shuffle", .shuffle, session.shuffled)
                control("backward.fill", .previous)
                control(session.playing ? "pause.circle.fill" : "play.circle.fill", .toggle).font(.title)
                control("forward.fill", .next)
                control("repeat", .repeatMode, session.repeating)
            }.font(.title3)
        }.disabled(!session.connected)
    }
    private func control(_ name: String, _ op: MusicSource.Control, _ active: Bool = false) -> some View {
        Button { session.control(op) } label: {
            Image(systemName: name).foregroundStyle(active ? Color.accentColor : Color.primary)
        }.buttonStyle(.plain)
    }
    private func time(_ seconds: Double) -> String {
        let n = Int(min(604800, max(0, seconds)))
        return String(format: "%d:%02d", n / 60, n % 60)
    }
}

struct TrayMenu: View {
    let model: Workspace
    @AppOption("showTasks") private var showTasks = false
    @Environment(\.openWindow) private var openWindow
    var body: some View {
        Button(MacReleaseTarget.current.title) { model.showMain() }
        Button(tr("Обновления cliknwin", "cliknwin updates") + (model.releases.notice.map { " · \($0.version)" } ?? "")) {
            model.showMain()
            model.releaseSheet = true
        }
        Button("cliknwin Search") { openWindow(id: "search"); NSApp.activate(ignoringOtherApps: true) }
        DiskRefreshMenu(model: model)
        Button("FreeSpace") { model.page = .board; model.showMain() }
        DiskCleanupReviewLink(model: model)
        if showTasks { TaskStatusMenu(model: model) }
        Button(tr("Обновления программ", "App updates")) { model.packages.section = 2; model.page = .store; model.showMain() }
        Divider()
        if model.music.connected {
            Text(model.music.title)
            Button(tr("Назад", "Previous")) { model.music.control(.previous) }
            Button(model.music.playing ? tr("Пауза", "Pause") : tr("Воспроизвести", "Play")) { model.music.control(.toggle) }
            Button(tr("Вперёд", "Next")) { model.music.control(.next) }
        }
        Button(tr("Мини-плеер", "Mini player")) { openWindow(id: "mini"); NSApp.activate(ignoringOtherApps: true) }
        Divider()
        Toggle(tr("Не давать Mac уснуть", "Prevent idle sleep"), isOn: Binding(get: { model.awake }, set: { model.setAwake($0) }))
        if let date = model.power.deadline {
            Button(tr("Отменить таймер", "Cancel timer") + " · " + date.formatted()) { model.power.cancel() }
        } else { Button(Utility.power.title) { model.showTool(.power) } }
        if model.windowPreview.active {
            Button(tr("Закрыть просмотр окна", "Close window preview")) { model.windowPreview.stop() }
        }
        if model.desktop.active {
            Button(tr("Остановить обновление рабочего стола", "Stop Desktop refresh")) { model.desktop.stop() }
        }
        Button(Utility.ocr.title) { model.showTool(.ocr) }
        Button(tr("Очистить буфер…", "Clear clipboard…")) { model.tools.clearClipboard(model) }
        Button(model.light.enabled ? tr("Выключить подсветку", "Turn light off") : Utility.light.title) {
            if model.light.enabled { model.light.stop() } else { model.showTool(.light) }
        }
        Menu(tr("Корзина", "Trash")) {
            TrashReviewButton(model: model)
            Button(tr("Открыть Корзину", "Open Trash")) { model.finderTrash(empty: false) }
            Button(tr("Очистить Корзину…", "Empty Trash…")) { model.finderTrash(empty: true) }
                .disabled(model.diskSession.cleanup.busy || model.trashBusy)
        }
        Divider()
        Button(tr("Выйти", "Quit")) { NSApp.terminate(nil) }.keyboardShortcut("q")
    }
}

private struct VolumeWheel: NSViewRepresentable {
    let session: MusicSession
    final class Wheel: NSView {
        weak var session: MusicSession?
        override func scrollWheel(with event: NSEvent) {
            guard let session, session.connected, event.momentumPhase.isEmpty else { return }
            let scale = event.hasPreciseScrollingDeltas ? 0.15 : 1.0
            let direction = event.isDirectionInvertedFromDevice ? -1.0 : 1.0
            session.adjustVolume(max(-3, min(3, event.scrollingDeltaY * scale * direction)))
        }
    }
    func makeNSView(context: Context) -> Wheel { Wheel() }
    func updateNSView(_ view: Wheel, context: Context) { view.session = session }
}
