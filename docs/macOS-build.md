# cliknwin 0.1.0 for Mac

[Build 5a7b280](https://github.com/jabrailkhalil/clicknwin/actions/runs/52630382794) · [Source](https://github.com/jabrailkhalil/clicknwin/tree/5a7b280b61600e039d6d71fe5d49d1765a427094/Mac) · [Installation](macOS.md) · [Установка](macOS.ru.md)

The checksums apply to the **inner ZIP** containing cliknwin.app, after extracting the GitHub Actions wrapper.

| ZIP | SHA-256 |
|---|---|
| cliknwin-macOS-arm64.zip | `ab9f7d23d535e0d072d957c37a8aa39cdfcb0bf2e88570de1d4a867e38a8bac8` |
| cliknwin-macOS-x86_64.zip | `121820459724fb993aee63eee3ee0d5ef42ce46e9551ee87ca024d33d92e1485` |

Download the archive for the current Mac while the Actions artifacts are available.

```bash
gh run download 52630382794 --repo jabrailkhalil/clicknwin --name "cliknwin-macOS-$(uname -m)"
shasum -a 256 "cliknwin-macOS-$(uname -m).zip"
```

## Verification

The macOS 15 jobs use Apple Silicon and Intel runners. Each runs 107 Python tests and two JavaScript profile tests, compiles the Swift shell, checks the ad hoc signature and installs the packaged app in /Applications. The WebKit test captures 12 views, including a search for generated files. The app targets macOS 13 or later. These builds do not have Apple notarization.

The [live test](../Mac/tests/live_install.py) exercises the installed app’s backend. It installs the Homebrew formula **tree** and the **KeepingYouAwake** cask, checks repeated installation, export, reinstallation, removal and the action history. Homebrew can select different packages in subsequent runs. The test only covers these examples. Third-party login flows, system permission dialogs, shutdown timers and destructive operations on a personal Mac remain outside its scope.

Store includes a universal development build of [Shifrus 1.4.8](https://github.com/jabrailkhalil/shifrus/tree/26e019c28f3cf1715cc39634ad23458ef88f7732). The build job verifies the app’s bundle identifier, signature and two CPU slices. The SHA-256 of this independently packaged ZIP is `c62b52ba275712ae14829c0ac7b4da71d7c6c5d42e0e852873bf163dd595e40d`. The four files in the embedded Shifrus app are byte-for-byte identical to those in the [standalone Shifrus build](https://github.com/jabrailkhalil/shifrus/actions/runs/52629162461). The test exports it from the installed app and verifies the archives of Click’n’Translate and Softbeam. The Store leaves these apps for the user to open.

See [Windows builds and checksums](desktop-builds.md) for the redesigned Windows app.

## Search

The macOS preview uses generated files on the hosted Mac. The Windows preview uses sample results rendered by the WPF search view shared with the standalone executable.

| macOS | Windows |
|---|---|
| ![Quick Search on Mac](mac-search.png) | ![Quick Search on Windows](windows-search.png) |
