import Foundation
import Darwin

@main
struct PortableTests {
    static func main() throws {
        let fm = FileManager.default
        let location = fm.temporaryDirectory.resolvingSymlinksInPath().appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: location, withIntermediateDirectories: false)
        defer { try? fm.removeItem(at: location) }

        let normal = AppData.root(for: MacReleaseTarget.main.identifier, app: location, home: location)
        let search = AppData.root(for: MacReleaseTarget.search.identifier, app: location, home: location)
        precondition(normal != search && search.lastPathComponent == MacReleaseTarget.search.identifier)
        let app = location.appendingPathComponent(MacReleaseTarget.portable.bundle)
        let portable = AppData.root(for: MacReleaseTarget.portable.identifier, app: app, home: location)
        precondition(portable.path == location.path + "/ClicknWin Portable Data")
        let edition = MacReleaseTarget.portable
        precondition(edition.bundle == "ClicknWin Portable.app" && edition.identifier == "dev.clickn.clicknwin.mac.portable")
        precondition(edition.filename(MacVersion("0.2.0")!) == "ClicknWin-Portable-macOS-0.2.0.zip")

        let initial = AppPreferences(portableAt: portable)
        if let message = initial.problem { throw ToolError(message) }
        let unique = "test." + UUID().uuidString
        try initial.store("Синий", forKey: unique)
        precondition(UserDefaults.standard.object(forKey: unique) == nil)
        try initial.store(true, forKey: "showTray")
        try initial.store(0.65, forKey: "miniOpacity")
        try initial.store(["foo", "bar"], forKey: "store.favoriteIDs")
        try initial.store(Data([1, 2, 3]), forKey: Cache.Profile.key)
        try initial.store(false, forKey: "saveActivity")
        initial.removeObject(forKey: "saveActivity")
        let data = portable.appendingPathComponent("Preferences.plist")
        var state = stat()
        precondition(lstat(data.path, &state) == 0 && state.st_mode & 0o777 == 0o600)
        let reopened = AppPreferences(portableAt: portable)
        precondition(reopened.string(forKey: unique) == "Синий" && reopened.bool(forKey: "showTray"))
        precondition(reopened.stringArray(forKey: "store.favoriteIDs") == ["foo", "bar"])
        precondition(reopened.object(forKey: "miniOpacity") as? Double == 0.65)
        precondition(reopened.data(forKey: Cache.Profile.key) == Data([1, 2, 3]))
        precondition(reopened.object(forKey: "saveActivity") == nil && !fm.fileExists(atPath: normal.path))
        print("PASS isolated installed, Search and Portable paths, data types, reload and file permissions")

        let system = SettingsPreferences.system(local: reopened)
        let theme = MacSetting.byID["local-theme"]!
        let previous = UserDefaults.standard.object(forKey: theme.key) as? Int
        try system.write(theme, "2")
        let checked = try system.read(theme)
        precondition(checked == "2" && reopened.integer(forKey: theme.key) == 2)
        precondition(previous == UserDefaults.standard.object(forKey: theme.key) as? Int)
        try system.write(theme, "default")
        let removed = try system.read(theme)
        precondition(removed == "default" && reopened.object(forKey: theme.key) == nil)
        try reopened.store("es", forKey: "language")
        let journal = ActivityStore(root: portable)
        try journal.write([ActivityRecord("Click’n’Win")])
        let folder = location.appendingPathComponent("Второй Mac")
        try fm.createDirectory(at: folder, withIntermediateDirectories: false)
        let copy = folder.appendingPathComponent(portable.lastPathComponent)
        try fm.copyItem(at: portable, to: copy)
        let moved = AppPreferences(portableAt: copy)
        precondition(moved.string(forKey: "language") == "es" && ActivityStore(root: copy).read().first?.text == "Click’n’Win")
        precondition(!fm.fileExists(atPath: normal.path))
        print("PASS portable local settings with profile readback and activity after moving data")

        func rejected(_ action: () throws -> Void) {
            do { try action(); preconditionFailure("Accepted an invalid write") } catch {}
        }
        let before = try Data(contentsOf: data)
        rejected { try initial.store(false, forKey: "showTray") }
        precondition(initial.problem != nil && initial.bool(forKey: "showTray"))
        rejected { try reopened.store(Data(count: 2 * 1024 * 1024), forKey: "large") }
        let after = try Data(contentsOf: data)
        precondition(before == after)
        let bad = location.appendingPathComponent("bad")
        try fm.createDirectory(at: bad, withIntermediateDirectories: false)
        let damaged = bad.appendingPathComponent("Preferences.plist")
        try Data([1, 2]).write(to: damaged)
        let broken = AppPreferences(portableAt: bad)
        precondition(broken.problem != nil)
        rejected { try broken.store(2, forKey: "test") }
        precondition((try? Data(contentsOf: damaged)) == Data([1, 2]))
        let redirect = location.appendingPathComponent("redirect")
        try fm.createSymbolicLink(at: redirect, withDestinationURL: portable)
        precondition(AppPreferences(portableAt: redirect).problem != nil)
        let mirror = location.appendingPathComponent("mirror")
        try fm.createDirectory(at: mirror, withIntermediateDirectories: false)
        try fm.createSymbolicLink(at: mirror.appendingPathComponent("Preferences.plist"), withDestinationURL: data)
        precondition(AppPreferences(portableAt: mirror).problem != nil)
        let renamed = location.appendingPathComponent("renamed")
        try fm.moveItem(at: portable, to: renamed)
        try fm.createDirectory(at: portable, withIntermediateDirectories: false)
        rejected { try reopened.store(true, forKey: "changed") }
        precondition(!fm.fileExists(atPath: data.path))
        print("PASS no overwrite of newer, oversized, malformed or redirected portable settings")
    }
}
