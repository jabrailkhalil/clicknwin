import SwiftUI

struct Activity: View {
    let model: Workspace
    @ViewState private var query = ""
    @ViewState private var detail: ActivityRecord?
    @ViewState private var brew = false
    private var filtered: [ActivityRecord] {
        model.events.filter { query.isEmpty || $0.text.localizedCaseInsensitiveContains(query) }
    }
    var body: some View {
        HStack {
            TextField(tr("Фильтр", "Filter"), text: $query).textFieldStyle(.roundedBorder)
            Button("Homebrew") { brew = true }.disabled(model.installOutput.isEmpty)
            Button(tr("Экспорт…", "Export…")) {
                saveDocument(filtered.map(\.display).joined(separator: "\n"), as: "ClicknWin-Activity.txt", model: model)
            }.disabled(filtered.isEmpty)
            Button(tr("Очистить", "Clear")) {
                guard model.confirm(tr("Очистить журнал?", "Clear activity?"),
                                    "\(model.events.count)", tr("Очистить", "Clear")) else { return }
                model.events = []
                model.installOutput = ""
                model.saveEvents()
            }.disabled(model.events.isEmpty && model.installOutput.isEmpty)
        }
        if !model.journalError.isEmpty { Text(model.journalError).foregroundStyle(.orange) }
        List(filtered) { entry in
            HStack {
                VStack(alignment: .leading, spacing: 5) {
                    Text(entry.text).lineLimit(2)
                    Text(entry.time.formatted(date: .abbreviated, time: .standard)).font(.caption).foregroundStyle(.secondary)
                }
                Spacer()
                Button(tr("Подробнее", "Details")) { detail = entry }
            }.padding(.vertical, 4)
        }.listStyle(.inset)
            .overlay { if filtered.isEmpty { Text(tr("Нет записей", "No entries")).foregroundStyle(.secondary) } }
            .sheet(item: $detail) { report($0.display) }
            .sheet(isPresented: $brew) { report(model.installOutput) }
        Toggle(AppData.portable ? tr("Сохранять последние 120 действий в данных Portable", "Keep the last 120 actions in Portable data") :
                tr("Сохранять последние 120 действий на этом Mac", "Keep the last 120 actions on this Mac"),
               isOn: Binding(get: { model.storeEvents }, set: { keep in
                   if !keep && !model.events.isEmpty {
                       guard model.confirm(tr("Выключить сохранение журнала?", "Stop saving activity?"),
                                           tr("Сохранённые записи будут удалены с диска и останутся в окне до выхода.",
                                              "Saved entries will be removed from disk and remain in this window until quit."),
                                           tr("Выключить", "Turn off")) else { return }
                   }
                   model.storeEvents = keep
                   AppPreferences.standard.set(keep, forKey: "saveActivity")
                   model.saveEvents()
               }))
    }
    private func report(_ text: String) -> some View {
        VStack {
            ScrollView {
                Text(text).font(.system(.body, design: .monospaced)).textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
            }
            Button(tr("Закрыть", "Close")) { detail = nil; brew = false }.keyboardShortcut(.cancelAction)
        }.padding().frame(width: 625, height: 380)
    }
}
