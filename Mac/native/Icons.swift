import AppKit

enum Icons {
    static func preview(_ path: String, size: Int) -> String {
        guard path.hasPrefix("/"), !path.hasPrefix("//"),
              FileManager.default.fileExists(atPath: path) else { return "" }
        let icon = NSWorkspace.shared.icon(forFile: path)
        guard let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: size, pixelsHigh: size,
                    bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false,
                    colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
              let graphics = NSGraphicsContext(bitmapImageRep: rep) else { return "" }
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = graphics
        graphics.imageInterpolation = .high
        icon.draw(in: NSRect(x: 0, y: 0, width: CGFloat(size), height: CGFloat(size)))
        NSGraphicsContext.restoreGraphicsState()
        guard let data = rep.representation(using: .png, properties: [:]) else { return "" }
        return "data:image/png;base64," + data.base64EncodedString()
    }

    static func folder(_ args: [String: Any], _ reply: Reply) {
        guard let paths = args["paths"] as? [String], (1...100).contains(paths.count),
              let mode = args["mode"] as? String else { reply(nil, "Choose folders"); return }
        var image: NSImage?
        if mode == "custom" {
            guard let file = args["image"] as? String, file.hasPrefix("/"),
                  let icon = NSImage(contentsOfFile: file), icon.isValid else {
                reply(nil, "Cannot read this image"); return
            }
            image = icon
        } else if mode != "reset" {
            let colors: [String: NSColor] = ["blue": .systemBlue, "mint": .systemMint, "violet": .systemPurple,
                "pink": .systemPink, "gold": .systemOrange, "gray": .systemGray]
            guard let color = colors[mode], let folder = NSImage(named: NSImage.folderName) else {
                reply(nil, "Choose a color"); return
            }
            let icon = NSImage(size: NSSize(width: 512, height: 512))
            let rect = NSRect(x: 0, y: 0, width: 512, height: 512)
            icon.lockFocus()
            folder.draw(in: rect)
            color.withAlphaComponent(0.82).setFill()
            rect.fill(using: .sourceAtop)
            icon.unlockFocus()
            image = icon
        }
        var failed: [String] = []
        for path in paths {
            let url = URL(fileURLWithPath: path)
            guard path.hasPrefix("/"), path != "/",
                  let info = try? url.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey, .isPackageKey]),
                  info.isDirectory == true, info.isSymbolicLink != true, info.isPackage != true,
                  NSWorkspace.shared.setIcon(image, forFile: path, options: []) else {
                failed.append(path); continue
            }
        }
        reply(failed, nil)
    }
}
