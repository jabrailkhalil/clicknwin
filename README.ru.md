<div align="center">
  <h1>cliknwin для Mac</h1>
  <p>macOS 13+ · Apple Silicon и Intel · Магазин для Mac · Shifrus · 6 языков</p>

[**Сборки для Mac**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52630382794) · [Установка и возможности](docs/macOS.ru.md) · [Сравнение с Windows](docs/platforms.ru.md) · [English](docs/macOS.md) · [Контрольные суммы и вид поиска](docs/macOS-build.md)

  <img src="docs/mac-home.png" alt="Главная страница cliknwin для Mac" width="100%">
</div>

В ветке macos доступны настройки Finder и Dock, перенос профилей, магазин, FreeSpace, очистка и быстрый поиск. Нажмите **⌘2** для поиска файлов, папок и приложений. Чтобы вызывать поиск из других программ, включите **⌃⌥Пробел** в настройках. В магазине для Mac есть встроенный ZIP с Shifrus 1.4.8, который можно сохранить без сети.

---

<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin</h1>
  <strong>Windows 10 и 11 в одном приложении</strong>
  <p>Установи нужные программы, найди файлы и посмотри, чем занят диск. Сохрани свой набор в одном профиле для следующего ПК.</p>
  <p>Windows 11 x64 · Windows 10 x64 · .NET Framework 4.8 · Бесплатно · 6 языков</p>

[English](README.md) &nbsp; · &nbsp; **Русский** &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**Windows с новым интерфейсом · 0.22.3 preview 1**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [SHA-256](docs/desktop-builds.md)

В разделе Artifacts скачайте **cliknwin-Windows-x64**. Распакуйте загрузку GitHub, затем выберите MSI или разверните portable-архив и откройте `cliknwin.exe`. Для поиска настроек в заголовке окна нажмите **Ctrl+K**.

**Стабильный выпуск**

[**Установить MSI ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) &nbsp; · &nbsp; [**Portable ZIP ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) &nbsp; · &nbsp; [Описание релиза](https://github.com/jabrailkhalil/clicknwin/releases/latest) &nbsp; · &nbsp; [clickn.dev](https://clickn.dev/ru/clicknwin/)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark.png">
  <img alt="cliknwin · Windows 10 и 11 в одном приложении" src="docs/home-light.png" width="100%">
</picture>
</div>

## Совместимость с Windows

При каждом запуске cliknwin [определяет сборку Windows](Source/Platform.cs), даже если перенести папку Portable на другой ПК. В поиске и наборах видны совместимые настройки. При импорте наведите указатель на число пропущенных параметров, чтобы увидеть их названия.

| Версия | Возможности cliknwin |
| --- | --- |
| **Windows 10 и 11** | Поиск файлов, очистка кэша, удаление и обновление программ, исключение источников в плеере. Открытие отдельного окна поиска при вводе в «Пуске» включается по желанию. |
| **[Windows 10](Source/FolderIcons.cs)** | Для обычных папок, ZIP и ярлыков Проводника используются отдельные файлы ICO. Для смены значков обычных папок во всей системе нужны права администратора. На Windows 10 также можно включить мелкие кнопки панели задач и отдельную кнопку для каждого окна. |
| **[Windows 11](Source/Catalog.cs)** | Настройки контекстного меню Проводника и расположения кнопок панели задач. Команда «Завершить задачу» на панели задач доступна со сборки `22621.2361`. |
| **[Сборка Windows 11](Source/TaskbarChoices.cs)** | Раздельные кнопки окон — с `22621.2361`. Маленькие значки панели задач — с `26100.4484`. |

**0.22.2** проверили на Windows 11 с реальными и тестовыми номерами сборок. Проверка на самой Windows 10 ещё предстоит. Выпуск 0.22.1 снят после срабатывания Microsoft Defender на его EXE. Не восстанавливайте файлы из карантина.

## С чего начать

| Windows x64 | Выбери формат |
| --- | --- |
| [**MSI**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) | Добавляет cliknwin и поиск в «Пуск», а удаление в список приложений Windows. Запускай с обычными правами. |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) | Распакуй весь ZIP в папку с правом записи и запусти clicknwin.exe. Настройки останутся в Data. Нет регистрации установщика и автоматического запуска при входе. Оставь portable.txt рядом с программой. |
| [**Offline ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) | В расширенном архиве есть установщики Click’n’Translate, Visual C++ и DirectX, а также инструменты для .NET Framework. Для части операций всё равно нужен интернет. |
| [**Search EXE**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/ClickNWin.Search.exe) | cliknwin Search · *.pdf · *.png · *.docx |

🌐 В меню с глобусом выбери язык Windows или нужный язык вручную. Новые переводы пока в бета-тестировании.

### Обновление cliknwin

Нажми стрелку загрузки вверху окна и выбери режим. По умолчанию cliknwin проверяет GitHub при запуске и каждые 6 часов, затем сообщает о новом выпуске. В автоматическом режиме программа обновится и вернётся в трей, когда главное окно свёрнуто в трей и Search закрыт. В ручном режиме проверка запускается при открытии окна обновления.

