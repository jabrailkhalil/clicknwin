import SwiftUI

struct Applications: View {
    let model: Workspace
    @ViewState private var filter = ""
    @ViewState private var source = 0
    private var center: PackageCenter { model.packages }

    var body: some View {
        @Bindable var packages = center
        HStack {
            TextField(tr("Программа или ID", "Application or ID"), text: $filter).textFieldStyle(.roundedBorder)
            Picker(tr("Источник", "Source"), selection: $source) {
                Text(tr("Программы", "Applications")).tag(0)
                Text(tr("Сторонние", "Third party")).tag(1)
                Text("Homebrew").tag(2)
                Text(tr("История", "History")).tag(3)
            }.labelsHidden().frame(width: 145)
            if center.checking { ProgressView().controlSize(.small) }
            Button { model.refresh() } label: { Image(systemName: "arrow.clockwise") }
        }
        if source == 3 {
            PackageHistory(model: model, filter: filter)
        } else if source == 2 {
            HomebrewList(model: model, filter: filter)
        } else {
            let shown = center.apps.filter { item in
                (source == 0 || !item.protected) && (filter.isEmpty || item.name.localizedCaseInsensitiveContains(filter)
                    || item.bundleID?.localizedCaseInsensitiveContains(filter) == true)
            }
            List(shown) { app in
                HStack {
                    Image(nsImage: NSWorkspace.shared.icon(forFile: app.url.path)).resizable().frame(width: 32, height: 32)
                    VStack(alignment: .leading) {
                        Text(app.name).bold().lineLimit(1)
                        Text([app.version, app.bundleID ?? app.url.path].filter { !$0.isEmpty }.joined(separator: " · "))
                            .font(.caption).lineLimit(1).foregroundStyle(.secondary)
                    }.help(app.url.path)
                    Spacer()
                    Button(tr("Открыть", "Open")) { NSWorkspace.shared.open(app.url) }
                    Button("Finder") { reveal(app.url) }
                    Button { center.review(app, model: model) } label: { Image(systemName: "trash") }
                        .help(tr("Проверить перед удалением", "Review before removal"))
                        .disabled(!center.canRemove(app) || model.installing || center.checking)
                }.padding(.vertical, 4)
            }.listStyle(.inset)
            Text(tr("Найдено", "Found") + " · \(shown.count)").foregroundStyle(.secondary)
        }
        Color.clear.frame(height: 0).sheet(item: $packages.removing) { review in
            RemovalView(model: model, review: review)
        }.sheet(item: $packages.pending) { plan in PackagePlanView(model: model, plan: plan) }
    }
}

private struct HomebrewList: View {
    let model: Workspace
    let filter: String
    private var center: PackageCenter { model.packages }
    var body: some View {
        let items = center.receipts.keys.filter { filter.isEmpty || $0.name.localizedCaseInsensitiveContains(filter)
            || $0.id.localizedCaseInsensitiveContains(filter) }
            .sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
        List(items) { item in
            let bundles = center.apps.filter { center.owner($0) == item }
            HStack {
                VStack(alignment: .leading) {
                    Text(item.name).bold()
                    Text(item.id + " · " + (center.receipts[item] ?? "")).foregroundStyle(.secondary).font(.caption)
                }
                Spacer()
                Button(tr("Удалить…", "Uninstall…")) {
                    if let app = bundles.first {
                        center.review(app, model: model)
                    } else {
                        center.pending = PackagePlan(action: .uninstall, items: [item], receipts: center.inventory)
                    }
                }.disabled(model.installing || center.checking || !center.canManage(item))
            }.padding(.vertical, 4)
        }.listStyle(.inset)
        Text("Homebrew · \(items.count)").foregroundStyle(.secondary)
    }
}

private struct RemovalView: View {
    let model: Workspace
    let review: PackageRemoval
    @Environment(\.dismiss) private var dismiss
    @ViewState private var selected = Set<String>()
    private var duplicate: Bool {
        review.duplicate || model.packages.apps.contains {
            $0.id != review.id && $0.bundleID?.lowercased() == review.app.bundleID?.lowercased()
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(review.app.name).font(.title2.bold())
            Text(review.app.url.path).textSelection(.enabled)
            if let item = review.owner {
                Text((["brew"] + BrewAction.uninstall.arguments(item)).joined(separator: " "))
                    .font(.system(.body, design: .monospaced)).textSelection(.enabled)
                Text(tr("Homebrew удалит пакет штатным способом. Это действие нельзя отменить из Корзины.",
                        "Homebrew will uninstall this package. This cannot be undone through Trash.")).foregroundStyle(.orange)
                if !review.otherApps.isEmpty {
                    Text(tr("В этот пакет также входят", "Also included in this package") + " · " +
                         review.otherApps.joined(separator: ", ")).foregroundStyle(.orange)
                }
            } else {
                Text(tr("Пакет .app будет перенесён в Корзину. Отдельные службы и расширения могут остаться.",
                        "The .app bundle will go to Trash. Separate services and extensions may remain."))
            }
            Divider()
            Text(tr("Совпадения по ID программы", "Matches by app ID") + " · \(review.traces.count)").bold()
            if duplicate {
                Text(tr("Есть другая копия программы. Её данные сохранятся.", "Another copy exists. Data will be kept."))
            } else if !review.traces.isEmpty && review.evidence == nil {
                Text(tr("Принадлежность данных не подтверждена. Доступен только просмотр в Finder.",
                        "Data ownership could not be verified. You can only view these items in Finder."))
            } else {
                Text(tr("Отметь только ненужные данные. Они могут содержать настройки и документы. Выбранные объекты попадут в Корзину.",
                        "Select only data you no longer need. It may include settings and documents. Selected items go to Trash."))
                    .foregroundStyle(.secondary)
            }
            List(review.traces) { trace in
                HStack {
                    Toggle(trace.url.path, isOn: Binding(get: { selected.contains(trace.id) }, set: {
                        if $0 { selected.insert(trace.id) } else { selected.remove(trace.id) }
                    })).disabled(duplicate || review.evidence?.known(trace) != true)
                    Spacer()
                    Button("Finder") { if trace.unchanged() { reveal(trace.url) } }
                }
            }
            HStack {
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                Button(role: .destructive) {
                    let ids = duplicate ? Set<String>() : selected
                    dismiss()
                    model.packages.remove(review, selected: ids, model: model)
                } label: {
                    Text(review.owner == nil ? tr("В Корзину", "Move to Trash") : tr("Удалить через Homebrew", "Uninstall via Homebrew"))
                }.disabled(model.installing || model.packages.checking)
            }
        }.padding(20).frame(width: 600, height: 500)
    }
}
