# Click’n’Win for Mac

[Русский](macOS.ru.md) · [Source](../Mac) · [Mac builds](https://github.com/jabrailkhalil/clicknwin/actions?query=branch%3Amacos)

Click’n’Win runs on macOS 13 or later. Each GitHub Actions build contains the native app, a local WebKit interface and a private Python runtime. The two windows share one backend over local pipes.

## Get the app

1. Sign in to GitHub and open a successful **ClickNWin macOS** run. Scroll to **Artifacts**.
2. Select **ClickNWin-macOS-arm64** for Apple Silicon or **ClickNWin-macOS-x86_64** for Intel. Check **About This Mac** if unsure.
3. Extract the GitHub artifact and the ZIP inside it. Move **ClickNWin.app** to Applications.

The builds are ad hoc signed. They have no Apple notarization and Gatekeeper may block first launch. A local build from source is also available.

![Home on macOS](mac-home.png)

## Quick Search

Press **⌘2** to open the floating search window. In Preferences you can register **⌃⌥Space** for global use, save a search shortcut and start indexing your home folder at launch. Closing the main window keeps Click’n’Win in the menu bar. **⌘Q** quits the app and cancels its timers.

![Quick Search on macOS](mac-search.png)

| Action | Shortcut or example |
|---|---|
| Find a setting or catalog entry | ⌘K in the main window |
| Select and open a result | ↑ ↓ and Return |
| Show the item in Finder | ⌘Return |
| Copy the path | ⌘C when no query text is selected |
| Refresh the index | ⌘R in the search field |
| Search by wildcard and exclude drafts | `*.pdf !draft` |
| Search for two formats | `ext:png;jpg` |

Quick Search shows apps and partial results as it builds a temporary SQLite index. The active search refreshes periodically. To work with an item from Finder, select a file or folder and choose **Services → Click’n’Win**.

## Features and dependencies

| Area | Mac implementation |
|---|---|
| Profiles | Preview Click’n’Win JSON v1–3 and supported WinUtil lists, inspect skipped choices, save a preset and export settings with optional apps. Undo restores the last profile’s preferences. It leaves installations in place. |
| Store | 332 packages in the Homebrew catalog and two verified GitHub ZIPs. Search by category, save favorites, install in batches, prefetch packages and check for Homebrew upgrades. Click’n’Translate 1.8.3 requires macOS 13.4+. Install it and Softbeam 1.2.0 manually after the archive checks finish. |
| Uninstaller | Review .app bundles and selected matching data before moving them to Trash. Homebrew receipts, system services and extensions can remain. Follow vendor instructions for software with a dedicated uninstaller. |
| FreeSpace and cleanup | Explore folders, charts and treemaps, filter by type and size, export CSV and compare snapshots. Inspect caches and logs with exclusions. Downloads are opt-in. The duplicate finder rechecks SHA-256 before trashing and protects the oldest copy. Shared APFS blocks, clones and inaccessible files can affect totals. |
| Disks and memory | Inspect mounted volumes and verify the file system without repair. See resident memory for each app’s main process and request a normal quit for eligible apps. |
| Appearance and System | 36 Finder, Dock, desktop, typing and dialog preferences. Change wallpaper and individual folder icons, review hardware and diagnostics, manage DNS or request a local Time Machine snapshot. Some preferences take effect at next sign-in. |
| Login items | Manage login apps and preview XML profiles by bundle ID. macOS controls third-party background services. |
| Utilities | Preview batch renames, undo the last move in this session, clean plain text, keep the Mac awake, schedule sleep or shutdown, inspect open files, make ZIPs and convert images or media. Control Music or Spotify from Click’n’Win or the menu bar. |

Homebrew manages package installs. GitHub imports, release checks and developer downloads require an authenticated GitHub CLI. FFmpeg handles audio and video. YouTube downloads additionally require yt-dlp. These tools appear in Store. Local search, profiles and FreeSpace work independently.

### Windows compatibility

Windows registry, MSI, WinGet, Explorer extensions, taskbar hooks, INF driver maintenance, NTFS MFT and DISM operations are specific to Windows. Imports report unsupported settings and apps. The `brew:` choices in a Mac export are for use on another Mac. Folder customization applies to selected folders. Always-on-top controls Click’n’Win’s own window. Manual Mac update checks look for stable `macos-vX.Y.Z` release tags. The app does not install Windows updates or replace itself in the background.

Click’n’Win stores preferences, exclusions, logs and rollback files under `~/Library/Application Support/ClickNWin`. The activity log records time, operation and outcome. macOS may request access to folders or permission to automate a selected application.

## Build from source

On a Mac with Xcode Command Line Tools and Python 3.9 or later, start in the root of the `macos` branch.

```bash
cd Mac
python3 -B -m unittest discover -s tests -v
bash build.sh
build/ClickNWin.app/Contents/MacOS/ClickNWin --smoke
open build/ClickNWin.app
```

For a self-contained build, run `bash tools/runtime.sh` followed by `bash build.sh "$PWD/build/python"` from Mac. The runtime script downloads a pinned release of python-build-standalone with gh and checks its SHA-256. See the [build and test workflow](../.github/workflows/macos.yml) for both architectures.

To check the catalog against local Git checkouts of Homebrew’s two official taps, run `python3 tools/catalog.py /path/to/homebrew-cask /path/to/homebrew-core`. Availability still depends on macOS version and hardware.
