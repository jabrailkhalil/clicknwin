<div align="center">
  <h1>cliknwin for Mac</h1>
  <p>macOS 13+ · Apple Silicon and Intel · Mac Store · Shifrus · 6 languages</p>

[**Mac builds**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52635496469) · [Install and build](docs/macOS.md) · [Русский](docs/macOS.ru.md) · [Checksums and search previews](docs/macOS-build.md)

  <img src="docs/mac-home.png" alt="cliknwin on Mac" width="100%">
</div>

The macOS branch includes Finder and Dock preferences, profiles, Store, FreeSpace, cleanup and Quick Search. Press **⌘2** to search files, folders and applications. Open Preferences to enable **⌃⌥Space** across apps. Store includes a local archive of Shifrus 1.4.8 for Mac that can be saved offline.

---

<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin</h1>
  <strong>One app for Windows 10 and 11</strong>
  <p>Set up your apps, find files and see what fills your drives. Save your choices in one profile for your next PC.</p>
  <p>Windows 11 x64 · Windows 10 x64 · .NET Framework 4.8 · Free · 6 languages</p>

**English** &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**Windows preview with the new window design · 0.22.3 preview 1**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [SHA-256](docs/desktop-builds.md)

Get **cliknwin-Windows-x64** under Artifacts. Extract the GitHub download, then choose the MSI or unzip the portable app and open `cliknwin.exe`. Use **Ctrl+K** to search settings from the title bar.

**Stable release downloads**

[**Install with MSI ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) &nbsp; · &nbsp; [**Portable ZIP ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) &nbsp; · &nbsp; [Release notes](https://github.com/jabrailkhalil/clicknwin/releases/latest) &nbsp; · &nbsp; [clickn.dev](https://clickn.dev/en/clicknwin/)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-en.png">
  <img alt="cliknwin · One app for Windows 10 and 11" src="docs/home-light-en.png" width="100%">
</picture>
</div>

## Windows compatibility

cliknwin [checks the Windows build](Source/Platform.cs) at every launch, including when you move the portable folder to another PC. Settings search and setup profiles show compatible options. On import, hover over the skipped count to see which settings were left out.

| Version | cliknwin features |
| --- | --- |
| **Windows 10 and 11** | File search, cache cleanup, app removal and updates, and player source exclusions. You can opt in to open a separate search window when typing in Start. |
| **[Windows 10](Source/FolderIcons.cs)** | Regular folders, ZIP files and File Explorer shortcuts use standalone ICO files. Changing regular folder icons system-wide requires administrator rights. On Windows 10, you can also use small taskbar buttons and show a separate button for each window. |
| **[Windows 11](Source/Catalog.cs)** | Customize the File Explorer context menu and taskbar alignment. The taskbar’s End task command requires build `22621.2361` or later. |
| **[Windows 11 build](Source/TaskbarChoices.cs)** | Separate taskbar buttons for each window require `22621.2361` or later. Small taskbar icons require `26100.4484` or later. |

**0.22.2** was tested on Windows 11 with real and simulated build numbers. A native Windows 10 test is pending. We withdrew 0.22.1 after Microsoft Defender flagged its executable. Do not restore quarantined files.

## Get started

| Windows x64 | Pick a format |
| --- | --- |
| [**MSI**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) | Adds cliknwin and Search to Start and registers the uninstaller in Windows. Run as a regular user. |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) | Extract the entire ZIP into a writable folder and run clicknwin.exe. Settings stay in Data. No automatic startup or installer registration. Keep portable.txt beside the app. |
| [**Offline ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) | The extended archive includes installers for Click’n’Translate, Visual C++ and DirectX, plus tools for .NET Framework. Some tasks still require internet access. |
| [**Search EXE**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/ClickNWin.Search.exe) | cliknwin Search · *.pdf · *.png · *.docx |

🌐 The globe menu follows Windows or sets a language manually. New translations are in beta.

### Update cliknwin

Select the download arrow at the top of the window to choose a mode. By default, cliknwin checks GitHub at startup and every 6 hours and notifies you of new releases. Automatic mode installs updates and returns to the tray when cliknwin is in the tray and Search is closed. Manual mode checks only when you open the update window.

Portable uses ZIP and installed copies use MSI. Search updates with cliknwin. The app verifies the manifest signature, version and SHA-256 before installation.

