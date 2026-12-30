<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin 0.23.0</h1>
  <p>安装应用、查找文件、查看磁盘空间占用。把你的选择保存为配置文件，在新电脑上继续使用。</p>
  <p>macOS 13+ · Windows 11 x64 · Windows 10 x64 · 免费 · 支持 6 种语言</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; **简体中文**

[**v0.23.0 · GitHub Releases**](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0) · [英文指南](docs/macOS.md) · [Mac 构建](docs/macOS-build.md) · [Windows 安装指南](docs/desktop-builds.md)

</div>

## 安装 0.23.0 版

**旧版本不会自动安装这些软件包。** 版本发布后，请在发布页面的 **Assets** 下选择适合你系统的文件。

| 系统 | 文件 |
| --- | --- |
| macOS · Apple Silicon | `cliknwin-macOS-arm64.zip` |
| macOS · Intel | `cliknwin-macOS-x86_64.zip` |
| Windows x64 · 安装版 | `cliknwin-setup.msi` |
| Windows x64 · 便携版 | `cliknwin-portable.zip` |
| Windows x64 · 独立搜索工具 | `cliknwin.Search.exe` |

> [!IMPORTANT]
> Mac 应用使用 ad hoc 签名，未经 Apple 公证。Gatekeeper 可能会阻止首次启动。
>
> Windows 软件包使用临时自签名 Authenticode 证书。系统可能会提示发布者未知。请勿安装此证书。如果杀毒软件报告威胁，请停止安装。

### macOS 13+

按 **⌘Q** 退出 cliknwin，解压 ZIP 并将 `cliknwin.app` 移到“应用程序”文件夹，替换旧版本。

在**偏好设置 → 检查更新**中，cliknwin 会在 GitHub 上查找适用于此 Mac 的更新稳定版。启动时检查默认关闭，开启后每天最多检查一次。你可以将提醒推迟 24 小时或跳过当前版本。更新需要手动下载和安装。

### Windows 10 / 11 x64 · .NET Framework 4.8

**MSI** · 从系统托盘退出 cliknwin 并关闭 Search。要升级已安装的版本，请用当前账户运行新的 MSI。安装程序会在开始菜单中添加 cliknwin 和 Search，并注册卸载项。

**Portable** · 备份 `Data`，将整个 ZIP 解压到单独的可写文件夹，再将 `Data` 的副本复制到该文件夹。保留与 `cliknwin.exe` 同目录的 `portable.txt`，然后启动应用。按 **Ctrl+K** 可在标题栏搜索设置。

