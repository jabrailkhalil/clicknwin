import SwiftUI

/// Keep per-service undo and in-flight work when the user changes tools.
@MainActor @Observable
final class NetworkSession {
    private(set) var services: [String] = []
    private(set) var service = ""
    private(set) var current: [String]?
    private(set) var enabled: Bool?
    private(set) var state = ""
    private(set) var loading = false
    private(set) var writing = false
    private var history: [String: [String]] = [:]
    private let command: NetworkService.Command
    var addresses = ""
    var busy: Bool { loading || writing }
    var previous: [String]? { history[service] }

    init(command: @escaping NetworkService.Command = NetworkService.run) { self.command = command }

    func reload(_ selected: String? = nil) {
        guard !busy else { return }
        if let selected { service = selected }
        loading = true
        current = nil
        enabled = nil
        state = ""
        Task {
            defer { loading = false }
            do {
                services = try await NetworkService.services(using: command)
                if !services.contains(service) { service = services.first ?? "" }
                guard !service.isEmpty else { return }
                do { enabled = try await NetworkService.enabled(service, using: command) }
                catch { state = error.localizedDescription }
                let dns = try await NetworkService.servers(service, using: command)
                current = dns
                addresses = dns.joined(separator: " ")
            } catch { state = error.localizedDescription }
        }
    }

    func changeDNS(_ addresses: [String], for name: String, from old: [String]) async throws {
        guard !busy, service == name, current == old else {
            throw ToolError(tr("Настройки изменились. Обнови данные.", "Settings changed. Refresh first."))
        }
        writing = true
        defer { writing = false; reload() }
        try await NetworkService.update(name, from: old, to: addresses, using: command) { [self] in
            history[name] = old
        }
    }

    func toggle(_ name: String, from old: Bool) async throws {
        guard !busy, service == name, enabled == old else {
            throw ToolError(tr("Настройки изменились. Обнови данные.", "Settings changed. Refresh first."))
        }
        writing = true
        defer { writing = false; reload() }
        try await NetworkService.toggle(name, from: old, using: command)
    }
}

struct NetworkPanel: View {
    let model: Workspace
    private var automatic: String { tr("Автоматически", "Automatic") }
    private func display(_ servers: [String]) -> String { servers.isEmpty ? automatic : servers.joined(separator: " · ") }
    var body: some View {
        @Bindable var network = model.network
        let name = network.service
        HStack {
            Picker(tr("Служба", "Service"), selection: Binding(get: { network.service }, set: { network.reload($0) })) {
                if network.services.isEmpty { Text("—").tag("") }
                ForEach(network.services, id: \.self) { Text($0).tag($0) }
            }.disabled(network.busy)
            Button(tr("Обновить", "Refresh")) { network.reload() }.disabled(network.busy)
            Link(tr("Настройки сети", "Network Settings"), destination: URL(string: "x-apple.systempreferences:com.apple.Network-Settings.extension")!)
        }
        if let current = network.current {
            Text("DNS · " + display(current)).bold().textSelection(.enabled)
            HStack {
                ForEach(NetworkService.providers, id: \.0) { entry in
                    Button(entry.0) { network.addresses = entry.1 }
                }
            }.disabled(network.busy)
            TextField("IPv4 / IPv6", text: $network.addresses).disabled(network.busy)
            HStack {
                Button(automatic + "…") { change([], for: name, from: current) }.disabled(network.busy || current.isEmpty)
                if let previous = network.previous, previous != current {
                    Button(tr("Вернуть прежний DNS…", "Restore previous DNS…")) { change(previous, for: name, from: current) }
                        .disabled(network.busy).help(display(previous))
                }
                Spacer()
                Button(tr("Применить…", "Apply…")) {
                    do { change(try NetworkService.parse(network.addresses), for: name, from: current) }
                    catch { model.report(error.localizedDescription) }
                }.disabled(network.busy).buttonStyle(.borderedProminent)
            }
        }
        if let enabled = network.enabled {
            Button(enabled ? tr("Отключить службу…", "Disable service…") : tr("Включить службу…", "Enable service…")) {
                guard model.confirm(name, tr("Соединение с сетью может прерваться.", "Network connectivity may be interrupted."),
                                    enabled ? tr("Отключить", "Disable") : tr("Включить", "Enable")) else { return }
                Task {
                    do {
                        try await network.toggle(name, from: enabled)
                        model.log(name + " · " + (enabled ? "off" : "on"))
                    } catch { model.report(error.localizedDescription) }
                }
            }.disabled(network.busy)
        }
        if network.busy { ProgressView() }
        Text(network.state).foregroundStyle(.secondary).textSelection(.enabled)
            .onAppear { network.reload() }
        DNSProbeView(model: model)
    }

    private func change(_ new: [String], for name: String, from old: [String]) {
        guard old != new, model.confirm("DNS · " + name, display(old) + "\n→ " + display(new), tr("Применить", "Apply")) else {
            return
        }
        Task {
            do {
                try await model.network.changeDNS(new, for: name, from: old)
                model.log("DNS · " + name + " · " + display(new))
            } catch { model.report(error.localizedDescription) }
        }
    }
}
