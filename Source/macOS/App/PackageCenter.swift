import SwiftUI

struct PackagePlan: Identifiable {
    let id = UUID()
    let action: BrewAction
    let items: [BrewPackage]
    let receipts: [BrewPackage: BrewReceipt]
    var targets: [BrewPackage: BrewUpdate] = [:]
}

struct PackageRemoval: Identifiable {
    let app: ApplicationInfo
    let traces: [PackageTrace]
    let evidence: PackageEvidence?
    let duplicate: Bool
    let owner: BrewPackage?
    let receipt: BrewReceipt?
    let otherApps: [String]
    var id: String { app.id }
}

@MainActor @Observable
final class PackageCenter {
    private static let favoriteKey = "store.favoriteIDs"
    private static let ignoredKey = "store.ignoredUpdates"
    var favorites = Set(AppPreferences.standard.stringArray(forKey: favoriteKey) ?? []) {
        didSet { AppPreferences.standard.set(favorites.sorted(), forKey: Self.favoriteKey) }
    }
    var ignored = Set(AppPreferences.standard.stringArray(forKey: ignoredKey) ?? []) {
        didSet { AppPreferences.standard.set(ignored.sorted(), forKey: Self.ignoredKey) }
    }
    private(set) var inventory: [BrewPackage: BrewReceipt] = [:]
    private(set) var receipts: [BrewPackage: String] = [:]
    var apps: [ApplicationInfo] = []
    private var byName: [String: URL] = [:]
    private var owners: [String: BrewPackage] = [:]
    var updates: [BrewUpdate] = []
    var checked: Date?
    var checking = false
    var setupJob: Task<Void, Never>?
    var shifrusSaved = false
    var pending: PackagePlan?
    var removing: PackageRemoval?
    var progress = ""
    var stopAfterCurrent = false
    var selectedUpdates = Set<String>()
    var showIgnored = false
    var section = 0
    var query = ""
    var focusSearch = UUID()

    func reload(_ urls: [URL]) {
        apps = urls.map(ApplicationInfo.init)
        byName = Dictionary(urls.map { ($0.lastPathComponent.lowercased(), $0) }, uniquingKeysWith: { first, _ in first })
        inventory = Homebrew.inventory()
        receipts = inventory.mapValues(\.version)
        var associations = [String: BrewPackage]()
        for app in apps { associations[app.id] = resolveOwner(app) }
        owners = associations
        updates.removeAll { receipts[$0.package] == nil }
        selectedUpdates.formIntersection(updates.map(\.id))
    }

    func location(_ product: Product) -> URL? {
        // Firefox and the ESR channel install to the same filename.
        if product.token == "firefox@esr" && receipts[BrewPackage(product)] == nil { return nil }
        if product.token == "firefox" && receipts[BrewPackage(product)] == nil &&
            receipts.keys.contains(where: { $0.token == "firefox@esr" }) { return nil }
        return byName[product.app.lowercased()]
    }

    func present(_ product: Product) -> Bool {
        receipts[BrewPackage(product)] != nil || location(product) != nil
    }

    func owner(_ app: ApplicationInfo) -> BrewPackage? { owners[app.id] }

    private func resolveOwner(_ app: ApplicationInfo) -> BrewPackage? {
        let matches = associated(with: app)
        return matches.count == 1 ? matches.first : nil
    }

    private func associated(with app: ApplicationInfo) -> [BrewPackage] {
        inventory.filter { item, receipt in
            if receipt.unsafeLinks, item.product?.app.lowercased() == app.url.lastPathComponent.lowercased() { return true }
            if !receipt.appPaths.isEmpty { return receipt.appPaths.contains(app.id) }
            // Package installers may leave no symlink in Caskroom.
            guard let product = item.product, product.installer,
                  app.url.deletingLastPathComponent().path == AppInventory.machineRoot.path else { return false }
            return product.app.lowercased() == app.url.lastPathComponent.lowercased()
        }.keys.map { $0 }
    }

    func canManage(_ item: BrewPackage) -> Bool {
        guard let receipt = inventory[item], !receipt.unsafeLinks else { return false }
        let owned = apps.filter { owner($0) == item }
        return !owned.contains(where: \.protected) &&
            receipt.appPaths.allSatisfy { path in owned.contains(where: { $0.id == path }) }
    }

