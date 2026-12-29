# cliknwin 0.23.0 for Mac

[Русский](macOS.ru.md) · [Release v0.23.0](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0) · [Source](../Mac) · [Mac build 52638048196](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638048196)

cliknwin runs on macOS 13 or later. The main window and Quick Search use AppKit and WebKit and share a local Python process over pipes. The GitHub Actions packages include Python.

## Get the app

1. Open **Apple menu → About This Mac** to check your processor. Mac and Windows share the [v0.23.0 release page](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0).
2. Under **Assets**, choose `cliknwin-macOS-arm64.zip` for Apple Silicon or `cliknwin-macOS-x86_64.zip` for Intel. If the release or your ZIP is still pending, wait for publication.
3. If you have an earlier copy, quit cliknwin with **⌘Q**. Closing the window leaves the menu bar app running. Extract the ZIP and move **cliknwin.app** to **Applications**, replacing the previous copy. Open the app and check its version in **Preferences**.

**Install this version manually.** Earlier builds will not install it automatically. The Mac app has an ad hoc signature and no Apple notarization. Gatekeeper may block the first launch. You can also [build from source](#build-from-source).

![Home on macOS](mac-home.png)

## Check for cliknwin updates

Choose **Preferences → Check for updates** for a one-time check. cliknwin requests the public list of releases from GitHub without requiring an account or GitHub CLI. It looks for a newer stable version with a Mac ZIP for your processor. Both shared `vX.Y.Z` tags and Mac-specific `macos-vX.Y.Z` tags qualify. Drafts, prereleases and Windows-only packages are excluded.

**Check at startup, at most once a day** is off by default. Turn it on to allow automatic checks. A failed attempt also starts the 24-hour interval. You can still check manually at any time.

When a newer version is available, **GitHub ↗** opens its release page. **Remind me later** pauses reminders for 24 hours. **Skip this version** suppresses reminders for that version only. To undo either choice, select **Resume reminders** in Preferences. You download and install the app yourself. Use **Store → App updates** for Homebrew packages.

## Store

The default **Apps for Mac** view lists compatible applications. Choose **Command-line tools** to find utilities such as `gh`, or **Entire catalog** to browse both. Search by name, package ID, category or common alias. Store also recognizes many queries typed with the wrong Russian or English keyboard layout.

![Store on macOS with the Shifrus test build and two GitHub downloads](mac-store.png)

### Three ZIPs for manual installation

| App | How to get it |
|---|---|
| Shifrus 1.4.8 · test build | Choose **Save ZIP** on the first card. The universal archive comes with the Actions build and works offline without Homebrew or GitHub CLI. Only this card exports Shifrus. Batch operations and profiles skip it. |
| Click’n’Translate 1.8.3 | Choose **Download ZIP**. GitHub CLI fetches the release for your processor. Requires macOS 13.4 or later. |
| Softbeam 1.2.0 | Choose **Download ZIP**. GitHub CLI fetches the universal release. |

For the two GitHub downloads, install GitHub CLI and sign in with `gh auth login`. After you confirm, cliknwin checks each ZIP’s size, SHA-256, app identity, version and processor support. It verifies the macOS quarantine marker and saves the archive in **Downloads** without overwriting existing files. To install, open the archive yourself and move the app to **Applications**. cliknwin leaves the app closed.

### First launch

FreeSpace prepares a temporary home-folder summary in the background. It skips hidden top-level folders, Library, Desktop, Documents, Downloads, Pictures, Music and Movies. The snapshot can be reused for five minutes. Turn off preparation in Preferences if needed. Choose a specific folder for a focused scan. macOS may request separate permissions for broader access.

In **Cleanup**, analyze first and review all eligible caches across pages before moving files to Trash. Downloads and logs are excluded from bulk selection. The advanced section sets the minimum age, seven days by default. Uninstaller displays local app icons. Select Music or Spotify before using the playback buttons in the header.

### Homebrew packages

On macOS 14 and later, open **Store → Install Homebrew** if needed. Install Apple Command Line Tools first if prompted. cliknwin checks the pinned package size, SHA-256, Apple installer signature and Gatekeeper assessment before opening Installer. Complete the system prompts and return to Store. No password is collected by cliknwin.

The [base catalog](../Mac/backend/catalog.json) has **332 Homebrew packages** (213 casks and 119 formulae), plus the two GitHub releases. Shifrus appears when its archive and checksum are bundled. At launch, cliknwin filters the catalog by macOS version, processor and Rosetta availability. Counts vary by Mac and by filter. Reopen cliknwin after installing Rosetta or upgrading macOS.

Use native Homebrew at `/opt/homebrew/bin/brew` on Apple Silicon or `/usr/local/bin/brew` on Intel. You can mark favorites, select several packages, cache downloads, install and review package history. Installation may still need a connection, dependencies or administrator approval. **App updates** checks Homebrew-managed packages and lets you ignore individual updates. Some apps update themselves.

- **Applications** — Quit the app and its helpers. In **Uninstaller**, review the app and optional data matched by bundle ID before moving them to Trash. Services, extensions and Homebrew receipts can remain. If Store finds a receipt without the app, check for a relocated copy before reinstalling. Follow the vendor’s instructions for apps with a dedicated uninstaller.
- **Formulae** — Review the version, location and dependent packages before reinstalling or removing a formula. cliknwin blocks these actions for pinned, active or multi-version formulae and those needed by other packages. Homebrew removal is permanent and bypasses Trash.

## Settings and profiles

**Appearance** and **System** offer 40 switches and four menus for Finder view, Dock position, accent color and selection color. Select changes, review the list and choose **Apply**. Some preferences take effect at next sign-in. Automatic appearance stays under macOS control.

1. In **Profiles**, start with a preset, import local JSON or use a public GitHub file link with an authenticated `gh`. cliknwin reads its own JSON versions 1–3 and supported WinUtil application lists. The limit is 256 KiB and 1,000 choices.
2. Compare current and proposed values, review skipped items and select apps. **Include installed apps** adds recognized catalog entries. **Save JSON** exports the selection as v3. **My setup** keeps a local copy.
3. **Apply** asks for confirmation before changing preferences, installing Homebrew packages or downloading selected GitHub ZIPs. **Restore settings** restores the last profile’s preference changes. Direct preference edits have a separate **Undo**. A conflicting external change can block restoration. Undo leaves installed software and downloaded archives in place.

## Quick Search

Press **⌘2** to open the floating search window. In **Preferences**, you can register **⌃⌥Space** globally, save a search shortcut and start indexing your home folder at launch. Closing the main window keeps cliknwin in the menu bar. **⌘Q** quits the app and cancels its timers.

![Quick Search on macOS](mac-search.png)

| Action | Shortcut or example |
|---|---|
| Find a setting or catalog entry | ⌘K in the main window |
| Select and open a result | ↑ ↓ and Return |
| Show the item in Finder | ⌘Return |
| Copy the path | ⌘C when no query text is selected |
| Show size, age and sort options | ⇧⌘F |
| Rebuild the index | ⌘R in the search field |
| Search by wildcard and exclude drafts | `*.pdf !draft` |
| Search for two formats | `ext:png;jpg` |

Choose a folder to limit the search. Apps and partial results are available while cliknwin builds a temporary SQLite index. During an active file search, macOS FSEvents lets cliknwin refresh changed directories. Dropped events trigger a rescan. If monitoring is unavailable, the active search periodically rebuilds the index. Access restrictions can leave items out of results.

## Other tools and limits

| Area | What to expect |
|---|---|
| FreeSpace, Cleanup and Duplicates | Explore charts and treemaps, filter by type and size, export CSV and compare snapshots. Review caches, logs and exclusions. Downloads are opt-in. The duplicate finder rechecks SHA-256 before trashing and protects the oldest copy. Shared APFS blocks, clones and inaccessible files affect totals. |
| Disks & memory | Inspect mounted volumes and verify the file system without repair. See resident memory for each app’s main process and request a normal quit for eligible apps. |
| System | Review hardware, system extensions and diagnostics, change DNS for one network service or request a local Time Machine snapshot. A local `.pkg` must pass signature and Gatekeeper checks before you can open it in Apple’s Installer for approval. |
| Login items | Manage login apps and preview XML profiles by bundle ID. Inspect LaunchAgents and LaunchDaemons. macOS controls third-party background services. |
| Finder and utilities | Select a file or folder in Finder and choose **Services → cliknwin**. Customize individual folder icons and wallpaper, preview batch renames, undo the last rename in this session, clean plain text, inspect open files, make ZIPs, prevent sleep or schedule sleep, restart or shutdown. |
| Media | Control Music or Spotify from cliknwin or the menu bar. Image conversion uses macOS tools. Audio and video conversion requires FFmpeg. Single-video YouTube downloads also require yt-dlp. Both tools are in Store. |

Windows registry changes, MSI, WinGet, Explorer extensions, taskbar hooks, INF driver maintenance, NTFS MFT and DISM operations are Windows-specific. Imports skip unsupported choices. The `mac:` and `brew:` entries in exported profiles are for other Macs. Always-on-top applies to cliknwin’s own window.

Local profiles, logs, exclusions and rollback files live under `~/Library/Application Support/cliknwin`. macOS may request folder access or permission to automate a selected application.

## Build from source

On a Mac with Xcode Command Line Tools and Python 3.9 or later, start in the root of the `macos` branch.

```bash
cd Mac
python3 -B -m unittest discover -s tests -v
bash build.sh
build/cliknwin.app/Contents/MacOS/cliknwin --smoke
open build/cliknwin.app
```

The basic build uses local Python and omits Shifrus. For a self-contained build, run `bash tools/runtime.sh` and then `bash build.sh "$PWD/build/python"` from `Mac`. The runtime script downloads a pinned release of python-build-standalone with `gh` and checks SHA-256. To include Shifrus, pass the path to `Shifrus-macos-universal.zip` as the second argument to `build.sh`. The [workflow](../.github/workflows/macos.yml) builds that ZIP from a fixed revision.

To compare the catalog with local checkouts of the official Homebrew taps, run `python3 tools/catalog.py /path/to/homebrew-cask /path/to/homebrew-core` from `Mac`.

### What the installation checks cover

The workflow targets GitHub-hosted macOS 15 machines on Apple Silicon and Intel. It extracts the packaged app into `/Applications`, verifies its signature and exercises WebKit views and search with sample files. A separate preferences test writes, reads and restores values in an isolated domain.

The [live Store test](../Mac/tests/live_install.py) on the `macos` branch selects one unused formula and one unused cask. It checks installation, skipping an already installed package, profile export and import, reinstallation, removal and history. The ZIP check verifies all three archives without launching their apps. These checks cover a sample of the catalog. See the [run logs](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638048196) for each job’s status.
