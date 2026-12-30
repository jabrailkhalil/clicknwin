import SwiftUI

struct PackageHistory: View {
    let model: Workspace
    let filter: String
    @ViewState private var selected: ActivityRecord?

    var body: some View {
        let records = model.events.filter { $0.package != nil }
        let visible = records.filter { entry in
            guard let item = entry.package else { return false }
            return filter.isEmpty || item.name.localizedCaseInsensitiveContains(filter) ||
                   item.summary.localizedCaseInsensitiveContains(filter)
        }
        Text(tr("Здесь видны только подтверждённые операции Click’n’Win из журнала последних 120 действий.",
                "Only verified Click’n’Win operations in the last 120 activity entries appear here."))
            .font(.callout).foregroundStyle(.secondary)
        List(visible) { record in
            if let item = record.package {
                HStack {
                    Image(systemName: icon(item.action)).frame(width: 26).foregroundStyle(.secondary)
                    VStack(alignment: .leading, spacing: 4) {
                        Text(item.name).bold().lineLimit(1)
                        Text(item.summary).font(.callout).lineLimit(2).textSelection(.enabled)
                        Text(record.time.formatted(date: .abbreviated, time: .standard))
                            .font(.caption).foregroundStyle(.secondary)
                    }
                    Spacer()
                    if item.action == .uninstall, item.bundleID != nil {
                        Button(tr("Проверить данные…", "Check related data…")) { selected = record }
                            .disabled(model.installing || model.packages.checking)
                    }
                }.padding(.vertical, 4)
            }
        }
        .listStyle(.inset)
        .overlay {
            if visible.isEmpty { Text(tr("Нет записей", "No entries")).foregroundStyle(.secondary) }
        }
        .sheet(item: $selected) { record in
            PackageHistoryReview(model: model, record: record)
        }
        HStack {
            Text(tr("Найдено", "Found") + " · \(visible.count)").foregroundStyle(.secondary)
            Spacer()
            if !model.storeEvents { Text(tr("До выхода из приложения", "Until you quit")).foregroundStyle(.secondary) }
            Button(tr("Очистить историю…", "Clear history…")) {
                guard model.confirm(tr("Очистить историю программ?", "Clear app history?"),
                    tr("Все записи установок, обновлений и удалений исчезнут и из журнала. Файлы останутся на месте.",
                       "All install, update and removal records will also disappear from Activity. Files will stay in place."),
                    tr("Очистить", "Clear")) else { return }
                model.events.removeAll { $0.package != nil }
                model.saveEvents()
            }.disabled(records.isEmpty || model.installing || model.packages.checking)
        }
        if !model.journalError.isEmpty { Text(model.journalError).foregroundStyle(.orange) }
    }

    private func icon(_ action: BrewAction) -> String {
        switch action {
        case .install: "arrow.down.circle"
        case .upgrade: "arrow.triangle.2.circlepath"
        case .uninstall: "trash"
        }
    }
}

private struct PackageHistoryReview: View {
    let model: Workspace
    let record: ActivityRecord
    @Environment(\.dismiss) private var dismiss
    @ViewState private var review: PackageDataReview?
    @ViewState private var selected = Set<String>()

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(record.package?.name ?? "").font(.title2.bold())
            Text(record.package?.bundleID ?? "").textSelection(.enabled)
            if let review {
                if review.traces.isEmpty {
                    Text(tr("Данных с этим ID не найдено.", "No data found for this ID.")).foregroundStyle(.secondary)
                    Spacer()
                } else {
                    if review.permitted.count < review.traces.count {
                        Text(tr("После перезапуска, переустановки или изменения данных доступен только просмотр в Finder. То же правило действует, если проверка не удалась.",
                                "After a restart, reinstall or data change, items can only be viewed in Finder. This also applies if verification fails."))
                            .foregroundStyle(.secondary)
                    }
                    if !review.permitted.isEmpty {
                        Text(tr("Отметь только ненужные данные. Они могут содержать настройки и документы. Выбранные объекты попадут в Корзину.",
                                "Select only data you no longer need. It may include settings and documents. Selected items go to Trash."))
                    }
                    List(review.traces) { trace in
                        HStack {
                            if review.permitted.contains(trace.id) {
                                Toggle(trace.id, isOn: Binding(get: { selected.contains(trace.id) }, set: {
                                    if $0 { selected.insert(trace.id) } else { selected.remove(trace.id) }
                                })).labelsHidden()
                            } else {
                                Image(systemName: "lock").foregroundStyle(.secondary)
                            }
                            Text(trace.id).font(.callout).textSelection(.enabled)
                            Spacer()
                            Button("Finder") { if trace.unchanged() { reveal(trace.url) } }
                        }.padding(.vertical, 4)
                    }
                }
            } else {
                ProgressView().frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            HStack {
                Button(tr("Закрыть", "Close")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                if let review, !review.permitted.isEmpty {
                    Button(role: .destructive) {
                        dismiss()
                        model.packages.clean(review, selected: selected, model: model)
                    } label: { Text(tr("В Корзину", "Move to Trash") + " · \(selected.count)") }
                        .disabled(selected.isEmpty || model.installing || model.packages.checking)
                }
            }
        }.padding(20).frame(width: 620, height: 465)
        .task {
            review = await model.packages.recheck(record, model: model)
            if review == nil { dismiss() }
        }
    }
}
