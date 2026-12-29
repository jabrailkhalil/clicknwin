# cliknwin 0.23.0 for Mac

[Build 648ebd8](https://github.com/jabrailkhalil/clicknwin/actions/runs/52640672251) · [Source](https://github.com/jabrailkhalil/clicknwin/tree/648ebd860a5473abe654d9efb7ee05a00a25599a/Mac) · [Installation](macOS.md) · [Установка](macOS.ru.md)

Download the ZIP for your processor from [v0.23.0](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0). Each archive contains cliknwin.app.

| ZIP | SHA-256 |
|---|---|
| cliknwin-macOS-arm64.zip | `e0fbc7c013d72da6d43bd6172492ec8946eb906d1f16664dbf076210b9a4ee29` |
| cliknwin-macOS-x86_64.zip | `e800eee0155c966439c746383406bbb8aaa3d66fac219a6b266108d635839c51` |

Use GitHub CLI to select the archive for the current architecture.

```bash
gh release download v0.23.0 --repo jabrailkhalil/clicknwin --pattern "cliknwin-macOS-$(uname -m).zip"
shasum -a 256 "cliknwin-macOS-$(uname -m).zip"
```

## Verification

The macOS 15 jobs use Apple Silicon and Intel runners. Each runs 128 Python tests and ten JavaScript tests, compiles the Swift shell, checks the ad hoc signature and installs the packaged app in /Applications. The WebKit test opens 15 views, including a search for generated files. The app targets macOS 13 or later. These builds do not have Apple notarization.

The [live test](../Mac/tests/live_install.py) exercises the installed app’s backend. It installs the Homebrew formula **tree** and the **KeepingYouAwake** cask, checks repeated installation, export, reinstallation, removal and the action history. Homebrew can select different packages in subsequent runs. The test only covers these examples. Third-party login flows, system permission dialogs, shutdown timers and destructive operations on a personal Mac remain outside its scope.

Store includes a universal build of [Shifrus 1.4.8](https://github.com/jabrailkhalil/shifrus/tree/a3e3153158f087ad17f36f62b35d4825e1ac112e). The build job verifies the app’s bundle identifier, signature and two CPU slices. The SHA-256 of this independently packaged ZIP is `3b7c2e38e4d0086d9746afb39adcd98458a4fce5b8986591926e51129213d85d`. The four files in the embedded Shifrus app are byte-for-byte identical to those in the [standalone Shifrus build](https://github.com/jabrailkhalil/shifrus/actions/runs/52638001839). The test exports it from the installed app and verifies the archives of Click’n’Translate and Softbeam. The Store leaves these apps for the user to open.

See [Windows builds and checksums](desktop-builds.md) for the redesigned Windows app.

[Uninstaller](mac-uninstall.png) · [Cleanup](mac-clean.png) · [Playback controls](mac-music.png)

## Search

The macOS preview uses generated files on the hosted Mac. The Windows preview uses sample results rendered by the WPF search view shared with the standalone executable.

| macOS | Windows |
|---|---|
| ![Quick Search on Mac](mac-search.png) | ![Quick Search on Windows](windows-search.png) |