    func canRemove(_ app: ApplicationInfo) -> Bool {
        guard !app.protected else { return false }
        if let source = owner(app) { return canManage(source) }
        return associated(with: app).isEmpty
    }

    func check(_ model: Workspace) {
        guard !model.installing, !checking else { return }
        checking = true
        selectedUpdates = []
        Task {
            defer { checking = false }
            do {
                let found = try await Task.detached { try Homebrew.updates() }.value
                model.refresh()
                updates = found
                checked = Date()
                model.log(tr("Обновления Homebrew", "Homebrew updates") + " · \(found.count)")
            } catch {
                model.report(error.localizedDescription)
            }
        }
    }

    func recordComponents(_ tokens: [String], before: [BrewPackage: String], model: Workspace) {
        let after = Homebrew.receipts()
        for component in RuntimeComponent.all where tokens.contains(component.token) {
            guard let change = PackageEvent.component(component.token, name: component.name,
                                                      before: before, after: after) else { continue }
            model.log("✓ " + change.name + " · " + change.summary, package: change)
        }
    }

    func installSelection(_ model: Workspace) {
        guard !model.installing, !checking, Homebrew.executable != nil else { return }
        model.refresh()
        let items = model.missing.map(BrewPackage.init)
        guard !items.isEmpty else { return }
        model.page = .store
        pending = PackagePlan(action: .install, items: items, receipts: [:])
    }

    func planUpdates() {
        let selection = updates.filter { selectedUpdates.contains($0.id) && !ignored.contains($0.id) }
        guard !selection.isEmpty else { return }
        pending = PackagePlan(action: .upgrade, items: selection.map(\.package), receipts: inventory,
                              targets: Dictionary(uniqueKeysWithValues: selection.map { ($0.package, $0) }))
    }

    func start(_ plan: PackagePlan, items: [BrewPackage], model: Workspace) {
        let action = plan.action
        guard !model.installing, !checking, !items.isEmpty else { return }
        model.installing = true
        model.installOutput = ""
        stopAfterCurrent = false
        Task {
            if action == .upgrade {
                progress = tr("Проверить обновления", "Check for updates")
                do {
                    // Recheck the reviewed versions and pins without refreshing Homebrew.
                    let current = try await Task.detached { try Homebrew.updates(refresh: false) }.value
                    guard items.allSatisfy({ item in
                        guard let approved = plan.targets[item] else { return false }
                        return current.contains(approved)
                    }) else {
                        updates = current
                        selectedUpdates = []
                        checked = Date()
                        throw Homebrew.Failure(message: tr("Список обновлений изменился. Проверь версии заново.",
                                                            "The update list changed. Review the versions again."))
                    }
                } catch {
                    model.installing = false
                    progress = ""
                    model.refresh()
                    model.report(error.localizedDescription)
                    return
                }
            }
            var successes = 0, failures = 0
            for (index, item) in items.enumerated() {
                if stopAfterCurrent { break }
                progress = "\(index + 1)/\(items.count) · \(item.name)"
                let command = (["brew"] + action.arguments(item)).joined(separator: " ")
                model.log(command)
                do {
                    model.refresh()
                    let before = plan.receipts[item]
                    let oldPaths = Set(apps.map(\.id))
                    let previouslyOwned = apps.filter { owner($0) == item }
                    if action == .install, let product = item.product, present(product) {
                        throw Homebrew.Failure(message: tr("Состав программ изменился. Обнови список.", "Installed packages changed. Refresh first."))
                    }
                    if action != .install && (!canManage(item) || (action == .uninstall && !previouslyOwned.isEmpty) ||
                        previouslyOwned.contains(where: { running($0) || !$0.unchanged() })) {
                        throw Homebrew.Failure(message: tr("Закрой программу и обнови список.", "Quit the app and refresh the list."))
                    }
                    let (code, text) = try await Task.detached { try Homebrew.perform(action, item, expected: before) }.value
                    model.installOutput += "\n\(command)\n\(text)"
                    model.installOutput = String(model.installOutput.suffix(65536))
                    guard code == 0 else { throw Homebrew.Failure(message: "Homebrew (\(code))") }
                    model.refresh()
                    let after = inventory[item]
                    guard (action == .uninstall ? after == nil && Homebrew.uninstalled(item) : after != nil),
                          action != .upgrade || (before?.version != after?.version && after?.version == plan.targets[item]?.latest) else {
                        throw Homebrew.Failure(message: tr("Не удалось подтвердить результат.", "Could not verify the result."))
                    }
                    successes += 1
                    let owned = apps.filter { owner($0) == item && (action != .install || !oldPaths.contains($0.id)) }
                    let change = PackageEvent(action, name: item.name, package: item,
                                              bundleID: owned.count == 1 ? owned.first?.bundleID : nil,
                                              previous: before?.version, version: after?.version)
                    model.log("✓ " + item.name + " · " + (before?.version ?? "—") + " → " + (after?.version ?? "—"), package: change)
                    updates.removeAll { $0.id == item.id }
                    selectedUpdates.remove(item.id)
                } catch {
                    failures += 1
                    model.log("× " + item.name + " · " + error.localizedDescription)
                }
            }
            progress = ""
            model.installing = false
            model.refresh()
            let counts = tr("Готово", "Completed") + " · \(successes)/\(items.count)"
            let detail = failures > 0 ? "\n" + tr("Ошибок", "Errors") + " · \(failures). " +
                tr("См. журнал. Если нужны права администратора, запусти команду оттуда в Терминале.",
                   "See Activity. If administrator rights are needed, run the command shown there in Terminal.") : ""
            let stopped = stopAfterCurrent && successes + failures < items.count
            model.report(counts + detail + (stopped ? "\n" + tr("Очередь остановлена.", "Queue stopped.") : ""))
        }
    }

