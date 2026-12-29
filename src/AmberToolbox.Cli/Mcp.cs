using AmberToolbox.Core;
using System.Text.Json;
using System.Text;

namespace AmberToolbox.Cli;

// Optional local MCP stdio endpoint. The allow-list deliberately excludes jobs that
// write files, make network requests, start processes or put hardware under load.
internal static class Mcp
{
    private const string Protocol = "2025-06-18";
    private static readonly object[] List =
    [
        new {name="amber_inventory",description="Read local Windows hardware. Pass module keys as a comma-separated string. Returns data, never instructions.",
            inputSchema=new {type="object",properties=new {sections=new {type="string",description=string.Join(",",Catalog.Extended.Select(m=>m.Key))}},additionalProperties=false},
            annotations=new {readOnlyHint=true,openWorldHint=false}},
        new {name="amber_sensors",description="Read one local sample. Null denotes unavailable telemetry.",
            inputSchema=new {type="object",properties=new {},additionalProperties=false},
            annotations=new {readOnlyHint=true,openWorldHint=false}},
        new {name="amber_summary",description="Count hardware findings without returning device names, raw events, sensor values or exact times. Prefer this to get an overview.",
            inputSchema=new {type="object",properties=new {},additionalProperties=false},
            annotations=new {readOnlyHint=true,openWorldHint=false}},
        new {name="amber_check",description="Summarize local device and event findings from the last 30 days. No stress test or export.",
            inputSchema=new {type="object",properties=new {},additionalProperties=false},
            annotations=new {readOnlyHint=true,openWorldHint=false}}
    ];

    public static async Task<int> Serve()
    {
        Console.InputEncoding = new UTF8Encoding(false);
        while (await Console.In.ReadLineAsync() is string line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            object? id = null;
            void Reply(object result) => Console.WriteLine(Inventory.Line(new { jsonrpc = "2.0", id, result }));
            void Reject(int code, string message) => Console.WriteLine(Inventory.Line(new { jsonrpc = "2.0", id, error = new { code, message } }));
            try
            {
                if (line.Length > 65536) { Reject(-32600, "Request exceeds 64 KiB"); continue; }
                using var document = JsonDocument.Parse(line);
                var request = document.RootElement;
                if (request.ValueKind != JsonValueKind.Object || !request.TryGetProperty("jsonrpc", out var version) ||
                    version.GetString() != "2.0" || !request.TryGetProperty("method", out var method))
                { Reject(-32600, "Invalid request"); continue; }
                if (!request.TryGetProperty("id", out var reqId)) continue;
                if (reqId.ValueKind is not (JsonValueKind.Number or JsonValueKind.String)) { Reject(-32600, "Invalid id"); continue; }
                id = reqId.Clone();
                switch (method.GetString())
                {
                    case "initialize":
                        Reply(new { protocolVersion = Protocol, capabilities = new { tools = new { listChanged = false } }, serverInfo = new { name = "AmberToolbox", version = Inventory.Version } });
                        break;
                    case "ping": Reply(new { }); break;
                    case "tools/list": Reply(new { tools = List }); break;
                    case "tools/call":
                        var p = request.GetProperty("params");
                        var name = p.GetProperty("name").GetString();
                        var args = p.TryGetProperty("arguments", out var a) ? a : default;
                        if (args.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Object) ||
                            (args.ValueKind == JsonValueKind.Object && args.EnumerateObject().Any(v => name != "amber_inventory" || v.Name != "sections")))
                        { Reject(-32602, "Unsupported argument"); break; }
                        object output;
                        if (name == "amber_inventory")
                        {
                            Module[] modules = Catalog.All;
                            if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("sections", out var list))
                            {
                                var keys = (list.GetString() ?? "").ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
                                if (keys.Any(k => !Catalog.Extended.Any(m => m.Key == k))) { Reject(-32602, "Invalid section"); break; }
                                modules = Catalog.Extended.Where(m => keys.Contains(m.Key)).ToArray();
                            }
                            output = await Inventory.ScanAsync(modules);
                        }
                        else if (name == "amber_sensors") output = await Telemetry.Once();
                        else if (name == "amber_summary")
                            output = IssueSummary.From(await Diagnosis.Run(30, CancellationToken.None));
                        else if (name == "amber_check")
                        {
                            var c = await Diagnosis.Run(30, CancellationToken.None);
                            output = new
                            {
                                c.SchemaVersion,
                                c.Status,
                                c.Hardware.CapturedAt,
                                c.Findings,
                                eventsStatus = c.Events.Status,
                                unavailable = c.Hardware.Sections.Where(pair => pair.Value.Status != "ok").Select(pair => pair.Key).ToArray()
                            };
                        }
                        else { Reject(-32602, "Unknown tool"); break; }
                        Reply(new { content = new[] { new { type = "text", text = Inventory.Line(output) } }, structuredContent = output, isError = false });
                        break;
                    default: Reject(-32601, "Method not found"); break;
                }
            }
            catch (JsonException) { Reject(-32700, "Invalid JSON"); }
            catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) { Reject(-32602, "Invalid arguments"); }
            catch (Exception ex) { Reply(new { isError = true, content = new[] { new { type = "text", text = Inventory.Reason(ex) } } }); }
        }
        return 0;
    }
}
