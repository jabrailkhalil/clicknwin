# cliknwin 0.1.0 for Mac

[Build 1d6a392](https://github.com/jabrailkhalil/clicknwin/actions/runs/52635496469) · [Source](https://github.com/jabrailkhalil/clicknwin/tree/1d6a392b7e80fe37e93826663c458455ee316ecc/Mac) · [Installation](macOS.md) · [Установка](macOS.ru.md)

The checksums apply to the **inner ZIP** containing cliknwin.app, after extracting the GitHub Actions wrapper.

| ZIP | SHA-256 |
|---|---|
| cliknwin-macOS-arm64.zip | `7b691ca3771a86cc909878bad2b9df1d519a586b732b4752f8464e6cab068a0c` |
| cliknwin-macOS-x86_64.zip | `429bd6fe6a2f3ed8d0671f5f31a78adfbd5bf6c95e7d5118a7f8570f32953cf0` |

Download the archive for the current Mac while the Actions artifacts are available.

```bash
gh run download 52635496469 --repo jabrailkhalil/clicknwin --name "cliknwin-macOS-$(uname -m)"
shasum -a 256 "cliknwin-macOS-$(uname -m).zip"
```

## Verification

The macOS 15 jobs use Apple Silicon and Intel runners. Each runs 107 Python tests and two JavaScript profile tests, compiles the Swift shell, checks the ad hoc signature and installs the packaged app in /Applications. The WebKit test captures 12 views, including a search for generated files. The app targets macOS 13 or later. These builds do not have Apple notarization.

The [live test](../Mac/tests/live_install.py) exercises the installed app’s backend. It installs the Homebrew formula **tree** and the **KeepingYouAwake** cask, checks repeated installation, export, reinstallation, removal and the action history. Homebrew can select different packages in subsequent runs. The test only covers these examples. Third-party login flows, system permission dialogs, shutdown timers and destructive operations on a personal Mac remain outside its scope.

Store includes a universal development build of [Shifrus 1.4.8](https://github.com/jabrailkhalil/shifrus/tree/7e814540de17f12e02058814cf00f2da20495076). The build job verifies the app’s bundle identifier, signature and two CPU slices. The SHA-256 of this independently packaged ZIP is `7bb29d9f03e98a1197712b53b5134e3889de09736f41e3041b12cde309e88cc3`. The four files in the embedded Shifrus app are byte-for-byte identical to those in the [standalone Shifrus build](https://github.com/jabrailkhalil/shifrus/actions/runs/52635453790). The test exports it from the installed app and verifies the archives of Click’n’Translate and Softbeam. The Store leaves these apps for the user to open.

See [Windows builds and checksums](desktop-builds.md) for the redesigned Windows app.

## Search

The macOS preview uses generated files on the hosted Mac. The Windows preview uses sample results rendered by the WPF search view shared with the standalone executable.

| macOS | Windows |
|---|---|
| ![Quick Search on Mac](mac-search.png) | ![Quick Search on Windows](windows-search.png) |
