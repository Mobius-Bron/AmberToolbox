using System.Diagnostics;
using System.Globalization;
using System.Text;
using AmberToolbox.Core;

namespace AmberToolbox.Cli;

internal static partial class Tools
{
    public static readonly Dictionary<string, string> Commands = new()
    {
        ["scan"] = "--section all --timeout 20",
        ["monitor"] = "--section cpu,gpu --interval 1000 --duration 60 --count 60 --format jsonl",
        ["check"] = "--days 30 --save --rules FILE --share",
        ["report"] = "--days 30 --format html --rules FILE --output FILE",
        ["explain"] = "--days 30 --model NAME",
        ["history"] = "",
        ["compare"] = "",
        ["network"] = "--host HOST",
        ["mcp"] = "stdio",
        ["bench"] = "--test cpu|memory|gpu|disk",
        ["stress"] = "--test cpu|memory|gpu|combined --duration 30 --confirm"
    };
    private sealed class Options
    {
        private readonly Dictionary<string, string> _values = new();
        public bool Has(string key) => _values.ContainsKey(key);
        public string Get(string key, string value = "") => _values.GetValueOrDefault(key, value);
        public int Number(string key, int fallback, int min, int max) => !Has(key) ? fallback :
            int.TryParse(Get(key), out int v) && v >= min && v <= max ? v : throw new ArgumentException($"--{key} 范围为 {min} 至 {max}。");
        public Options(string[] args)
        {
            if (!Commands.TryGetValue(args[0], out var allowed)) throw new ArgumentException("未知命令，请查看 amber --help。");
            for (int i = 1; i < args.Length; i++)
            {
                var option = args[i];
                if (!option.StartsWith("--", StringComparison.Ordinal) ||
                    !(allowed + " --json --output").Split(' ').Contains(option))
                    throw new ArgumentException("命令不支持此选项。");
                var key = option[2..];
                string value = "true";
                if (key is not ("json" or "confirm" or "save" or "share"))
                {
                    if (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(args[i]))
                        throw new ArgumentException($"--{key} 缺少值。");
                    value = args[i];
                }
                if (!_values.TryAdd(key, value)) throw new ArgumentException("选项重复。");
            }
            if (Has("share") && (Has("save") || Has("rules")))
                throw new ArgumentException("--share 不接受 --save 或 --rules，避免意外保存完整快照或执行自定义规则。");
            if (Has("json") && Has("format") && Get("format") is not ("json" or "jsonl"))
                throw new ArgumentException("--json 与选定格式不兼容。");
        }
    }
    public static async Task<int> Run(string[] args, Func<int, string, int> error)
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        try
        {
            var options = new Options(args);
            if (args[0] == "monitor") return await Monitor(options, cancel.Token);
            return await Execute(args[0], options, cancel.Token);
        }
        catch (OperationCanceledException) { return error(130, "操作已取消。"); }
        catch (ArgumentException ex) { return error(2, ex.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return error(4, "文件无法访问或目标已存在。"); }
        catch (Exception e) { return error(3, e is InvalidOperationException ? e.Message : Inventory.Reason(e)); }
    }

