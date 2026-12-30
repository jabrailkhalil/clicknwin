import SwiftUI

struct Store: View {
    @Bindable var model: Workspace
    @Environment(\.openWindow) private var openWindow
    @ViewState private var category: ProductGroup?
    @ViewState private var filter = 0
    @ViewState private var reviewing = false
    @ViewState private var comparing = false
    @ViewState private var cachePlan: PackageCachePlan?
    @FocusState private var focused: Bool
    private var packages: PackageCenter { model.packages }

    private var catalog: [Product] {
        let scope = packages.section == 0 ? Product.featured : Product.all
        return CatalogSearch.products(scope, packages.section == 0 ? "" : packages.query).filter { product in
            if let category, category != product.group { return false }
            switch filter {
            case 1: return product.restriction == nil && !packages.present(product)
            case 2: return packages.present(product)
            case 3: return packages.favorites.contains(product.id)
            case 4: return model.selection.contains(product.id)
            default: return true
            }
        }
    }

    var body: some View {
        @Bindable var center = packages
        HStack {
            Picker("Store", selection: $center.section) {
                Text(tr("Подборка", "Featured")).tag(0)
                Text(tr("Каталог", "Catalog") + " · \(Product.all.count)").tag(1)
                Text(tr("Обновления", "Updates") + (packages.updates.isEmpty ? "" : " · \(packages.updates.count)")).tag(2)
            }.labelsHidden().pickerStyle(.segmented).fixedSize()
            Spacer()
            Button { comparing = true } label: {
                ViewThatFits {
                    Text("Windows · \(WindowsStore.all.count)").fixedSize()
                    Image(systemName: "arrow.left.arrow.right")
                }
            }.help(tr("Каталог Windows", "Windows catalog"))
            Menu {
                Button(tr("Импорт…", "Import…")) { model.load() }.disabled(model.installing)
                Button(tr("Экспорт…", "Export…")) { model.save() }.disabled(model.selection.isEmpty)
                Divider()
                Button(tr("Выбрать установленные", "Select installed")) {
                    model.selection.formUnion(Product.all.filter(packages.present).map(\.id))
                }
                Button(tr("Снять все отметки", "Clear selection")) { model.selection.removeAll() }
            } label: { Label(tr("Список", "App list"), systemImage: "list.bullet") }.fixedSize()
            Button { model.refresh() } label: { Image(systemName: "arrow.clockwise") }
                .help(tr("Проверить установленные", "Check installed apps")).keyboardShortcut(KeyEquivalent(Character(UnicodeScalar(NSF5FunctionKey)!)), modifiers: [])
        }
        .onChange(of: packages.section) {
            filter = 0
            category = nil
        }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            if !model.installing && !packages.checking { model.refresh() }
        }
        .onChange(of: packages.focusSearch) {
            packages.section = 1
            focused = true
        }
        .onChange(of: packages.query) {
            // A result chosen from global search may be outside the current category.
            if Product.all.contains(where: { ($0.windows ?? $0.id) == packages.query }) {
                category = nil
                filter = 0
            }
        }
        .sheet(item: $center.pending) { plan in PackagePlanView(model: model, plan: plan) }
        .sheet(isPresented: $reviewing) { SelectionReview(model: model) }
        .sheet(isPresented: $comparing) {
            WindowsStoreView(model: model, query: packages.section == 1 ? packages.query : "")
        }
        .sheet(item: $cachePlan) { plan in PackageCacheView(model: model, plan: plan) }

