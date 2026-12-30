import Foundation

enum MacReport: String, CaseIterable, Identifiable {
    case overview, storage, memory, power, network, hosts, updates, history, snapshots, disks, verify, crashes
    case extensions, issues, drivers, usb, thunderbolt, bluetooth, audio, graphics, cameras, pci, packages
    var id: String { rawValue }
    static let device: [Self] = [.overview, .storage, .memory, .power, .network, .hosts, .disks, .verify, .snapshots, .updates, .history, .crashes]
    static let hardware: [Self] = [.extensions, .issues, .drivers, .usb, .thunderbolt, .bluetooth, .audio, .graphics, .cameras, .pci, .packages]
    var title: String {
        switch self {
        case .overview: tr("Сводка", "Overview")
        case .storage: tr("Накопители", "Storage")
        case .memory: tr("Память", "Memory")
        case .power: tr("Батарея", "Battery")
        case .network: tr("Сетевые адаптеры", "Network adapters")
        case .hosts: tr("Локальные адреса · hosts", "Local mappings · hosts")
        case .updates: tr("Доступные обновления macOS", "Available macOS updates")
        case .history: tr("История обновлений", "Update history")
        case .snapshots: tr("Снимки Time Machine", "Time Machine snapshots")
        case .disks: tr("Разделы дисков", "Partitions")
        case .verify: tr("Проверить том", "Verify volume")
        case .crashes: tr("Отчёты о сбоях", "Crash reports")
        case .extensions: tr("Системные расширения", "System extensions")
        case .issues: tr("Проверка расширений", "Extension health")
        case .drivers: tr("Расширения ядра", "Kernel extensions")
        case .usb: "USB"
        case .thunderbolt: "Thunderbolt"
        case .bluetooth: "Bluetooth"
        case .audio: tr("Аудиоустройства", "Audio devices")
        case .graphics: tr("Графика и мониторы", "Graphics & displays")
        case .cameras: tr("Камеры", "Cameras")
        case .pci: "PCI"
        case .packages: tr("Установленные пакеты", "Installed packages")
        }
    }

    var command: (String,[String]) {
        let profiler = "/usr/sbin/system_profiler"
        switch self {
        case .overview: return (profiler, ["-detailLevel","mini","SPHardwareDataType","SPSoftwareDataType","SPDisplaysDataType"])
        case .storage: return (profiler, ["SPStorageDataType","SPNVMeDataType"])
        case .memory: return ("/usr/bin/vm_stat", [])
        case .power: return (profiler, ["SPPowerDataType"])
        case .network: return (NetworkService.executable, ["-listallhardwareports"])
        case .hosts: return ("/bin/cat", ["/etc/hosts"])
        case .updates: return ("/usr/sbin/softwareupdate", ["--list"])
        case .history: return ("/usr/sbin/softwareupdate", ["--history"])
        case .snapshots: return ("/usr/bin/tmutil", ["listlocalsnapshots", "/"])
        case .disks: return ("/usr/sbin/diskutil", ["list"])
        case .verify: return ("/usr/sbin/diskutil", ["verifyVolume", "/"])
        case .crashes: return ("/bin/ls", ["-lt", FileManager.default.homeDirectoryForCurrentUser.path + "/Library/Logs/DiagnosticReports"])
        case .extensions: return ("/usr/bin/systemextensionsctl", ["list"])
        case .issues: return (profiler, ["-json", "SPExtensionsDataType"])
        case .drivers: return (profiler, ["SPExtensionsDataType"])
        case .usb:
            if #available(macOS 26, *) { return (profiler, ["SPUSBHostDataType"]) }
            return (profiler, ["SPUSBDataType"])
        case .thunderbolt: return (profiler, ["SPThunderboltDataType"])
        case .bluetooth: return (profiler, ["SPBluetoothDataType"])
        case .audio: return (profiler, ["SPAudioDataType"])
        case .graphics: return (profiler, ["SPDisplaysDataType"])
        case .cameras: return (profiler, ["SPCameraDataType"])
        case .pci: return (profiler, ["SPPCIDataType"])
        case .packages: return ("/usr/sbin/pkgutil", ["--pkgs"])
        }
    }

    func run(volume: String = "/") async throws -> String {
        let (binary, args) = command
        let actual = self == .verify ? ["verifyVolume", volume] : args
        let output = try await MacCommand.run(binary, actual, timeout: 600, limit: self == .issues ? 20_000_000 : 6_000_000)
        if output.status != 0 { return "Exit \(output.status)\n" + output.text }
        if self == .issues {
            let system = try await MacCommand.run("/usr/bin/systemextensionsctl", ["list"]).checked()
            return try ExtensionReview(drivers: output.text, system: system).report
        }
        if self == .memory {
            let swap = try await MacCommand.run("/usr/sbin/sysctl", ["vm.swapusage"]).checked()
            return [swap, output.text].joined(separator: "\n\n")
        }
        return output.text.isEmpty ? tr("Нет данных.", "No data.") : output.text
    }
}

struct RuntimeComponent: Identifiable, Sendable {
    let name: String
    let token: String
    let executable: String
    var id: String { token }

    init(_ name: String, _ token: String, _ executable: String? = nil) {
        self.name = name
        self.token = token
        self.executable = executable ?? token
    }

    static let all: [RuntimeComponent] = [
        .init("FFmpeg", "ffmpeg"), .init("yt-dlp", "yt-dlp"), .init("WebP", "webp", "cwebp"),
        .init("ImageMagick", "imagemagick", "magick"), .init("7-Zip", "sevenzip", "7zz"),
        .init("Git", "git"), .init("Python", "python@3.14", "python3"), .init("Node.js", "node"),
        .init("Deno", "deno"), .init("OpenJDK", "openjdk", "java"), .init("Go", "go"),
        .init("Rust", "rust", "rustc"), .init("CMake", "cmake"), .init("SwiftLint", "swiftlint"),
        .init("jq", "jq"), .init("ExifTool", "exiftool"), .init("Pandoc", "pandoc"),
        .init("Vulkan Loader", "vulkan-loader", "libvulkan.dylib"), .init("SDL 3", "sdl3", "libSDL3.dylib")
    ]
}
