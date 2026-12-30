import SwiftUI

struct TrashReviewButton: View {
    let model: Workspace
    var body: some View {
        if let status = model.trashStatus { Text(status) }
        Button(model.trashBusy ? tr("Проверка…", "Scanning…") : tr("Состав и размер…", "Contents and size…")) {
            model.reviewTrash(empty: false)
        }.disabled(model.trashBusy || model.diskSession.cleanup.busy)
    }
}

extension Workspace {
    func finderTrash(empty: Bool) {
        if empty { reviewTrash(empty: true); return }
        var error: NSDictionary?
        guard let script = NSAppleScript(source: TrashSnapshot.open) else { report(TrashSnapshot.error.localizedDescription); return }
        script.executeAndReturnError(&error)
        if error != nil { report(TrashSnapshot.error.localizedDescription) }
    }

    private func trashSummary(_ snapshot: TrashSnapshot) -> String {
        tr("Объектов", "Items") + " · \(snapshot.locations.count)" + (snapshot.size.map { " · " + bytes($0) } ?? "")
    }

    func reviewTrash(empty: Bool) {
        guard !trashBusy, !diskSession.cleanup.busy else { return }
        trashBusy = true
        trashStatus = nil
        Task {
            defer { trashBusy = false }
            do {
                let snapshot = try await TrashSnapshot.read()
                trashStatus = trashSummary(snapshot) + " · " + Date.now.formatted(date: .omitted, time: .shortened)
                let deleting = empty && !snapshot.locations.isEmpty
                let alert = NSAlert()
                alert.alertStyle = deleting ? .critical : .informational
                alert.messageText = deleting ? tr("Безвозвратно очистить Корзину?", "Permanently empty Trash?") : tr("Корзина", "Trash")
                var summary = trashSummary(snapshot)
                if deleting {
                    summary += "\n\n" + tr("Finder удалит все объекты в твоей Корзине на подключённых томах. Проверь её содержимое перед подтверждением.",
                                            "Finder will permanently delete everything in your Trash across mounted volumes. Review its contents before confirming.")
                }
                alert.informativeText = summary
                if !snapshot.locations.isEmpty {
                    let frame = NSRect(x: 0, y: 0, width: 440, height: 190)
                    let scroll = NSScrollView(frame: frame)
                    scroll.hasVerticalScroller = true
                    scroll.borderType = .bezelBorder
                    let list = NSTextView(frame: frame)
                    list.isEditable = false
                    list.isRichText = false
                    list.isVerticallyResizable = true
                    list.autoresizingMask = .width
                    list.textContainer?.widthTracksTextView = true
                    list.font = .monospacedSystemFont(ofSize: 11, weight: .regular)
                    list.string = snapshot.locations.compactMap { URL(string: $0)?.path }
                        .map { $0.replacingOccurrences(of: "\n", with: "\\n").replacingOccurrences(of: "\r", with: "\\r") }
                        .joined(separator: "\n")
                    scroll.documentView = list
                    alert.accessoryView = scroll
                }
                alert.addButton(withTitle: deleting ? tr("Отмена", "Cancel") : "OK")
                if deleting {
                    alert.addButton(withTitle: tr("Очистить безвозвратно", "Delete permanently")).hasDestructiveAction = true
                }
                guard alert.runModal() == .alertSecondButtonReturn, deleting, !diskSession.cleanup.busy else { return }
                trashStatus = nil
                let result = try await snapshot.verifiedEmpty()
                trashStatus = trashSummary(result) + " · " + Date.now.formatted(date: .omitted, time: .shortened)
                if result.locations.isEmpty { log(tr("Finder выполнил очистку Корзины", "Finder completed Empty Trash")) }
                else { report(tr("В Корзине остались объекты.", "Some items remain in Trash.")) }
            } catch {
                showMain()
                report(error.localizedDescription)
            }
        }
    }
}
