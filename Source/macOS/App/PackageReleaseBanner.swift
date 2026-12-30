import SwiftUI

struct MacReleaseBanner: View {
    let model: Workspace
    let open: () -> Void
    var body: some View {
        if let item = model.releases.notice {
            HStack {
                Label(tr("Доступна новая версия", "New version available") + " · \(item.version)", systemImage: "arrow.down.circle")
                Spacer()
                Button(tr("Подробнее", "Details"), action: open)
                Button { model.releases.dismissed = item.version } label: { Image(systemName: "xmark") }
                    .buttonStyle(.plain).help(tr("Закрыть", "Close"))
            }.panel()
        }
    }
}
