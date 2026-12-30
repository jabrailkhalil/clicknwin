import AppKit

/// An optional launcher owned by Click’n’Win. No changes to the user's Dock
/// layout, keyboard shortcuts, or other menu bar items.
@MainActor
final class MissionControlButton: NSObject {
    private static let controller = MissionControlButton()
    private var statusItem: NSStatusItem?

    @discardableResult
    static func sync() -> String? {
        let enabled = AppPreferences.standard.bool(forKey: MissionControlLauncher.key)
        do {
            try controller.setVisible(enabled)
            return nil
        } catch { return error.localizedDescription }
    }

    private func setVisible(_ enabled: Bool) throws {
        if !enabled {
            if let statusItem { NSStatusBar.system.removeStatusItem(statusItem) }
            statusItem = nil
            return
        }
        guard MissionControlLauncher.available else { throw SettingsError.unsupported("Mission Control") }
        if statusItem?.isVisible == true { return }
        if let statusItem { NSStatusBar.system.removeStatusItem(statusItem) }
        statusItem = nil
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        item.isVisible = true
        guard let button = item.button, item.isVisible,
              let icon = NSImage(systemSymbolName: "rectangle.3.group", accessibilityDescription: "Mission Control") else {
            NSStatusBar.system.removeStatusItem(item)
            throw SettingsError.save("Mission Control")
        }
        button.image = icon
        button.toolTip = "Mission Control · Click’n’Win"
        button.target = self
        button.action = #selector(openMissionControl)
        statusItem = item
    }

    @objc private func openMissionControl() {
        guard MissionControlLauncher.available, NSWorkspace.shared.open(MissionControlLauncher.application) else {
            NSApp.presentError(ToolError(tr("Не удалось открыть Mission Control.", "Could not open Mission Control.")))
            return
        }
    }
}
