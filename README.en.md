# AmberToolbox

A local Windows x64 hardware inventory, telemetry and diagnostics toolkit. The main desktop interface is in Simplified Chinese. The Settings page offers an English inventory view. CLI keys and MCP tools use English identifiers.

## Start

Unpack the complete portable release and run `start-gui.cmd`. Run `dist\amber.exe --help` for command-line use. The portable build includes .NET Desktop. For source builds, use a Windows .NET 10 SDK with the desktop targeting pack and run `build.cmd`. Use `publish-portable.cmd` to publish with the runtime.

```bat
dist\amber.exe scan --section all --json
dist\amber.exe monitor --section cpu,gpu --interval 1000 --count 10 --json
dist\amber.exe check --days 30 --json
dist\amber.exe report --format html --output check.html
dist\amber.exe mcp
```

The MCP command waits for newline-delimited JSON-RPC requests on standard input. It exposes only inventory, sensor samples and check summaries. It does not accept commands to generate load, write files or probe a remote host.

A complete scan means providers responded. Missing values are null. GPU compute uses CUDA, and some monitoring fields require a separate hardware sensor provider. Stress tests are opt-in and require a temperature reading. Do not treat a successful sample as proof of full hardware stability.

History is local and opt-in. Review hardware names before sharing reports. [License](LICENSE) · [Notices](THIRD-PARTY-NOTICES.md) · [Examples](examples)
