import SwiftUI

struct PackageCachePlan: Identifiable {
    let id = UUID()
    let items: [BrewPackage]
}

struct PackageCacheView: View {
    let model: Workspace
    let plan: PackageCachePlan
    @Environment(\.dismiss) private var dismiss
    @ViewState private var results = [String: PackageCacheResult]()
    @ViewState private var failures = [String: String]()
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var stopping = false
    @ViewState private var activeID: String?
    @ViewState private var status = ""
    @ViewState private var exported: URL?
    @ViewState private var exportID: UUID?

    private var ready: [PackageCacheResult] { plan.items.compactMap { results[$0.id] } }
    private var unavailable: Bool { model.installing || model.packages.checking }
    private var title: String { tr("Загрузить в кэш", "Cache downloads") }
    private var copyLabel: String { tr("Скопировать в новую папку…", "Copy to new folder…") }

    var body: some View {
        VStack(alignment: .leading, spacing: 11) {
            Text(title + " · \(plan.items.count)").font(.title2.bold())
            Text(tr("Homebrew загрузит файлы для этого Mac без установки. Может потребоваться несколько ГБ. Формулы загружаются с зависимостями, cask — без них. При установке могут понадобиться интернет и действия в установщике.",
                    "Homebrew downloads files for this Mac without installing them. Allow several GB of space. Dependencies are fetched for formulae only. Installing may still require internet access and installer prompts."))
                .fixedSize(horizontal: false, vertical: true)
            List(plan.items) { item in row(item) }
                .listStyle(.inset)
            if let exported {
                Button(tr("Показать в Finder", "Reveal in Finder") + " · " + exported.lastPathComponent) {
                    reveal(exported)
                }.lineLimit(1)
            }
            if !results.isEmpty {
                details
            }
            if !status.isEmpty {
                HStack {
                    if job != nil { ProgressView().controlSize(.small) }
                    Text(status).lineLimit(3).textSelection(.enabled).help(status)
                }
            }
            HStack {
                if job != nil {
                    Spacer()
                    Button(tr("Остановить", "Stop")) {
                        stopping = true
                        status = tr("Останавливаем…", "Stopping…")
                        job?.cancel()
                    }.disabled(stopping).keyboardShortcut(.cancelAction)
                } else {
                    Button(status.isEmpty ? tr("Отмена", "Cancel") : tr("Готово", "Done")) {
                        dismiss()
                    }.keyboardShortcut(.cancelAction)
                    Spacer()
                    if !results.isEmpty {
                        Button(copyLabel) { chooseFolder() }
                            .disabled(unavailable || (try? PackageCache.files(ready)) == nil)
                    }
                    Button(title) { download() }
                        .buttonStyle(.borderedProminent)
                        .disabled(unavailable || plan.items.isEmpty || Homebrew.executable == nil)
                }
            }
        }
        .padding(20).frame(width: 660, height: 565)
        .interactiveDismissDisabled(job != nil)
        .onDisappear { job?.cancel() }
    }

    private func row(_ item: BrewPackage) -> some View {
        HStack {
            VStack(alignment: .leading, spacing: 3) {
                Text(item.name).bold()
                if let arguments = try? PackageCache.arguments(item) {
                    Text("brew " + arguments.joined(separator: " "))
                        .font(.system(.caption, design: .monospaced)).textSelection(.enabled)
                }
                if let failure = failures[item.id] {
                    Text(failure).foregroundStyle(.red).font(.caption).lineLimit(3)
                        .textSelection(.enabled).help(failure)
                }
            }
            Spacer()
            if activeID == item.id {
                ProgressView().controlSize(.small)
            } else if let result = results[item.id] {
                Image(systemName: "checkmark.circle.fill").foregroundStyle(.green)
                Button(tr("Показать в Finder", "Reveal in Finder")) {
                    guard result.files.allSatisfy(\.unchanged) else {
                        status = PackageCache.invalid.localizedDescription
                        results.removeValue(forKey: item.id)
                        return
                    }
                    NSWorkspace.shared.activateFileViewerSelecting(result.files.map(\.url))
                }.buttonStyle(.borderless)
            }
        }.padding(.vertical, 3)
    }

    @ViewBuilder private var details: some View {
        if let files = try? PackageCache.files(ready) {
            let size = files.reduce(Int64(0)) { $0 + min(Int64.max - $0, $1.stamp.bytes) }
            Text(tr("Файлов", "Files") + " · \(files.count) · " + bytes(size)).bold()
            Text(tr("В копию попадут только найденные файлы. Набор зависимостей может быть неполным. Исходные имена указаны в Packages.json, контрольные суммы — в SHA256SUMS.",
                    "Only detected files are copied. Some dependencies may be missing. See Packages.json for original filenames and SHA256SUMS for checksums."))
                .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        } else {
            Text(PackageCache.invalid.localizedDescription).foregroundStyle(.red)
        }
    }

    private func finish() {
        model.installing = false
        model.packages.progress = ""
        activeID = nil
        exportID = nil
        stopping = false
        job = nil
    }

    private func download() {
        guard !unavailable, job == nil else { return }
        results.removeAll()
        failures.removeAll()
        exported = nil
        model.installing = true
        job = Task {
            defer { finish() }
            for (index, item) in plan.items.enumerated() {
                if Task.isCancelled { break }
                activeID = item.id
                status = "\(index + 1)/\(plan.items.count) · \(item.name)"
                model.packages.progress = title + " · " + status
                do { results[item.id] = try await PackageCache.fetch(item) }
                catch {
                    if Task.isCancelled { break }
                    failures[item.id] = error.localizedDescription
                }
            }
            status = (Task.isCancelled ? tr("Остановлено", "Stopped") : tr("Готово", "Completed"))
                + " · \(results.count)/\(plan.items.count)"
            if !failures.isEmpty { status += " · " + tr("Ошибок", "Errors") + " · \(failures.count)" }
            model.log(title + " · " + status)
        }
    }

    private func chooseFolder() {
        let picker = NSOpenPanel()
        picker.message = copyLabel
        picker.canChooseFiles = false
        picker.canChooseDirectories = true
        picker.canCreateDirectories = false
        picker.allowsMultipleSelection = false
        guard picker.runModal() == .OK, let parent = picker.url, !unavailable, job == nil else { return }
        let snapshot = ready
        let id = UUID()
        exportID = id
        exported = nil
        status = copyLabel
        model.installing = true
        model.packages.progress = status
        job = Task {
            defer { finish() }
            let worker = Task.detached(priority: .utility) {
                try PackageCacheExport.write(snapshot, into: parent, identifier: id) { index, count in
                    Task { @MainActor in
                        guard exportID == id, !stopping else { return }
                        status = copyLabel + " · \(index)/\(count)"
                    }
                }
            }
            do {
                exported = try await withTaskCancellationHandler {
                    try await worker.value
                } onCancel: { worker.cancel() }
                status = tr("Готово", "Done") + " · SHA256SUMS"
                model.log(title + " · " + status)
            } catch is CancellationError {
                status = tr("Остановлено", "Stopped")
            } catch {
                status = error.localizedDescription
            }
        }
    }
}
