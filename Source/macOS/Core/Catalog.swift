import Foundation

enum ProductGroup: String, CaseIterable, Sendable {
    case web, chat, games, media, docs, files, tools, dev, microsoft, security, diagnostics, pro, server

    var title: String {
        switch self {
        case .web: tr("Браузеры", "Browsers")
        case .chat: tr("Общение", "Communication")
        case .games: tr("Игры", "Games")
        case .media: tr("Мультимедиа", "Multimedia")
        case .docs: tr("Документы", "Documents")
        case .files: tr("Файлы и диски", "Files & storage")
        case .tools: tr("Утилиты", "Utilities")
        case .dev: tr("Разработка", "Development")
        case .microsoft: "Microsoft"
        case .security: tr("Безопасность", "Security")
        case .diagnostics: tr("Диагностика", "Diagnostics")
        case .pro: tr("Профессиональные", "Pro tools")
        case .server: tr("Серверы", "Self-hosted")
        }
    }

    var symbol: String {
        switch self {
        case .web: "globe"
        case .chat: "message.fill"
        case .games: "gamecontroller.fill"
        case .media: "play.rectangle.fill"
        case .docs: "doc.richtext.fill"
        case .files: "folder.fill"
        case .tools: "wrench.and.screwdriver.fill"
        case .dev: "chevron.left.forwardslash.chevron.right"
        case .microsoft: "square.grid.2x2.fill"
        case .security: "lock.shield.fill"
        case .diagnostics: "waveform.path.ecg"
        case .pro: "briefcase.fill"
        case .server: "server.rack"
        }
    }

    var keywords: String {
        switch self {
        case .web: "браузеры browsers internet интернет 网络 浏览器 navigator navigateurs navegadores"
        case .chat: "общение чаты сообщения звонки мессенджеры chat messaging messenger communication 通讯 comunicación kommunikation"
        case .games: "игры games gaming spiele juegos jeux 游戏"
        case .media: "мультимедиа multimedia медиа 多媒体 multimédia"
        case .docs: "документы documents office текст text 文档 dokumente documentos"
        case .files: "файлы диски files storage 文件 存储 dateien fichiers archivos"
        case .tools: "утилиты utilities tools utilidades outils 工具"
        case .dev: "разработка development code программирование 开发 entwicklung développement desarrollo"
        case .microsoft: "майкрософт microsoft"
        case .security: "безопасность security защита sicherheit sécurité seguridad 安全"
        case .diagnostics: "диагностика diagnostics system мониторинг 诊断"
        case .pro: "профессиональные pro tools 专业工具"
        case .server: "серверы server selfhosted 服务器"
        }
    }
}

// Independent Mac utilities. Their profile IDs never substitute a different Windows app.
enum MacControl: String, CaseIterable, Sendable {
    case monitor = "monitorcontrol"
    case display = "betterdisplay"
    case volume = "background-music"
    case equalizer = "betteraudio"
    case keyboard = "karabiner-elements"
    case mouse = "linearmouse"

    var title: String {
        switch self {
        case .monitor: tr("Яркость внешних мониторов", "External display brightness")
        case .display: tr("Настройки мониторов", "Display management")
        case .volume: tr("Громкость по приложениям", "Per-app volume")
        case .equalizer: tr("Громкость и эквалайзер", "Volume and equalizer")
        case .keyboard: tr("Переназначение клавиш", "Key remapping")
        case .mouse: tr("Мышь и трекпад", "Mouse and trackpad")
        }
    }

    var keywords: String {
        switch self {
        case .monitor, .display:
            "яркость внешних мониторов настройки экрана brightness monitor external display luminosité écran helligkeit bildschirm brillo pantalla 亮度 显示器"
        case .volume, .equalizer:
            "громкость отдельных приложений звук аудио микшер per-app volume audio mixer sound lautstärke mélangeur volumen mezclador 音量 混音器"
        case .keyboard:
            "переназначение клавиш клавиатура keyboard remap keys shortcuts clavier tastatur teclado 键盘 快捷键"
        case .mouse:
            "мышь трекпад прокрутка mouse trackpad scrolling souris maus ratón 鼠标 触控板"
        }
    }
}

