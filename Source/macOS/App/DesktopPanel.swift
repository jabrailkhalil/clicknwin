import SwiftUI

struct DesktopPanel: View {
    let model: Workspace
    @ViewState private var running: [NSRunningApplication] = []
    @ViewState private var query = ""
    @ViewState private var updating = false
    @AppOption("showTasks") private var showTasks = false
    var body: some View {
        WindowPreviewControls(preview: model.windowPreview)
        VStack(alignment: .leading, spacing: 10) {
            Toggle(tr("Обновлять рабочий стол при изменениях", "Refresh Desktop on changes"),
                   isOn: Binding(get: { model.desktop.active }, set: watch))
            Text(tr("Пока Click’n’Win запущен, Finder обновляет значки после добавления, удаления и переименования файлов. macOS может запросить доступ к рабочему столу и Finder.",
                    "While Click’n’Win runs, Finder refreshes icons when files are added, removed or renamed. macOS may request Desktop and Finder access."))
                .foregroundStyle(.secondary)
            if let date = model.desktop.last {
                Text(tr("Последнее обновление", "Last refresh") + " · " + date.formatted()).font(.caption)
            }
            if !model.desktop.error.isEmpty { Text(model.desktop.error).foregroundStyle(.orange) }
            HStack {
                Button(tr("Обновить сейчас", "Refresh now")) {
                    updating = true
                    Task {
                        defer { updating = false }
                        do { try await DesktopRefresh.updateFinder(); model.log(Utility.desktop.title) }
                        catch { model.report(error.localizedDescription) }
                    }
                }.disabled(updating)
                Button(tr("Сбросить эскизы…", "Reset thumbnails…")) { resetThumbnails() }.disabled(updating)
                Spacer()
                Button(tr("Перезапустить Finder…", "Relaunch Finder…")) { MacServices.restart("Finder", model: model) }
                Button(tr("Перезапустить Dock…", "Relaunch Dock…")) { MacServices.restart("Dock", model: model) }
            }
        }.panel()
        HStack {
            Text(tr("Запущенные программы", "Running applications")).font(.headline)
            TextField(tr("Фильтр", "Filter"), text: $query).textFieldStyle(.roundedBorder)
            Toggle(tr("В меню Click’n’Win", "In Click’n’Win menu"), isOn: $showTasks)
            Button { list() } label: { Image(systemName: "arrow.clockwise") }
        }
        List(running.filter { query.isEmpty || $0.localizedName?.localizedCaseInsensitiveContains(query) == true },
             id: \.processIdentifier) { app in
            HStack {
                if let icon = app.icon { Image(nsImage: icon).resizable().frame(width: 29, height: 29) }
                Text(app.localizedName ?? app.bundleIdentifier ?? "—")
                Spacer()
                Text("PID \(app.processIdentifier)").foregroundStyle(.secondary).font(.caption)
                if let url = app.bundleURL { Button("Finder") { reveal(url) } }
                Button(tr("Закрыть программу…", "Quit app…")) {
                    TaskControls.quit(app, force: false, model: model)
                }.disabled(!TaskControls.canQuit(app))
                Menu {
                    Button(tr("Завершить принудительно…", "Force Quit…"), role: .destructive) {
                        TaskControls.quit(app, force: true, model: model)
                    }
                } label: { Image(systemName: "ellipsis") }.fixedSize().disabled(!TaskControls.canQuit(app))
            }.padding(.vertical, 4)
        }.onAppear { list() }
            .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didLaunchApplicationNotification)) { _ in list() }
            .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didTerminateApplicationNotification)) { _ in list() }
    }

    private func list() {
        running = NSWorkspace.shared.runningApplications.filter {
            $0.activationPolicy == .regular && !$0.isTerminated && $0 != NSRunningApplication.current
        }.sorted { ($0.localizedName ?? "").localizedStandardCompare($1.localizedName ?? "") == .orderedAscending }
    }
    private func resetThumbnails() {
        let title = tr("Сбросить кэш эскизов Quick Look?", "Reset the Quick Look thumbnail cache?")
        guard !updating, model.confirm(title,
            tr("macOS заново создаст эскизы по мере открытия папок. Исходные файлы сохранятся.",
               "macOS will regenerate thumbnails when folders open. Original files will be kept."),
            tr("Сбросить", "Reset")) else { return }
        updating = true
        Task {
            defer { updating = false }
            do {
                _ = try await MacCommand.run("/usr/bin/qlmanage", ["-r", "cache"]).checked()
                let result = tr("Кэш эскизов Quick Look сброшен.", "Quick Look thumbnail cache reset.")
                model.log(result)
                model.message = result
            } catch { model.report(error.localizedDescription) }
        }
    }
    private func watch(_ enable: Bool) {
        if !enable { model.desktop.stop(); return }
        guard let url = FileManager.default.urls(for: .desktopDirectory, in: .userDomainMask).first else { return }
        do { try model.desktop.start(folder: url) }
        catch { model.report(error.localizedDescription) }
    }
}
