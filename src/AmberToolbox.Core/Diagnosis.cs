using System.Diagnostics.Eventing.Reader;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AmberToolbox.Core;

public sealed record EventMark(DateTimeOffset At, string Provider, int Id, int? Port);
public sealed record Evidence(string Status, int Days, EventMark[] Items, string? Message);
public sealed record Finding(string Id, string Level, string Title, string Evidence, string Action, string Confidence = "high");
public sealed record HealthCheck(string SchemaVersion, Snapshot Hardware, Sample? Sensors, Evidence Events, Finding[] Findings)
{
    public string Status => Hardware.Status == "unavailable" ? "unavailable" :
        Hardware.Status == "complete" && Events.Status == "ok" && Sensors != null ? "complete" : "partial";
}

public sealed record Rule(string Id, string Metric, string Op, double Threshold, string Title, string Action)
{
    public bool Matches(Sample? sample) => sample?.Values.GetValueOrDefault(Metric) is double v && Op switch
    {
        "gt" => v > Threshold,
        "lt" => v < Threshold,
        "gte" => v >= Threshold,
        "lte" => v <= Threshold,
        _ => false
    };
    public static Rule[] Read(string path)
    {
        if (new FileInfo(path).Length > 65536) throw new ArgumentException("规则文件不能超过 64 KiB。");
        Rule[] rules;
        try
        {
            var settings = new JsonSerializerOptions(Inventory.JsonOptions) { RespectRequiredConstructorParameters = true };
            rules = JsonSerializer.Deserialize<Rule[]>(File.ReadAllText(path), settings) ?? throw new JsonException();
        }
        catch (JsonException) { throw new ArgumentException("规则文件需要有效的 JSON 数组。"); }
        if (rules.Length > 128 || rules.Any(r => r == null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.Title) ||
            string.IsNullOrWhiteSpace(r.Action) || !Regex.IsMatch(r.Id, "^[a-zA-Z0-9._-]{1,40}$") ||
            !Telemetry.Metrics.ContainsKey(r.Metric ?? "") || r.Op is not ("gt" or "gte" or "lt" or "lte") ||
            !double.IsFinite(r.Threshold) || r.Title.Length > 120 || r.Action.Length > 500) ||
            rules.Select(r => r.Id).Distinct().Count() != rules.Length)
            throw new ArgumentException("规则项无效。请检查 ID、指标、比较符和阈值。");
        return rules;
    }
}