struct Product: Identifiable, Sendable {
    let name: String
    let token: String
    let app: String
    let group: ProductGroup
    let formula: Bool
    let installer: Bool
    let windows: String?

    init(_ group: ProductGroup, _ name: String, _ token: String, formula: Bool = false,
         installer: Bool = false, bundle: String? = nil, windows: String? = nil) {
        self.name = name
        self.group = group
        self.token = token
        self.formula = formula
        self.installer = installer
        self.app = bundle ?? name + ".app"
        self.windows = windows
    }

    var source: String { formula ? "formula" : "cask" }
    var key: String { source + ":" + token }
    var info: URL { URL(string: "https://formulae.brew.sh/\(source)/\(token)")! }

    // ProgramProfiles.cs accepts a shorter list than Windows Transfer.cs.
    private var browserID: String? {
        switch windows {
        case "Google.Chrome": "chrome"
        case "Mozilla.Firefox": "firefox"
        case "Microsoft.Edge": "edge"
        default: nil
        }
    }

    var id: String { browserID ?? windows.map { "catalog:" + $0 } ?? "mac:" + key }

    var windowsChoice: String? {
        guard let windows else { return nil }
        if let browserID { return "app:" + browserID }
        return windows.hasPrefix("msstore:") ? windows : "package:" + windows
    }

    var supportsV1: Bool {
        browserID != nil || ["steam", "epic-games", "whatsapp", "telegram-desktop", "spotify"].contains(token)
    }

    var artwork: String? {
        windows?.lowercased().replacingOccurrences(of: ":", with: "_")
    }

    private static let alias: [String: String] = {
        var result: [String: String] = [:]
        for item in all {
            result[item.id] = item.id
            if let windows = item.windows, let choice = item.windowsChoice {
                result[windows] = item.id
                result[choice] = item.id
                result["catalog:" + windows] = item.id
                if !windows.hasPrefix("msstore:") { result["package:" + windows] = item.id }
            }
        }
        // The macOS 13 client exports brew:<token> in v3. Resolve only its
        // compiled entries, by both token and kind, without executing the ID.
        for item in ClassicCatalog.products {
            if let product = indexed[item.key] { result["brew:" + item.token] = product.id }
        }
        return result
    }()

    static func canonical(_ value: String) -> String? { alias[value] }
    static func selected(_ ids: Set<String>) -> [Product] {
        let known = Set(ids.compactMap(canonical))
        return all.filter { known.contains($0.id) }
    }
    static let indexed = Dictionary(uniqueKeysWithValues: all.map { ($0.key, $0) })
    var control: MacControl? { MacControl(rawValue: token) }
    static let featured = all.filter { $0.control != nil || $0.supportsV1 || ["vlc", "blender", "obs", "visual-studio-code", "rectangle", "keka", "raycast", "iina"].contains($0.token) }
}

enum CatalogSearch {
    static func products(_ candidates: [Product], _ query: String) -> [Product] {
        let text = query.lowercased().trimmingCharacters(in: .whitespacesAndNewlines)
        if text.isEmpty { return candidates }
        if let item = Product.all.first(where: { $0.windows?.lowercased() == text || $0.id.lowercased() == text && $0.id.contains(":") }) {
            return candidates.filter { $0.id == item.id }
        }
        let words = text.split(whereSeparator: \.isWhitespace).map(String.init)
        let plain = candidates.filter { product in
            guard let full = index[product.id] else { return false }
            return words.allSatisfy(full.contains)
        }
        guard plain.isEmpty else { return plain }
        let pairs = words.map { ($0, swapLayout($0)) }
        return candidates.filter { product in
            guard let full = index[product.id] else { return false }
            return pairs.allSatisfy { full.contains($0.0) || full.contains($0.1) }
        }
    }

