import SwiftUI
import UniformTypeIdentifiers

struct MacReleases: View {
    let model: Workspace
    @Environment(\.dismiss) private var dismiss
    @ViewState private var job: Task<Void, Never>?
    @ViewState private var progress = 0.0
    @ViewState private var result: Saved?
    @ViewState private var errorText: String?

    private struct Saved {
        let file: URL
        let signature: MacReleaseArchive.Signature
        let digest: String
    }

    var body: some View {
        @Bindable var center = model.releases
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 12) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 50, height: 50)
                VStack(alignment: .leading) {
                    Text(MacReleaseTarget.current.title + " · macOS").font(.title2.bold())
                    Text(tr("Установлена версия", "Installed version") + " · \(MacRelease.installed)").foregroundStyle(.secondary)
                }
                Spacer()
                Button(tr("Проверить", "Check")) {
                    result = nil
                    errorText = nil
                    center.check()
                }.disabled(center.busy || job != nil)
            }
            Toggle(tr("Проверять GitHub при запуске и каждые 6 часов", "Check GitHub at launch and every 6 hours"),
                   isOn: $center.automatic)
            Text(tr("Загрузка только по запросу. Приложение не запускает ZIP и не заменяет текущую версию.",
                    "Downloads require your approval. The ZIP is never launched and the current app is never replaced."))
                .font(.callout).foregroundStyle(.secondary)
            if let date = center.checked {
                Text(tr("Последняя проверка", "Last checked") + " · " + date.formatted()).foregroundStyle(.secondary)
            }
            if center.busy {
                ProgressView().progressViewStyle(.linear)
            } else if let message = center.errorText {
                Text(message).foregroundStyle(.orange).textSelection(.enabled)
            } else if let release = center.release {
                details(release)
            } else if center.checked != nil {
                Text(tr("В последних 30 публикациях нет подходящего стабильного ZIP для macOS.",
                        "No compatible stable macOS ZIP in the latest 30 releases."))
            }
            if let errorText { Text(errorText).foregroundStyle(.orange).textSelection(.enabled) }
            if let result { report(result) }
            if !center.skipped.isEmpty {
                HStack {
                    Text(tr("Пропущена версия", "Skipped version") + " · " + center.skipped)
                    Spacer()
                    Button(tr("Вернуть", "Restore")) { center.skipped = "" }
                }
            }
            Divider()
            HStack {
                Link("GitHub Releases ↗", destination: MacRelease.releases)
                Spacer()
                Button(tr("Закрыть", "Close")) { dismiss() }.keyboardShortcut(.cancelAction)
            }
        }
        .padding(22).frame(width: 540)
        .onDisappear { job?.cancel() }
    }

    @ViewBuilder private func details(_ item: MacRelease) -> some View {
        if item.version <= MacRelease.installed {
            Text(tr("Обновлений для Mac не найдено.", "No newer Mac release found."))
        } else if model.releases.skipped != item.version.description {
            VStack(alignment: .leading, spacing: 10) {
                Text(item.filename + " · " + bytes(item.bytes)).font(.headline)
                if job != nil {
                    ProgressView(value: progress)
                    HStack {
                        Text(progress < 1 ? tr("Загрузка", "Downloading") :
                                tr("Проверка SHA-256 и подписи", "Checking SHA-256 and signature"))
                        Spacer()
                        Button(tr("Отмена", "Cancel")) { job?.cancel() }
                    }
                } else {
                    if item.checksum == nil {
                        Text(tr("В выпуске нет подходящего файла .sha256. Загрузка недоступна.",
                                "This release lacks a matching .sha256 file. Download unavailable.")).foregroundStyle(.orange)
                    }
                    HStack {
                        Button(tr("Скачать и проверить…", "Download and verify…")) { download(item) }
                            .disabled(item.checksum == nil)
                        Link(tr("Что нового ↗", "Release notes ↗"), destination: item.page)
                        Spacer()
                        Button(tr("Пропустить", "Skip version")) { model.releases.skipped = item.version.description }
                    }
                }
            }.panel()
        }
    }

    @ViewBuilder private func report(_ saved: Saved) -> some View {
        HStack {
            Text(tr("ZIP сохранён", "ZIP saved")).font(.headline)
            Spacer()
            Button(tr("Показать в Finder", "Reveal in Finder")) { reveal(saved.file) }
        }
        Text("SHA-256 · " + saved.digest).font(.system(.caption, design: .monospaced)).textSelection(.enabled)
        switch saved.signature {
        case .adHoc:
            Text(tr("Подпись ad hoc. Целостность проверена, личность разработчика не подтверждена.",
                    "Ad hoc signature. File integrity checked. The developer’s identity is unverified.")).foregroundStyle(.orange)
        case .signed(let team):
            Text(tr("Статическая подпись проверена. Издатель и нотариальное заверение не проверялись.",
                    "Static signature checked. Publisher identity and notarization were not verified.") +
                 (team.map { " · Team ID " + $0 } ?? "")).foregroundStyle(.secondary)
        }
    }

    private func download(_ item: MacRelease) {
        guard job == nil, item.checksum != nil else { return }
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.zip]
        panel.nameFieldStringValue = item.filename
        guard panel.runModal() == .OK, let url = panel.url else { return }
        errorText = nil
        result = nil
        progress = 0
        job = Task {
            defer { job = nil }
            do {
                let archive = try await MacReleaseDownload.load(item) { value in
                    await MainActor.run { progress = value }
                }
                try Task.checkCancellation()
                try await archive.save(to: url)
                result = Saved(file: url, signature: archive.signature, digest: archive.digest)
                model.log(item.target.title + " · \(item.version) · SHA-256 " + archive.digest)
            } catch {
                if !Task.isCancelled { errorText = error.localizedDescription }
            }
        }
    }
}