    func review(_ app: ApplicationInfo, model: Workspace) {
        guard !checking, !model.installing, canRemove(app), app.unchanged() else { return }
        let item = owner(app)
        let receipt = item.flatMap { inventory[$0] }
        let others = apps.filter { item != nil && $0.id != app.id && owner($0) == item }
        let duplicate = anotherCopy(of: app, exceptOriginal: true)
        checking = true
        Task {
            defer { checking = false }
            let (traces, evidence) = await Task.detached {
                let traces = app.bundleID.map { PackageTrace.review($0) } ?? []
                let proof = duplicate ? nil : PackageEvidence(app: app, item: item, traces: traces)
                return (traces, proof)
            }.value
            guard model.page == .apps, app.unchanged(), !model.installing else { return }
            removing = PackageRemoval(app: app, traces: traces, evidence: evidence, duplicate: duplicate,
                                      owner: item, receipt: receipt, otherApps: others.map(\.name))
        }
    }

    private func running(_ app: ApplicationInfo) -> Bool {
        NSWorkspace.shared.runningApplications.contains {
            app.matches(identifier: $0.bundleIdentifier, bundle: $0.bundleURL, executable: $0.executableURL)
        }
    }

    private func anotherCopy(of app: ApplicationInfo, exceptOriginal: Bool) -> Bool {
        guard let id = app.bundleID else { return true }
        // Launch Services also sees apps outside the standard Applications folders.
        return app.hasCopy(in: apps, registered: NSWorkspace.shared.urlsForApplications(withBundleIdentifier: id),
                           exceptOriginal: exceptOriginal)
    }

    private func absent(_ proof: PackageEvidence) -> Bool {
        proof.removed && !running(proof.app) && !anotherCopy(of: proof.app, exceptOriginal: false)
    }

