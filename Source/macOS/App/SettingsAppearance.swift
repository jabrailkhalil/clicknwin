import SwiftUI
import UniformTypeIdentifiers
import IOKit.pwr_mgt

@MainActor @Observable
private final class SettingsEnergy {
    static let shared = SettingsEnergy()
    var disk: IOPMAssertionID = 0

    func setDisk(_ on: Bool, model: Workspace) {
        guard on != (disk != 0) else { return }
        var id: IOPMAssertionID = 0
        let result = on ? IOPMAssertionCreateWithName(kIOPMAssertPreventDiskIdle as CFString,
                IOPMAssertionLevel(kIOPMAssertionLevelOn), "cliknwin · disk activity" as CFString, &id) :
                IOPMAssertionRelease(disk)
        if result == kIOReturnSuccess {
            disk = id
            model.log(on ? tr("Сон дисков отключён", "Disk sleep prevented") : tr("Сон дисков восстановлен", "Disk sleep restored"))
        } else {
            model.report(tr("macOS не приняла запрос питания", "macOS did not accept the power request") + " · \(result)")
        }
    }
}

struct SettingsPowerView: View {
    let model: Workspace
    @ViewState private var power = SettingsEnergy.shared
    @ViewState private var report = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text(tr("Не выключать при простое", "Prevent idle sleep")).font(.headline)
                Spacer()
                Button(tr("Таймер…", "Timer…")) { model.showTool(.power) }
                Button(tr("Состояние сна", "Sleep status")) {
                    Task {
                        do {
                            let caps = try await MacCommand.run("/usr/bin/pmset", ["-g", "cap"]).checked()
                            let detail = try await MacCommand.run("/usr/bin/pmset", ["-g", "assertions"]).checked()
                            report = caps + "\n" + detail
                        } catch { model.report(error.localizedDescription) }
                    }
                }
            }
            HStack(spacing: 18) {
                Toggle("Mac", isOn: Binding(get: { model.awake }, set: { model.setAwake($0) }))
                Toggle(tr("Экран", "Display"), isOn: Binding(get: { model.power.preventDisplaySleep }, set: { model.power.setDisplay($0) }))
                Toggle(tr("Диски", "Disks"), isOn: Binding(get: { power.disk != 0 }, set: { power.setDisk($0, model: model) }))
            }.toggleStyle(.switch)
            Text(tr("До выхода из приложения. Режимы могут ускорить расход заряда.",
                    "Until the app quits. These modes may increase battery use.")).font(.caption).foregroundStyle(.secondary)
        }.panel()
        .sheet(isPresented: Binding(get: { !report.isEmpty }, set: { if !$0 { report = "" } })) {
            VStack(alignment: .leading) {
                ScrollView {
                    Text(report).font(.system(.caption, design: .monospaced)).textSelection(.enabled)
                        .frame(maxWidth: .infinity, alignment: .leading)
                }
                Button(tr("Закрыть", "Close")) { report = "" }.keyboardShortcut(.cancelAction)
            }.padding(20).frame(width: 650, height: 480)
        }
    }
}

@MainActor @Observable
private final class SettingsWallpaper {
    static let shared = SettingsWallpaper()
    private var previous: (NSScreen, URL, [NSWorkspace.DesktopImageOptionKey: Any])?
    var canRestore: Bool { previous != nil }

    func choose(model: Workspace) {
        let picker = NSOpenPanel()
        picker.allowedContentTypes = [.png, .jpeg, .heic, .tiff, .bmp]
        guard picker.runModal() == .OK, let url = picker.url, let screen = NSScreen.main else { return }
        let workspace = NSWorkspace.shared
        let old = workspace.desktopImageURL(for: screen)
        let options = workspace.desktopImageOptions(for: screen) ?? [:]
        let note = old == nil ? tr("\nТекущие обои можно вернуть только через настройки macOS.",
                                    "\nRestore the current wallpaper using System Settings.") : ""
        guard model.confirm(tr("Установить обои для экрана?", "Set wallpaper on this screen?"),
                            screen.localizedName + "\n" + url.path + note, tr("Установить", "Set")) else { return }
        do {
            try workspace.setDesktopImageURL(url, for: screen, options: [.allowClipping: true])
            previous = old.map { (screen, $0, options) }
            model.log(tr("Обои", "Wallpaper") + " · " + url.lastPathComponent)
        } catch { model.report(error.localizedDescription) }
    }

    func restore(model: Workspace) {
        guard let (screen, url, options) = previous,
              model.confirm(tr("Вернуть обои?", "Restore wallpaper?"), screen.localizedName + "\n" + url.path,
                            tr("Вернуть", "Restore")) else { return }
        do {
            try NSWorkspace.shared.setDesktopImageURL(url, for: screen, options: options)
            previous = nil
            model.log(tr("Обои восстановлены", "Wallpaper restored"))
        } catch { model.report(error.localizedDescription) }
    }
}

struct SettingsAppearanceActions: View {
    let model: Workspace
    let session: MacSettingsSession
    @ViewState private var wallpaper = SettingsWallpaper.shared

