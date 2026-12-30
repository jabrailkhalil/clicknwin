import SwiftUI

struct DiskDiagram: Sendable {
    struct Part: Identifiable, Sendable {
        let id: Int
        let item: DiskIndex.Entry
        let other: Bool
        let size: Int64
        let color: Int
        let level: Int
        let start: Double
        let sweep: Double
        var title: String { other ? tr("Остальное", "Other") : item.name }
    }

    var parts: [Part] = []
    var legend: [Part] { parts.filter { $0.level == 0 } }

    init(disk: DiskIndex, root: DiskIndex.Entry, onDisk: Bool, nested: Bool) throws {
        try divide(disk, root, onDisk, nested ? 3 : 1, 0, 0, 1, 0)
    }

    private mutating func divide(_ disk: DiskIndex, _ folder: DiskIndex.Entry, _ onDisk: Bool,
                                 _ levels: Int, _ level: Int, _ start: Double, _ sweep: Double, _ group: Int) throws {
        let total = folder.measure(onDisk)
        guard total > 0 else { return }
        var largest: [DiskIndex.Entry] = []
        var id = folder.id + 1
        while id < folder.end {
            try Task.checkCancellation()
            let entry = disk.entries[id]
            id = entry.end
            let size = entry.measure(onDisk)
            guard size > 0, largest.count < 12 || size > largest[11].measure(onDisk) else { continue }
            let at = largest.firstIndex { $0.measure(onDisk) < size } ?? largest.count
            largest.insert(entry, at: at)
            if largest.count > 12 { largest.removeLast() }
        }
        var remainder = total
        var angle = start
        for (i, entry) in largest.enumerated() {
            let size = entry.measure(onDisk)
            let span = Double(size) / Double(total) * sweep
            if i > 4 && span < 0.008 { break }
            let color = level == 0 ? i : group
            parts.append(Part(id: parts.count, item: entry, other: false, size: size, color: color,
                              level: level, start: angle, sweep: span))
            if level + 1 < levels && entry.directory && span > 0.012 {
                try divide(disk, entry, onDisk, levels, level + 1, angle, span, color)
            }
            angle += span
            remainder -= size
        }
        if remainder > 0 {
            parts.append(Part(id: parts.count, item: folder, other: true, size: remainder, color: -1,
                              level: level, start: angle, sweep: Double(remainder) / Double(total) * sweep))
        }
    }
}

private extension DiskDiagram.Part {
    var tint: Color {
        if color < 0 { return Color(red: 0.32, green: 0.36, blue: 0.42) }
        return Color(hue: (0.59 + Double(color) * 0.382).truncatingRemainder(dividingBy: 1),
                     saturation: 0.79 - Double(level) * 0.1, brightness: 0.67 + Double(level) * 0.12)
    }
    var percent: String { sweep.formatted(.percent.precision(.fractionLength(1))) }
    var hint: String { title + " · " + bytes(size) + " · " + percent }
}

struct DiskTiles: View {
    let diagram: DiskDiagram
    let choose: (DiskDiagram.Part) -> Void

    private struct Tile: Identifiable {
        let part: DiskDiagram.Part
        let rect: CGRect
        var id: Int { part.id }
    }
    private func split(_ items: ArraySlice<DiskDiagram.Part>, _ rect: CGRect) -> [Tile] {
        guard let first = items.first else { return [] }
        if items.count == 1 { return [Tile(part: first, rect: rect)] }
        let total = items.reduce(0) { $0 + $1.sweep }
        var prefix = first.sweep
        var cut = items.startIndex + 1
        while cut < items.endIndex - 1 {
            let next = prefix + items[cut].sweep
            if abs(total * 0.5 - next) > abs(total * 0.5 - prefix) { break }
            cut += 1
            prefix = next
        }
        let horizontal = rect.width >= rect.height
        let (a, b) = rect.divided(atDistance: (horizontal ? rect.width : rect.height) * (prefix / total),
                                  from: horizontal ? .minXEdge : .minYEdge)
        return split(items[..<cut], a) + split(items[cut...], b)
    }