    private static let index: [String: String] = {
        var groups = [ProductGroup: String]()
        var controls = [MacControl: String]()
        for language in MacLanguage.names.keys {
            MacLanguage.$overrideCode.withValue(language) {
                for group in ProductGroup.allCases { groups[group, default: ""] += " " + group.title }
                for control in MacControl.allCases { controls[control, default: ""] += " " + control.title }
            }
        }
        return Dictionary(uniqueKeysWithValues: Product.all.map { item -> (String, String) in
            let purpose = item.control.map { $0.keywords + (controls[$0] ?? "") } ?? ""
            let text = [item.id, item.windows ?? "", item.name, item.token, item.group.keywords, groups[item.group] ?? "",
                        item.app, keywords(item.token), purpose].joined(separator: " ").lowercased()
            return (item.id, text + " " + text.folding(options: .diacriticInsensitive, locale: nil))
        })
    }()

    private static func keywords(_ token: String) -> String {
        switch token {
        case "google-chrome": "гугл хром googlechrome"
        case "firefox", "firefox@esr": "мозилла фаерфокс файрфокс mozilla"
        case "telegram", "telegram-desktop": "телеграм телега"
        case "whatsapp": "ватсап вотсап вацап"
        case "steam": "стим"
        case "epic-games": "эпик"
        case "discord": "дискорд"
        case "vlc", "mpv", "iina", "elmedia-player", "plex": "плеер проигрыватель аудио видео mp3 mp4 player audio video 播放器 lecteur reproductor"
        case "obs", "kap", "camo-studio": "трансляция запись экрана screen streaming recording"
        case "shotcut", "kdenlive", "losslesscut": "монтаж видео редактор video editor"
        case "inkscape", "gimp", "krita", "paintbrush", "acorn": "рисование редактор фото графика image photo editor drawing"
        case "reaper", "audacity", "blackhole-2ch", "loopback": "запись аудио звук audio recording"
        case "spotify", "plexamp", "audirvana", "foobar2000": "музыка music audio аудио"
        case "sevenzip", "keka", "betterzip", "the-unarchiver": "архивы архиватор zip rar 7z archive archives compression archivador 压缩"
        case "appcleaner", "pearcleaner": "удаление программ uninstall cleanup"
        case "onedrive", "google-drive", "dropbox", "nextcloud", "proton-drive": "облако хранение файлов cloud storage"
        case "1password", "bitwarden", "keepassxc", "proton-pass": "пароли менеджер паролей passwords password manager"
        case "utm", "virtualbox", "parallels": "виртуальная машина virtual machine vm"
        case "bitwarden-cli", "1password-cli": "password manager пароли"
        case "maccy", "paste", "pastebot": "буфер обмена clipboard"
        case "amethyst", "rectangle", "bettertouchtool": "окна управление окнами window manager"
        case "pdf-expert", "adobe-acrobat-reader", "skim", "foxitreader": "pdf чтение reader"
        case "raycast", "alfred": "поиск запуск search launcher"
        case "ghostty", "wezterm", "kitty", "iterm2", "warp": "терминал terminal"
        case "chatgpt", "claude", "ollama-app", "lm-studio": "искусственный интеллект нейросеть ии ai llm"
        case "visual-studio-code", "vscodium", "zed", "sublime-text", "neovim": "редактор кода editor code"
        default: ""
        }
    }

    private static let letters: [Character: Character] = {
        let pairs = zip("qwertyuiop[]asdfghjkl;'zxcvbnm,.", "йцукенгшщзхъфывапролджэячсмитьбю")
        var result: [Character: Character] = [:]
        for (en, ru) in pairs { result[en] = ru; result[ru] = en }
        return result
    }()

