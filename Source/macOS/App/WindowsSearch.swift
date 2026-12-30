import SwiftUI

/// Navigation only. A search result can open a screen, never apply a setting,
/// start an installation, schedule an action or process a file.
@MainActor
enum WindowsDestination {
    case page(Page)
    case tool(Utility)
    case report(MacReport)
    case settings(SettingsGroup, String = "")
    case system(String)
    case store(String)
    case agents(scheduled: Bool)
    case drivers(Int)

    init?(_ command: WindowsCommand) {
        guard command.support != .windows else { return nil }
        switch command.id {
        case "blue", "folder", "blue-view", "context-folder": self = .settings(.icons)
        case "extensions", "hidden": self = .settings(.finder, command.id)
        case "pc": self = .settings(.finder, "start-folder")
        case "folder-options", "fast-folder", "icons-only": self = .settings(.finder)
        case "app-theme": self = .settings(.desktop, "local-theme")
        case "shell-theme": self = .settings(.desktop, "system-theme")
        case "wallpaper", "desktop-icons": self = .settings(.desktop)
        case "taskbar", "taskbar-small", "taskbar-separate": self = .settings(.dock)
        case "seconds": self = .settings(.dock, "seconds")
        case "day": self = .settings(.dock, "weekday")
        case "taskview": self = .settings(.dock, "mission-control")
        case "mouse": self = .settings(.pointer)
        case "endtask", "refresh", "desktop-watch", "pin": self = .tool(.desktop)
        case "context-path", "menu-jpg", "menu-ico", "menu-extract", "menu-clear", "menu-restart", "menu-cmd",
             "menu-lens", "files-lens": self = .page(.context)
        case "menu-media", "files-media": self = .tool(.media)
        case "menu-picture", "files-picture": self = .tool(.image)
        case "menu-youtube", "files-youtube": self = .tool(.download)
        case "menu-locked", "files-locked", "locks": self = .tool(.locks)
        case "files-pack", "menu-pack": self = .tool(.diskImage)
        case "open-with", "defaults": self = .tool(.defaults)
        case "menu-sizes", "menu-dupes", "files-dupes", "disk-space": self = .page(.board)
        case "cache-sweep", "temp", "edge-cache", "ram-clean", "storage", "disk-clean", "native-clean",
             "clean-settings", "clean-profile", "storage-auto": self = .page(.clean)
        case "power", "power-status", "screen-ac", "disk-ac", "awake", "power-timer": self = .tool(.power)
        case "pagefile": self = .report(.memory)
        case "services", "scheduler": self = .agents(scheduled: command.id == "scheduler")
        case "optional-updates", "update", "update-opt": self = .report(.updates)
        case "dns", "ethernet", "dns-set", "connections", "dns-jumper": self = .tool(.network)
        case "hosts": self = .report(.hosts)
        case "devices-scan", "devices", "drivers-list": self = .report(.extensions)
        case "drivers-export", "old-drivers", "driver-store", "driver-remove": self = .drivers(1)
        case "drivers-install", "drivers-folder": self = .drivers(2)
        case "startup-list", "autorun", "startup-save", "startup-load", "onedrive-login": self = .page(.startup)
        case "inventory", "apps", "remove-app", "packaged-apps": self = .page(.apps)
        case "packages-cache", "ffmpeg", "yt-dlp": self = .page(.components)
        case "icaros": self = .page(.file)
        case "chrome": self = .store("Google.Chrome")
        case "firefox": self = .store("Mozilla.Firefox")
        case "edge": self = .store("Microsoft.Edge")
        case "powertoys": self = .page(.tools)
        case "batch-rename": self = .tool(.rename)
        case "clip-history": self = .tool(.history)
        case "clipboard-text": self = .tool(.text)
        case "pc-summary", "properties": self = .report(.overview)
        case "device-issues": self = .report(.issues)
        case "reliability": self = .report(.crashes)
        case "update-history": self = .report(.history)
        case "dxdiag": self = .report(.graphics)
        case "check-disk": self = .report(.verify)
        case "restore-create", "restorepoint", "restore": self = .report(.snapshots)
        case "resmon", "taskmgr": self = .system("/System/Applications/Utilities/Activity Monitor.app")
        case "optimize-disks": self = .system("/System/Applications/Utilities/Disk Utility.app")
        case "ad-id", "diagnostics-basic", "security": self = .system("com.apple.settings.PrivacySecurity.extension")
        case "web-search": self = .system("com.apple.Spotlight-Settings.extension")
        case "region": self = .system("com.apple.Localization-Settings.extension")
        case "remote": self = .system("com.apple.Sharing-Settings.extension")
        case "drivers-manual": self = .system("com.apple.Software-Update-Settings.extension")
        case "accounts": self = .system("com.apple.Users-Groups-Settings.extension")
        case "clock": self = .system("com.apple.Date-Time-Settings.extension")
        case "power-panel": self = .system("com.apple.Battery-Settings.extension")
        case "sounds": self = .system("com.apple.Sound-Settings.extension")
        case "sticky": self = .system("com.apple.Accessibility-Settings.extension")
        case "notifications": self = .system("com.apple.Notifications-Settings.extension")
        case "lockscreen": self = .system("com.apple.Lock-Screen-Settings.extension")
        default:
            guard let guide = SettingsGuide(rawValue: command.id) else { return nil }
            self = .settings(guide.group, guide.id)
        }
    }

    var title: String {
        switch self {
        case .page(let page): page.title
        case .tool(let item): item.title
        case .report(let report): report.title
        case .settings(let group, _): group.title
        case .agents: Page.startup.title
        case .drivers: Page.drivers.title
        case .store: "Store"
        case .system(let key): SystemLinks.links.first(where: { $0.1 == key })?.0 ?? ""
        }
    }

    func open(_ model: Workspace) {
        switch self {
        case .page(let page):
            if page == .tools { model.tool = nil }
            model.page = page
        case .tool(let item): model.showTool(item)
        case .report(let report): model.showReport(report)
        case .agents(let scheduled):
            model.agentTarget = scheduled
            model.page = .startup
        case .drivers(let tab):
            model.reportTarget = nil
            model.driverTarget = tab
            model.reportRequest = UUID()
            model.page = .drivers
        case .store(let query):
            model.packages.section = 1
            model.packages.query = query
            model.page = .store
        case .settings(let group, let search): Self.settings(group, search: search, model: model)
        case .system(let key):
            guard let (title, value) = SystemLinks.links.first(where: { $0.1 == key }) else { return }
            SystemLinks.open(title, value, model: model)
        }
    }

    static func settings(_ group: SettingsGroup, search: String, model: Workspace) {
        let session = MacSettingsSession.shared
        session.group = group.tab
        session.search = search
        model.page = SettingsSection.appearance.groups.contains(group.tab) ? .appearance : .optimization
    }
}
