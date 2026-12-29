# AmberToolbox · 琥珀工具箱

**v0.1.0 · Windows 10 / 11 x64 · .NET 10 Desktop · MPL-2.0**

本地硬件信息工具。桌面窗口和命令行共用一个只读采集核心。可交互浏览、定向查询或把带时间戳的结果交给脚本及 AI。无需登录，无后台服务，无自动上传。

## 使用已构建版本

解压完整目录，保留 dist 中的全部文件。需要 .NET 10 Desktop Runtime x64。双击 `start-gui.cmd` 或 `dist\AmberToolbox.exe`。打开时自动扫描，F5 刷新，Esc 回首页，Ctrl+S 导出当前完整快照。导出需要使用新文件名。

在 CMD 中进入项目目录。PowerShell 中可把下面的 `amber` 换成 `.\dist\amber.exe`。

```bat
cd /d C:\Work\AmberToolbox
amber --help
amber scan
amber scan --section cpu,memory,gpu --json
amber scan --json --output amber-inventory.json
amber describe --json
```

从任意目录调用时可使用 `C:\Work\AmberToolbox\dist\amber.exe` 的完整路径。工具不会修改 PATH。

## 检测范围

| 模块 | 主要数据 |
| --- | --- |
| cpu | 处理器型号、核心、线程、系统报告频率、缓存 |
| memory | 内存条、容量、速率、数据位宽和插槽 |
| gpu | 显示适配器、驱动报告显存、分辨率、刷新率 |
| storage / volumes | 物理硬盘及固定逻辑卷，容量和可用空间 |
| board / system | 主板、BIOS、Windows 版本和运行时间 |
| network / display | 物理网卡连接速率、显示器 EDID 信息 |
| devices | 当前在用且带错误代码的设备，按名称、错误代码和硬件类型分组 |

采集完成仅说明相应接口成功返回。缺失字段用 null 表示。设备异常页显示 Windows 设备管理器的报告，不能据此判定物理损坏。此版不包括持续传感器监控、完整 SMART、事件日志诊断、跑分、压力测试和驱动安装。

程序不请求管理员权限。系统接口可能受权限、驱动、虚拟机及远程会话影响。部分字段由固件或驱动提供，数值可能接近标称值。界面将内存和逻辑卷换算为 GiB，物理硬盘按十进制 GB/TB 显示。概览展示第一个处理器、主显示适配器和第一块物理盘，点击可查看全部条目。

## 自动化

参阅 [命令行与 AI 集成](docs/automation.md) 和 [Python 示例](examples/inventory.py)。输出不单独收集序列号、MAC、IP、主机名或用户名。设备名称和固件文本可能由厂商或用户自定义，对外分享前请检查原文。

## 从源码构建

安装支持 .NET 10 和 slnx 的 .NET SDK 及 Windows Desktop 目标包，在 Windows CMD 执行 `build.cmd`。脚本执行还原、Release 构建、MSTest 测试和发布。已还原依赖时可使用 `build.cmd --no-restore`。请先关闭运行中的发布版再更新。构建产物位于 dist 目录。

- `src/AmberToolbox.Core` 定义模块、采集、格式化和快照契约。
- `src/AmberToolbox.App` 是 WPF 桌面程序。
- `src/AmberToolbox.Cli` 是命令行入口。
- `tests/AmberToolbox.Tests` 使用模拟采集器验证不可用、超时、字段精度、隐私过滤及防覆盖。

## License

AmberToolbox 自有源码采用 [MPL-2.0](LICENSE)。运行依赖及许可见 [第三方声明](THIRD-PARTY-NOTICES.md)。本地构建未做代码签名。