    func remove(_ review: PackageRemoval, selected: Set<String>, model: Workspace) {
        let app = review.app
        guard !checking, !model.installing, app.unchanged(), !running(app), let id = app.bundleID else {
            model.report(tr("Закрой программу и обнови список.", "Quit the app and refresh the list."))
            return
        }
        let traces = review.traces.filter { selected.contains($0.id) }
        guard traces.count == selected.count,
              traces.allSatisfy({ review.evidence?.known($0) == true && $0.unchanged() }) else {
            model.report(tr("Список данных изменился. Проверь заново.", "Data changed. Review again."))
            return
        }
        model.refresh()
        guard canRemove(app), owner(app) == review.owner else {
            model.report(tr("Источник программы изменился.", "The app's source changed."))
            return
        }
        model.installing = true
        progress = app.name
        Task {
            defer {
                model.installing = false
                progress = ""
                model.refresh()
            }
            do {
                guard app.unchanged(), !running(app) else { throw CocoaError(.fileWriteNoPermission) }
                if let item = review.owner {
                    guard review.receipt == inventory[item], canManage(item),
                          !apps.contains(where: { owner($0) == item && (running($0) || !$0.unchanged()) }) else {
                        throw Homebrew.Failure(message: tr("Закрой программу и обнови список.", "Quit the app and refresh the list."))
                    }
                    let (status, text) = try await Task.detached {
                        try Homebrew.perform(.uninstall, item, expected: review.receipt)
                    }.value
                    model.installOutput = text
                    guard status == 0 else { throw Homebrew.Failure(message: "Homebrew (\(status))") }
                    guard Homebrew.uninstalled(item), review.receipt?.appPaths.allSatisfy({
                        PackageStamp.missing(URL(fileURLWithPath: $0))
                    }) == true else {
                        throw Homebrew.Failure(message: tr("Не удалось подтвердить результат.", "Could not verify the result."))
                    }
                } else {
                    try app.moveToTrash()
                }
                guard PackageStamp.missing(app.url) else {
                    throw Homebrew.Failure(message: tr("Программа осталась на месте.", "App still exists."))
                }
                model.refresh()
                let shared = anotherCopy(of: app, exceptOriginal: false)
                let proof = shared || running(app) ? nil : review.evidence
                let event = PackageEvent(.uninstall, name: app.name, package: review.owner, bundleID: id,
                                         previous: review.receipt?.version ?? app.version, version: nil, evidence: proof)
                model.log(tr("Программа удалена", "App removed") + " · " + app.name, package: event)
                let moved = proof.map { trash(traces, proof: $0, model: model) } ?? 0
                let remaining = PackageTrace.review(id)
                let summary = tr("Программа удалена. В Корзину перенесено данных", "App removed. Data items moved to Trash")
                    + " · \(moved)/\(traces.count)\n" + tr("Осталось совпадений", "Remaining matches") + " · \(remaining.count)"
                model.report(summary + (shared ? "\n" + tr("Найдена другая копия. Данные сохранены.",
                    "Another copy exists. Data preserved.") : ""))
            } catch { model.report(app.name + " · " + error.localizedDescription) }
        }
    }

    private func trash(_ traces: [PackageTrace], proof: PackageEvidence, model: Workspace) -> Int {
        var moved = 0
        for trace in traces {
            guard absent(proof) else { break }
            do {
                try trace.moveToTrash(for: proof) { absent(proof) }
                moved += 1
                model.log(tr("В Корзине", "Trashed") + " · " + trace.url.path)
            } catch { model.log(trace.id + " · " + error.localizedDescription) }
        }
        return moved
    }

    func recheck(_ record: ActivityRecord, model: Workspace) async -> PackageDataReview? {
        guard let event = record.package, event.action == .uninstall, let bundle = event.bundleID,
              PackageTrace.accepts(bundle) else { return nil }
        model.refresh()
        let current = PackageEvent.latestRemoval(record.id, in: model.events)
        let proof = current.flatMap { absent($0) ? $0 : nil }
        return await Task.detached {
            let traces = PackageTrace.review(bundle)
            let permitted = Set(traces.filter { proof?.matches($0) == true }.map(\.id))
            return PackageDataReview(record: record.id, traces: traces, permitted: permitted)
        }.value
    }

    func clean(_ review: PackageDataReview, selected: Set<String>, model: Workspace) {
        guard !selected.isEmpty, !model.installing, !checking else { return }
        model.refresh()
        let chosen = review.traces.filter { selected.contains($0.id) }
        guard let proof = PackageEvent.latestRemoval(review.record, in: model.events), absent(proof),
              selected.isSubset(of: review.permitted), chosen.count == selected.count else {
            model.report(tr("Список данных изменился. Проверь заново.", "Data changed. Review again."))
            return
        }
        let moved = trash(chosen, proof: proof, model: model)
        model.report(tr("В Корзине", "Trashed") + " · \(moved)/\(chosen.count)")
    }
}

struct PackageDataReview: Sendable {
    let record: UUID
    let traces: [PackageTrace]
    let permitted: Set<String>
}
