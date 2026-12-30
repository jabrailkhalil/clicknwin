import SwiftUI

@MainActor
extension WindowsStore.Entry {
    /// Navigation only. A recommendation never installs software, starts a
    /// download or changes a system preference.
    var destination: WindowsDestination? {
        if let item = product ?? alternative { return .store(item.windows ?? item.id) }
        guard let native else { return nil }
        switch native {
        case .shifrus: return .page(.store)
        case .home: return .page(.home)
        case .search, .quickLook: return .page(.file)
        case .light: return .tool(.light)
        case .ocr: return .tool(.ocr)
        case .startup: return .page(.startup)
        case .storage: return .page(.board)
        case .applications: return .page(.apps)
        case .clipboard: return .tool(.history)
        case .device: return .report(.overview)
        case .graphics: return .report(.graphics)
        case .locks: return .tool(.locks)
        case .tools: return .page(.tools)
        case .context: return .page(.context)
        case .desktop: return .tool(.desktop)
        case .player: return .page(.player)
        case .media: return .tool(.media)
        case .appearance: return .page(.appearance)
        case .cleanup: return .page(.clean)
        }
    }

    var macTitle: String {
        if let item = product ?? alternative { return item.name }
        if native == .quickLook { return "Quick Look" }
        if native == .ocr, #available(macOS 14.4, *) {
            return "OCR · " + tr("Перевести", "Translate")
        }
        return destination?.title ?? tr("Нет соответствия", "No match")
    }
}

struct WindowsStoreView: View {
    let model: Workspace
    @ViewState var query: String
    @ViewState private var filter = 0
    @Environment(\.dismiss) private var dismiss
    @FocusState private var focused: Bool

    private var visible: [WindowsStore.Entry] {
        WindowsStore.all.filter { entry in
            guard entry.matchesQuery(query) else { return false }
            switch filter {
            case 1: return entry.product != nil
            case 2: return entry.native != nil
            case 3: return entry.alternative != nil
            case 4: return !entry.available
            default: return true
            }
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(tr("Каталог Windows", "Windows catalog")).font(.title2.bold())
                Spacer()
                Text("\(visible.count) / \(WindowsStore.all.count)").monospacedDigit().foregroundStyle(.secondary)
            }
            Text(tr("Можно отметить совпадающие программы для Store. Встроенные инструменты и другие программы решают похожие задачи. Замены нужно выбирать отдельно.",
                    "Select matching apps for Store. Built-in tools and other apps perform related tasks. Choose alternatives separately."))
                .foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            TextField(tr("Программа, назначение или ID", "App, use or ID"), text: $query)
                .textFieldStyle(.roundedBorder).focused($focused)
            ShifrusExportNotice(model: model)
            Picker(tr("Фильтр", "Filter"), selection: $filter) {
                Text(tr("Все", "All")).tag(0)
                Text("Homebrew").tag(1)
                Text(tr("Встроено", "Built in")).tag(2)
                Text(tr("Другие программы", "Other apps")).tag(3)
                Text(tr("Нет соответствия", "No match")).tag(4)
            }.pickerStyle(.segmented).labelsHidden()
            List(visible) { entry in
                HStack(spacing: 10) {
                    if let product = entry.product {
                        Toggle(entry.name, isOn: Binding(get: { model.selection.contains(product.id) }, set: { on in
                            if on { model.selection.insert(product.id) } else { model.selection.remove(product.id) }
                        })).labelsHidden().frame(width: 18)
                            .disabled(product.restriction != nil && !model.selection.contains(product.id))
                    } else {
                        Image(systemName: entry.native != nil ? "square.grid.2x2" :
                                entry.alternative != nil ? "arrow.triangle.branch" : "minus.circle")
                            .frame(width: 18).foregroundStyle(.secondary)
                    }
                    VStack(alignment: .leading, spacing: 4) {
                        Text(entry.name).bold().lineLimit(1)
                        Text(entry.id).font(.caption).foregroundStyle(.secondary).lineLimit(1)
                    }.frame(maxWidth: .infinity, alignment: .leading).help(entry.name + "\n" + entry.id)
                    if entry.id == "app:shifrus" {
                        ShifrusButton(model: model)
                    } else if let destination = entry.destination {
                        VStack(alignment: .trailing, spacing: 4) {
                            Button(entry.macTitle) { dismiss(); destination.open(model) }
                                .buttonStyle(.link).lineLimit(1).help(entry.macTitle)
                            Text(entry.product?.restriction ?? (entry.product != nil ? "Homebrew" :
                                 entry.native != nil ? tr("Встроено", "Built in") : tr("Другая программа", "Alternative app")))
                                .font(.caption).foregroundStyle(.secondary)
                        }.frame(maxWidth: 305, alignment: .trailing)
                    } else {
                        Text(entry.macTitle).foregroundStyle(.secondary)
                    }
                }.padding(.vertical, 3)
            }
            HStack {
                Text(tr("Выбрано", "Selected") + " · \(model.selection.count)").foregroundStyle(.secondary)
                Spacer()
                Button(tr("Готово", "Done")) { dismiss() }.keyboardShortcut(.cancelAction)
            }
        }.padding(22).frame(width: 740, height: 535)
        .onAppear { focused = true }
    }
}