> [!IMPORTANT]
> Beta with a self-signed certificate. Windows may show an unknown publisher. Verify the download. If antivirus reports a threat, stop and report it.
>
> [SHA-256 checksums](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt) · [SHA256SUMS.txt.p7s](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt.p7s) · [VerifyDownload.ps1](Source/VerifyDownload.ps1)

```powershell
.\Source\VerifyDownload.ps1 -File .\clicknwin-setup.msi
```

## 261 entries in Store

Choose browsers, messengers, games and utilities by category, then install your selection together. Check the source of each app in the catalog. Xynapse and Xynapse Light follow separate GitHub releases.

In the development build, [Shifrus](https://clickn.dev/en/shifrus/) is the first pick in Store. Choose **Portable** and a folder. cliknwin checks the latest stable Windows ZIP before unpacking it. Firefox integration is optional.

On Home, Save settings writes supported Windows settings to JSON. Full profile lets you add apps. Preview changes before importing.

![Recommendations by category in Store](docs/programs-en.png)

### Uninstaller

Install through the catalog to record selected registry changes before and after setup. No always-on registry service. After uninstall, review matching leftovers and back up selected keys before removal.

**PuTTY 0.85 test** · Windows Installer removed all 10 files and 10 registry keys tracked in the MSI. cliknwin verified zero remaining from that list. A broader scan could not read one key.

| MSI | files | keys | left |
| :--- | ---: | ---: | ---: |
| PuTTY 0.85 x64 | 10 | 10 | 0 |

> Select cliknwin in Uninstaller to remove the MSI edition. Data is kept by default. The optional checkbox recycles user settings, logs and file backups and permanently removes saved startup entries from the registry. It affects shared profiles. Active Windows themes and other apps stay. For Portable, exit and remove only its dedicated folder.

## FreeSpace & cliknwin Search

Explore drive usage by folder, open a chart segment in Explorer and check the path before moving files to the Recycle Bin. Search accepts wildcards such as `*.pdf`.

### How fast is file search?

| Windows 11 x64 | *.txt |
| :--- | ---: |
| cliknwin Search | **0.034 ms** |
| Windows Search (OLE DB) | 13.86 ms |

10,000 files · 100 matches · median of 21 queries on one Windows 11 PC. Warm indexes, no UI. cliknwin ran in memory. Windows Search included SQL and OLE DB. Building our index took 22.95 ms separately.

[Reproduce the test](Source/Checks/SearchBenchmark.ps1) · [JSON](docs/search-benchmark-0.21.0.json) · [FreeSpace / NTFS](docs/freespace-test.md)

## Color-code your folders

Pick individual folders or change the full set. Customize cursors, shortcut arrows and the taskbar. Create a restore point before replacing system icons.

![cliknwin · Color-code your folders](docs/appearance-en.png)

- **Startup** · Drop a shortcut into Startup. One tray app can run playback controls, taskbar effects and a live index. Disable sign-in launch to keep them off until you start them yourself.
- **Cleanup** · Review cache sizes first. Downloads and the Recycle Bin require explicit selection. Emptying the bin is permanent. Windows changes and third-party installers can write to the registry even in Portable mode.

## Move your setup

Export a JSON profile, open it on another PC and review changes before applying. You can also load a preset from GitHub.

[Explorer + QuickLook](Source/Presets/work.json) · [Dark](Source/Presets/night.json) · [Click’n’Translate + Softbeam](Source/Presets/author.json)

## Build and test

C# · WPF · .NET Framework 4.8 · Windows PowerShell 5.1 · [WiX 5](Source/Packaging)

```powershell
.\Source\build.ps1 -Destination .\bin
.\Source\Standalone\BuildSearch.ps1 -Destination .\bin
powershell.exe -STA -NoProfile -File .\Source\Checks\Verify.ps1 -Exe .\bin\cliknwin.exe
```

[Checks](Source/Checks) · [Libraries & licenses](Source/Libraries) · [W11 Cursors © Jepri Creations](https://www.deviantart.com/jepricreations) · [Softbeam](Source/Softbeam/README.md) · [GitHub Issues](https://github.com/jabrailkhalil/clicknwin/issues)

---

[clickn.dev](https://clickn.dev/en/clicknwin/) · [@jabrailkhalil](https://github.com/jabrailkhalil)
