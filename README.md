# <img src="docs/images/amber.png" width="44" alt=""> AmberToolbox · 琥珀工具箱

[![Windows 构建与测试](https://github.com/Mobius-Bron/AmberToolbox/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/Mobius-Bron/AmberToolbox/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/Mobius-Bron/AmberToolbox?label=Release&color=cc790c)](https://github.com/Mobius-Bron/AmberToolbox/releases/latest)
[![MPL-2.0](https://img.shields.io/badge/license-MPL--2.0-21645d)](LICENSE)
[English](README.en.md)

在 Windows 上查看电脑配置、监控硬件、排查故障。桌面窗口、命令行和 AI 客户端共用同一套采集逻辑。

**[直接下载图形版 EXE](https://github.com/Mobius-Bron/AmberToolbox/releases/download/v1.2.0/AmberToolbox-1.2.0-win-x64.exe)**　·　**[下载完整版 ZIP（含 CLI 和 MCP）](https://github.com/Mobius-Bron/AmberToolbox/releases/download/v1.2.0/AmberToolbox-1.2.0-win-x64.zip)**

[全部版本与校验文件](https://github.com/Mobius-Bron/AmberToolbox/releases/latest)　·　[命令行与 MCP](docs/automation.md)　·　[检测方法与限制](docs/testing.md)　·　[更新记录](CHANGELOG.md)

![AmberToolbox 硬件概览，展示处理器、显卡、内存、物理盘和异常设备入口](docs/images/overview.png)

## 第一次使用

两个版本都适用于 Windows 10 / 11 x64，已包含 .NET 桌面运行时。GitHub 的 `Source code` 压缩包仅供开发者编译。

- **只想看电脑配置**　下载 `AmberToolbox-1.2.0-win-x64.exe`，直接双击琥珀色 A 图标。首次启动会把部分运行库释放到本机临时目录，可能需要几秒。
- **还需要命令行或 AI 调用**　完整解压 ZIP，双击第一层的 **`AmberToolbox.exe`**。请保留旁边的 `dist` 文件夹。独立图标在 `dist\AmberToolbox.ico`。

打开 **一键体检**，查看需要优先处理的提醒。选择 **导出报告** 保留完整记录，或选择 **分享摘要** 预览适合贴到 Issue 的 Markdown。

软件未做 Windows 代码签名。可用 `Get-FileHash .\AmberToolbox-1.2.0-win-x64.exe -Algorithm SHA256` 与同名 `.sha256` 文件核对。默认无需安装。可选的 `install.cmd` 会询问是否复制到当前用户的程序目录并添加带图标的开始菜单快捷方式。

## 自定义监控

打开 **实时监控 → 编辑布局**，分别配置 **实时面板** 和 **悬浮窗**。搜索或勾选指标，用拖动或上下箭头排序，选择每行 1–4 列，最后点 **保存布局**。每个面板至少保留一项。也可以从游戏、渲染、存储与网络或全部可用预设开始。

![实时面板的指标卡、趋势曲线与统计](docs/images/live.png)

- **实时面板**　直接拖动卡片可调整顺序。点击卡片切换主图，悬停查看时间和数值。迷你曲线、趋势大图和会话统计可分别开关。导出时可选择面板指标或全部指标。
- **悬浮窗**　在监控页点击“打开悬浮窗”。拖动标题栏可移动，拖动数值块可排序，点击“编辑”或按 Ctrl+E 可配置列数、字号、置顶和不透明度。切换页面或最小化主窗口时悬浮窗继续采样。退出主程序时悬浮窗一并关闭。
- **保存与恢复**　两块面板共用一次采样，暂停与继续同步。布局、悬浮位置、主题和间隔保存在 `%LOCALAPPDATA%\AmberToolbox\monitor-layout.json`。该文件只保存设置，不记录硬件读数。“重置当前面板”只重置当前选中的面板。

<details>
<summary>查看布局编辑器、游戏悬浮窗和深色主题</summary>

![独立选择、排序和预览悬浮窗内容](docs/images/layout-editor.png)

![六指标游戏悬浮窗](docs/images/overlay.png)

![深色实时面板](docs/images/live-dark.png)

</details>

## 从一个问题开始

| 遇到的情况 | 打开页面 | 重点看什么 |
| --- | --- | --- |
| 电脑偶尔卡住，硬盘仍显示健康 | 一键体检、硬盘健康 | 对照 NVMe SMART 与存储重置事件时间。单次超时不能确定硬盘已损坏。 |
| 新装系统后设备不能用 | 设备异常、驱动与平台 | 设备错误代码、硬件类型 ID、驱动版本及签名状态。 |
| 玩游戏时掉帧 | 实时监控、性能与压力 | 记录负载、温度和频率。3D 短测只衡量工具自带的场景。 |
| 验收新机或二手电脑 | 硬件详情、网络与外设、验机清单 | 核对配置，检查屏幕、键鼠、手柄及音频，记录人工检查结果。 |
| 更换硬件前后对比 | 一键体检 → 保存至历史 | 在历史对比页查看最近两份记录的差异。历史仅在手动保存后生成。 |

<details>
<summary>查看体检界面和报告格式</summary>

![体检页按优先级列出提醒、证据和建议](docs/images/diagnostics.png)

本文界面图均由 WPF 使用模拟数据渲染。体检报告可导出 HTML、PDF、JSON、Markdown、TXT 和 CSV。PDF 采用栅格化页面，适合打印。筛选数据建议使用 JSON。按 F5 刷新当前页，Esc 回到概览。

</details>

## CMD、PowerShell 和 AI

在解压目录打开 **CMD**。PowerShell 中把 `amber` 换成 `.\dist\amber.exe`。

```bat
amber scan --section cpu,gpu,smart --json
amber check --days 30 --share
amber report --format html --output report.html
amber monitor --section cpu,gpu --interval 1000 --duration 60 --output monitor.json
```

- `amber scan` 默认读取 10 项基础信息，`--section all` 扩展到 15 项。`amber describe --json` 可枚举命令、字段和单位。
- `amber monitor --json` 向标准输出逐行发送样本与最终统计。省略时长时按 Ctrl+C 停止。文件输出使用新文件名，不覆盖已有内容。
- `amber mcp` 提供 4 个只读工具。配置示例中的路径需指向自己的 `amber.exe`。优先用 `amber_summary` 获取精简信息，按需再读取设备清单。连接前请确认客户端如何处理工具返回的数据。

[Python 示例](examples/inventory.py) · [MCP 配置](examples/mcp.json) · [自定义诊断规则](examples/rules.json) · [命令与退出码](docs/automation.md)

## 数据和安全

打开程序默认采集本机数据，不安装驱动、修改 BIOS 或自动上传报告。**完整报告可能包含自定义设备名和时间记录**。分享摘要省略型号、具体时间、原始日志和自定义规则，复制前仍可预览。提交问题请遵循[隐私说明](SECURITY.md)。

监控提供 21 项候选读数。部分 CPU 温度、转速和电压需要已有的 LibreHardwareMonitor 或 OpenHardwareMonitor WMI 数据。NVIDIA 监控优先使用 NVML。传感器读不到时显示横线或 `null`。采集成功只表示接口返回了数据。

性能测试由用户主动启动。磁盘短测会写入并回读 32 MiB 临时文件，GPU 计算需要兼容 CUDA 的显卡。压力测试限时运行，缺少相应温度读数时拒绝启动。开始前请保存工作。详见[测试方法](docs/testing.md)。

## 从源码构建

在 Windows x64 安装含桌面目标包的 .NET 10 SDK。关闭正在运行的开发版后，使用 CMD 执行以下命令。

```bat
git clone https://github.com/Mobius-Bron/AmberToolbox.git
cd AmberToolbox
build.cmd
dist\amber.exe --version
```

`build.cmd` 会还原依赖、编译、运行测试并在项目根目录生成 `AmberToolbox.exe`，依赖项位于 `dist`。用 PowerShell 7 执行 `./scripts/package.ps1` 可生成单文件 EXE、完整 ZIP 和各自的 SHA-256 校验文件。维护者请阅读[发布流程](docs/releasing.md)。

项目采用 [MPL-2.0](LICENSE)。欢迎提交[兼容性反馈](https://github.com/Mobius-Bron/AmberToolbox/issues/new/choose)或[参与开发](CONTRIBUTING.md)。另见[第三方许可](THIRD-PARTY-NOTICES.md)与[后续计划](docs/roadmap.md)。
