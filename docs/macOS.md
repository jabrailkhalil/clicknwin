# cliknwin for Mac

[Русский](macOS.ru.md) · [Source](../Mac) · [Mac builds](https://github.com/jabrailkhalil/clicknwin/actions?query=branch%3Amacos)

cliknwin runs on macOS 13 or later. The main window and Quick Search use AppKit and WebKit and share a local Python process over pipes. The GitHub Actions packages include Python.

## Get the app

1. Sign in to GitHub and open [build 52630382794](https://github.com/jabrailkhalil/clicknwin/actions/runs/52630382794) or a newer **cliknwin macOS** run. Check the job for your Mac and scroll to **Artifacts**.
2. Choose **cliknwin-macOS-arm64** for Apple Silicon or **cliknwin-macOS-x86_64** for Intel. Check **Apple menu → About This Mac** if unsure.
3. Extract the GitHub archive. You can compare the inner ZIP’s SHA-256 with the value printed by **Package native app** in the matching job. Extract that ZIP and move **cliknwin.app** to Applications.

The builds have an ad hoc signature and no Apple notarization. Gatekeeper may block the first launch. You can also [build from source](#build-from-source).

![Home on macOS](mac-home.png)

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

### Homebrew packages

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

Windows registry changes, MSI, WinGet, Explorer extensions, taskbar hooks, INF driver maintenance, NTFS MFT and DISM operations are Windows-specific. Imports skip unsupported choices. The `mac:` and `brew:` entries in exported profiles are for other Macs. Always-on-top applies to cliknwin’s own window. Manual update checks for cliknwin use `gh` to find stable `macos-vX.Y.Z` releases. The app does not replace itself in the background.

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

The [live Store test](../Mac/tests/live_install.py) on the `macos` branch selects one unused formula and one unused cask. It checks installation, skipping an already installed package, profile export and import, reinstallation, removal and history. The ZIP check verifies all three archives without launching their apps. These checks cover a sample of the catalog. See the [run logs](https://github.com/jabrailkhalil/clicknwin/actions/runs/52630382794) for each job’s results.
