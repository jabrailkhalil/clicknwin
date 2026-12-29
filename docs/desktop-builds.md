# cliknwin for Windows · 0.22.3 preview 1

[Windows x64 build](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [Source](https://github.com/jabrailkhalil/clicknwin/tree/971d6d48a63802ad1f8948d8c958ff59861e364c) · [macOS packages](macOS-build.md) · [Shifrus](https://github.com/jabrailkhalil/shifrus/blob/macos/docs/desktop.md)

## Установка на Windows

1. Скачайте **cliknwin-Windows-x64** со страницы сборки. При загрузке через браузер распакуйте архив GitHub Actions один раз.
2. Выберите один вариант. Для проверки в отдельной папке распакуйте весь `cliknwin-portable.zip`, оставьте `portable.txt` рядом с программой и откройте `cliknwin.exe`. Для установки в текущую учётную запись используйте `cliknwin-setup.msi`. Сборка для разработки не подписана.
3. Для обновления с MSI 0.22.2 закройте приложение, значок в трее и отдельный поиск. Запустите новый MSI напрямую. Установщик сохраняет прежнюю папку и обновляет существующие ярлыки. Для portable сначала сохраните резервную копию папки Data. Распакуйте пакет в отдельную папку, перенесите в неё копию Data и проверьте параметры.
4. **Ctrl+K** переводит фокус в поиск настроек. Отдельный поиск файлов запускается через `cliknwin.Search.exe`. В новой шапке перетаскивайте окно за свободное место между названием, поиском и кнопками. Двойной щелчок разворачивает и восстанавливает окно. Щелчок по логотипу открывает системное меню.

Это предварительная сборка из ветки `macos`. В стабильном выпуске 0.22.2 ещё используется прежнее оформление. Старые идентификаторы профилей и каталогов оставлены для совместимости.

![Главная в тёмной теме](home-dark.png)

[Светлая тема](home-light.png) · [Компактный вид](windows-compact.png) · [Результаты поиска настроек](windows-settings-search.png) · [Поиск файлов](windows-search.png)

## Download and verify

For a separate copy extract the entire portable ZIP into a writable directory and keep `portable.txt`. Run `cliknwin.exe` or open `cliknwin.Search.exe` independently. Close the app, tray host and search before upgrading an MSI installation. Run the new MSI directly as the current user. This development build is unsigned. The previous stable release uses the old file names.

```powershell
gh run download 52631762732 --repo jabrailkhalil/clicknwin --name cliknwin-Windows-x64
Get-FileHash -Algorithm SHA256 cliknwin-portable.zip,cliknwin-setup.msi
```

| File | SHA-256 |
| --- | --- |
| cliknwin-portable.zip | `98ace0355996e085b06971c42959eb0c6e24c6da11f40122a95c5c86aa83b274` |
| cliknwin-setup.msi | `f732733901c81f74c386afe4eb233f4a16de4289a3bad623d29c79c733a8fe5b` |
| cliknwin.Search.exe (inside the portable ZIP) | `3393ec551ac5c7ccdd1930334404840c8de94b7356caf85b699e689fc5e8b831` |

## Tested scope

The [Windows workflow](../.github/workflows/windows.yml) built the WPF app and standalone search on Windows Server 2025. It installed the public 0.22.2 MSI after checking its digest, upgraded to this build, checked both Start menu shortcuts and the existing startup link, then uninstalled the app. A separate clean MSI install and uninstall also passed.

The [window test](../Source/Checks/Window.ps1) captures both themes in six languages, the minimum window size, a settings query, live language switching and an alternate Windows compatibility profile. It checks the operating system's hit targets for caption dragging, resizing, search and window controls. The hosted job exercises native maximize, restore, minimize and close, cancels a press released outside the maximize button and checks the maximized work area. The screenshots are WPF client renders. Manually check the Windows 11 Snap flyout, touch input and transitions between monitors with different DPI settings on the target hardware.
