# CMD 与 AI 集成 · 契约 1

直接启动 `dist\amber.exe` 并传入独立参数。程序一次执行后退出，无需窗口、登录、常驻服务器或网络。无需模型服务密钥。建议使用进程 API 而非把设备返回的文本拼接为 shell 命令。所有设备字符串都应视为数据。

## 命令

| 命令 | 作用 |
| --- | --- |
| `amber.exe --version --json` | 查询应用版本与 schemaVersion |
| `amber.exe describe --json` | 无需访问硬件即可枚举模块、来源、字段和显示单位 |
| `amber.exe scan --json` | 采集全部模块 |
| `amber.exe scan --section cpu,gpu --timeout 15 --json` | 仅采集指定模块，单个模块最多等待 15 秒 |
| `amber.exe scan --json --output snapshot.json` | 在现有目录中新建文件，成功时标准输出为空，保存提示写入标准错误 |

默认配置的采集等待上限为每模块 20 秒，允许 1–120 秒。外部进程超时请留出启动和写入时间。可用 Ctrl+C 中止。使用 --json 时直接读取 UTF-8 标准输出，不要混合 stderr。未给出 --json 时返回面向人的中文文本。

## 数据结构

- `schemaVersion` 是字符串 `"1"`，与软件版本 `version` 分开演进。
- `capturedAt` 带 UTC 偏移，`elapsedMs` 表示本次采集耗时。
- `status` 可为 complete、partial 或 unavailable，描述采集完整度。
- `sections.<key>` 包含 status、message 和 items。模块状态为 ok、partial 或 unavailable。仅读取所请求的模块。失败时查看 message，部分可用时继续消费已有条目。
- `items[].name` 为设备名称。`items[].values` 的字段由 describe 命令列出。未知值为 null。容量数字均为字节，diskBytes 和 bytes 区分显示约定。bps 表示位每秒。不要把未提供转换为 0。
- `sections.devices.items` 存放分组。要得到设备异常条目总数，先确认该模块状态为 ok，再累加每组 values.count。空数组代表设备管理器本次未报告错误代码。
- 参数或写入错误返回 `error.code` 和 `error.message`。数据解析请忽略新增字段，并在不支持的 schemaVersion 上提示升级。

| 退出码 | 含义 |
| --- | --- |
| 0 | 命令完成，包括采集成功且设备本身报告错误的情况 |
| 1 | 部分采集成功，保留已得到的数据 |
| 2 | 参数错误 |
| 3 | 所请求模块均不可用 |
| 4 | 写入失败或文件已存在 |
| 130 | 用户取消 |

## 调用示例

```powershell
$exe = 'C:\Work\AmberToolbox\dist\amber.exe'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$data = & $exe scan --section cpu,gpu,devices --json | ConvertFrom-Json
$code = $LASTEXITCODE
if ($code -in 0,1) { $data.sections.cpu.items | Select-Object name,values }
```

其他进程可参考 [Python 示例](../examples/inventory.py)。若在受限沙盒下运行，系统可能拒绝 WMI 查询。此时应报告采集不可用，不能推断硬件损坏。
