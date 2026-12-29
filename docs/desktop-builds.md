# cliknwin for Windows · 0.23.0

[Windows x64 build](https://github.com/jabrailkhalil/clicknwin/actions/runs/52641195065) · [Source](https://github.com/jabrailkhalil/clicknwin/tree/dec7c5fccb72c61aa590c657824f5976e88ec213) · [macOS packages](macOS-build.md) · [Shifrus](https://github.com/jabrailkhalil/shifrus/blob/macos/docs/desktop.md)

## Установка на Windows

1. Откройте [выпуск 0.23.0](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0) и выберите нужный файл в разделе Assets.
2. Выберите один вариант. Для проверки в отдельной папке распакуйте весь `cliknwin-portable.zip`, оставьте `portable.txt` рядом с программой и откройте `cliknwin.exe`. Для установки в текущую учётную запись используйте `cliknwin-setup.msi`. Временный самоподписанный сертификат Windows не подтверждает издателя. Не добавляйте сертификат в доверенные.
3. Для обновления с MSI 0.22.2 закройте приложение, значок в трее и отдельный поиск. Запустите новый MSI напрямую. Установщик сохраняет прежнюю папку и обновляет существующие ярлыки. Для portable сначала сохраните резервную копию папки Data. Распакуйте пакет в отдельную папку, перенесите в неё копию Data и проверьте параметры.
4. **Ctrl+K** переводит фокус в поиск настроек. Отдельный поиск файлов запускается через `cliknwin.Search.exe`. В новой шапке перетаскивайте окно за свободное место между названием, поиском и кнопками. Двойной щелчок разворачивает и восстанавливает окно. Щелчок по логотипу открывает системное меню.

Версия 0.23.0 из ветки `macos` устанавливается вручную. В версии 0.22.2 ещё используется прежнее оформление. Старые идентификаторы профилей и каталогов оставлены для совместимости.

![Главная в тёмной теме](home-dark.png)

[Светлая тема](home-light.png) · [Компактный вид](windows-compact.png) · [Результаты поиска настроек](windows-settings-search.png) · [Поиск файлов](windows-search.png)

## Download and verify

For a separate copy extract the entire portable ZIP into a writable directory and keep `portable.txt`. Run `cliknwin.exe` or open `cliknwin.Search.exe` independently. Close the app, tray host and search before upgrading an MSI installation. Run the new MSI directly as the current user. The temporary self-signed certificate is not trusted by Windows. Do not install it. This release requires manual installation. The previous stable release uses the old file names.

```powershell
gh release download v0.23.0 --repo jabrailkhalil/clicknwin --pattern cliknwin-portable.zip --pattern cliknwin-setup.msi
Get-FileHash -Algorithm SHA256 cliknwin-portable.zip,cliknwin-setup.msi
```

| File | SHA-256 |
| --- | --- |
| cliknwin-portable.zip | `fb50f185c1e2b0fa98619b0d77ddf71556a65669b5206007700c1801e50cf195` |
| cliknwin-setup.msi | `e9595391e5bc312b0357a901911c9bcb38e4b85c0b4ec673623b7f5cdf9de793` |
| cliknwin.Search.exe (inside the portable ZIP) | `15c746db083f8b5b3970efe822b309ad7b9511720af639ca947ecfd0dba312a2` |

## Tested scope

The [Windows workflow](../.github/workflows/windows.yml) built the WPF app and standalone search on Windows Server 2025. It installed the public 0.22.2 MSI after checking its digest, upgraded to this build, checked both Start menu shortcuts and the existing startup link, then uninstalled the app. A separate clean MSI install and uninstall also passed.

The [window test](../Source/Checks/Window.ps1) captures both themes in six languages, the minimum window size, a settings query, live language switching and an alternate Windows compatibility profile. It checks the operating system's hit targets for caption dragging, resizing, search and window controls. The hosted job exercises native maximize, restore, minimize and close, cancels a press released outside the maximize button and checks the maximized work area. The screenshots are WPF client renders. Manually check the Windows 11 Snap flyout, touch input and transitions between monitors with different DPI settings on the target hardware.
