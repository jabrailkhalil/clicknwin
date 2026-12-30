import SwiftUI
import UniformTypeIdentifiers

/// Keep undo per content type while moving between tools, including while
/// Launch Services is waiting for its own system confirmation.
@MainActor @Observable
final class DefaultApplicationSession {
    @MainActor
    struct Registry {
        var current: (UTType) -> URL?
        var candidates: (UTType) -> [URL]
        var set: (URL, UTType) async throws -> Void
        static var system: Self {
            Self(current: { NSWorkspace.shared.urlForApplication(toOpen: $0) },
                 candidates: { NSWorkspace.shared.urlsForApplications(toOpen: $0) },
                 set: { try await NSWorkspace.shared.setDefaultApplication(at: $0, toOpen: $1) })
        }
    }

    var content = UTType.pdf
    private(set) var current: URL?
    private(set) var candidates: [URL] = []
    private(set) var busy = false
    private var history: [String: URL] = [:]
    private let registry: Registry
    var previous: URL? { history[content.identifier] }
    private let preferences: AppPreferences?
    private static let hiddenKey = "openWith.hiddenApplications"
    private(set) var hidden: Set<String>

    init(registry: Registry = .system, preferences: AppPreferences? = .standard) {
        self.registry = registry
        self.preferences = preferences
        hidden = Set(preferences?.stringArray(forKey: Self.hiddenKey) ?? [])
    }

    func hiddenInMenu(_ app: URL) -> Bool { hidden.contains(app.standardizedFileURL.path) }

    func toggleMenu(_ app: URL) {
        guard app.isFileURL, candidates.contains(app), !busy else { return }
        let path = app.standardizedFileURL.path
        if !hidden.insert(path).inserted { hidden.remove(path) }
        preferences?.set(hidden.sorted(), forKey: Self.hiddenKey)
    }

    func showAll() {
        hidden = []
        preferences?.removeObject(forKey: Self.hiddenKey)
    }

    func refresh() {
        guard !busy else { return }
        current = registry.current(content)
        var apps = Set(registry.candidates(content))
        if let current { apps.insert(current) }
        candidates = apps.sorted { a, b in
            if (a == current) != (b == current) { return a == current }
            return a.lastPathComponent.localizedStandardCompare(b.lastPathComponent) == .orderedAscending
        }
    }

    func change(_ type: UTType, from before: URL?, to app: URL) async throws {
        guard !busy, type == content, app != before, registry.candidates(type).contains(app),
              registry.current(type) == before else {
            refresh()
            throw ToolError(tr("Настройки изменились. Обнови данные.", "Settings changed. Refresh first."))
        }
        busy = true
        defer { busy = false; refresh() }
        try await registry.set(app, type)
        history[type.identifier] = before
        guard registry.current(type) == app else {
            throw ToolError(tr("Не удалось подтвердить результат.", "Could not verify the result."))
        }
    }
}

struct DefaultApps: View {
    let model: Workspace
    private let common: [UTType] = [.pdf, .plainText, .html, .commaSeparatedText, .json,
                                     .jpeg, .png, .heic, .mp3, .mpeg4Movie, .quickTimeMovie, .zip]
    var body: some View {
        @Bindable var session = model.defaultApps
        let content = session.content
        let current = session.current
        let candidates = session.candidates
        let busy = session.busy
        HStack {
            Picker(tr("Тип файла", "File type"), selection: $session.content) {
                ForEach(common.contains(content) ? common : common + [content], id: \.identifier) { type in
                    Text((type.localizedDescription ?? type.identifier) + " · " +
                         (type.preferredFilenameExtension ?? type.identifier)).tag(type)
                }
            }
            Button(tr("По файлу…", "From file…")) {
                guard let url = chooseFiles().first else { return }
                guard let type = try? url.resourceValues(forKeys: [.contentTypeKey]).contentType,
                      !type.isDynamic, !type.conforms(to: .executable), !type.conforms(to: .applicationBundle),
                      type.conforms(to: .data), type != .data, type.preferredFilenameExtension != nil else {
                    model.report(tr("Выбери документ с известным типом файла.", "Choose a document with a known file type."))
                    return
                }
                session.content = type
            }
            Button { session.refresh() } label: { Image(systemName: "arrow.clockwise") }
        }.disabled(busy)
        HStack {
            Text(content.identifier).foregroundStyle(.secondary).textSelection(.enabled)
            Spacer()
            if !session.hidden.isEmpty {
                Button(tr("Показать все в меню", "Show all in menu") + " · \(session.hidden.count)") { session.showAll() }
            }
            if let value = session.previous, candidates.contains(value), value != current {
                Button(tr("Вернуть", "Restore") + " · " + value.deletingPathExtension().lastPathComponent) {
                    set(value)
                }.disabled(busy)
            }
            if busy { ProgressView().controlSize(.small) }
        }
        List(candidates, id: \.self) { url in
            HStack(spacing: 12) {
                Image(nsImage: NSWorkspace.shared.icon(forFile: url.path)).resizable().frame(width: 34, height: 34)
                VStack(alignment: .leading) {
                    Text(url.deletingPathExtension().lastPathComponent).bold()
                    Text(url.path).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                }
                Spacer()
                let hidden = session.hiddenInMenu(url)
                Button { session.toggleMenu(url) } label: { Image(systemName: hidden ? "eye.slash" : "eye") }
                    .help(hidden ? tr("Показать в меню", "Show in menu") : tr("Скрыть в меню", "Hide in menu"))
                    .disabled(busy)
                if url == current {
                    Label(tr("По умолчанию", "Default"), systemImage: "checkmark.circle.fill").foregroundStyle(.green)
                } else {
                    Button(tr("Назначить…", "Set default…")) { set(url) }.disabled(busy)
                }
            }.padding(.vertical, 4)
        }.listStyle(.inset)
            .overlay { if candidates.isEmpty { Text(tr("Нет совпадений", "No matches")).foregroundStyle(.secondary) } }
            .onAppear { session.refresh() }
            .onChange(of: content) { session.refresh() }
        Text(tr("Значок глаза управляет списком «Открыть в…» для всех типов в Click’n’Win. Меню Finder остаётся прежним.",
                "The eye controls Open With for all file types in Click’n’Win. Finder’s menu stays unchanged."))
            .font(.caption).foregroundStyle(.secondary)
        Link(tr("Браузер по умолчанию", "Default web browser"),
             destination: URL(string: "x-apple.systempreferences:com.apple.Desktop-Settings.extension")!)
    }

    private func set(_ url: URL) {
        let session = model.defaultApps
        let type = session.content, before = session.current
        guard !session.busy, model.confirm(tr("Для всех файлов этого типа?", "For all files of this type?"),
            type.identifier + "\n" + (before?.path ?? "—") + "\n→ " + url.path, tr("Применить", "Apply")) else { return }
        Task {
            do {
                try await session.change(type, from: before, to: url)
                model.log(type.identifier + " → " + url.lastPathComponent)
            } catch { model.report(error.localizedDescription) }
        }
    }
}
