<div align="center">
  <img src="docs/brand.png" alt="" width="92">
  <h1>Click'n'Win</h1>
  <p><strong>Set up Windows once. Take your favorite settings and apps to your next PC.</strong></p>
  <p>Windows 11 x64 &nbsp; · &nbsp; .NET Framework 4.8 &nbsp; · &nbsp; Russian interface</p>
  <p>
    <a href="https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip"><strong>Download for Windows</strong></a>
    &nbsp; · &nbsp; <a href="https://github.com/jabrailkhalil/clicknwin/releases/latest">Release notes</a>
    &nbsp; · &nbsp; <a href="#build-from-source">Build from source</a>
    &nbsp; · &nbsp; <a href="README.ru.md">Русский</a>
  </p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark.png">
    <img alt="Click'n'Win home screen with basic setup, file tools, dark mode and custom presets" src="docs/home-light.png" width="100%">
  </picture>
</div>

## Download and run

| Windows x64 | Choose this package if… |
| --- | --- |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) · 24 MB | You want to start with Click'n'Win and download extra apps as needed. |
| [**Offline bundle**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) · 372 MB | You want local copies of the Click'n'Translate, Visual C++ and DirectX installers, plus .NET tools. Some features still need internet access. |

1. Extract the entire ZIP into a folder you want to keep. Run **clicknwin.exe** as a regular user.
2. On the home screen, choose **Базовая настройка** (Basic setup). Review the proposed changes and clear anything you want to skip.
3. Choose **Применить** (Apply). Check **Журнал действий** (Activity log) to see what changed.

Version 0.16.1 is an unsigned test build. The [release page](https://github.com/jabrailkhalil/clicknwin/releases/latest) includes SHA-256 checksums and known limitations. Some system changes require administrator approval.

## What you can do

| Task | How it works |
| --- | --- |
| **Install apps** | Select multiple apps, review their download sources and install them together. Point Click'n'Win to a portable app you already have. |
| **Free up space** | Compare cache sizes, choose categories and see which files were locked or skipped. |
| **Customize Explorer** | Show file extensions, start in This PC, change folder colors and adjust shortcut arrows. |
| **Set up the taskbar** | Adjust transparency and put media controls where you want them. |
| **Manage startup** | Drag a shortcut into the startup list or toggle an existing entry. |

| App selection | Folder colors and shortcuts |
| :---: | :---: |
| [![Choosing three apps for installation in the light theme](docs/programs.png)](docs/programs.png) | [![Choosing a folder color in the dark theme](docs/appearance.png)](docs/appearance.png) |

> [!IMPORTANT]
> Create a restore point before replacing system icons. Finish any file transfers first, since Explorer may restart. A Windows update can restore the original icons.

## Take your setup with you

Open **Мой набор** (My preset) to save a selection as JSON. On another PC, load the file from disk or GitHub and review the choices before applying them.

- [**File tools**](Source/Presets/work.json) shows extensions and hidden files, adds Copy path, and selects Everything and QuickLook.
- [**Dark mode**](Source/Presets/night.json) switches Windows and supported apps to a dark theme.
- [**Author’s apps**](Source/Presets/author.json) pairs [Click'n'Translate](https://github.com/jabrailkhalil/clickntranslate) for text and screenshot translation with [Softbeam](https://github.com/jabrailkhalil/Softbeam) for screen lighting during video calls.

**Shortcuts** &nbsp; <kbd>Ctrl</kbd> + <kbd>K</kbd> Search &nbsp; · &nbsp; <kbd>Esc</kbd> Clear search &nbsp; · &nbsp; <kbd>F5</kbd> Refresh

## Build from source

Click'n'Win uses C# and WPF. Download the [source ZIP](https://github.com/jabrailkhalil/clicknwin/archive/refs/heads/main.zip) or clone the repository. Open Windows PowerShell in the project root. The build script uses the .NET Framework compiler included with Windows.

```powershell
.\Source\build.ps1
.\clicknwin.exe
```

To run the [verification suite](Source/Checks) after building, use Windows PowerShell in STA mode.

```powershell
powershell.exe -NoProfile -STA -File .\Source\Checks\Verify.ps1
```

The [command catalog](Source/Каталог.md) maps 187 Russian UI entries to their identifiers in the source. See [third-party components and licenses](Source/Libraries) and the [Softbeam build guide](Source/Softbeam/README.md).

## Report a problem

[Open an issue](https://github.com/jabrailkhalil/clicknwin/issues/new) with your Windows build, Click'n'Win version, steps to reproduce and the exact error message. Remove personal information from screenshots before sharing them.

---

Built by [@jabrailkhalil](https://github.com/jabrailkhalil)
