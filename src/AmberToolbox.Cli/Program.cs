using System.Text;
using AmberToolbox.Core;

Console.OutputEncoding = new UTF8Encoding(false);
var json = args.Contains("--json");
int Error(int exit, string message)
{
    var info = new { schemaVersion = Inventory.Schema, error = new { code = exit, message } };
    if (json) Console.WriteLine(Inventory.Json(info));
    else Console.Error.WriteLine(message);
    return exit;
}

if (args.Length == 0 || args is ["--help"] or ["-h"] or ["help"])
{
    Console.WriteLine($"""
        AmberToolbox {Inventory.Version}    本地硬件信息 / Hardware inventory

        amber scan [--section cpu,gpu] [--json] [--output FILE] [--timeout SECONDS]
        amber describe [--json]
        amber --version [--json]

        scan       读取硬件快照。省略 --section 时采集全部项目。
        describe   列出可用模块、字段、单位和来源，无需访问硬件。
        --output   新建 UTF-8 文件，不覆盖已有文件。默认输出到 stdout。
        --timeout  每个模块的超时上限，1 至 120 秒，默认 20 秒。

        可用模块  {string.Join(", ", Catalog.All.Select(m => m.Key))}
        退出码    0 完成，1 仅部分可用，2 参数错误，3 采集不可用，4 写入失败，130 取消。
        """);
    return 0;
}
if (args is ["--version"] or ["--version","--json"])
{
    Console.WriteLine(json ? Inventory.Json(new { version = Inventory.Version, schemaVersion = Inventory.Schema })
        : Inventory.Version);
    return 0;
}
if (args is ["describe"] or ["describe","--json"])
{
    Console.WriteLine(json ? Inventory.Json(new { schemaVersion = Inventory.Schema, version = Inventory.Version,
        modules = Catalog.All }) : string.Join(Environment.NewLine, Catalog.All.Select(m =>
            $"{m.Key,-10} {m.Title}  |  {m.Source}\n  {string.Join(", ", m.Fields.Select(f => $"{f.Key} ({f.Format})"))}")));
    return 0;
}
if (args[0] != "scan") return Error(2, "未知命令。请运行 amber --help。");
string? file = null;
int timeout = 20;
var modules = Catalog.All;
var seen = new HashSet<string>();
for (int i = 1; i < args.Length; i++)
{
    string option = args[i];
    if (!seen.Add(option)) return Error(2, "选项不能重复。");
    if (option == "--json") continue;
    if (option is not ("--section" or "--output" or "--timeout") || ++i >= args.Length
        || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal))
        return Error(2, "选项无效或缺少参数。请运行 amber --help。");
    switch (option)
    {
        case "--section":
            var keys = args[i].ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries).Distinct().ToArray();
            modules = Catalog.All.Where(m => keys.Contains(m.Key)).ToArray();
            if (keys.Length != modules.Length) return Error(2, "模块名称无效。请运行 amber describe --json。");
            break;
        case "--output": file = args[i]; break;
        case "--timeout":
            if (!int.TryParse(args[i], out timeout) || timeout is < 1 or > 120)
                return Error(2, "超时必须为 1 至 120 之间的整数秒。");
            break;
    }
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    var capture = await Inventory.ScanAsync(modules, timeout, stop.Token);
    string result = json ? Inventory.Json(capture) : Inventory.Summary(capture);
    if (file is null) Console.WriteLine(result);
    else
    {
        Inventory.SaveNew(file, result);
        Console.Error.WriteLine($"已保存到 {file}");
    }
    return capture.Status switch { "complete" => 0, "partial" => 1, _ => 3 };
}
catch (OperationCanceledException) { return Error(130, "采集已取消。"); }
catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
{ return Error(4, "无法写入目标。请确认目录存在、文件名未占用且具有写入权限。"); }
