import Carbon
import SwiftUI

enum SearchKey: Int, CaseIterable, Identifiable {
    case none, optionSpace, controlOptionSpace, commandShiftSpace, controlOptionF, controlOptionS, controlShiftF
    var id: Int { rawValue }
    var title: String {
        switch self {
        case .none: tr("Отключено", "Off")
        case .optionSpace: "⌥ Space"
        case .controlOptionSpace: "⌃⌥ Space"
        case .commandShiftSpace: "⌘⇧ Space"
        case .controlOptionF: "⌃⌥ F"
        case .controlOptionS: "⌃⌥ S"
        case .controlShiftF: "⌃⇧ F"
        }
    }
    var modifiers: UInt32 {
        switch self {
        case .none: 0
        case .optionSpace: UInt32(optionKey)
        case .controlShiftF: UInt32(controlKey | shiftKey)
        case .controlOptionSpace, .controlOptionF, .controlOptionS: UInt32(controlKey | optionKey)
        case .commandShiftSpace: UInt32(cmdKey | shiftKey)
        }
    }
}

@MainActor @Observable
final class SearchShortcut {
    static let shared = SearchShortcut()
    private var reference: EventHotKeyRef?
    private var handler: EventHandlerRef?
    private var action: (() -> Void)?
    private let backend: Backend
    private(set) var choice = SearchKey.none
    private(set) var error = ""
    private(set) var storedConflict = false

    @MainActor
    struct Backend {
        var install: () throws -> EventHandlerRef
        var register: (SearchKey) throws -> EventHotKeyRef
        var unregister: (EventHotKeyRef) -> OSStatus
        var read: () -> Int
        var save: (Int) -> Void

        static var system: Self {
            Self(install: {
                var handler: EventHandlerRef?
                var type = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
                let status = InstallEventHandler(GetApplicationEventTarget(), { _, event, _ in
                    var id = EventHotKeyID()
                    guard GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID),
                                            nil, MemoryLayout<EventHotKeyID>.size, nil, &id) == noErr,
                          id.signature == 0x434e5753 else { return OSStatus(eventNotHandledErr) }
                    let received = Int(id.id)
                    Task { @MainActor in
                        let shortcut = SearchShortcut.shared
                        if received == shortcut.choice.rawValue { shortcut.action?() }
                    }
                    return noErr
                }, 1, &type, nil, &handler)
                guard status == noErr, let handler else { throw ToolError("HotKey · \(status)") }
                return handler
            }, register: { key in
                let code: UInt32 = switch key {
                case .controlOptionF, .controlShiftF: UInt32(kVK_ANSI_F)
                case .controlOptionS: UInt32(kVK_ANSI_S)
                default: UInt32(kVK_Space)
                }
                var ref: EventHotKeyRef?
                let id = EventHotKeyID(signature: 0x434e5753, id: UInt32(key.rawValue))
                let status = RegisterEventHotKey(code, key.modifiers, id, GetApplicationEventTarget(), 0, &ref)
                guard status == noErr, let ref else {
                    throw ToolError(tr("Сочетание занято или недоступно.", "Shortcut unavailable or in use.") + " (\(status))")
                }
                return ref
            }, unregister: { UnregisterEventHotKey($0) },
               read: { AppPreferences.standard.integer(forKey: "searchShortcut") },
               save: { AppPreferences.standard.set($0, forKey: "searchShortcut") })
        }
    }

    init(backend: Backend = .system) { self.backend = backend }

    func configure(_ action: @escaping () -> Void) {
        let first = self.action == nil
        self.action = action
        guard first else { return }
        let stored = backend.read()
        guard stored != 0 else { return }
        if let key = SearchKey(rawValue: stored) { change(key, save: false) }
        else { error = tr("Сочетание занято или недоступно.", "Shortcut unavailable or in use.") }
        storedConflict = choice == .none
    }

    func set(_ key: SearchKey) { change(key, save: true) }

    private func change(_ key: SearchKey, save: Bool) {
        if key == choice {
            // A stored shortcut may have failed to register during launch.
            // "Off" must still clear it even though no hot key is active.
            if save && key == .none { backend.save(0); storedConflict = false; error = "" }
            return
        }
        do {
            var next: EventHotKeyRef?
            if key != .none {
                guard action != nil else { throw ToolError(tr("Сочетание занято или недоступно.", "Shortcut unavailable or in use.")) }
                if handler == nil { handler = try backend.install() }
                next = try backend.register(key)
            }
            if let old = reference {
                let status = backend.unregister(old)
                guard status == noErr else {
                    if let next { _ = backend.unregister(next) }
                    throw ToolError("HotKey · \(status)")
                }
            }
            reference = next
            choice = key
            storedConflict = false
            error = ""
            if save { backend.save(key.rawValue) }
        } catch { self.error = error.localizedDescription }
    }
}

struct SearchShortcutPicker: View {
    private let shortcut = SearchShortcut.shared
    var body: some View {
        HStack {
            Picker(tr("Поиск из любой программы", "Search from any app"),
                   selection: Binding(get: { shortcut.choice }, set: { shortcut.set($0) })) {
                ForEach(SearchKey.allCases) { Text($0.title).tag($0) }
            }.fixedSize()
            if !shortcut.error.isEmpty { Text(shortcut.error).foregroundStyle(.orange) }
            if shortcut.storedConflict {
                Button(tr("Сбросить", "Clear")) { shortcut.set(.none) }
            }
        }
    }
}
