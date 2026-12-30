import Foundation

/// Read v3 profiles written by Mac/backend/profiles.py. Only map settings
/// whose domain, key and value semantics match the SwiftUI implementation.
enum ClassicSettings {
    private static let flags = [
        "extensions": "extensions", "hidden": "hidden", "finder-path": "path",
        "finder-status": "status", "finder-first": "folders-first", "desktop-icons": "desktop-icons",
        "desktop-hd": "drives", "desktop-external": "external", "desktop-media": "removable",
        "desktop-shared": "servers", "dock-hide": "dock-hide", "dock-magnify": "dock-zoom",
        "dock-recent": "dock-recent", "dock-lights": "dock-running", "dock-effects": "dock-animate",
        "dock-minimize": "dock-group", "spaces-order": "spaces-reorder", "spaces-group": "spaces-group",
        "natural-scroll": "natural-scroll", "spelling": "spelling", "uppercase": "capitals",
        "period": "period", "quotes": "quotes", "dashes": "dashes", "save-cloud": "cloud-save",
        "save-expand": "expand-save", "print-expand": "expand-print"
    ]
    private static let switches = [
        "pc": ("start-folder", "PfCm", "PfHm"), "finder-local": ("search-scope", "SCcf", "SCev"),
        "dock-scale": ("dock-effect", "scale", "genie"), "scroll-bars": ("scroll", "Always", "Automatic"),
        "taskbar-small": ("dock-size", "32", "48"), "app-theme": ("system-theme", "Dark", MacSetting.inherited)
    ]
    private static let options: [String: (String, [String: String])] = [
        "finder-view": ("view", ["icons": "icnv", "list": "Nlsv", "columns": "clmv", "gallery": "glyv"]),
        "dock-position": ("dock-side", ["left": "left", "bottom": "bottom", "right": "right"]),
        "accent": ("accent", ["red": "0", "orange": "1", "yellow": "2", "green": "3", "blue": "4",
                               "purple": "5", "pink": "6", "graphite": "-1"]),
        "highlight": ("highlight", [
            "blue": "0.698039 0.843137 1.000000 Blue", "purple": "0.968627 0.831373 1.000000 Purple",
            "pink": "1.000000 0.749020 0.823529 Pink", "red": "1.000000 0.733333 0.721569 Red",
            "orange": "1.000000 0.874510 0.701961 Orange", "yellow": "1.000000 0.937255 0.690196 Yellow",
            "green": "0.752941 0.964706 0.678431 Green", "graphite": "0.847059 0.847059 0.862745 Graphite"
        ])
    ]
    private static let unsupported: Set<String> = [
        "finder-title", "finder-tabs", "finder-quit", "desktop-first", "dock-dim", "dock-active", "hold"
    ]

    static func recognizes(_ token: String) -> Bool {
        if token.hasPrefix("mac:") || token.hasPrefix("brew:") { return true }
        guard token.hasPrefix("on:") || token.hasPrefix("off:") else { return false }
        let key = String(token.drop(while: { $0 != ":" }).dropFirst())
        if ["extensions", "hidden", "app-theme", "taskbar-small", "pc"].contains(key) { return false }
        return flags[key] != nil || switches[key] != nil || unsupported.contains(key)
    }

    static func decode(_ choices: [String], check: (String) throws -> Void) throws -> SettingsProfile {
        let catalog = MacSetting.byID
        var result = SettingsProfile()
        var seen = Set<String>()
        func select(_ id: String, _ value: String) throws {
            guard catalog[id]?.accepts(value) == true, result.values[id] == nil else { throw SettingsError.invalid }
            result.values[id] = value
        }
        for token in choices {
            try check(token)
            let parts = token.components(separatedBy: ":")
            guard parts.count == 2, !parts[1].isEmpty, seen.insert(token).inserted else { throw SettingsError.invalid }
            let key = parts[1]
            switch parts[0] {
            case "on", "off":
                if let id = flags[key] { try select(id, parts[0]) }
                else if let (id, on, off) = switches[key] {
                    try select(id, parts[0] == "on" ? on : off)
                    if key == "app-theme" { try select("theme-auto", "off") }
                } else { result.skipped.append(token) }
            case "mac":
                let pair = key.components(separatedBy: ".")
                guard pair.count == 2, let (id, values) = options[pair[0]],
                      let value = pair[1] == "default" ? MacSetting.inherited : values[pair[1]] else {
                    result.skipped.append(token)
                    continue
                }
                try select(id, value)
            case "brew", "app", "package", "catalog", "msstore":
                if let known = Product.canonical(token) {
                    if !result.programs.contains(known) { result.programs.append(known) }
                } else { result.skipped.append(token) }
            default: throw SettingsError.invalid
            }
        }
        return result
    }
}