    private static async Task<int> Monitor(Options o, CancellationToken token)
    {
        var groups = o.Get("section", string.Join(',', Telemetry.Groups)).ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
        if (groups.Except(Telemetry.Groups).Any()) throw new ArgumentException("监控模块无效，请查看 describe --json。");
        var duration = o.Number("duration", 0, 1, 86400);
        var count = o.Number("count", int.MaxValue, 1, 86400);
        var interval = o.Number("interval", 1000, 250, 60000);
        string format = o.Get("format", o.Has("json") ? (o.Get("output").EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? "json" : "jsonl") : Path.GetExtension(o.Get("output")).ToLowerInvariant() switch
        {
            ".json" => "json",
            ".jsonl" => "jsonl",
            ".csv" => "csv",
            _ => "txt"
        });
        if (format is not ("json" or "jsonl" or "txt" or "csv")) throw new ArgumentException("监控格式为 json、jsonl、csv 或 txt。");
        using var file = o.Has("output") ? new StreamWriter(new FileStream(o.Get("output"), FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = true } : null;
        TextWriter output = file ?? Console.Out;
        var trends = new Trends();
        using var probe = new Telemetry(groups);
        await Task.Delay(Math.Min(interval, 250), token);
        var clock = Stopwatch.StartNew();
        int n = 0;
        if (format == "json") output.Write("{\"schemaVersion\":\"1\",\"samples\":[");
        try
        {
            while (!token.IsCancellationRequested && n < count && (duration == 0 || clock.Elapsed.TotalSeconds < duration))
            {
                long start = clock.ElapsedMilliseconds;
                var sample = await Task.Run(probe.Next, token);
                trends.Add(sample);
                string Num(double? v) => v?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
                switch (format)
                {
                    case "json": output.Write((n > 0 ? "," : "") + Inventory.Line(sample)); break;
                    case "jsonl": output.WriteLine(Inventory.Line(new { type = "sample", schemaVersion = Inventory.Schema, sample.At, sample.Values })); break;
                    case "csv":
                        if (n == 0) output.WriteLine("at," + string.Join(',', sample.Values.Keys));
                        output.WriteLine(sample.At.ToString("O") + "," + string.Join(',', sample.Values.Values.Select(Num))); break;
                    default: output.WriteLine($"{sample.At:HH:mm:ss}  " + string.Join("  ", sample.Values.Select(p => p.Key + "=" + (p.Value == null ? "--" : Num(p.Value))))); break;
                }
                if (++n >= count) break;
                var sleep = start + interval - clock.ElapsedMilliseconds;
                if (duration > 0) sleep = Math.Min(sleep, duration * 1000L - clock.ElapsedMilliseconds);
                if (sleep > 0) await Task.Delay((int)sleep, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            var stats = trends.Result();
            if (format == "json") output.WriteLine("],\"summary\":" + Inventory.Line(stats) + ",\"cancelled\":" + (token.IsCancellationRequested ? "true" : "false") + "}");
            if (format == "jsonl") output.WriteLine(Inventory.Line(new { type = "summary", schemaVersion = Inventory.Schema, count = n, cancelled = token.IsCancellationRequested, stats }));
            if (format == "txt") foreach (var (key, s) in stats) output.WriteLine($"{key}  min {s.Min}   avg {s.Avg}   max {s.Max}");
        }
        return token.IsCancellationRequested ? 130 : trends.Result().Count == 0 ? 3 : 0;
    }
    private static async Task<int> Execute(string cmd, Options o, CancellationToken token)
    {
        int Send(object value, string text, int code = 0)
        {
            var content = o.Has("json") ? Inventory.Json(value) : text;
            if (o.Has("output")) Inventory.SaveNew(o.Get("output"), content);
            else Console.WriteLine(content);
            return code;
        }
        switch (cmd)
        {
            case "explain":
                if (!o.Has("model")) throw new ArgumentException("必须指定本机已安装的 --model。");
                var snapshot = await Diagnosis.Run(o.Number("days", 30, 1, 365), token);
                var advice = await LocalAdvice.Explain(snapshot, o.Get("model"), token);
                return Send(new { schemaVersion = Inventory.Schema, advice }, advice);
            case "check":
            case "report":
                string fmt = o.Get("format", o.Has("json") ? "json" : cmd == "check" ? "txt" : "html");
                if (!Reports.Formats.Contains(fmt) || fmt == "pdf" && !o.Has("output"))
                    throw new ArgumentException("请检查报告格式，PDF 需要指定 --output。");
                var rules = o.Has("rules") ? Rule.Read(o.Get("rules")) : null;
                var check = await Diagnosis.Run(o.Number("days", 30, 1, 365), token, rules);
                if (o.Has("share"))
                {
                    var issue = IssueSummary.From(check);
                    return Send(issue, issue.Markdown(), issue.Status switch { "complete" => 0, "partial" => 1, _ => 3 });
                }
                if (o.Has("save")) History.Save(check);
                if (o.Has("output")) Reports.Export(check, fmt, o.Get("output"));
                else if (cmd == "check" && !o.Has("json"))
                {
                    Console.WriteLine($"AmberToolbox {check.Status} · {check.Findings.Length} 项提醒 · {check.Events.Items.Length} 条事件");
                    foreach (var f in check.Findings) Console.WriteLine($"[{Reports.Severity(f.Level)}] {f.Title}    {f.Evidence}\n    {f.Action}");
                    foreach (var (key, s) in check.Hardware.Sections.Where(p => p.Value.Status != "ok"))
                        Console.WriteLine($"{key}   {s.Message}");
                    if (check.Events.Message != null) Console.WriteLine(check.Events.Message);
                }
                else Console.WriteLine(Reports.Render(check, fmt));
                return check.Status switch { "complete" => 0, "partial" => 1, _ => 3 };
            case "history":
                var items = History.List().Select(r => new { r.At, r.Alerts }).ToArray();
                return Send(new { schemaVersion = Inventory.Schema, items }, items.Length == 0 ? "暂无历史记录。" :
                    string.Join("\n", items.Select(i => $"{i.At:yyyy-MM-dd HH:mm:ss}    {i.Alerts.Length} 项提醒")));
            case "compare":
                var history = History.List(2);
                if (history.Length < 2) throw new InvalidOperationException("需要至少两条历史记录。");
                var changes = History.Compare(history[1], history[0]);
                return Send(new { schemaVersion = Inventory.Schema, from = history[1].At, to = history[0].At, changes },
                    changes.Length == 0 ? "两条记录一致。" : string.Join("\n", changes));
            case "network":
                var connection = await Connection.Inspect(o.Get("host"), token);
                return Send(new { schemaVersion = Inventory.Schema, connection }, connection.Text(),
                    o.Has("host") && connection.AverageMs == null ? 1 : 0);
            case "stress":
            case "bench":
                if (!o.Has("test")) throw new ArgumentException("请指定 --test。");
                var run = await Benchmarks.Run(o.Get("test"), cmd == "stress", o.Number("duration", 30, 1, 300), o.Has("confirm"), token);
                return Send(new { schemaVersion = Inventory.Schema, run }, run.Text(), run.Status == "completed" ? 0 : 3);
            default: throw new ArgumentException("未知命令。");
        }
    }
}
