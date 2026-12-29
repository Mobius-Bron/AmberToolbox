# <img src="docs/images/amber.png" width="44" alt=""> AmberToolbox

[简体中文](README.md) · [Download GUI EXE](https://github.com/Mobius-Bron/AmberToolbox/releases/download/v1.2.0/AmberToolbox-1.2.0-win-x64.exe) · [Download full ZIP](https://github.com/Mobius-Bron/AmberToolbox/releases/download/v1.2.0/AmberToolbox-1.2.0-win-x64.zip) · [CLI & MCP reference](docs/automation.md) · [License](LICENSE)

Inspect hardware, record sensor readings and correlate Windows events with storage and driver information. The desktop interface is primarily in Simplified Chinese. Settings includes an English inventory view. CLI commands, JSON keys and MCP tool names use English identifiers.

![Hardware overview rendered using synthetic data](docs/images/overview.png)

## Get started

1. On Windows 10 or 11 x64, double-click the standalone EXE for the GUI. It includes .NET Desktop and extracts native libraries on first launch. The executables are unsigned. Check the matching SHA-256 digest on the [Releases page](https://github.com/Mobius-Bron/AmberToolbox/releases).
2. For CLI or MCP support, extract the full ZIP and run **`AmberToolbox.exe`** from its top folder. Keep the adjacent `dist` folder. A separate icon is available at `dist\AmberToolbox.ico`. Source archives require building.
3. Select **一键体检** for a local check. **导出报告** saves full reports, while **分享摘要** previews a short Markdown summary for issue reports.

## Personalize the monitor

Open **实时监控 → 编辑布局**. Choose the dashboard or floating panel, select metrics and drag to reorder or use the arrows. Set 1–4 columns and save with **保存布局**. Presets include gaming, rendering and storage/network. Click a card to inspect its trend.

The floating panel has separate metrics, density, opacity and always-on-top preferences. Drag the title bar to reposition it. Ctrl+E opens its editor. The same sampling session stays active when you change pages or minimize the main window while the floating panel is open. Settings are stored in `%LOCALAPPDATA%\AmberToolbox\monitor-layout.json`, without sample values.

![Customizable monitoring dashboard](docs/images/live-dark.png)

## Automation

Run these commands from the extracted folder in PowerShell.

```powershell
.\dist\amber.exe describe --json
.\dist\amber.exe scan --section cpu,memory,gpu,smart --json
.\dist\amber.exe check --days 30 --share
.\dist\amber.exe monitor --interval 1000 --count 10 --json
.\dist\amber.exe report --format html --output report.html
```

The default inventory contains 10 sections. Pass `--section all` for all 15. JSON streaming uses one record per line, with a final summary. Missing fields are null. A complete scan means the providers responded. It cannot certify hardware stability.

Use the [MCP example](examples/mcp.json) with an absolute path to the local `amber.exe`. The read-only stdio server exposes `amber_summary`, `amber_inventory`, `amber_sensors` and `amber_check`. Start with `amber_summary` to avoid passing device names or exact timestamps to the client. No tool can start a stress test, run a shell command or write a report. See the [Python example](examples/inventory.py).

## Scope and privacy

Report export supports HTML, PDF, Markdown, plain text, CSV and JSON. History is opt-in. Full reports and detailed tool responses may contain identifying device names. Review all data before sharing. The optional local model integration contacts an existing Ollama service on loopback only when requested.

CPU temperature and fan readings may require a separate WMI sensor provider. GPU compute tests require a compatible NVIDIA CUDA device. Stress tests require temperature readings. The disk benchmark writes a temporary 32 MiB file. Save your work before running benchmarks.

## Build

On Windows x64 with .NET 10 SDK, run `build.cmd`. It restores, builds, tests and publishes the framework-dependent application to `dist`. Use PowerShell 7 and `./scripts/package.ps1` to produce the standalone GUI, full ZIP and SHA-256 checksums.

[MPL-2.0](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Contributing](CONTRIBUTING.md) · [Report an issue](https://github.com/Mobius-Bron/AmberToolbox/issues/new/choose)