public static partial class Diagnosis
{
    private static Evidence ReadEvents(int days)
    {
        var result = new List<EventMark>();
        try
        {
            var filter = $"*[System[TimeCreated[timediff(@SystemTime) <= {days * 86400000L}] and (Level=1 or Level=2 or Level=3)]]";
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, filter) { ReverseDirection = true });
            for (int i = 0; i < 30000; i++)
            {
                using var evt = reader.ReadEvent();
                if (evt == null) return new("ok", days, result.ToArray(), null);
                var src = evt.ProviderName ?? "";
                bool keep = src.ToLowerInvariant() switch
                {
                    "microsoft-windows-whea-logger" => true,
                    "microsoft-windows-kernel-power" => evt.Id == 41,
                    "microsoft-windows-wer-systemerrorreporting" => evt.Id == 1001,
                    "disk" => evt.Id is 7 or 11 or 51 or 153 or 157,
                    "stornvme" or "storahci" or "storport" => evt.Id == 129,
                    "nvlddmkm" or "amdkmdag" or "amdwddmg" => true,
                    "display" => evt.Id == 4101,
                    "ipmidrv" => evt.Id == 1003,
                    "microsoft-windows-kernel-processor-power" => evt.Id == 37,
                    "ntfs" or "microsoft-windows-ntfs" => evt.Id is 55 or 140,
                    _ => false
                };
                if (!keep || evt.TimeCreated is not DateTime at) continue;
                int? port = null;
                if (evt.Id == 129)
                    foreach (var p in evt.Properties)
                        if (p.Value is string str && Regex.Match(str, @"RaidPort(\d+)", RegexOptions.IgnoreCase) is { Success: true } m &&
                           int.TryParse(m.Groups[1].Value, out var id)) port = id;
                result.Add(new(at, src, evt.Id, port));
                if (result.Count == 2000) break;
            }
            return new("partial", days, result.ToArray(), "日志达到读取上限，仅显示最近的匹配事件。");
        }
        catch (Exception ex) { return new("unavailable", days, result.ToArray(), Inventory.Reason(ex)); }
    }

    private static async Task<Evidence> Events(int days, CancellationToken token)
    {
        try { return await Task.Run(() => ReadEvents(days), token).WaitAsync(TimeSpan.FromSeconds(12), token); }
        catch (TimeoutException) { return new("unavailable", days, [], "事件日志读取超时。"); }
    }
    private static async Task<Sample?> SensorRead(CancellationToken token)
    {
        try { return await Telemetry.Once(token); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return null; }
    }
    public static async Task<HealthCheck> Run(int days, CancellationToken token, Rule[]? rules = null)
    {
        var sensors = SensorRead(token);
        var events = Events(days, token);
        var snap = await Inventory.ScanAsync(Catalog.Extended, 25, token);
        var report = new HealthCheck(Inventory.Schema, snap, await sensors, await events, []);
        return report with { Findings = Analyze(report, rules ?? []) };
    }

    public static Finding[] Analyze(HealthCheck report, Rule[] rules)
    {
        var list = new List<Finding>();
        Item[] Get(string key) => report.Hardware.Sections.GetValueOrDefault(key)?.Items ?? [];
        foreach (var disk in Get("smart"))
        {
            var warn = disk.Number("warning");
            if (warn > 0 || disk.Number("mediaErrors") > 0 || disk.Number("readErrors") > 0 || disk.Number("writeErrors") > 0)
                list.Add(new("disk.media", "high", disk.Name + " 报告健康异常",
                    $"警告位 {disk.Text("warning")}，介质错误 {disk.Text("mediaErrors")}，未纠正读写错误 {disk.Text("readErrors")} / {disk.Text("writeErrors")}",
                    "优先备份重要数据，暂停写入测试，查看厂商诊断结果。"));
            if (disk.Number("wear") >= 90) list.Add(new("disk.wear", "warning", disk.Name + " 寿命消耗较高",
                $"估计已使用 {disk.Text("wear")}%", "检查后续变化并安排备份。"));
        }
        foreach (var group in report.Events.Items.GroupBy(e => (e.Provider, e.Id, e.Port)))
        {
            var provider = group.Key.Provider;
            var (level, title, action) = provider.ToLowerInvariant() switch
            {
                "stornvme" or "storahci" or "storport" => ("high", "存储请求超时后发生重置", "先备份重要文件。若再次卡顿，核对固件、连接和驱动。此事件不能单独证明介质损坏。"),
                "disk" or "ntfs" or "microsoft-windows-ntfs" => ("high", "磁盘或文件系统事件", "先备份重要文件，核对对应设备和文件系统状态。"),
                "ipmidrv" => ("warning", "IPMI 通信超时", "确认是否配置了 BMC 模块，再核对主板管理驱动。"),
                "microsoft-windows-whea-logger" => ("high", "WHEA 硬件事件", "按时间和事件编号检查 Windows 硬件错误详情，区分已纠正和未纠正事件。"),
                "microsoft-windows-kernel-power" => ("warning", "系统意外关机", "核对关机时间和崩溃记录，不能仅凭这一项判断电源损坏。"),
                "microsoft-windows-wer-systemerrorreporting" => ("warning", "系统崩溃报告", "核对故障发生时的驱动和应用记录。"),
                "microsoft-windows-kernel-processor-power" => ("notice", "处理器受到固件限频", "检查温度和系统电源策略。"),
                _ => ("notice", "显示驱动事件", "对照黑屏、闪退时间检查驱动版本和温度。")
            };
            var hint = "";
            if (group.Key.Port is int p)
            {
                var models = Get("smart").Where(d => d.Number("port") == p).Select(d => d.Name).ToArray();
                hint = $" · RaidPort{p}" + (models.Length > 0 ? "，当前对应 " + string.Join(" / ", models) : "");
            }
            list.Add(new("event." + provider + "." + group.Key.Id, level, title,
                $"{provider} / {group.Key.Id} · {group.Count()} 次 · 最近 {group.Max(e => e.At):yyyy-MM-dd HH:mm:ss}{hint}", action));
        }
        foreach (var group in Get("devices").GroupBy(d => d.Number("deviceCode")))
        {
            var first = group.First();
            list.Add(new("device." + group.Key, "warning", first.Text("description"),
                $"代码 {group.Key} · {group.Sum(d => d.Number("count"))} 个条目 · " + string.Join("、", group.Select(d => d.Name).Distinct()),
                "在设备管理器中核对硬件 ID，按电脑或主板型号检查官方驱动。"));
        }
        foreach (var link in Get("network").Where(d => d.Number("speedBps") is > 0 and <= 100000000))
            list.Add(new("link.slow", "notice", "网卡当前连接为百兆或更低", link.Name + " · " + Catalog.Get("network").Display(link, "speedBps"),
                "若预期千兆以上，检查网线、交换机接口与自动协商设置。", "medium"));
        foreach (var vol in Get("volumes").Where(d => d.Number("sizeBytes") > 0 && d.Number("freeBytes") < d.Number("sizeBytes") * .1))
            list.Add(new("volume.low", "warning", vol.Name + " 剩余空间小于 10%", Catalog.Get("volumes").Display(vol, "freeBytes"), "检查磁盘空间占用。"));
        foreach (var key in new[] { "cpu.tempC", "gpu.tempC", "storage.tempC" })
            if (report.Sensors?.Values.GetValueOrDefault(key) is double temp && temp >= (key == "storage.tempC" ? 70 : 85))
                list.Add(new("temp." + key, "warning", Telemetry.Metrics[key].Label + " 超过观察阈值", $"{temp} °C", "暂停高负载任务，结合厂商参数核对散热。", "medium"));
        foreach (var rule in rules.Where(r => r.Matches(report.Sensors)))
            list.Add(new("custom." + rule.Id, "notice", rule.Title, $"{rule.Metric} = {report.Sensors!.Values[rule.Metric]} · 自定义规则", rule.Action, "custom"));
        return list.OrderBy(f => f.Level switch { "high" => 0, "warning" => 1, _ => 2 }).ToArray();
    }
}