Portable получает ZIP, установленная версия — MSI. Search обновляется вместе с cliknwin. Перед установкой программа сверяет подпись списка файлов, версию и SHA-256.

> [!IMPORTANT]
> Бета с самоподписанным сертификатом. Windows может показать неизвестного издателя. Проверь файл. Если антивирус обнаружил угрозу, остановись и сообщи о ней.
>
> [Контрольные суммы SHA-256](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt) · [SHA256SUMS.txt.p7s](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt.p7s) · [VerifyDownload.ps1](Source/VerifyDownload.ps1)

```powershell
.\Source\VerifyDownload.ps1 -File .\clicknwin-setup.msi
```

## 261 позиция в Store

В подборке программы разбиты по задачам. Выбери браузер, мессенджеры, игры и инструменты, затем установи их вместе. В каталоге виден источник каждого приложения. Xynapse и Xynapse Light получают свои выпуски с GitHub отдельно.

В сборке из исходников [Shifrus](https://clickn.dev/ru/shifrus/) стоит первым в разделе «Автор рекомендует» в Store. Нажми **Portable** и выбери папку. cliknwin проверит архив последнего стабильного релиза для Windows и распакует его. Firefox можно подключить отдельно.

На главной «Сохранить настройки» записывает поддерживаемые параметры Windows в JSON. В «Полном профиле» можно выбрать и программы. Импорт покажет изменения до применения.

![Программы в Store, разбитые по категориям](docs/programs.png)

### Удаление программ

При установке через каталог программа сравнивает выбранные ветки реестра до и после. Постоянной службы слежения нет. После удаления проверь найденные остатки. Перед очисткой выбранные ключи сохраняются в резервной копии.

**Тест с PuTTY 0.85** · Windows Installer удалил 10 файлов и 10 разделов реестра из списка MSI. cliknwin проверил список и подтвердил нулевой остаток. В расширенной проверке один раздел был недоступен.

| MSI | файлов | разделов | осталось |
| :--- | ---: | ---: | ---: |
| PuTTY 0.85 x64 | 10 | 10 | 0 |

> Выбери cliknwin в «Удалении программ», чтобы удалить MSI-версию. По умолчанию данные сохраняются. Дополнительная галочка отправляет настройки, журналы и файловые копии в корзину, а резервные записи автозагрузки в реестре удаляет безвозвратно. Профиль общий для обычных копий. Активные темы Windows и другие приложения остаются. Для Portable закрой программу и удали только её отдельную папку.

## FreeSpace & cliknwin Search

Сравни размеры папок, открой сектор диаграммы в Проводнике и проверь путь перед отправкой в корзину. Поиск понимает маски вроде `*.pdf`.

### Как быстро работает поиск?

| Windows 11 x64 | *.txt |
| :--- | ---: |
| cliknwin Search | **0.034 мс** |
| Windows Search (OLE DB) | 13.86 мс |

10 000 файлов, 100 совпадений, медиана 21 запроса на одном ПК с Windows 11. Готовые индексы, без отрисовки. cliknwin искал в памяти. Время Windows Search включает SQL и OLE DB. Построение нашего индекса заняло отдельно 22,95 мс.

[Повторить тест](Source/Checks/SearchBenchmark.ps1) · [JSON](docs/search-benchmark-0.21.0.json) · [FreeSpace / NTFS](docs/freespace-test.md)

## Различай папки по цвету

Выбери отдельные папки или весь набор. Настрой курсор, стрелки ярлыков и панель задач. Перед заменой системных значков создай точку восстановления.

![cliknwin · Различай папки по цвету](docs/appearance.png)

- **Автозагрузка** · Перетащи ярлык в «Автозагрузку». Одна программа в трее управляет плеером, оформлением панели и индексом поиска. Без запуска при входе эти функции потребуется запускать вручную.
- **Очистка** · Сначала проверь объём кэша. Загрузки и корзину нужно выбрать вручную. Очистка корзины необратима. Даже в Portable выбранные изменения Windows и сторонние установщики могут записывать данные в реестр.

## Перенеси настройки

Экспортируй профиль в JSON, открой на другом ПК и проверь изменения перед применением. Можно загрузить набор и с GitHub.

[Explorer + QuickLook](Source/Presets/work.json) · [Dark](Source/Presets/night.json) · [Click’n’Translate + Softbeam](Source/Presets/author.json)

## Сборка и тестирование

C# · WPF · .NET Framework 4.8 · Windows PowerShell 5.1 · [WiX 5](Source/Packaging)

```powershell
.\Source\build.ps1 -Destination .\bin
.\Source\Standalone\BuildSearch.ps1 -Destination .\bin
powershell.exe -STA -NoProfile -File .\Source\Checks\Verify.ps1 -Exe .\bin\cliknwin.exe
```

[Checks](Source/Checks) · [Libraries & licenses](Source/Libraries) · [W11 Cursors © Jepri Creations](https://www.deviantart.com/jepricreations) · [Softbeam](Source/Softbeam/README.md) · [GitHub Issues](https://github.com/jabrailkhalil/clicknwin/issues)

---

[clickn.dev](https://clickn.dev/ru/clicknwin/) · [@jabrailkhalil](https://github.com/jabrailkhalil)
