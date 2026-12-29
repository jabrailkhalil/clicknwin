**macOS 13+ · Apple 芯片和 Intel** — [下载](https://github.com/jabrailkhalil/clicknwin/actions/runs/52635496469) · [英文使用指南](docs/macOS.md)

<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin</h1>
  <strong>一款应用，适用于 Windows 10 和 11</strong>
  <p>安装应用、查找文件、查看磁盘空间占用。把你的选择保存为配置文件，在新电脑上继续使用。</p>
  <p>Windows 11 x64 · Windows 10 x64 · .NET Framework 4.8 · 免费 · 支持 6 种语言</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; **简体中文**

[**Windows 新界面预览版 · 0.22.3 preview 1**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [SHA-256](docs/desktop-builds.md)

在 Artifacts 中下载 **cliknwin-Windows-x64**。解压后运行 MSI，或解压便携版 ZIP 并打开 `cliknwin.exe`。按 **Ctrl+K** 可在标题栏搜索设置。

**稳定版下载**

[**下载 MSI 安装包 ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) &nbsp; · &nbsp; [**Portable ZIP ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) &nbsp; · &nbsp; [版本说明](https://github.com/jabrailkhalil/clicknwin/releases/latest) &nbsp; · &nbsp; [clickn.dev](https://clickn.dev/zh-CN/clicknwin/)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-zh.png">
  <img alt="cliknwin · 一款应用，适用于 Windows 10 和 11" src="docs/home-light-zh.png" width="100%">
</picture>
</div>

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

| Windows x64 | 选择版本 |
| --- | --- |
| [**MSI**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) | 在开始菜单添加 cliknwin 和搜索，并在 Windows 中注册卸载项。请以普通用户身份运行。 |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) | 完整解压 ZIP 到可写文件夹，运行 clicknwin.exe。设置保存在 Data 目录，不自动注册安装信息或开机启动。请保留同目录的 portable.txt。 |
| [**Offline ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) | 扩展压缩包内含 Click’n’Translate、Visual C++ 和 DirectX 安装程序，以及 .NET Framework 工具。部分操作仍需联网。 |
| [**Search EXE**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/ClickNWin.Search.exe) | cliknwin Search · *.pdf · *.png · *.docx |

🌐 点击地球图标，跟随 Windows 语言或手动选择。新增翻译仍在测试中。

### 更新 cliknwin

点击窗口顶部的下载箭头选择更新模式。默认情况下，cliknwin 会在启动时及每 6 小时检查一次 GitHub，并在有新版本时通知你。在自动模式下，当 cliknwin 位于托盘且 Search 已关闭时，程序会在后台安装更新并返回托盘。手动模式仅在打开更新窗口时检查。

便携版使用 ZIP，安装版使用 MSI。Search 随 cliknwin 一起更新。安装前会验证清单签名、版本及 SHA-256。

> [!IMPORTANT]
> 测试版使用自签名证书，Windows 可能提示未知发布者。请核对下载文件。如果杀毒软件报告威胁，请停止运行并反馈。
>
> [SHA-256 校验值](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt) · [SHA256SUMS.txt.p7s](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt.p7s) · [VerifyDownload.ps1](Source/VerifyDownload.ps1)

```powershell
.\Source\VerifyDownload.ps1 -File .\clicknwin-setup.msi
```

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
