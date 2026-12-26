<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="92">
  <h1>Click'n'Win</h1>
  <p><strong>Set up Windows once. Take your favorite settings and apps to your next PC.</strong></p>
  <p>Windows 11 x64 &nbsp; · &nbsp; .NET Framework 4.8 &nbsp; · &nbsp; English · Русский · 简体中文</p>
  <p>
    <a href="https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip"><strong>Download for Windows</strong></a>
    &nbsp; · &nbsp; <a href="https://github.com/jabrailkhalil/clicknwin/releases/latest">Release notes</a>
    &nbsp; · &nbsp; <a href="#build-from-source">Build from source</a>
    &nbsp; · &nbsp; <a href="README.ru.md">Русский</a>
  </p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-en.png">
    <img alt="Click'n'Win home screen with basic setup, file tools, dark mode and custom presets" src="docs/home-light-en.png" width="100%">
  </picture>
</div>

## Download and run

| Windows x64 | Choose this package if… |
| --- | --- |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) · 25 MB | You want to start with Click'n'Win and download extra apps as needed. |
| [**Offline bundle**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) · 372 MB | You want local copies of the Click'n'Translate, Visual C++ and DirectX installers, plus .NET tools. Some features still need internet access. |

1. Extract the entire ZIP into a folder you want to keep. Run **clicknwin.exe** as a regular user.
2. On the home screen, choose **Quick setup**. Review the proposed changes and clear anything you want to skip.
3. Choose **Apply**. Check **Activity log** to see what changed.

