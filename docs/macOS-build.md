# Click’n’Win 0.1.0 for Mac

[Build c4aa405](https://github.com/jabrailkhalil/clicknwin/actions/runs/52624172437) · [Source](https://github.com/jabrailkhalil/clicknwin/tree/c4aa405cabc316ac912004c10e5f5717e33681f8/Mac) · [Installation](macOS.md) · [Установка](macOS.ru.md)

The checksums apply to the **inner ZIP** containing ClickNWin.app, after extracting the GitHub Actions wrapper.

| ZIP | SHA-256 |
|---|---|
| ClickNWin-macOS-arm64.zip | `c778f1b0b63e107e544f88c3bae3ddcb972ad5e85038e12f8d4e11bde921b93f` |
| ClickNWin-macOS-x86_64.zip | `0b0bafcbc61868b2e05db923fef527060ecc9e2e121e834e867ef70ac5c707e5` |

Download the archive for the current Mac while the Actions artifacts are available.

```bash
gh run download 52624172437 --repo jabrailkhalil/clicknwin --name "ClickNWin-macOS-$(uname -m)"
shasum -a 256 "ClickNWin-macOS-$(uname -m).zip"
```

Both macOS 15.8.3 jobs ran 77 tests, checked the JavaScript, compiled the Swift shell and verified its ad hoc signature. The packaged application opened all 12 views in the smoke test and returned search results for generated sample files. The tests include real preference reads, volume metadata and a disposable file moved to Trash. Package installs, third-party uninstalls, system changes, power timers and interactive permission prompts still need hands-on testing. The minimum deployment target is macOS 13.

## Search

The macOS preview uses generated files on the hosted Mac. The Windows preview uses sample results rendered by the WPF search view shared with the standalone executable.

| macOS | Windows |
|---|---|
| ![Quick Search on Mac](mac-search.png) | ![Quick Search on Windows](windows-search.png) |