        if Homebrew.executable == nil || packages.setupJob != nil {
            BrewSetupView(model: model)
        }
        if packages.section == 2 {
            PackageUpdates(model: model)
        } else {
            ShifrusExportNotice(model: model)
            let products = catalog
            if packages.section == 0 {
                HStack {
                    Label("cliknwin", systemImage: "sparkles").font(.headline)
                    Spacer()
                    Button(tr("Открыть Search", "Open Search")) { openWindow(id: "search") }
                    Button("OCR") { model.showTool(.ocr) }.help(Utility.ocr.title)
                    Button(Utility.light.title) { model.showTool(.light) }
                    ShifrusButton(model: model)
                    Menu("clickn.dev") {
                        Link("Softbeam ↗", destination: URL(string: "https://github.com/jabrailkhalil/Softbeam/releases")!)
                        Link("Click’n’Translate ↗", destination: URL(string: "https://github.com/jabrailkhalil/clickntranslate/releases")!)
                    }.fixedSize()
                }.panel()
            } else {
                HStack {
                    TextField(tr("Программа, назначение или ID", "App, use or ID"), text: $center.query)
                        .textFieldStyle(.roundedBorder).focused($focused)
                        .onExitCommand { packages.query = "" }
                    Picker(tr("Категория", "Category"), selection: $category) {
                        Text(tr("Все категории", "All categories")).tag(ProductGroup?.none)
                        ForEach(ProductGroup.allCases, id: \.self) { group in
                            Text(group.title).tag(Optional(group))
                        }
                    }.labelsHidden().frame(width: 155)
                    Picker(tr("Фильтр", "Filter"), selection: $filter) {
                        Text(tr("Все", "All")).tag(0)
                        Text(tr("Доступные", "Available")).tag(1)
                        Text(tr("Установлены", "Installed")).tag(2)
                        Text(tr("Избранное", "Favorites")).tag(3)
                        Text(tr("Выбранные", "Selected")).tag(4)
                    }.labelsHidden().frame(width: 135)
                    Text("\(products.count)").monospacedDigit().foregroundStyle(.secondary)
                }
                if filter == 3 {
                    Button(tr("Выбрать доступные", "Select available")) {
                        model.selection.formUnion(products.filter { $0.restriction == nil && !packages.present($0) }.map(\.id))
                    }
                }
            }

            ScrollView {
                if packages.section == 0 {
                    VStack(alignment: .leading, spacing: 8) {
                        Text(tr("Управление Mac", "Mac controls")).font(.headline)
                        grid(MacControl.allCases.compactMap { action in products.first { $0.control == action } })
                        Text(tr("Программы", "Applications")).font(.headline).padding(.top, 6)
                        grid(products.filter { $0.control == nil })
                    }
                } else {
                    grid(products)
                }
            }.overlay {
                if products.isEmpty {
                    VStack {
                        if let entry = WindowsStore.exact(packages.query), entry.id == "app:shifrus" {
                            ShifrusButton(model: model)
                        } else if let entry = WindowsStore.exact(packages.query), entry.product == nil {
                            Text(entry.name).font(.headline)
                            Text(tr("Для этой позиции Windows нет пакета в каталоге Mac.",
                                    "This Windows item has no mapping in the Mac catalog."))
                                .foregroundStyle(.secondary)
                            if let destination = entry.destination {
                                Button(tr("Аналог macOS", "macOS equivalent") + " · " + entry.macTitle) {
                                    destination.open(model)
                                }
                            }
                        }
                        Button(tr("Показать весь каталог", "Show full catalog")) {
                            category = nil
                            filter = 0
                            packages.query = ""
                        }
                    }
                }
            }
            if !model.installing {
                HStack {
                    Button(tr("Выбрано", "Selected") + " · \(model.selection.count)") { reviewing = true }
                        .disabled(model.selection.isEmpty)
                    Spacer()
                    Button(tr("Загрузить в кэш…", "Download to cache…")) {
                        cachePlan = PackageCachePlan(items: Product.selected(model.selection).map(BrewPackage.init))
                    }
                    .disabled(packages.checking || model.selection.isEmpty || Homebrew.executable == nil)
                    Button(tr("Установить", "Install") + " · \(model.missing.count)…") { model.install() }
                        .buttonStyle(.borderedProminent).controlSize(.large)
                        .disabled(packages.checking || model.missing.isEmpty || Homebrew.executable == nil)
                }
            }
        }
        if model.installing && cachePlan == nil {
            HStack {
                ProgressView().controlSize(.small)
                Text(packages.progress).lineLimit(1)
                Spacer()
                Button(tr("Остановить после текущей", "Stop after current")) { packages.stopAfterCurrent = true }
                    .disabled(packages.stopAfterCurrent)
            }
        }
    }

    private func grid(_ products: [Product]) -> some View {
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 287))], spacing: 10) {
            ForEach(products) { ProductTile(model: model, product: $0) }
        }.padding(2)
    }
}

private struct ProductTile: View {
    let model: Workspace
    let product: Product
    @ViewState private var details = false
    private var center: PackageCenter { model.packages }