    var body: some View {
        GeometryReader { area in
            ForEach(split(diagram.legend[...], CGRect(origin: .zero, size: area.size))) { tile in
                let part = tile.part
                let rect = tile.rect.insetBy(dx: 2, dy: 2)
                if rect.width > 5 && rect.height > 5 {
                    Button { choose(part) } label: {
                        ZStack {
                            RoundedRectangle(cornerRadius: 9).fill(part.tint)
                            if rect.width > 40 && rect.height > 20 {
                                VStack(spacing: 5) {
                                    Text(part.title).bold().lineLimit(1).truncationMode(.middle)
                                    if rect.height > 50 {
                                        Text(bytes(part.size) + (rect.width > 140 ? " · " + part.percent : ""))
                                            .font(.caption).lineLimit(1)
                                    }
                                }.foregroundStyle(.white).padding(.horizontal, 6)
                            }
                        }.frame(width: rect.width, height: rect.height).clipped()
                    }
                    .buttonStyle(.plain).help(part.hint).accessibilityLabel(part.hint)
                    .position(x: rect.midX, y: rect.midY)
                }
            }
        }
    }
}

struct DiskRings: View {
    let diagram: DiskDiagram
    let nested: Bool
    let total: Int64
    let choose: (DiskDiagram.Part) -> Void
    @ViewState private var hovered: Int?
    private func sector(_ part: DiskDiagram.Part, _ size: CGSize) -> Path {
        let center = CGPoint(x: size.width / 2, y: size.height / 2)
        let radius = min(center.x, center.y)
        let band = radius * 0.67 / (nested ? 3 : 1)
        let outer = radius * 0.33 + CGFloat(part.level + 1) * band
        let gap = min(0.001, part.sweep * 0.08)
        let from = Angle.degrees((part.start + gap - 0.25) * 360)
        let to = Angle.degrees((part.start + part.sweep - gap - 0.25) * 360)
        var path = Path()
        path.addArc(center: center, radius: outer - 1, startAngle: from, endAngle: to, clockwise: false)
        path.addArc(center: center, radius: outer - band, startAngle: to, endAngle: from, clockwise: true)
        path.closeSubpath()
        return path
    }

    var body: some View {
        HStack(spacing: 20) {
            GeometryReader { area in
                ZStack {
                    ForEach(diagram.parts) { item in
                        let shape = sector(item, area.size)
                        shape.fill(item.tint).contentShape(shape)
                            .opacity(hovered == nil || hovered == item.id ? 1 : 0.7)
                            .onHover { present in hovered = present ? item.id : hovered == item.id ? nil : hovered }
                            .onTapGesture { choose(item) }.help(item.hint)
                            .accessibilityLabel(item.hint).accessibilityAddTraits(.isButton)
                            .accessibilityAction { choose(item) }
                    }
                    Text(bytes(total)).bold().lineLimit(1).minimumScaleFactor(0.65)
                        .frame(width: min(area.size.width, area.size.height) * 0.31)
                        .allowsHitTesting(false)
                }.frame(width: area.size.width, height: area.size.height)
            }
            ScrollView {
                VStack(spacing: 3) {
                    ForEach(diagram.legend) { item in
                        Button { choose(item) } label: {
                            HStack {
                                Circle().fill(item.tint).frame(width: 10, height: 10)
                                Text(item.title).lineLimit(1).truncationMode(.middle)
                                Spacer()
                                Text(bytes(item.size)).monospacedDigit()
                                Text(item.percent).foregroundStyle(.secondary).font(.caption)
                            }.padding(.vertical, 6).contentShape(Rectangle())
                        }.buttonStyle(.plain).help(item.hint)
                    }
                }
            }.frame(minWidth: 235, maxWidth: 350)
        }
    }
}
