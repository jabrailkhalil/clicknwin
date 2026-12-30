import SwiftUI

extension Page {
    var tip: String {
        switch self {
        case .home:
            tr("Начни с базовой настройки или загрузи свой набор. Через ⌘K можно найти функцию на любом из шести языков.",
               "Start with Basic setup or load your own preset. Use ⌘K to find a feature in any of the six languages.")
        case .store:
            tr("Выбери программы и проверь очередь перед установкой. Обновления доступны для пакетов Homebrew. Профиль можно сохранить через ⌘S.",
               "Select apps and review the queue before installing. Updates cover Homebrew packages. Press ⌘S to save a profile.")
        case .apps:
            tr("Открой сведения о программе и проверь связанные файлы. Удаление самой программы и её данных выбирается отдельно.",
               "Open an app’s details and inspect its related files. Removing the app and removing its data are separate choices.")
        case .board:
            tr("Выбери папку или диск. Изучи карту, кольца или дерево и сохрани снимок для сравнения. Дубликаты проверяются по содержимому.",
               "Choose a folder or volume. Explore the map, rings or tree and save a snapshot for comparison. Duplicate detection checks contents.")
        case .file:
            tr("Введи часть имени или маску *.pdf. Поиск по дискам использует Spotlight. Выбери папку для собственного индекса и фонового обновления.",
               "Enter part of a name or a pattern like *.pdf. All-volume search uses Spotlight. Choose a folder for a dedicated index and background refresh.")
        case .clean:
            tr("Проверь файлы по категориям и исключи нужные. Для освобождения места после переноса в Корзину её можно очистить отдельно.",
               "Review files by category and exclude anything you need. Empty Trash separately to reclaim space after moving files there.")
        case .appearance:
            tr("Выбери значки, Finder, Dock, рабочий стол или курсор. Перед применением параметров проверь список изменений и резервную копию.",
               "Choose icons, Finder, Dock, desktop or pointer. Review changes and the backup before applying settings.")
        case .context:
            tr("Выбери файлы в Finder и открой «Службы» в контекстном меню. Команды также можно вызвать отсюда, перетащив файлы в окно.",
               "Select files in Finder and open Services in the shortcut menu. You can also drop files here to use these actions.")
        case .optimization:
            tr("Параметры сгруппированы по задачам. Отметь нужные изменения. Часть настроек вступит в силу после повторного входа.",
               "Settings are grouped by task. Review your selection. Some changes take effect after signing in again.")
        case .drivers:
            tr("Проверь устройства и расширения или сохрани файлы расширения в ZIP. Для установки используй подписанный пакет производителя.",
               "Inspect devices and extensions or back up extension files to ZIP. Use a signed vendor package for installation.")
        case .components:
            tr("Выбери установку, обновление или загрузку пакетов Homebrew в кэш. Для работы с видео понадобятся FFmpeg и yt-dlp.",
               "Choose to install, upgrade or cache Homebrew packages. Video downloads require FFmpeg and yt-dlp.")
        case .tools:
            tr("Файлы, текст, сеть, экранная подсветка и питание доступны здесь и через ⌘K. Обработку медиа можно остановить.",
               "Open file, text, network, screen light and power tools here or with ⌘K. Media processing can be stopped.")
        case .startup:
            tr("Настрой запуск при входе и сочетание клавиш поиска. Чтобы показать программы автозагрузки, разреши управление System Events.",
               "Configure login and the search shortcut. Allow control of System Events to list login items.")
        case .player:
            tr("Перетащи аудиофайлы или подключи Music либо Spotify. Мини-плеер можно закрепить поверх окон и переместить.",
               "Drop audio files or connect Music or Spotify. Move the mini player or pin it above other windows.")
        case .journal:
            tr("В журнале сохраняется до 120 записей. Фильтр действует и при экспорте. Полный вывод Homebrew доступен до выхода.",
               "Activity holds up to 120 entries. The filter also applies to export. Homebrew output is available until quit.")
        case .device:
            tr("Выбери отчёт и при необходимости отфильтруй строки. Проверка тома и поиск обновлений запускаются отдельной кнопкой.",
               "Choose a report and filter lines as needed. Volume verification and update checks start only when requested.")
        case .setup:
            tr("Открой готовый набор и выбери, что применить. Сохрани свой набор, чтобы повторить настройку позже.",
               "Open a preset and select what to apply. Save your own preset to repeat this setup later.")
        case .transfer:
            tr("Загрузи JSON с диска или GitHub. Проверь совместимые настройки и пропуски. Программы попадут в очередь Store для отдельного подтверждения.",
               "Load JSON from a file or GitHub. Review compatible settings and skipped entries. Confirm app installation separately in Store.")
        }
    }
}

struct PageGuide: View {
    @Bindable var model: Workspace
    var body: some View {
        VStack(alignment: .leading, spacing: 13) {
            HStack {
                art(model.page.rawValue).resizable().scaledToFit().frame(width: 26, height: 26)
                Text(model.page.title).font(.headline)
                Spacer()
                Button { model.guide = false } label: { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.plain).keyboardShortcut(.cancelAction)
                    .help(tr("Закрыть", "Close"))
            }
            Text(model.page.tip).fixedSize(horizontal: false, vertical: true)
            if model.page == .store, ShifrusArchive.bundled != nil {
                Text("Shifrus").bold()
                ShifrusGuide()
            }
            Divider()
            Grid(alignment: .leading, horizontalSpacing: 12, verticalSpacing: 7) {
                GridRow { Text("⌘K").bold(); Text(tr("Поиск настроек", "Search settings")) }
                GridRow { Text("⌘O").bold(); Text(tr("Сканировать папку…", "Scan folder…")) }
                GridRow { Text("⌘F").bold(); Text(tr("Поиск файлов", "File search") + " / Store") }
                GridRow { Text("⌘I · ⌘S").bold(); Text(tr("Список программ", "App list")) }
            }.font(.callout)
            HStack {
                open("README", tr("Открыть руководство", "Open guide"))
                open("PARITY.ru", tr("Сравнение с Windows", "Windows comparison (RU)"))
            }
        }.padding(17).frame(width: 344)
    }
    @ViewBuilder private func open(_ name: String, _ label: String) -> some View {
        if let file = Bundle.main.url(forResource: name, withExtension: "md") {
            Button(label) {
                let app = URL(fileURLWithPath: "/System/Applications/TextEdit.app")
                NSWorkspace.shared.open([file], withApplicationAt: app, configuration: NSWorkspace.OpenConfiguration())
            }
        }
    }
}