    var body: some View {
        HStack(spacing: 8) {
            Toggle(product.name, isOn: Binding(get: { model.selection.contains(product.id) }, set: { on in
                if on { model.selection.insert(product.id) } else { model.selection.remove(product.id) }
            })).labelsHidden().disabled(product.restriction != nil && !model.selection.contains(product.id))
            if let name = product.artwork, Bundle.main.url(forResource: name, withExtension: "png") != nil {
                art(name).resizable().scaledToFit().frame(width: 26, height: 26)
            } else {
                Image(systemName: product.group.symbol).foregroundStyle(.blue).font(.title2).frame(width: 26)
            }
            VStack(alignment: .leading, spacing: 4) {
                Text(product.name).bold().lineLimit(1).help(product.name)
                if let restriction = product.restriction {
                    Label(restriction, systemImage: "exclamationmark.triangle").font(.caption).foregroundStyle(.orange)
                } else {
                    Text(product.control?.title ?? product.group.title).font(.caption).lineLimit(1).foregroundStyle(.secondary)
                }
            }
            Spacer(minLength: 0)
            if let url = center.location(product) {
                Button { NSWorkspace.shared.open(url) } label: {
                    Image(systemName: "play.circle.fill").foregroundStyle(.green)
                }.buttonStyle(.plain).help(tr("Открыть", "Open") + " · " + url.path)
            } else if center.present(product) {
                Image(systemName: "checkmark.circle.fill").foregroundStyle(.green)
            }
            Button {
                if !center.favorites.insert(product.id).inserted { center.favorites.remove(product.id) }
            } label: {
                Image(systemName: center.favorites.contains(product.id) ? "star.fill" : "star")
                    .foregroundStyle(center.favorites.contains(product.id) ? Color.orange : Color.secondary)
            }.buttonStyle(.plain).help(tr("Избранное", "Favorites"))
            Button { details = true } label: { Image(systemName: "info.circle") }
                .buttonStyle(.plain).help(tr("Источник и установка", "Source and installation"))
                .popover(isPresented: $details) {
                    VStack(alignment: .leading, spacing: 10) {
                        Text(product.name).font(.headline)
                        if let control = product.control { Text(control.title) }
                        Text("Homebrew · \(product.key)").textSelection(.enabled)
                        if let id = product.windows { Text("Windows · " + id).textSelection(.enabled) }
                        if let version = center.receipts[BrewPackage(product)] {
                            Text(tr("Установлено", "Installed") + " · \(version)")
                        }
                        if let url = center.location(product) {
                            Button(tr("Показать в Finder", "Reveal in Finder")) { reveal(url) }
                            if let app = center.apps.first(where: { $0.id == url.path && !$0.protected }) {
                                Button(tr("Добавить при входе", "Add at login") + "…") {
                                    details = false
                                    guard app.unchanged() else {
                                        model.report(tr("Состав программ изменился. Обнови список.", "Installed packages changed. Refresh first."))
                                        return
                                    }
                                    model.startupCandidate = url
                                    model.page = .startup
                                }.disabled(model.installing)
                            }
                        }
                        Text("brew install --\(product.source) \(product.token)").font(.system(.caption, design: .monospaced))
                            .textSelection(.enabled)
                        if product.installer {
                            Text(tr("Установщик может запросить права администратора в Терминале.",
                                    "The installer may require administrator privileges in Terminal."))
                        }
                        Link(tr("Описание пакета ↗", "Package details ↗"), destination: product.info)
                        if let website = product.developerSite {
                            Link(tr("Сайт разработчика ↗", "Developer website ↗"), destination: website)
                        }
                    }.padding().frame(width: 320, alignment: .leading)
                }
        }.panel()
    }
}

private struct SelectionReview: View {
    let model: Workspace
    @Environment(\.dismiss) private var dismiss
    var body: some View {
        VStack(alignment: .leading) {
            Text(tr("Список программ", "App list")).font(.headline)
            List(Product.selected(model.selection)) { product in
                HStack {
                    Text(product.name)
                    Spacer()
                    if model.packages.present(product) { Text(tr("Уже есть", "Installed")).foregroundStyle(.secondary) }
                    else if let restriction = product.restriction { Text(restriction).foregroundStyle(.orange) }
                    Button { model.selection.remove(product.id) } label: { Image(systemName: "minus.circle") }
                }
            }
            HStack {
                Button(tr("Снять все отметки", "Clear selection")) { model.selection.removeAll() }
                Spacer()
                Button(tr("Готово", "Done")) { dismiss() }.keyboardShortcut(.defaultAction)
            }
        }.padding().frame(width: 490, height: 420)
    }
}

func reveal(_ url: URL) {
    NSWorkspace.shared.activateFileViewerSelecting([url])
}
