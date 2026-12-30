import Darwin
import Foundation
import Observation

/// Watches the selected directory itself. No walk of the Desktop, filenames or file contents.
@MainActor @Observable
final class DesktopRefresh {
    static let script = "tell application \"Finder\" to update desktop"
    private var source: DispatchSourceFileSystemObject?
    private var queued: Task<Void, Never>?
    private var current = UUID()
    private var revision = 0
    private(set) var error = ""
    private(set) var last: Date?
    var active: Bool { source != nil }

    func stop() {
        current = UUID()
        source?.cancel()
        source = nil
        queued?.cancel()
        queued = nil
    }

    static func updateFinder() async throws {
        _ = try await MacCommand.run("/usr/bin/osascript", ["-e", script], timeout: 30).checked()
    }

    func start(folder: URL, wait: Duration = .milliseconds(700),
               refresh: @escaping @MainActor @Sendable () async throws -> Void = DesktopRefresh.updateFinder) throws {
        stop()
        error = ""
        guard folder.isFileURL, try folder.resourceValues(forKeys: [.isDirectoryKey]).isDirectory == true else {
            throw CocoaError(.fileReadNoSuchFile)
        }
        let fd = open(folder.path, O_EVTONLY | O_CLOEXEC | O_DIRECTORY)
        guard fd >= 0 else { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
        let channel = DispatchSource.makeFileSystemObjectSource(fileDescriptor: fd,
            eventMask: [.write, .rename, .delete, .revoke], queue: .main)
        let token = current
        channel.setCancelHandler { close(fd) }
        channel.setEventHandler { [weak self] in
            MainActor.assumeIsolated {
                guard let self, self.current == token, let source = self.source else { return }
                if !source.data.intersection([.rename, .delete, .revoke]).isEmpty {
                    self.stop()
                    self.error = tr("Папка рабочего стола недоступна.", "Desktop folder unavailable.")
                    return
                }
                self.revision &+= 1
                guard self.queued == nil else { return }
                self.queued = Task { [weak self] in
                    guard let self else { return }
                    defer { if self.current == token { self.queued = nil } }
                    do {
                        while self.current == token {
                            let latest = self.revision
                            try await Task.sleep(for: wait)
                            guard latest == self.revision else { continue }
                            try await refresh()
                            try Task.checkCancellation()
                            self.last = Date()
                            if latest == self.revision { return }
                        }
                    } catch is CancellationError {} catch {
                        guard self.current == token else { return }
                        self.stop()
                        self.error = error.localizedDescription
                    }
                }
            }
        }
        source = channel
        channel.activate()
    }
}
