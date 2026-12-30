import SwiftUI
import ScreenCaptureKit
import AVFoundation

/// The system picker grants a single window for a visible, in-memory preview.
/// There are no file, microphone, system audio or network outputs.
@MainActor @Observable
final class WindowPreview: NSObject, NSWindowDelegate {
    private var driver: PreviewDriver?
    private var capture: SCStream?
    private var panel: NSPanel?
    private var onImage: ((CGImage) -> Void)?
    private var pendingImage = false
    private var phase = UUID()
    private(set) var warning = ""
    var active: Bool { driver != nil }
    var showing: Bool { panel != nil }
    var takingImage: Bool { onImage != nil }

    func choose(onImage: ((CGImage) -> Void)? = nil) {
        guard !active else { return }
        warning = ""
        self.onImage = onImage
        let driver = PreviewDriver(owner: self, id: phase)
        self.driver = driver
        let picker = SCContentSharingPicker.shared
        var config = SCContentSharingPickerConfiguration()
        config.allowedPickerModes = [.singleWindow]
        config.allowsChangingSelectedContent = false
        if let identifier = Bundle.main.bundleIdentifier { config.excludedBundleIDs = [identifier] }
        picker.maximumStreamCount = 1
        picker.defaultConfiguration = config
        picker.add(driver)
        picker.isActive = true
        picker.present(using: .window)
    }

    func stop(id: UUID? = nil, error: String = "") {
        guard id == nil || id == phase else { return }
        phase = UUID()
        warning = error
        if let driver {
            SCContentSharingPicker.shared.remove(driver)
            SCContentSharingPicker.shared.isActive = false
        }
        let outgoing = capture
        if let driver, let outgoing { try? outgoing.removeStreamOutput(driver, type: .screen) }
        capture = nil
        driver = nil
        onImage = nil
        pendingImage = false
        panel?.delegate = nil
        panel?.close()
        panel = nil
        if let outgoing { Self.endStream(outgoing) }
    }

    // Both window dismissal and a delayed start callback can request a stop.
    // Neither path has work to do after the asynchronous completion.
    private static func endStream(_ stream: SCStream) {
        stream.stopCapture(completionHandler: nil)
    }

    func windowWillClose(_ notification: Notification) {
        guard let window = notification.object as? NSWindow, window === panel else { return }
        panel = nil
        stop()
    }

    static func dimensions(_ size: CGSize, scale: CGFloat, still: Bool = false) -> CGSize? {
        guard size.width.isFinite, size.height.isFinite, size.width > 0, size.height > 0,
              scale.isFinite, scale > 0 else { return nil }
        let factor = min(scale, (still ? 5120 : 1920) / size.width, (still ? 3840 : 1200) / size.height)
        return CGSize(width: max(2, floor(size.width * factor / 2) * 2),
                      height: max(2, floor(size.height * factor / 2) * 2))
    }

