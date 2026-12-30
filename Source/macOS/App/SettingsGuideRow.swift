import SwiftUI

struct SettingsGuideRow: View {
    let model: Workspace
    let guide: SettingsGuide

    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text(guide.title).bold()
                Text(guide.detail).foregroundStyle(.secondary).font(.callout).textSelection(.enabled)
            }
            Spacer(minLength: 0)
            Button {
                if guide == .recents,
                   let finder = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.finder").first,
                   finder.activate(options: []) { return }
                if !NSWorkspace.shared.open(guide.destination) {
                    model.report(tr("Не удалось открыть раздел", "Could not open settings") + " · " + guide.title)
                }
            } label: {
                Label(tr("Открыть", "Open"), systemImage: "arrow.up.forward.square")
            }.buttonStyle(.bordered)
        }
    }
}
