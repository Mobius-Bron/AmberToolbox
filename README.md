# AmberToolbox · 琥珀工具箱

Windows 10 / 11 x64 · v1.0.0 · C# / .NET 10 · MPL-2.0

用图形界面检查这台电脑，也能把同一套数据交给 CMD、Python 和支持 MCP 的 AI 客户端。默认在本地采集，打开软件不会自动运行跑分、启动压力测试或发送网络请求。

[English](README.en.md) · [CLI 和 MCP 契约](docs/automation.md) · [测试方法](docs/testing.md) · [版本说明](CHANGELOG.md)

## 快速开始

- **便携包**　解压完整文件夹，双击 `start-gui.cmd` 或 `dist\AmberToolbox.exe`。便携包自带运行时，请保留 dist 内的所有文件。
- **源码版**　安装 .NET 10 SDK 或具有 .NET 10 Windows Desktop 目标包的更新 SDK。在 Windows CMD 运行 `build.cmd`，会还原依赖、构建、测试并发布到 dist。再次构建前请先关闭正在使用的发布版。`publish-portable.cmd` 可构建自包含版。
- **可选安装**　运行 `install.cmd` 并确认后，脚本会复制到当前用户的本地程序目录，在开始菜单添加一项。不会要求管理员权限或修改 PATH。退出应用后，可手动删除该版本目录及菜单项。默认便携使用无需安装。

```bat
cd /d C:\Work\AmberToolbox
amber scan
amber scan --section cpu,gpu,smart --json
amber check --days 30
amber report --format html --output my-check.html
amber monitor --interval 1000 --duration 60 --output monitor.json
amber describe --json
```

在 PowerShell 中用 `.\dist\amber.exe` 代替 `amber`。新建报告或监控记录时请选择空闲文件名。系统接口受限时，程序会标明未提供或部分可用，不会将空值当零。

## 图形界面

| 页面 | 用法 |
| --- | --- |
| 硬件概览、硬件详情 | 浏览处理器、显卡、内存、物理盘和卷、主板及 BIOS、网卡、显示器、系统。首页卡片可点进详情。 |
| 一键体检 | 读取 15 类硬件、传感器快照和系统日志。按重要程度展示证据、时间、建议。可保存历史、导出文件、填写验机清单。 |
| 实时监控 | 最近 60 个采样点、最小/平均/最大值、暂停、悬浮窗、温度提醒。最多保留最近 3600 个点供导出，会话统计从启动监控开始累计。 |
| 硬盘健康 | NVMe SMART 温度、通电时长、备用空间、寿命消耗、读写量、介质错误和异常关机累计等。其他接口尝试 Windows 存储可靠性计数。 |
| 设备异常、驱动与平台 | 按名称、硬件类型及错误代码分组。驱动筛选、签名状态、外设、电池容量、NUMA、纠错类型与 IPMI 状态。 |
| 性能与压力 | 短测、3D 帧时间、限时测试和停止控制。进入页面不会启动负载。 |
| 网络与外设 | 本地接口计数、指定单个目标的连通性、纯色和渐变、键鼠、XInput、左右声道、麦克风录音回放、系统相机入口。 |
| 历史对比 | 查看最近 50 次手动保存记录，比较最近两份配置和提醒。 |
| 设置与帮助 | 切换深浅配色、会话采样间隔、温度提醒与日志范围，载入本地 JSON 规则，查看英文字段概览。 |

F5 刷新当前页。Esc 返回首页。Ctrl+S 可在基础硬件页导出 JSON，在体检页导出体检报告。切换页面会取消正在进行的监控和限时测试。健康报告支持 HTML、PDF、JSON、Markdown、TXT、CSV。PDF 采用 Windows 字体栅格化，适合打印；检索与数据分析请使用 HTML、JSON。

## 边界与隐私

- **采集状态和健康状态不同**。设备驱动报错、历史超时或意外重启本身不能证明部件损坏。存储端口与磁盘的对应关系仅表示当前映射。时间窗口内没有记录也不能排除问题。
- 默认不安装驱动、不请求管理员权限。部分传感器依赖另行启用的 LibreHardwareMonitor 或 OpenHardwareMonitor WMI 服务。NVIDIA 监控使用已安装驱动提供的 NVML。诊断器未提供的温度、电压、风扇读数显示为空。
- 显卡计算测试需兼容的 CUDA 驱动和硬件。温度保护缺失时对应压力测试会被阻止。短测不能替代完整的内存、显存、坏块或电源检测。详见[测试方法与限制](docs/testing.md)。
- 序列号、主机名、MAC、IP 和设备实例后缀不作为报告字段。设备名等厂商文本仍可能包含标识符，分享前请自行检查。历史目录为 `%LOCALAPPDATA%\AmberToolbox\History`。默认不保存历史。麦克风测试只在点击开始后录 3 秒，缓冲区在内存中，关闭即清除。
- AI 客户端由用户自行选择。MCP 只开放三个只读工具。可选 Ollama 解释功能仅向固定回环地址请求已安装模型，不自动下载。规则文件只支持阈值判断，不加载可执行代码。
- 没有自动上传、自动更新驱动、清理系统或修改 BIOS 的功能。软件未做代码签名。

## 工程与开源

`src/AmberToolbox.Core` 放采集、诊断、监控、报告和测试逻辑，`src/AmberToolbox.App` 为 WPF 界面，`src/AmberToolbox.Cli` 提供命令行和 MCP。`tests` 内为自动化测试，`examples` 提供规则、MCP 和 Python 示例。Windows CI 只构建、测试和验证命令契约，不自动发布。

自有代码按 [MPL-2.0](LICENSE) 提供。参见[第三方许可](THIRD-PARTY-NOTICES.md)及[贡献说明](CONTRIBUTING.md)。