    var body: some View {
        HStack {
            Button {
                let panel = NSOpenPanel()
                panel.canChooseDirectories = true
                panel.canChooseFiles = false
                panel.allowsMultipleSelection = true
                guard panel.runModal() == .OK else { return }
                MacServices.perform(.folderIcon, urls: panel.urls, model: model)
            } label: { Label(tr("Значки папок…", "Folder icons…"), systemImage: "paintpalette") }
            Button { wallpaper.choose(model: model) } label: {
                Label(tr("Обои…", "Wallpaper…"), systemImage: "photo")
            }
            if wallpaper.canRestore {
                Button(tr("Вернуть обои…", "Restore wallpaper…")) { wallpaper.restore(model: model) }
            }
            Spacer()
        }
    }
}

struct SettingsFolderEditor: View {
    let model: Workspace
    let session: MacSettingsSession
    @Environment(\.dismiss) private var dismiss
    @ViewState private var color = Color.blue
    @ViewState private var badge = ""
    @ViewState private var custom: NSImage?
    @ViewState private var message = ""
    @ViewState private var selection = 0
    private var colors: [Color] { FolderTone.allCases.map(\.color) }
    private let symbols = ["", "star.fill", "heart.fill", "briefcase.fill", "camera.fill", "music.note", "photo.fill", "film.fill", "book.fill",
                           "person.fill", "doc.fill", "hammer.fill", "gamecontroller.fill", "checkmark", "icloud.fill"]

    var body: some View {
        let folders = session.iconFolders
        let preview = custom ?? FolderArt.render(color: NSColor(color), badge: badge)
        return VStack(alignment: .leading, spacing: 14) {
            Text(tr("Значки папок", "Folder icons") + " · \(folders.count)").font(.title2.bold())
            if folders.indices.contains(selection) {
                Picker(tr("Просмотр", "Preview"), selection: $selection) {
                    ForEach(folders.indices, id: \.self) { i in Text(folders[i].path).tag(i) }
                }
                HStack(spacing: 24) {
                    Spacer()
                    icon(NSWorkspace.shared.icon(forFile: folders[selection].path), tr("Сейчас", "Current"))
                    Image(systemName: "arrow.right")
                    icon(preview, tr("Новый значок", "New icon"))
                    Spacer()
                }
            }
            HStack {
                ForEach(colors.indices, id: \.self) { index in
                    Button { color = colors[index]; custom = nil } label: {
                        Circle().fill(colors[index]).frame(width: 26, height: 26)
                    }.buttonStyle(.plain)
                }
                ColorPicker("", selection: $color, supportsOpacity: false).labelsHidden().onChange(of: color) { custom = nil }
                Spacer()
                Button(tr("Из изображения…", "From image…")) {
                    let panel = NSOpenPanel()
                    panel.allowedContentTypes = [.image]
                    guard panel.runModal() == .OK, let url = panel.url else { return }
                    do { custom = try FolderArt.custom(url) } catch { message = error.localizedDescription }
                }
            }
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 32, maximum: 42), spacing: 5)], spacing: 5) {
                ForEach(symbols, id: \.self) { item in
                    Button { badge = item; custom = nil } label: {
                        Image(systemName: item.isEmpty ? "nosign" : item).frame(width: 18)
                    }.controlSize(.small).tint(badge == item ? .accentColor : nil)
                        .accessibilityLabel(item.isEmpty ? tr("Без символа", "No symbol") : item)
                }
            }
            Text(tr("Исходные значки сохраняются на этом Mac перед первой заменой. Настройка затронет все выбранные папки.",
                    "Original icons are saved on this Mac before the first change. All selected folders will be affected."))
                .foregroundStyle(.secondary).font(.callout)
            if !message.isEmpty { Text(message).foregroundStyle(.red).textSelection(.enabled) }
            HStack {
                Button(tr("Закрыть", "Close")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                Button(tr("Исходный…", "Original…")) { perform(nil, restore: true) }
                    .disabled(!folders.allSatisfy { folder in
                        guard let backup = try? FolderArt.backupURL(folder) else { return false }
                        return FileManager.default.fileExists(atPath: backup.path)
                    })
                Button(tr("Стандартный…", "Default…")) { perform(nil) }
                Button(tr("Применить…", "Apply…")) { perform(preview) }.buttonStyle(.borderedProminent)
            }
        }.padding(22).frame(width: 610)
            .onAppear { color = session.folderTone.color; badge = session.folderBadge }
    }

    private func icon(_ image: NSImage, _ name: String) -> some View {
        VStack {
            Image(nsImage: image).resizable().scaledToFit().frame(width: 142, height: 142)
            Text(name).font(.caption)
        }
    }

    private func perform(_ image: NSImage?, restore: Bool = false) {
        let urls = session.iconFolders
        let summary = urls.prefix(6).map(\.path).joined(separator: "\n") + (urls.count > 6 ? "\n…" : "")
        guard model.confirm(tr("Изменить значки?", "Change icons?") + " · \(urls.count)", summary, tr("Изменить", "Change")) else { return }
        do {
            try FolderArt.apply(urls, image: image, restore: restore)
            model.log(tr("Изменены значки папок", "Folder icons changed") + " · \(urls.count)")
            dismiss()
        } catch { message = error.localizedDescription }
    }
}
