import SwiftUI

private final class LightBorder: NSView {
    var color = NSColor.white
    var intensity = 0.6
    var width = 0.055

    override func draw(_ dirtyRect: NSRect) {
        NSColor.clear.setFill()
        dirtyRect.fill(using: .copy)
        let inset = min(bounds.width, bounds.height) * width
        let border = NSBezierPath(rect: bounds)
        border.appendRoundedRect(bounds.insetBy(dx: inset, dy: inset), xRadius: 22, yRadius: 22)
        border.windingRule = .evenOdd
        color.withAlphaComponent(intensity).setFill()
        border.fill()
    }
}

@MainActor @Observable
final class LightSession: NSObject {
    private var panel: NSPanel?
    private let border = LightBorder()
    private var timer: Task<Void, Never>?
    private(set) var screens = NSScreen.screens
    private(set) var end: Date?
    var display = 0 { didSet { update() } }
    var intensity = 0.6 { didSet { update() } }
    var width = 0.055 { didSet { update() } }
    var color = Color.white { didSet { update() } }
    var minutes = 0
    var enabled: Bool { panel != nil }

    override init() {
        super.init()
        NotificationCenter.default.addObserver(self, selector: #selector(reload),
            name: NSApplication.didChangeScreenParametersNotification, object: nil)
    }

    @objc private func reload() {
        let old = screens.indices.contains(display) ? screens[display] : nil
        screens = NSScreen.screens
        if let old, let i = screens.firstIndex(of: old) { display = i }
        else { stop(); display = 0 }
    }

    func start() {
        guard screens.indices.contains(display), !enabled else { return }
        let window = NSPanel(contentRect: screens[display].frame, styleMask: [.borderless, .nonactivatingPanel],
                             backing: .buffered, defer: false)
        window.level = .floating
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        window.ignoresMouseEvents = true
        window.hidesOnDeactivate = false
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.isReleasedWhenClosed = false
        window.contentView = border
        panel = window
        update()
        window.orderFrontRegardless()
        let duration = minutes * 60
        if duration > 0 {
            end = Date().addingTimeInterval(Double(duration))
            timer = Task { [weak self] in
                do { try await Task.sleep(for: .seconds(duration)); self?.stop() } catch {}
            }
        }
    }

    func stop() {
        panel?.orderOut(nil)
        panel?.contentView = nil
        panel = nil
        end = nil
        timer?.cancel()
        timer = nil
    }

    private func update() {
        guard let panel, screens.indices.contains(display) else { return }
        border.intensity = intensity
        border.color = NSColor(color)
        border.width = width
        if panel.frame != screens[display].frame { panel.setFrame(screens[display].frame, display: true) }
        border.frame = NSRect(origin: .zero, size: panel.frame.size)
        border.needsDisplay = true
    }
}

struct LightView: View {
    @Bindable var session: LightSession
    var body: some View {
        Text(tr("Светлая рамка для видеозвонков пропускает нажатия. Яркость самого монитора не меняется.",
                "The light border lets clicks through during video calls. Display brightness stays unchanged."))
            .foregroundStyle(.secondary)
        VStack(spacing: 17) {
            Picker(tr("Монитор", "Display"), selection: $session.display) {
                ForEach(session.screens.indices, id: \.self) { i in
                    Text("\(i + 1) · " + session.screens[i].localizedName).tag(i)
                }
            }
            Grid(alignment: .leading, horizontalSpacing: 12, verticalSpacing: 12) {
                GridRow {
                    Text(tr("Яркость рамки", "Light intensity"))
                    Slider(value: $session.intensity, in: 0.05...1)
                    Text(session.intensity.formatted(.percent.precision(.fractionLength(0))))
                }
                GridRow {
                    Text(tr("Ширина", "Width"))
                    Slider(value: $session.width, in: 0.015...0.2)
                    Text(session.width.formatted(.percent.precision(.fractionLength(0))))
                }
            }.monospacedDigit()
            HStack {
                ColorPicker(tr("Цвет", "Color"), selection: $session.color, supportsOpacity: false)
                Spacer()
                Button(tr("Тёплый", "Warm")) { session.color = Color(red: 1, green: 0.81, blue: 0.62) }
                Button(tr("Белый", "White")) { session.color = .white }
                Button(tr("Холодный", "Cool")) { session.color = Color(red: 0.76, green: 0.88, blue: 1) }
            }
            HStack {
                if let date = session.end { Text(date, style: .timer).monospacedDigit() }
                else {
                    Picker(tr("Таймер", "Timer"), selection: $session.minutes) {
                        Text(tr("До выключения", "Until switched off")).tag(0)
                        ForEach([10, 15, 30, 60, 120], id: \.self) { n in
                            Text("\(n) " + tr("мин.", "min")).tag(n)
                        }
                    }.disabled(session.enabled).fixedSize()
                }
                Spacer()
                Button(session.enabled ? tr("Выключить подсветку", "Turn light off") : tr("Включить подсветку", "Turn light on")) {
                    if session.enabled { session.stop() } else { session.start() }
                }.buttonStyle(.borderedProminent).disabled(session.screens.isEmpty && !session.enabled)
            }
        }.panel()
    }
}
