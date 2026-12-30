import SwiftUI
import Combine

/// Installed copies retain AppStorage's native observation and write behavior.
/// Portable uses the same keys in its private file, including edits from a profile.
@MainActor
private final class OptionChanges: ObservableObject {
    static let shared = OptionChanges()
    @Published private(set) var warning: String? = AppPreferences.standard.problem
    private var observer: AnyCancellable?

    private init() {
        guard AppData.portable else { return }
        observer = NotificationCenter.default.publisher(for: AppPreferences.changed)
            .receive(on: DispatchQueue.main)
            .sink { [weak self] _ in self?.warning = AppPreferences.standard.problem }
    }
}

@propertyWrapper
@MainActor
struct AppOption<Value: Sendable>: DynamicProperty {
    @ObservedObject private var changes = OptionChanges.shared
    private let fallback: Value
    private let key: String
    private var native: AppStorage<Value>

    private init(_ initial: Value, _ name: String, _ storage: AppStorage<Value>) {
        fallback = initial
        key = name
        native = storage
    }

    init(wrappedValue value: Value, _ name: String) where Value == Bool {
        self.init(value, name, AppStorage(wrappedValue: value, name))
    }
    init(wrappedValue value: Value, _ name: String) where Value == Int {
        self.init(value, name, AppStorage(wrappedValue: value, name))
    }
    init(wrappedValue value: Value, _ name: String) where Value == Double {
        self.init(value, name, AppStorage(wrappedValue: value, name))
    }
    init(wrappedValue value: Value, _ name: String) where Value == String {
        self.init(value, name, AppStorage(wrappedValue: value, name))
    }

    var wrappedValue: Value {
        get {
            if !AppData.portable { return native.wrappedValue }
            return AppPreferences.standard.object(forKey: key) as? Value ?? fallback
        }
        nonmutating set {
            if AppData.portable { AppPreferences.standard.set(newValue, forKey: key) }
            else { native.wrappedValue = newValue }
        }
    }

    var projectedValue: Binding<Value> {
        Binding(get: { wrappedValue }, set: { wrappedValue = $0 })
    }
}

struct PortableStatus: View {
    @ObservedObject private var changes = OptionChanges.shared

    var body: some View {
        VStack(alignment: .leading) {
            if let problem = changes.warning {
                Label(tr("Изменения не сохранены. Проверь папку данных и перезапусти Portable.",
                         "Changes were not saved. Check the data folder and restart Portable."),
                      systemImage: "exclamationmark.triangle")
                    .foregroundStyle(.orange).help(problem)
            }
            Button {
                NSWorkspace.shared.open(AppData.directory)
            } label: {
                Label(tr("Данные Portable", "Portable data"), systemImage: "externaldrive")
            }.help(AppData.directory.path)
        }
    }
}
