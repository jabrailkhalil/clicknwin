#if CLICKNWIN_LAUNCH_TEST
import AppKit
import Darwin

/// Compiled only into the three temporary --check-launch bundles. Each process
/// observes its own SwiftUI scene, without reading other windows or sending input.
@MainActor
enum LaunchCheck {
    static var searchResult: [String]?

    static func prepare(_ model: Workspace) {
        let target = MacReleaseTarget.current
        let id = "dev.clickn.clicknwin.mac.launchtest" + (target == .main ? "" : "." + target.rawValue)
        guard AppData.identifier == id, Bundle.main.executableURL?.lastPathComponent == target.executable else {
            finish(false, "Unexpected test bundle")
        }
        DispatchQueue.global().asyncAfter(deadline: .now() + 20) {
            finish(false, "Timed out waiting for \(target.title)")
        }
        if target == .search {
            do {
                let folder = Bundle.main.bundleURL.deletingLastPathComponent().appendingPathComponent("SearchFixture")
                try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
                for name in ["Образец.txt", "skip.txt", "Other.png"] {
                    try Data(name.utf8).write(to: folder.appendingPathComponent(name), options: .withoutOverwriting)
                }
                model.folder = folder
                model.index = try DiskIndex.scan(folder)
                model.query = "*.txt !skip"
            } catch { finish(false, error.localizedDescription) }
        }
        Task {
            for _ in 0..<80 {
                try? await Task.sleep(for: .milliseconds(150))
                let windows = NSApp.windows.filter { $0.isVisible && $0.canBecomeMain && $0.styleMask.contains(.titled) }
                guard windows.count == 1, let window = windows.first, let view = window.contentView,
                      view.bounds.width >= 560, view.bounds.height >= 320, !view.subviews.isEmpty,
                      model.presentMain != nil else { continue }
                if target == .search {
                    guard window.title.contains("cliknwin Search"), searchResult == ["Образец.txt"] else { continue }
                } else {
                    guard model.page == .home, !window.title.contains("cliknwin Search"),
                          AppPreferences.standard.problem == nil else { continue }
                }
                guard model.applicationRevision == 0, model.packages.apps.isEmpty else {
                    finish(false, "Unexpected package inventory during launch")
                }
                let dimensions = "\(Int(view.bounds.width))×\(Int(view.bounds.height))"
                let extra = target == .search ? " · *.txt !skip → Образец.txt" : ""
                finish(true, "\(target.title) · \(window.title) · \(dimensions)\(extra)")
            }
            let visible = NSApp.windows.filter(\.isVisible).map(\.title)
            finish(false, "\(target.title) · \(visible) · matches \(searchResult ?? [])")
        }
    }

    private nonisolated static func finish(_ ok: Bool, _ message: String) -> Never {
        let status = ok ? "PASS" : "FAIL"
        FileHandle.standardOutput.write(Data("\(status) \(message)\n".utf8))
        exit(ok ? EXIT_SUCCESS : EXIT_FAILURE)
    }
}
#endif
