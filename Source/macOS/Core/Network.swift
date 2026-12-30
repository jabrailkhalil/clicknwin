import Foundation
import Darwin

enum NetworkService {
    static let executable = "/usr/sbin/networksetup"
    static let providers = [
        ("Cloudflare", "1.1.1.1 1.0.0.1"),
        ("Google", "8.8.8.8 8.8.4.4"),
        ("Quad9", "9.9.9.9 149.112.112.112"),
        ("OpenDNS", "208.67.222.222 208.67.220.220")
    ]

    typealias Command = @Sendable ([String]) async throws -> String
    static let run: Command = { arguments in
        try await MacCommand.run(executable, arguments).checked()
    }

    /// Normalize both the user's addresses and networksetup's readback. The
    /// order is significant even when IPv6 spelling or capitalization differs.
    static func parse(_ text: String) throws -> [String] {
        let entries = text.split { $0.isWhitespace || $0 == "," }.map(String.init)
        guard !entries.isEmpty, entries.count <= 8 else { throw ToolError(tr("Укажи от 1 до 8 адресов.", "Enter 1 to 8 addresses.")) }
        return try entries.map { item in
            var ipv4 = in_addr(), ipv6 = in6_addr()
            var output = [CChar](repeating: 0, count: Int(INET6_ADDRSTRLEN))
            let length = socklen_t(output.count)
            // Darwin accepts IPv6 zone suffixes in inet_pton, but inet_ntop
            // would silently drop the interface. Accept plain IP literals only.
            guard item.utf8.allSatisfy({ (48...57).contains($0) || (65...70).contains($0) ||
                                         (97...102).contains($0) || $0 == 46 || $0 == 58 }),
                  (inet_pton(AF_INET, item, &ipv4) == 1 && inet_ntop(AF_INET, &ipv4, &output, length) != nil) ||
                  (inet_pton(AF_INET6, item, &ipv6) == 1 && inet_ntop(AF_INET6, &ipv6, &output, length) != nil) else {
                throw ToolError(tr("Неверный IP-адрес", "Invalid IP address") + " · " + item)
            }
            return String(decoding: output.prefix { $0 != 0 }.map { UInt8(bitPattern: $0) }, as: UTF8.self)
        }
    }

    private static func validName(_ value: String) -> Bool {
        !value.isEmpty && !value.hasPrefix("-") && value.rangeOfCharacter(from: .controlCharacters) == nil
    }

    static func services(using command: Command = run) async throws -> [String] {
        let text = try await command(["-listallnetworkservices"])
        return text.split(separator: "\n").dropFirst().map {
            $0.hasPrefix("*") ? String($0.dropFirst()) : String($0)
        }.filter(validName)
    }

    private static var changed: ToolError {
        ToolError(tr("Настройки изменились. Обнови данные.", "Settings changed. Refresh first."))
    }

    static func servers(_ service: String, using command: Command = run) async throws -> [String] {
        guard validName(service) else { throw changed }
        let text = try await command(["-getdnsservers", service])
        if text.hasPrefix("There aren't any DNS Servers set on") { return [] }
        return try parse(text)
    }

    static func enabled(_ service: String, using command: Command = run) async throws -> Bool {
        guard validName(service) else { throw changed }
        switch try await command(["-getnetworkserviceenabled", service]) {
        case "Enabled": return true
        case "Disabled": return false
        default: throw ToolError(tr("Не удалось определить состояние сетевой службы.", "Could not read the network service status."))
        }
    }

    static func toggle(_ service: String, from old: Bool, using command: Command = run) async throws {
        guard try await services(using: command).contains(service), try await enabled(service, using: command) == old else {
            throw changed
        }
        _ = try await command(["-setnetworkserviceenabled", service, old ? "off" : "on"])
        guard try await enabled(service, using: command) != old else {
            throw ToolError(tr("Состояние службы не изменилось.", "The network service did not change state."))
        }
    }

    static func update(_ service: String, from old: [String], to new: [String], using command: Command = run,
                       didWrite: @MainActor @Sendable () -> Void = {}) async throws {
        let previous = old.isEmpty ? [] : try parse(old.joined(separator: " "))
        let desired = new.isEmpty ? [] : try parse(new.joined(separator: " "))
        guard desired != previous else { return }
        guard try await services(using: command).contains(service), try await servers(service, using: command) == previous else {
            throw changed
        }
        _ = try await command(["-setdnsservers", service] + (desired.isEmpty ? ["Empty"] : desired))
        // Preserve the undo value before verification. A disconnected adapter
        // or a failed readback must not discard the only copy of the old DNS.
        await didWrite()
        guard try await servers(service, using: command) == desired else {
            throw ToolError(tr("Не удалось подтвердить DNS. Проверь системные настройки.", "DNS could not be verified. Check System Settings."))
        }
    }
}
