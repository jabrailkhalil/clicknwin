import SwiftUI

/// NSRunningApplication refers to a particular launch. Validate again after a
/// modal confirmation so a process reusing the PID cannot receive the request.
@MainActor
enum TaskControls {
    static func canQuit(_ app: NSRunningApplication) -> Bool {
        guard app.activationPolicy == .regular, app.processIdentifier > 1, !app.isTerminated,
              app != NSRunningApplication.current, let id = app.bundleIdentifier,
              !id.hasPrefix("dev.clickn.clicknwin.mac"),
              !["com.apple.finder","com.apple.loginwindow","com.apple.dock"].contains(id.lowercased()) else { return false }
        return NSRunningApplication(processIdentifier: app.processIdentifier) == app
    }

    static func quit(_ app: NSRunningApplication, force: Bool, model: Workspace) {
        let name = app.localizedName ?? app.bundleIdentifier ?? ""
        guard canQuit(app) else { return }
        let alert = NSAlert()
        alert.alertStyle = force ? .critical : .informational
        alert.messageText = force ? tr("Завершить принудительно?", "Force quit?") : tr("Запросить завершение?", "Request quit?")
        alert.informativeText = "\(name) · PID \(app.processIdentifier)\n" + (app.bundleURL?.path ?? "")
        if force {
            alert.informativeText += "\n\n" + tr("Несохранённые данные этой программы могут быть потеряны.",
                                                 "Unsaved changes in this app may be lost.")
        }
        alert.addButton(withTitle: tr("Отмена", "Cancel"))
        alert.addButton(withTitle: force ? tr("Завершить принудительно", "Force Quit") : tr("Закрыть", "Quit"))
            .hasDestructiveAction = force
        guard alert.runModal() == .alertSecondButtonReturn, canQuit(app) else { return }
        let requested = force ? app.forceTerminate() : app.terminate()
        if requested {
            model.log((force ? tr("Принудительное завершение запрошено", "Force quit requested") :
                       tr("Запрос на завершение", "Quit requested")) + " · " + name)
        } else { model.report(tr("Не удалось закрыть программу.", "Unable to quit app.")) }
    }
}

struct TaskStatusMenu: View {
    let model: Workspace
    @ViewState private var apps: [NSRunningApplication] = []

    var body: some View {
        Menu(tr("Запущенные программы", "Running applications")) {
            ForEach(apps, id: \.processIdentifier) { app in
                Menu((app.localizedName ?? app.bundleIdentifier ?? "—") + " · \(app.processIdentifier)") {
                    Button(tr("Закрыть программу…", "Quit app…")) { TaskControls.quit(app, force: false, model: model) }
                    Button(tr("Завершить принудительно…", "Force Quit…")) { TaskControls.quit(app, force: true, model: model) }
                }
            }
            Divider()
            Button(Utility.desktop.title) { model.showTool(.desktop) }
        }
        .onAppear { refresh() }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didLaunchApplicationNotification)) { _ in refresh() }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didTerminateApplicationNotification)) { _ in refresh() }
    }

    private func refresh() {
        apps = NSWorkspace.shared.runningApplications.filter { TaskControls.canQuit($0) }
            .sorted { ($0.localizedName ?? "").localizedStandardCompare($1.localizedName ?? "") == .orderedAscending }
    }
}
