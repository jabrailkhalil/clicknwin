# cliknwin and Search for macOS · 0.2.0

[Русский](#русский) · [Windows feature comparison in Russian](PARITY.ru.md)

Three native SwiftUI editions for macOS 14 or newer. **ClicknWin.app** opens the dashboard. **ClicknWin Search.app** starts with file search, has separate preferences and can be installed on its own. **ClicknWin Portable.app** keeps its own data next to the app. Only the main build publishes Finder Services. All editions share Swift code and artwork from this repository.

## Moving from the macOS 13 client

The SwiftUI build is a preview with its own preferences, bundle identifiers and update channel. [Classic](../../Mac/) remains available for macOS 13 and existing installations. Export a JSON profile in Classic. Open it in SwiftUI under **Transfer to Mac** or use **⌘I** in Store for the app list alone. Review skipped items and platform requirements. Importing a list does not install packages. The two apps never silently overwrite one another.

The main and Portable CI builds include a verified Shifrus ZIP. Choose **Shifrus · ZIP…** in Store to save it without launching it. For local builds the optional SHIFRUS_ARCHIVE variable takes an absolute path to the same build input. Without it Store links to the project.

## Build and run

Use Xcode 26 with its command line tools and Python 3. The build compiles the shared Mac catalog and Homebrew pins into Swift. The installed app does not need Python. The binary deployment target is macOS 14. From the repository root run

    cd Source/macOS
    ./build.sh
    open dist/ClicknWin.app
    open "dist/ClicknWin Search.app"

Copy the app you want to `~/Applications` or `/Applications`. Quit any earlier copy first. Homebrew is optional and is never installed by the build. `./build.sh --debug` makes host-only bundles with separate identifiers and no Finder Services. `./package.sh` packages the last universal build, checks both slices, verifies both extracted app signatures, compares the contents and writes one SHA-256 file per ZIP. Use `./package.sh --dmg` for an additional read-only installer disk image. The script mounts it without opening Finder and verifies both installed editions against the originals before ejecting it.

For Portable, unpack the ZIP in its own writable folder. Keep **ClicknWin Portable Data** next to the app when moving it. This folder contains preferences, profiles, rollback files, icon backups and history. Portable skips self-registration at login. macOS, installers and Homebrew can still write system settings, permissions, caches and other data on the host. Only use a trusted data folder and quit before moving it.

These are locally signed ad hoc development builds. A SHA-256 match and an ad hoc signature detect some forms of damage. They do not authenticate the publisher. Use Developer ID signing and notarization for a public release. The updater looks for stable GitHub releases with `ClicknWin-macOS-<version>.zip`, `ClicknWin-Search-macOS-<version>.zip` or `ClicknWin-Portable-macOS-<version>.zip` assets. The matching `.zip.sha256` is required for in-app downloads. A saved ZIP never runs automatically.

## Start here

- Use **⌘K** for settings, apps, tools and reports. Search includes six UI languages and Russian/English keyboard layout corrections. Turn on **Windows** in the search sheet to look up all 202 original command names or IDs, see support levels and open Mac equivalents. Windows-only commands are disabled. **⌘O** scans a folder. **⌘F** goes to file search or the Store filter. **⌘I** imports an app selection and **⌘S** exports it. **⌘⇧/** opens section help.
- Use **Basic setup** or **Transfer to Mac** to preview a preset, save selected settings and apps or open JSON from disk or GitHub. Supported inputs include Windows cliknwin v1–v3, WinUtil and macOS v4. The preview lists skipped entries. An imported app list still requires installation approval in Store. Startup has its own XML property list for macOS login apps. Inspect launchd configuration, schedules and the status of individual agents or daemons on the Background services tab.
- **Store** has 429 Homebrew packages before compatibility checks, favorites, categories, an installation queue and update checks. Choose **Windows · 261** to find the original products and available Mac alternatives. Only matching products have selection checkboxes. Suggestions never enter the queue automatically. Choose **Set up…** if Homebrew is missing. Confirm each step to install Apple’s command line tools if needed, then download the pinned package, check its size, SHA-256, Developer ID and Gatekeeper assessment and open macOS Installer. The tool uses `/opt/homebrew/bin/brew` or `/usr/local/bin/brew`. Some installers may require an administrator in Terminal. **Applications** inventories bundles and Homebrew receipts. Inspect related data separately before moving anything to Trash. Choose **Download to cache…** in Store to fetch selected packages without installing. Homebrew requests dependencies for formulae only. Export the detected files to a new folder with `Packages.json` and `SHA256SUMS`. Installation may still need internet access.
- **FreeSpace** scans one selected volume or folder at a time. Compare snapshots, browse a tree, map or rings, export CSV and review duplicates. Folder scans skip symlinks, other mounts and offline files. Incomplete results are marked. Logical and allocated sizes can differ, especially on APFS. Reported allocation is not a guarantee of reclaimable space.
- **Search** supports masks such as `*.pdf`, phrases, exclusions, type filters and Quick Look. Choose **All** and use `*.app` or `ext:app;pkg` to include app bundles. Searching a selected folder stays within that folder. Spotlight examines up to 3,000 candidates and displays up to 500 matches. A complete selected-folder index counts all matches and displays up to 500. Optional background refresh uses FSEvents for complete indexes up to 500,000 entries. The original FreeSpace snapshot stays unchanged.
- **Cleanup** reviews caches, temporary items, Downloads and memory usage. Choose an age from 7 to 90 days. A saved cache selection can be scanned on demand or every 1, 7 or 30 days while the app runs. Background scans are off by default and never delete files. Crash reports and old Edge installers are manual only. Files go to Trash after confirmation. Emptying Trash through Finder is a separate irreversible action across mounted volumes. cliknwin shows the list and any available total, rechecks them before requesting deletion and checks for remaining items. Finder does not lock the contents during the operation.
- **Appearance** controls Finder, Dock, clock, pointer, colors and wallpaper. A separate Mission Control menu bar button is optional. Six Finder view options and thumbnail previews have individual review and restore controls. Icons can be customized for selected folders and aliases without rewriting the original app. **Context menu** works inside cliknwin and from Finder → Services. Create a compressed DMG or a directly readable APFS copy of a folder or app. The reverse action creates an uncompressed copy on APFS or HFS+. Direct copies are compared byte by byte, and code signatures are checked. The source stays in place. macOS may leave some or all files uncompressed. The allocated size shown for the copy does not predict the amount of free space gained. macOS controls the enabled Services list in Keyboard Shortcuts.
- **Components** installs, upgrades or caches 19 Homebrew formulae. FFmpeg handles media conversion, cwebp provides a WebP fallback, and downloads of individual YouTube links use yt-dlp with FFmpeg. Use only material you are allowed to download.
- **Utilities** includes batch rename with preview and undo, plain text, clipboard history, Vision OCR, DNS, a power timer, screen light, floating window preview and file type associations. System translation requires macOS 14.4+. The Desktop tool can reset the Quick Look cache and optionally add app quit controls to the menu bar. Force Quit may discard unsaved work. The player supports local audio, Music and Spotify. No system-wide audio driver is installed.
- **Drivers** reports devices and extensions, compares build numbers, exports ZIP backups and checks flat PKG or MPKG files. The vendor installer is still needed for installation. **Device** includes system reports, read-only hosts, volume verification and local Time Machine snapshots. The startup volume snapshot list is compared before and after a request. A snapshot on the source disk cannot replace an independent backup.

## Permissions and data

Program actions run as the signed-in user. macOS can request folder access and Automation permission for Finder, System Events, Music or Spotify. The floating preview only uses the window selected in the system picker, with no audio, file or network output. Close the preview to stop. In the OCR tool, **From window…** takes a single image of the window you select. Drag to select a region or recognize the entire image. The image stays in memory and recognition runs on the Mac. Clipboard history is opt-in, keeps up to 50 items in memory and may include sensitive text if the source app failed to mark it.

The activity log holds up to 120 entries. Entries can include file names, package IDs, versions and network information. Turn saving off or clear records in **Activity**. Review any exported report before sharing. Profiles, rollback files, icon backups and history are under `~/Library/Application Support/dev.clickn.clicknwin.mac/`, with a separate `.search` domain for Search. Settings backed by CFPreferences may take effect after a Finder or Dock relaunch, or the next login. An app rollback does not revert changes already made to the system.

Closing the main window can leave the menu bar item and background tools active. Use **⌘Q** to quit. Timers, power assertions and index monitoring last only while the process runs. GitHub update checks are manual unless periodic checks are explicitly enabled.

## Verification

Run the following from `Source/macOS`. The suites use disposable fixtures. They do not install or uninstall real packages, change login items or network settings, empty Trash, send player commands to other apps or schedule a shutdown.

    ./test.sh
    ./test.sh --native
    ./build.sh --check-launch
    ./build.sh
    ./package.sh --dmg
    ./integration.sh --archives

The launch check opens three short-lived apps with separate test identifiers. It checks that the right SwiftUI window appears first and searches three generated files in standalone Search. The native option adds eight Services requests using an isolated pasteboard, disposable Finder icon tests, a compressed disk image, APFS compression and expansion, optical character recognition, read-only reports, FSEvents and a silent generated WAV. The archives option runs the updater’s own checks against all three local ZIPs without a network request. See [the standalone benchmark](Tests/DiskBenchmark.swift) for an in-memory file-search measurement. The matrix and routing tests check command IDs, source titles, support labels and navigation targets. They cannot establish equivalence of Windows and macOS behavior.

## Русский

Для macOS 14+ в этой ветке развивается версия на SwiftUI. У неё отдельные настройки и канал обновлений. [Клиент для macOS 13+](../../Mac/) остаётся доступен, в том числе для уже установивших 0.23.0. Для переноса экспортируй JSON старого клиента и открой в разделе **Перенос на другой Mac**. Если нужны только программы, используй **⌘I** в Store. Проверь пропущенные пункты и требования к системе перед применением. Сам импорт ничего не устанавливает.

В основной и портативной сборках из GitHub Actions кнопка **Shifrus · ZIP…** сохраняет проверенный архив без запуска. При локальной сборке можно указать абсолютный путь к такому архиву в SHIFRUS_ARCHIVE. Если его нет, Store предложит ссылку на проект.

**ClicknWin.app** открывает главную страницу. **ClicknWin Search.app** сразу открывает поиск и может работать отдельно. **ClicknWin Portable.app** хранит свои данные рядом с программой. Все три сборки рассчитаны на macOS 14 и новее, Apple Silicon и Intel. У Search отдельные настройки. Команды Finder регистрирует основная программа.

### Сборка

Для сборки нужны Xcode 26, его инструменты командной строки и Python 3. Сборка включает общий каталог и контрольные суммы установщиков Homebrew в код Swift. Готовому приложению Python не нужен. Из корня репозитория выполни

    cd Source/macOS
    ./build.sh
    open dist/ClicknWin.app
    open "dist/ClicknWin Search.app"

Закрой старую версию и перенеси нужные приложения в `~/Applications` или `/Applications`. Команда `./build.sh --debug` создаёт тестовые приложения для архитектуры текущего Mac с отдельными настройками. Команда `./package.sh` проверяет обе архитектуры, собирает ZIP, распаковывает его для сравнения, проверяет подпись и сохраняет SHA-256. Команда `./package.sh --dmg` дополнительно создаёт образ с cliknwin и Search, подключает его для проверки файлов и подписей и отключает. Для установки перетащи нужное приложение в «Программы».

**Portable** распакуй из ZIP в отдельную папку с правом записи. Рядом появится `ClicknWin Portable Data` с настройками, профилями, резервными копиями значков и журналом. Перед переносом закрой программу и скопируй обе части. Используй только доверенную папку данных. Portable не регистрирует собственный автозапуск и службы Finder. Изменения настроек macOS, кэши Homebrew, разрешения и работа установщиков по-прежнему относятся к самому Mac.

Сборки подписаны локально ad hoc. Для распространения нужны подпись Developer ID и нотариализация. Проверка обновлений на GitHub запускается вручную или с твоего согласия при запуске и затем раз в шесть часов. Для загрузки в приложении требуются архив своей версии и файл `.zip.sha256`. Проверяются SHA-256, структура архива, идентификатор, версия и целостность подписи. У приложения с подписью ad hoc издатель остаётся неподтверждённым. Обновление не запускается автоматически.

### С чего начать

| Задача | Как выполнить |
| --- | --- |
| Найти функцию | Нажми **⌘K** и набери название на русском, английском, немецком, французском, испанском или китайском. Переключатель **Windows** ищет по названиям и идентификаторам всех 202 команд исходной версии. Результат показывает статус и открывает соответствующий раздел Mac. **⌘⇧/** открывает подсказку раздела. |
| Перенести набор | В «Базовой настройке» выбери готовый набор. В «Переносе на другой Mac» открой JSON с диска или GitHub. Поддерживаются профили Windows v1–v3, WinUtil и macOS v4. Список изменений и пропусков виден до применения. Профиль объектов входа отдельно сохраняется в XML plist. В «Автозагрузке» видны конфигурация и расписания launchd, можно проверить состояние выбранной службы. |
| Установить программы | В Store отметь нужные позиции из 429, проверь очередь и подтверди установку. В «Windows · 261» можно найти исходную программу и посмотреть встроенные инструменты или варианты замены. Только у совпадающих программ есть галочка выбора. Замены в очередь автоматически не добавляются. Если Homebrew отсутствует, нажми **Настроить…**. Когда нужны инструменты командной строки Apple, установи их и вернись в Store. После подтверждения cliknwin скачает совместимый пакет Homebrew, проверит размер, SHA-256, подпись и допуск Gatekeeper и откроет системный установщик. **⌘I** открывает список программ, **⌘S** сохраняет. Есть избранное, обновления, исключения и просмотр зависимых данных при удалении. |
| Подготовить установщики | В Store выбери «Загрузить в кэш…». Для формул запрашиваются зависимости. Для cask скачивается сам установщик. Найденные файлы можно скопировать в новую папку с описанием `Packages.json` и контрольными суммами `SHA256SUMS`. Для установки может понадобиться интернет. |
| Разобрать диск | **⌘O** выбирает папку или диск. Во FreeSpace доступны дерево, карта, кольца, фильтры, дубликаты, CSV и сравнение снимков. Фактически освобождённое место на APFS может отличаться от расчёта. |
| Найти файл | Нажми **⌘F**. В Store сочетание переходит к поиску программ. Поиск понимает маски, фразы и исключения. Пробел открывает Quick Look. Для поиска из любой программы выбери сочетание в «Автозагрузке». |
| Освободить место | В «Очистке» можно выбрать срок от 7 до 90 дней, сохранить набор кэшей и включить проверку каждые 1, 7 или 30 суток. Расписание выключено по умолчанию. Фоновая проверка никогда не удаляет файлы. Загрузки, отчёты о сбоях и старые установщики Edge просматриваются вручную. |
| Настроить Mac | «Оформление» и «Оптимизация» управляют Finder, Dock, часами, вводом, окнами, питанием и цветами. Для шести параметров представления Finder и показа эскизов есть отдельные резервные копии. Можно добавить кнопку Mission Control в строку меню. Для значков программ создаются псевдонимы, исходный пакет не меняется. Некоторые параметры применяются после перезапуска Finder, Dock или входа в систему. |
| Обработать файл | Выдели объекты в Finder → «Службы» или перетащи их на страницу «Контекстное меню». Для папки или приложения есть проверяемый DMG и сжатая копия APFS с доступом к файлам без извлечения. Обратная операция создаёт отдельную несжатую копию на APFS или HFS+. При копировании сверяются файлы и подписи приложений. Исходник остаётся на месте. macOS может оставить все файлы без сжатия. Размер выделенных блоков не показывает, сколько места освободится. Включение 22 служб и их сочетания регулирует macOS в настройках клавиатуры. |
| Подготовить медиа | В «Компонентах» есть установка, обновление и загрузка в кэш 19 пакетов. Для видео нужен FFmpeg, для резервного экспорта WebP — cwebp, для разрешённых загрузок отдельных роликов — yt-dlp и FFmpeg. |
| Работать с текстом | Доступны простой текст, история копирования, OCR через Apple Vision и системный перевод с macOS 14.4. В «Тексте с изображения» нажми «Из окна…», выбери окно в системном диалоге и выдели фрагмент или распознай всё окно. Снимок хранится в памяти, распознавание выполняется на Mac. Для произвольной области экрана нажми **⌃⇧⌘4**, затем «Из буфера обмена». |
| Использовать виджеты | В «Плеере» открой файлы или подключи Music и Spotify. У мини-плеера есть закрепление, прозрачность и положение. «Утилиты» включают экранную подсветку и плавающий просмотр выбранного окна. В «Рабочем столе и процессах» можно сбросить эскизы Quick Look или включить список программ в меню cliknwin. При принудительном завершении есть риск потерять несохранённые изменения. |
| Проверить систему | «Драйверы» показывают оборудование и расширения, сравнивают версии, сохраняют ZIP и проверяют установочные пакеты. Для повторной установки нужен пакет разработчика. В «Об устройстве» доступны отчёты, чтение hosts, проверка тома и локальный снимок Time Machine. Список снимков загрузочного тома сверяется до и после запроса. |

### Границы и хранение данных

- «Поиск» для всех дисков использует Spotlight. Проверяется до 3 000 кандидатов, выводится до 500 результатов. Для поиска приложений по маске выбери «Всё» и введи `*.app` или `ext:app;pkg`. При выборе папки поиск по маске ограничен этой папкой. Лимит её индекса от 500 тысяч до 8 миллионов записей зависит от памяти Mac. Сканирование не проходит по символьным ссылкам, другим томам и недоступным локально файлам. Программа отмечает неполные результаты.
- Фоновое обновление поиска включается вручную для полного снимка до 500 тысяч объектов. После изменений оно выполняется не чаще одного раза за 30 секунд. Исходный снимок FreeSpace сохраняется для сравнения.
- Для Finder, System Events и внешних плееров macOS может запросить разрешение «Автоматизация». Система также управляет доступом к папкам. Плавающий просмотр показывает копию выбранного в системном диалоге окна без звука, записи и отправки по сети. Закрытие копии завершает просмотр.
- Файлы перемещаются в Корзину с подтверждением. Очистка Корзины безвозвратно удаляет её содержимое на всех подключённых томах. Список и доступный размер перепроверяются перед командой Finder. После неё проверяется остаток. Во время самой операции Finder не блокирует состав Корзины.
- История буфера по умолчанию выключена. Она хранит до 50 новых текстов в памяти до отключения функции. Если исходная программа не помечает секретные данные, они тоже могут попасть в список.
- Журнал хранит до 120 записей, включая имена файлов, программы, версии и сведения о сетевых операциях. Сохранение отключается в журнале. Проверь отчёты перед передачей другим людям.
- Локальные профили, резервные копии настроек и значков, журнал находятся в `~/Library/Application Support/dev.clickn.clicknwin.mac/`. Для Search используется отдельный идентификатор с суффиксом `.search`. Настройки системы восстанавливаются отдельно от замены приложения.
- При закрытии окна приложение может остаться в строке меню. **⌘Q** завершает работу. Таймер, запрет сна и наблюдение за файлами действуют только пока запущен процесс.

[Сверка с Windows по всем 202 командам](PARITY.ru.md) перечисляет точные соответствия, частичные аналоги и отсутствующие функции. Реестр, MSI, INF, CompactOS, меню «Пуск» и другие компоненты Windows не эмулируются. Команда `./build.sh --check-launch` откроет и закроет три временные тестовые сборки, проверит стартовые окна и поиск среди трёх созданных файлов. Проверки `./test.sh`, `./test.sh --native` и `./integration.sh --archives` описаны [выше](#verification).