    static func swapLayout(_ input: String) -> String {
        String(input.map { letters[$0] ?? $0 })
    }
}

struct Profile: Codable {
    let clicknwin: Int
    let programs: [String]
    static let limit = 65536

    private struct Input: Decodable {
        let clicknwin: Int?
        let programs: [String]?
        let choices: [String]?
        let settings: [String]?
        let platform: String?
        let WPFInstall: [String]?
    }

    private struct Transfer: Encodable {
        let clicknwin = 3
        let choices: [String]
    }

    private struct Native: Encodable {
        let clicknwin = 4
        let platform = "macOS"
        let preferences: [String] = []
        let programs: [String]
    }

    enum Issue: LocalizedError {
        case invalid, empty
        var errorDescription: String? {
            switch self {
            case .invalid: tr("Нужен список cliknwin или WinUtil в JSON.", "Expected a cliknwin or WinUtil JSON list.")
            case .empty: tr("В списке нет поддерживаемых программ.", "No supported apps in this list.")
            }
        }
    }

    static func read(_ url: URL) throws -> Profile {
        guard try url.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile == true else { throw Issue.invalid }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        return try parse(file.read(upToCount: limit * 4 + 1) ?? Data())
    }

    static func parse(_ data: Data) throws -> Profile {
        guard !data.isEmpty, data.count <= limit * 4 else { throw Issue.invalid }
        let decoder = JSONDecoder()
        var ids: [String]
        var version = 0
        if let doc = try? decoder.decode(Input.self, from: data) {
            version = doc.clicknwin ?? 0
            switch version {
            case 1, 2:
                guard let names = doc.programs, doc.WPFInstall == nil, version == 1 || doc.settings != nil else { throw Issue.invalid }
                ids = names
            case 3:
                guard let choices = doc.choices, choices.count <= 1000 else { throw Issue.invalid }
                ids = choices.filter { $0.hasPrefix("app:") || $0.hasPrefix("package:") || $0.hasPrefix("msstore:") ||
                                       $0.hasPrefix("brew:") || $0.hasPrefix("catalog:") }
            case 4:
                guard doc.platform == "macOS", let names = doc.programs, names.count <= 1000 else { throw Issue.invalid }
                ids = names
            case 0:
                guard let names = doc.WPFInstall, doc.programs == nil else { throw Issue.invalid }
                ids = names
            default: throw Issue.invalid
            }
        } else if let names = try? decoder.decode([String].self, from: data) {
            ids = names
        } else if let name = try? decoder.decode(String.self, from: data) {
            ids = [name]
        } else { throw Issue.invalid }
        guard (version >= 3 || data.count <= limit),
              ids.allSatisfy({ !$0.isEmpty && $0.count <= 190 }) else { throw Issue.invalid }
        if version == 0 {
            let winUtil = ["wpfinstallchrome": "chrome", "wpfinstallfirefox": "firefox", "wpfinstalledge": "edge"]
            ids = ids.map { winUtil[$0.lowercased()] ?? "skip:" + $0 }
        }
        let doc = Profile(clicknwin: version, programs: ids)
        guard !doc.supported.isEmpty else { throw Issue.empty }
        return doc
    }

    var supported: Set<String> { Set(programs.compactMap(Product.canonical)) }
    var skipped: Int { Set(programs.filter { Product.canonical($0) == nil }).count }

    static func export(_ ids: Set<String>) throws -> Data {
        let known = Product.selected(ids)
        guard !known.isEmpty else { throw Issue.empty }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        if known.allSatisfy(\.supportsV1) {
            return try encoder.encode(Profile(clicknwin: 1, programs: known.map(\.id)))
        }
        if known.contains(where: { $0.windows == nil }) {
            return try encoder.encode(Native(programs: known.map(\.id)))
        }
        return try encoder.encode(Transfer(choices: known.compactMap(\.windowsChoice)))
    }
}
