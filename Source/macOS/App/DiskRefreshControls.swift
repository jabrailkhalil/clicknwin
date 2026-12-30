import SwiftUI

struct DiskRefreshMenu: View {
    let model: Workspace
    private var refresh: DiskRefresh { model.diskSession.refresh }

    var body: some View {
        if refresh.active {
            Button(tr("Остановить фоновый поиск", "Stop background search")) {
                refresh.stop()
                model.log(tr("Фоновый поиск остановлен", "Background search stopped"))
            }
        } else if let disk = model.index {
            Button(tr("Обновлять поиск в фоне…", "Refresh search in background…")) { start(disk) }
                .disabled(!refresh.available(disk) || model.scanning || model.diskSession.busy)
                .help(tr("Для полных снимков до 500 000 объектов", "For complete scans of up to 500,000 items"))
        }
    }

    private func start(_ disk: DiskIndex) {
        let detail = disk.root.path + "\n\n" + tr(
            "После изменений поиск обновится в фоне, не чаще раза в 30 секунд. Снимок FreeSpace останется прежним. Новый анализ или выход из программы остановит наблюдение.",
            "Search will refresh after edits, at most once every 30 seconds. The FreeSpace snapshot stays unchanged. Starting a new scan or quitting the app stops monitoring.")
        guard model.confirm(tr("Обновлять поиск в фоне?", "Refresh search in background?"), detail,
                            tr("Включить", "Enable")), model.index?.id == disk.id else { return }
        do {
            try refresh.start(disk) { [weak model] in
                guard let model else { return false }
                return !model.scanning && !model.installing && !model.diskSession.busy && !model.diskSession.cleanup.busy
            }
            model.log(tr("Фоновый поиск", "Background search") + " · " + disk.root.name)
        } catch { model.report(error.localizedDescription) }
    }
}

struct DiskRefreshStatus: View {
    let model: Workspace
    let showStart: Bool
    private var refresh: DiskRefresh { model.diskSession.refresh }
    var body: some View {
        if refresh.active || showStart && model.index != nil || !refresh.warning.isEmpty {
            HStack(spacing: 8) {
                if refresh.scanning { ProgressView().controlSize(.small) }
                else { Image(systemName: refresh.active ? "arrow.triangle.2.circlepath" : "folder") }
                if !refresh.warning.isEmpty {
                    Text(refresh.warning).foregroundStyle(.orange).lineLimit(1).help(refresh.warning)
                } else {
                    Text(model.folder?.path ?? "").lineLimit(1).truncationMode(.middle)
                        .help(model.folder?.path ?? "")
                    if refresh.active {
                        if refresh.queued { Text(tr("Ожидание обновления", "Refresh pending")) }
                        else if let current = refresh.index {
                            Text(current.started.formatted(date: .omitted, time: .standard))
                        }
                    }
                }
                Spacer()
                DiskRefreshMenu(model: model)
            }.font(.caption).foregroundStyle(.secondary)
        }
    }
}