    fileprivate func begin(_ filter: SCContentFilter, id: UUID) async {
        guard id == phase, let driver, capture == nil, !pendingImage else { return }
        guard filter.style == .window,
              let size = Self.dimensions(filter.contentRect.size, scale: CGFloat(filter.pointPixelScale), still: takingImage) else {
            stop(id: id, error: tr("Выбери одно доступное окно.", "Select one available window."))
            return
        }
        let config = SCStreamConfiguration()
        config.width = Int(size.width)
        config.height = Int(size.height)
        config.minimumFrameInterval = CMTime(value: 1, timescale: 24)
        config.queueDepth = 3
        config.ignoreShadowsSingleWindow = true
        config.showsCursor = false
        config.capturesAudio = false
        if takingImage {
            // The one-shot picker never starts a stream. Ignore a late reply if
            // the source view has been closed or a newer selection has begun.
            pendingImage = true
            do {
                // Older SDKs do not mark SCContentFilter or SCStream Sendable.
                // Start requests here on the main actor and return only the result.
                let image: CGImage = try await withCheckedThrowingContinuation { continuation in
                    SCScreenshotManager.captureImage(contentFilter: filter, configuration: config) { image, error in
                        if let image { continuation.resume(returning: image) }
                        else { continuation.resume(throwing: error ?? CocoaError(.fileReadUnknown)) }
                    }
                }
                guard phase == id, let receive = onImage else { return }
                stop(id: id)
                receive(image)
            } catch { stop(id: id, error: error.localizedDescription) }
            return
        }
        let stream = SCStream(filter: filter, configuration: config, delegate: driver)
        capture = stream
        do {
            try stream.addStreamOutput(driver, type: .screen, sampleHandlerQueue: .main)
            try await withCheckedThrowingContinuation { (reply: CheckedContinuation<Void, Error>) in
                stream.startCapture { error in
                    if let error { reply.resume(throwing: error) }
                    else { reply.resume() }
                }
            }
            guard phase == id else { Self.endStream(stream); return }
            let factor = min(1.0, 620 / size.width, 420 / size.height)
            let frame = NSRect(x: 0, y: 0, width: max(200, size.width * factor), height: max(100, size.height * factor))
            let window = NSPanel(contentRect: frame, styleMask: [.titled, .closable, .resizable, .utilityWindow],
                                 backing: .buffered, defer: false)
            window.title = tr("Просмотр окна", "Window preview") + " · cliknwin"
            window.level = .floating
            window.isReleasedWhenClosed = false
            window.hidesOnDeactivate = false
            window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
            window.backgroundColor = .black
            window.contentMinSize = NSSize(width: 160, height: 90)
            let view = NSView(frame: frame)
            view.layer = driver.layer
            view.wantsLayer = true
            window.contentView = view
            window.delegate = self
            panel = window
            window.center()
            window.orderFrontRegardless()
        } catch { stop(id: id, error: error.localizedDescription) }
    }
}

@MainActor
private final class PreviewDriver: NSObject, SCContentSharingPickerObserver, SCStreamDelegate, @preconcurrency SCStreamOutput {
    @MainActor private weak var owner: WindowPreview?
    @MainActor let layer = AVSampleBufferDisplayLayer()
    private let id: UUID

    @MainActor init(owner: WindowPreview, id: UUID) {
        self.owner = owner
        self.id = id
        super.init()
        layer.videoGravity = .resizeAspect
    }

    // Picker callbacks can arrive off the main queue. Transfer the read-only, system-created
    // filter to its sole consumer, and ignore all callbacks for already stopped streams.
    private struct Selection: @unchecked Sendable {
        let filter: SCContentFilter
    }

    nonisolated func contentSharingPicker(_ picker: SCContentSharingPicker, didUpdateWith filter: SCContentFilter, for stream: SCStream?) {
        guard stream == nil else { return }
        let selection = Selection(filter: filter)
        Task { @MainActor [weak self] in
            guard let self else { return }
            await owner?.begin(selection.filter, id: id)
        }
    }

    nonisolated func contentSharingPicker(_ picker: SCContentSharingPicker, didCancelFor stream: SCStream?) {
        finish("")
    }
    nonisolated func contentSharingPickerStartDidFailWithError(_ error: Error) { finish(error.localizedDescription) }
    nonisolated func stream(_ stream: SCStream, didStopWithError error: Error) { finish(error.localizedDescription) }

    private nonisolated func finish(_ message: String) {
        Task { @MainActor [weak self] in
            guard let self else { return }
            owner?.stop(id: id, error: message)
        }
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer sample: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .screen, sample.isValid, sample.imageBuffer != nil else { return }
        // The stream output queue is explicitly the main queue.
        let renderer = layer.sampleBufferRenderer
        if renderer.requiresFlushToResumeDecoding { renderer.flush() }
        if renderer.isReadyForMoreMediaData { renderer.enqueue(sample) }
    }
}

struct WindowPreviewControls: View {
    let preview: WindowPreview
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Label(tr("Просмотр поверх окон", "Floating window preview"), systemImage: "macwindow.on.rectangle").bold()
                Spacer()
                if preview.active {
                    Button(tr("Остановить", "Stop")) { preview.stop() }
                } else {
                    Button(tr("Выбрать окно…", "Choose window…")) { preview.choose() }
                }
            }
            Text(tr("Выбери другое окно в системном меню. Его копия останется сверху для просмотра без звука и записи. Закрой копию, чтобы закончить.",
                    "Select another window in the system picker. A view-only copy floats above other windows without audio or recording. Close the copy to stop."))
                .foregroundStyle(.secondary)
            if !preview.warning.isEmpty { Text(preview.warning).foregroundStyle(.orange).lineLimit(3) }
        }.panel()
    }
}