**New in 0.20.1** · [FreeSpace](#freespace) scans supported NTFS SSDs faster and uses less memory when you rescan. Open **Skipped** to see which folders Windows denied access to and which paths disappeared during the scan.

This release uses a self-signed project certificate for clicknwin.exe. Windows may show an unknown publisher or a SmartScreen warning. No certificate needs to be installed. Some Windows changes require administrator approval.

### Check your download

Download **SHA256SUMS.txt** and **SHA256SUMS.txt.p7s** alongside your ZIP from the [release page](https://github.com/jabrailkhalil/clicknwin/releases/latest). Get [VerifyDownload.ps1](Source/VerifyDownload.ps1) separately from the corresponding source tag. In Windows PowerShell, run the following command in that folder, adjusting the filename for the offline bundle.

```powershell
.\VerifyDownload.ps1 -File .\clicknwin-portable.zip
```

The verifier compares the signature against the project certificate pinned in the script and checks the file hash. It leaves Windows trust settings unchanged.

### Cleanup

**All caches** and **Recommended** leave personal files alone. Choose **Downloads** or **Recycle Bin** explicitly and select **Review**. In Downloads, only top-level files created and last modified over 30 days ago are preselected. Check or uncheck individual files, or select all eligible files. Subfolders, links and common partial downloads are skipped.

Emptying the Recycle Bin permanently deletes its current contents across drives. If both boxes are checked, the bin is emptied first. Downloads then go into the bin and their size is excluded from reclaimed space. For caches alone, **Clean up** deletes the selected cache files immediately. Close busy apps and press **F5** to rescan.

### FreeSpace

![FreeSpace showing three levels of a sample folder as concentric rings](docs/freespace-en.png)

Open **FreeSpace** below **Cleanup**, choose a local drive or drop a folder onto the sidebar tab. The scan continues while you use other pages. It reads directory metadata and skips links to other locations, offline placeholders and inaccessible paths. Check **Skipped** for a breakdown and example paths. On supported NTFS solid-state drives, FreeSpace uses up to eight readers, capped at half the logical processor count. Other drives use one.

| To find out… | Use |
| --- | --- |
| Which folder is growing? | **Tree**. Expand with the arrow, enter a folder by its name and go up with Backspace. Press **F5**, then choose **… → Changes since last scan**. |
| Where does the space go? | **Map**. Click a rectangle to zoom in or switch to **Rings** to see three levels together. |
| Which files should I review? | **Files** or **Ctrl+F**. Search by name or path, filter by size or age, or find empty folders. Counts cover all matches. The list shows up to 1,000 files, largest first. |
| How much space does a file type take? | **Types**. Select an extension to see the corresponding files in this folder and its subfolders. |
| Which files have identical contents? | **… → Find duplicates**. This optional step reads eligible files of matching sizes and compares SHA-256 hashes. The results omit one reference file per group. |
| How do I keep a report? | **… → Export folder to CSV** saves paths and metadata. **Save scan snapshot** records folder paths and their logical sizes for later comparison against the same root. Keep reports private if file names are sensitive. |

Select the size in the header to switch between logical size and NTFS allocation when available. Allocation counts hard links once, at the first path visited. Volume metadata, inaccessible folders and skipped files can cause totals to differ from Windows drive properties.

Scanning never removes files. Right-click a file to reveal it in Explorer, copy its path or request a move to the Recycle Bin. Recycling requires confirmation.

## Languages and tools

Click'n'Win follows the Windows display language. It supports Russian, English and Simplified Chinese, with English as the fallback. Use the globe next to the Click'n'Win name to switch languages or return to **Use Windows language**. This per-user preference works offline and takes effect immediately. Search accepts terms in all three languages, in any order. If nothing matches, it also tries the other English or Russian keyboard layout without changing your input.

Open **Utilities** for four quick actions. They work locally without installing PowerToys.

## What you can do

| Task | How it works |
| --- | --- |
| **Install apps** | Select multiple apps, review their download sources and install them together. Point Click'n'Win to a portable app you already have. |
| **Free up space** | Compare cache sizes, choose categories and see which files were locked or skipped. |
| **Customize Explorer** | Show file extensions, start in This PC, change folder colors and adjust shortcut arrows. |
| **Set up the taskbar** | Adjust transparency and put media controls where you want them. |
| **Keep awake** | Prevent automatic sleep for 15, 30, 60 or 120 minutes, or until Click'n'Win closes. Keeping the display on is optional. |
| **Batch rename** | Drop files, preview a case-sensitive replacement in their names and undo the last batch before exiting. File extensions stay intact. |
| **Read text from a screenshot** | Press Ctrl + K, type **OCR**, then open or install Click'n'Translate. Capture and recognition happen in that app. |
| **Clean up text** | Paste plain text, join lines, then copy or save as TXT. Use Ctrl + Z to undo joining lines. |
| **Adjust the mouse** | Locate the pointer with Ctrl, hide it while typing or change pointer acceleration. Windows remembers the settings. |
| **Manage startup** | Drop a local desktop app or shortcut on **Startup** in the sidebar or anywhere on its page. Review the paths and select **Enable**. This affects the next sign-in for your Windows account. |

| App selection | Folder colors and shortcuts |
| :---: | :---: |
| [![Apps in the dark theme](docs/programs-en.png)](docs/programs-en.png) | [![Choosing a folder color in the dark theme](docs/appearance-en.png)](docs/appearance-en.png) |

> [!IMPORTANT]
> Create a restore point before replacing system icons. Finish any file transfers first, since Explorer may restart. A Windows update can restore the original icons.

## Take your setup with you

Open **My preset** to save a selection as JSON. On another PC, load the file from disk or GitHub and review the choices before applying them.

- [**File management**](Source/Presets/work.json) shows extensions and hidden files, adds Copy path, and selects Everything and QuickLook.
- [**Dark mode**](Source/Presets/night.json) switches Windows and supported apps to a dark theme.
- [**Apps by ClickN**](Source/Presets/author.json) pairs [Click'n'Translate](https://github.com/jabrailkhalil/clickntranslate) for text and screenshot translation with [Softbeam](https://github.com/jabrailkhalil/Softbeam) for screen lighting during video calls.

**Shortcuts** &nbsp; <kbd>Ctrl</kbd> + <kbd>K</kbd> Search &nbsp; · &nbsp; <kbd>Esc</kbd> Clear search &nbsp; · &nbsp; <kbd>F5</kbd> Refresh

## Build from source

For a signed Windows build, see the [Authenticode release guide](Source/WindowsSigning.md) (Russian). The regular development build below is unsigned.

Click'n'Win uses C# and WPF. Download the [source ZIP](https://github.com/jabrailkhalil/clicknwin/archive/refs/heads/main.zip) or clone the repository. Open Windows PowerShell in the project root. The build script uses the .NET Framework compiler included with Windows.

```powershell
.\Source\build.ps1
.\clicknwin.exe
```

To run the [verification suite](Source/Checks) after building, use Windows PowerShell in STA mode.

```powershell
powershell.exe -NoProfile -STA -File .\Source\Checks\Verify.ps1
```

The [command catalog](Source/Каталог.md) maps 190 commands in Russian to their identifiers in the source. See [third-party components and licenses](Source/Libraries) and the [Softbeam build guide](Source/Softbeam/README.md).

## Report a problem

[Open an issue](https://github.com/jabrailkhalil/clicknwin/issues/new) with your Windows build, Click'n'Win version, steps to reproduce and the exact error message. Remove personal information from screenshots before sharing them.

---

Built by [@jabrailkhalil](https://github.com/jabrailkhalil)
