import SwiftUI

struct PackageUpdates: View {
    let model: Workspace
    private var packages: PackageCenter { model.packages }

    var body: some View {
        @Bindable var center = packages
        let visible = packages.updates.filter { !packages.ignored.contains($0.id) }
        HStack {
            Button(tr("Проверить обновления", "Check for updates")) { packages.check(model) }
                .disabled(packages.checking || model.installing || Homebrew.executable == nil)
            if packages.checking { ProgressView().controlSize(.small) }
            else if let last = packages.checked { Text(last.formatted()).foregroundStyle(.secondary) }
            Spacer()
            Toggle(tr("Игнорируемые", "Ignored") + " · \(packages.ignored.count)", isOn: $center.showIgnored)
                .toggleStyle(.button)
        }
        if packages.showIgnored {
            List(packages.ignored.sorted(), id: \.self) { key in
                HStack {
                    Text(Product.indexed[key]?.name ?? key)
                    Spacer()
                    Button(tr("Вернуть", "Restore")) { packages.ignored.remove(key) }
                }
            }
        } else {
            List(visible) { update in
                HStack {
                    Toggle(update.package.name, isOn: Binding(get: { packages.selectedUpdates.contains(update.id) }, set: {
                        if $0 { packages.selectedUpdates.insert(update.id) } else { packages.selectedUpdates.remove(update.id) }
                    })).labelsHidden().disabled(!packages.canManage(update.package) || update.package.product?.restriction != nil)
                    VStack(alignment: .leading) {
                        Text(update.package.name).bold()
                        Text("\(update.id) · \(update.installed) → \(update.latest)").foregroundStyle(.secondary)
                        if let reason = update.package.product?.restriction { Text(reason).foregroundStyle(.orange) }
                    }
                    Spacer()
                    Button(tr("Игнорировать", "Ignore")) {
                        packages.ignored.insert(update.id)
                        packages.selectedUpdates.remove(update.id)
                    }
                }.padding(.vertical, 4)
            }.overlay {
                if visible.isEmpty && !packages.checking {
                    if Homebrew.executable == nil {
                        Link(tr("Установи Homebrew для проверки обновлений", "Get Homebrew to check for updates"),
                             destination: URL(string: "https://brew.sh")!)
                    } else {
                        Text(packages.checked == nil ? tr("Проверь установленные пакеты Homebrew.", "Check installed Homebrew packages.")
                            : tr("Нет доступных обновлений Homebrew.", "No Homebrew updates available."))
                            .foregroundStyle(.secondary)
                    }
                }
            }
            HStack {
                Button(tr("Выбрать все", "Select all")) {
                    packages.selectedUpdates = Set(visible.filter {
                        packages.canManage($0.package) && $0.package.product?.restriction == nil
                    }.map(\.id))
                }
                    .disabled(visible.isEmpty)
                Button(tr("Снять все отметки", "Clear selection")) { packages.selectedUpdates = [] }
                    .disabled(packages.selectedUpdates.isEmpty)
                Spacer()
                Button(tr("Обновить", "Update") + " · \(packages.selectedUpdates.count)…") { packages.planUpdates() }
                    .buttonStyle(.borderedProminent)
                    .disabled(packages.selectedUpdates.isEmpty || packages.checking || model.installing)
            }
        }
    }
}

struct PackagePlanView: View {
    let model: Workspace
    let plan: PackagePlan
    @Environment(\.dismiss) private var dismiss
    @ViewState private var excluded = Set<String>()

    private var selected: [BrewPackage] { plan.items.filter { !excluded.contains($0.id) } }
    private var conflict: Bool {
        let tokens = Set(selected.map(\.token)).union(model.packages.receipts.keys.map(\.token))
        return plan.action == .install && tokens.contains("firefox") && tokens.contains("firefox@esr")
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(plan.action.title + " · Homebrew").font(.title2.bold())
            if plan.action == .uninstall {
                Text(tr("Homebrew удалит пакет штатным способом. Это действие нельзя отменить из Корзины.",
                        "Homebrew will uninstall this package. This cannot be undone through Trash.")).foregroundStyle(.orange)
            } else {
                Text(tr("Сохрани работу. Homebrew может установить зависимости и закрыть приложения. Остановка очереди не откатит завершённые действия.",
                    "Save your work. Homebrew may install dependencies and quit apps. Stopping the queue does not undo completed steps."))
                    .foregroundStyle(.secondary)
            }
            List(plan.items) { item in
                HStack {
                    Toggle(item.name, isOn: Binding(get: { !excluded.contains(item.id) }, set: {
                        if $0 { excluded.remove(item.id) } else { excluded.insert(item.id) }
                    })).labelsHidden()
                    VStack(alignment: .leading) {
                        HStack {
                            Text(item.name).bold()
                            if let update = plan.targets[item] {
                                Text(update.installed + " → " + update.latest).foregroundStyle(.secondary)
                            } else if let receipt = plan.receipts[item] {
                                Text(receipt.version).foregroundStyle(.secondary)
                            }
                        }
                        Text((["brew"] + plan.action.arguments(item)).joined(separator: " "))
                            .font(.system(.caption, design: .monospaced)).textSelection(.enabled).foregroundStyle(.secondary)
                    }
                }.padding(.vertical, 4)
            }
            if conflict {
                Text(tr("Firefox и Firefox ESR используют один путь. Выбери одну редакцию.",
                        "Firefox and Firefox ESR share one path. Choose one edition.")).foregroundStyle(.orange)
            }
            if selected.contains(where: { $0.product?.installer == true }) {
                Text(tr("Некоторым установщикам нужны права администратора. Если Homebrew не сможет продолжить, выполни соответствующую команду в Терминале.",
                        "Some installers require administrator rights. If Homebrew cannot continue, run the relevant command in Terminal."))
                    .font(.callout)
            }
            HStack {
                Button(tr("Отмена", "Cancel")) { dismiss() }.keyboardShortcut(.cancelAction)
                Spacer()
                Button(plan.action.title + " · \(selected.count)") {
                    let items = selected
                    dismiss()
                    model.packages.start(plan, items: items, model: model)
                }.buttonStyle(.borderedProminent).disabled(selected.isEmpty || conflict || model.installing)
            }
        }.padding(20).frame(width: 580, height: 480)
    }
}