[**macOS 14+ · 原生应用与构建说明**](Source/macOS/README.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-zh.png">
  <img alt="cliknwin · 一款应用，适用于 Windows 10 和 11" src="docs/home-light-zh.png" width="100%">
</picture>

## Windows 兼容性

每次启动时，cliknwin 都会[检测 Windows 内部版本](Source/Platform.cs)。将便携版文件夹移到另一台电脑后，搜索和配置方案也只会显示兼容的设置。导入时，将鼠标悬停在跳过的设置数量上即可查看名称。

| 版本 | cliknwin 功能 |
| --- | --- |
| **Windows 10 和 11** | 搜索文件、清理缓存、卸载和更新应用、排除播放器来源。可选择在开始菜单中输入时打开独立的搜索窗口。 |
| **[Windows 10](Source/FolderIcons.cs)** | 普通文件夹、ZIP 文件和文件资源管理器快捷方式使用独立的 ICO 文件。更改全系统的普通文件夹图标需要管理员权限。在 Windows 10 上，还可使用小任务栏按钮，并为每个窗口显示单独的按钮。 |
| **[Windows 11](Source/Catalog.cs)** | 自定义文件资源管理器右键菜单和任务栏对齐方式。任务栏的“结束任务”命令需要内部版本 `22621.2361` 或更高版本。 |
| **[Windows 11 内部版本](Source/TaskbarChoices.cs)** | 为每个窗口显示独立按钮需要 `22621.2361` 或更高版本。使用小任务栏图标需要 `26100.4484` 或更高版本。 |

**0.22.2** 已在 Windows 11 上使用真实和模拟的内部版本号测试，仍需在 Windows 10 上实测。由于 Microsoft Defender 对 0.22.1 的可执行文件发出警报，我们已撤下该版本。请勿还原隔离文件。

## 快速上手

🌐 点击地球图标，跟随 Windows 语言或手动选择。新增翻译仍在测试中。

### 更新 cliknwin

此分支的 Windows 版本会保留你选择的更新模式。如果尚未选择，cliknwin 只会在你点击下载箭头打开更新窗口时检查 GitHub。选择**通知我**后，程序会在启动时及每六小时检查一次，同一版本每天最多在系统托盘提醒一次。选择**自动**后，当 cliknwin 在系统托盘中运行且 Search 已关闭时，程序还会自动安装更新。

更新程序要求使用由受信任的发布者签名的文件清单。请按以上步骤手动安装 0.23.0 版。

GitHub Actions · [macOS 52638048196](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638048196) · [Windows 52638151377](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638151377)

## Store 中有 261 个条目

按类别选择浏览器、聊天软件、游戏和实用工具，一次安装所选应用。目录列出每款应用的来源。Xynapse 和 Xynapse Light 分别从 GitHub 获取各自的版本。

在开发版中，[Shifrus](https://clickn.dev/zh-CN/shifrus/) 位于 Store 推荐列表的首位。选择 **Portable** 和目标文件夹，cliknwin 会先验证最新稳定版的 Windows ZIP 包，再将其解压。也可以单独连接 Firefox。

在主页点击“保存设置”即可将支持的 Windows 设置写入 JSON 文件。“完整配置”还可添加应用，导入前可预览更改。

![Store 中按类别显示的推荐应用](docs/programs-zh.png)

### 卸载程序

从目录安装时比较安装前后的指定注册表项，无需常驻监控服务。卸载后可查看匹配的残留项，清理前会备份所选注册表项。

**PuTTY 0.85 实测** · Windows Installer 删除了 MSI 列出的全部 10 个文件及 10 个注册表项。cliknwin 确认该清单无残留。扩展扫描有一个注册表项无法读取。

| MSI | 文件 | 注册表项 | 残留 |
| :--- | ---: | ---: | ---: |
| PuTTY 0.85 x64 | 10 | 10 | 0 |

> 在卸载程序中选择 cliknwin 即可卸载 MSI 版。默认保留数据。勾选清除选项会将共享配置、日志和备份文件移至回收站，并永久删除注册表中的启动项备份。当前 Windows 主题及其他应用会保留。便携版请退出后仅删除专用文件夹。

## FreeSpace & cliknwin Search

比较文件夹大小，从图表打开资源管理器，移至回收站前核对路径。搜索支持 `*.pdf` 等通配符。

### 文件搜索有多快？

| Windows 11 x64 | *.txt |
| :--- | ---: |
| cliknwin Search | **0.034 毫秒** |
| Windows Search (OLE DB) | 13.86 毫秒 |

在一台 Windows 11 电脑上测试 10,000 个文件，匹配 100 项，取 21 次查询的中位数。使用已预热的索引，不计界面渲染。cliknwin 在内存中搜索，Windows Search 包含 SQL 和 OLE DB 调用。单独构建本应用索引用时 22.95 毫秒。

[复现测试](Source/Checks/SearchBenchmark.ps1) · [JSON](docs/search-benchmark-0.21.0.json) · [FreeSpace / NTFS](docs/freespace-test.md)

## 按颜色区分文件夹

为指定文件夹或所有文件夹设置颜色。自定义光标、快捷方式箭头和任务栏。更换系统图标前请创建还原点。

![cliknwin · 按颜色区分文件夹](docs/appearance-zh.png)

- **启动项** · 将快捷方式拖入启动项。托盘应用统一管理播放控件、任务栏效果和实时索引。关闭登录自启后需要手动启动这些功能。
- **清理** · 先检查缓存大小。下载文件夹和回收站需手动选择，清空回收站不可撤销。即使在便携模式下，主动应用的 Windows 更改与第三方安装程序也可能写入注册表。

## 迁移配置

导出 JSON 配置文件并在另一台电脑打开。应用前请先查看更改。也可以从 GitHub 加载预设。

[Explorer + QuickLook](Source/Presets/work.json) · [Dark](Source/Presets/night.json) · [Click’n’Translate + Softbeam](Source/Presets/author.json)

## 构建与测试

C# · WPF · .NET Framework 4.8 · Windows PowerShell 5.1 · [WiX 5](Source/Packaging)

```powershell
.\Source\build.ps1 -Destination .\bin
.\Source\Standalone\BuildSearch.ps1 -Destination .\bin
powershell.exe -STA -NoProfile -File .\Source\Checks\Verify.ps1 -Exe .\bin\cliknwin.exe
```

[Checks](Source/Checks) · [Libraries & licenses](Source/Libraries) · [W11 Cursors © Jepri Creations](https://www.deviantart.com/jepricreations) · [Softbeam](Source/Softbeam/README.md) · [GitHub Issues](https://github.com/jabrailkhalil/clicknwin/issues)

---

[clickn.dev](https://clickn.dev/zh-CN/clicknwin/) · [@jabrailkhalil](https://github.com/jabrailkhalil)
