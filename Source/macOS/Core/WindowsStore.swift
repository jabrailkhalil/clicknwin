import Foundation

/// The Windows catalog is display data. Only Product.canonical can turn an
/// imported ID into a selection. An alternative must be chosen by the user.
enum WindowsStore {
    enum Native: String, Sendable {
        case home, search, light, ocr, quickLook, startup, storage, applications, clipboard, shifrus
        case device, graphics, locks, tools, context, desktop, player, media, appearance, cleanup
    }

    struct Entry: Identifiable, Sendable {
        let id: String
        let name: String
        var product: Product? { matches[id] }
        var alternative: Product? { suggestions[id].flatMap { Product.indexed["cask:" + $0] } }
        var native: Native? {
            if id == "app:shifrus", ShifrusArchive.bundled != nil { return .shifrus }
            return features[id]
        }
        var available: Bool { product != nil || alternative != nil || native != nil }

        func matchesQuery(_ query: String) -> Bool {
            if query.isEmpty { return true }
            let keywords = [id, name, product?.name, alternative?.name, native?.rawValue].compactMap { $0 }
                .joined(separator: " ").lowercased().replacingOccurrences(of: "’", with: "'")
            return query.lowercased().replacingOccurrences(of: "’", with: "'")
                .split(whereSeparator: \.isWhitespace).allSatisfy { term in
                    keywords.contains(term) || keywords.contains(CatalogSearch.swapLayout(String(term)))
                }
        }
    }

    // Match the first-party entries inserted by PackageShelf.Read() before the shared TSV.
    static let extra: [Entry] = [
        .init(id: "app:shifrus", name: "Shifrus"),
        .init(id: "Xynapse", name: "Xynapse"), .init(id: "XynapseLight", name: "Xynapse Light"),
        .init(id: "app:translate", name: "Click’n’Translate"), .init(id: "app:beam", name: "Softbeam"),
        .init(id: "app:clicknwin", name: "cliknwin"), .init(id: "app:find", name: "Search")
    ]
    private static let matches: [String: Product] = Dictionary(uniqueKeysWithValues: Product.all.compactMap { product in
        product.windows.map { ($0, product) }
    })

    private static let features: [String: Native] = [
        "app:clicknwin": .home, "app:find": .search, "app:translate": .ocr, "app:beam": .light,
        "voidtools.Everything": .search, "Microsoft.Sysinternals.Autoruns": .startup,
        "Klocman.BulkCrapUninstaller": .applications, "RevoUninstaller.RevoUninstaller": .applications,
        "WiseCleaner.WiseProgramUninstaller": .applications, "AdrienAllard.FileConverter": .media,
        "CPUID.CPU-Z": .device, "REALiX.HWiNFO": .device, "TechPowerUp.GPU-Z": .graphics,
        "Apple.iTunes": .player, "Microsoft.PowerToys": .tools, "Microsoft.Sysinternals.ProcessExplorer": .desktop,
        "BluePointLilac.ContextMenuManager": .context, "Nilesoft.Shell": .context,
        "WinDirStat.WinDirStat": .storage, "JAMSoftware.TreeSize.Free": .storage,
        "AntibodySoftware.WizTree": .storage, "Brio.FolderSize": .storage, "Ditto.Ditto": .clipboard,
        "CrystalRich.LockHunter": .locks, "winaero.tweaker": .appearance,
        "app:quicklook": .quickLook, "app:bin": .cleanup, "app:music": .player,
        "app:context-path": .context
    ]

    private static let suggestions: [String: String] = [
        "msstore:9NBLGGH516XP": "background-music", "RandyRants.SharpKeys": "karabiner-elements",
        "AutoHotkey.AutoHotkey": "hammerspoon", "AIMP.AIMP": "foobar2000", "Betterbird.Betterbird": "thunderbird",
        "Maxon.CinebenchR23": "cinebench", "CPUID.HWMonitor": "stats", "Anysphere.Cursor": "visual-studio-code",
        "FilesCommunity.Files": "forklift", "Ghisler.TotalCommander": "commander-one",
        "GitExtensionsTeam.GitExtensions": "sourcetree", "glzr-io.glazewm": "amethyst",
        "DuongDieuPhap.ImageGlass": "xnviewmp", "IrfanSkiljan.IrfanView": "xnviewmp",
        "sylikc.JPEGView": "xnviewmp", "nomacs.nomacs": "xnviewmp", "clsid2.mpc-hc": "iina",
        "mpc-qt.mpc-qt": "iina", "Notepad++.Notepad++": "coteditor", "dotPDN.PaintDotNet": "acorn",
        "KDE.Okular": "skim", "SumatraPDF.SumatraPDF": "skim", "TrackerSoftware.PDF-XChangeEditor": "pdf-expert",
        "PDFgear.PDFgear": "pdf-expert", "Giorgiotani.Peazip": "keka", "M2Team.NanaZip": "keka",
        "RARLab.WinRAR": "keka", "qBittorrent.qBittorrent": "transmission", "pbek.QOwnNotes": "joplin",
        "Microsoft.Sysinternals.RDCMan": "windows-app", "ShareX.ShareX": "shottr", "Henry++.simplewall": "lulu",
        "GermanCoding.SyncTrayzor": "syncthing-app", "GlavSoft.TightVNC": "realvnc-connect-viewer",
        "Microsoft.WindowsTerminal": "iterm2", "WinSCP.WinSCP": "cyberduck", "app:monitor": "monitorcontrol"
    ]

    static func parse(_ text: String) -> [Entry] {
        var entries = extra
        var seen = Set(extra.map(\.id))
        for line in text.split(whereSeparator: \.isNewline) {
            let values = line.split(separator: "\t", maxSplits: 3, omittingEmptySubsequences: false)
            guard values.count >= 3, !values[1].isEmpty, !values[2].isEmpty else { continue }
            let id = String(values[0]).trimmingCharacters(in: CharacterSet(charactersIn: "\u{FEFF}"))
            guard !id.isEmpty, seen.insert(id).inserted else { continue }
            entries.append(Entry(id: id, name: String(values[2])))
        }
        return entries
    }

    static let all: [Entry] = {
        guard let file = Bundle.main.url(forResource: "WinUtilApps", withExtension: "tsv"),
              let text = try? String(contentsOf: file, encoding: .utf8) else { return [] }
        return parse(text)
    }()

    static func exact(_ name: String) -> Entry? {
        all.first { $0.name.caseInsensitiveCompare(name) == .orderedSame || $0.id.caseInsensitiveCompare(name) == .orderedSame }
    }

    static func recommendation(for token: String) -> Entry? {
        var id = token
        for prefix in ["catalog:", "package:", "app:", "on:", "off:"] where token.hasPrefix(prefix) {
            id = String(token.dropFirst(prefix.count))
            break
        }
        switch id {
        case "ear": id = "msstore:9NBLGGH516XP"
        case "everything": id = "voidtools.Everything"
        case "index": id = "app:find"
        case "beam", "translate", "find", "quicklook", "monitor", "bin", "music", "context-path":
            id = "app:" + id
        default: break
        }
        let item = Entry(id: id, name: token)
        return item.native != nil || item.alternative != nil ? item : nil
    }
}
