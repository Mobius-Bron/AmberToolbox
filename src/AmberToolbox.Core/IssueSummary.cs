using System.Text;
namespace AmberToolbox.Core;

// Construct a new object from a fixed set of fields. Never redact a rendered report:
// hardware names, raw driver text and user-written rules can contain arbitrary data.
public sealed record IssueSummary(
    string SchemaVersion, string Version, string Status, int Days, string LogStatus,
    int? EventCount, int? DeviceErrorCount, int? SensorCount, int SensorTotal,
    string[] IncompleteSections, IssueGroup[] Groups)
{
    private static string Kind(string id) => id switch
    {
        "disk.media" => "磁盘健康",
        "disk.wear" => "磁盘寿命",
        "volume.low" => "分区空间",
        "link.slow" => "网络协商",
        "event.stornvme.129" or "event.storahci.129" or "event.storport.129" => "存储重置 (129)",
        "event.IPMIDRV.1003" => "IPMI (1003)",
        "event.Microsoft-Windows-Kernel-Power.41" => "意外关机 (41)",
        "device.10" => "设备启动 (10)",
        "device.28" => "驱动缺失 (28)",
        "device.31" => "驱动加载 (31)",
        "device.43" => "设备停止 (43)",
        _ when id.StartsWith("device.", StringComparison.Ordinal) => "其他设备状态",
        _ when id.StartsWith("event.Microsoft-Windows-WHEA-Logger.", StringComparison.OrdinalIgnoreCase) => "WHEA",
        _ when id.StartsWith("event.", StringComparison.Ordinal) => "其他系统事件",
        _ when id.StartsWith("temp.", StringComparison.Ordinal) => "温度提醒",
        _ => "其他"
    };

    public static IssueSummary From(HealthCheck check)
    {
        var fields = check.Hardware.Sections;
        var devices = fields.GetValueOrDefault("devices");
        var missing = Catalog.Extended.Where(m => fields.GetValueOrDefault(m.Key)?.Status != "ok")
            .Select(m => m.Key).ToArray();
        var groups = check.Findings.Where(f => !f.Id.StartsWith("custom.", StringComparison.Ordinal))
            .GroupBy(f => (Category: Kind(f.Id), Level: f.Level switch
            { "high" => "high", "warning" => "warning", _ => "notice" }))
            .Select(g => new IssueGroup(g.Key.Category, g.Key.Level, g.Count())).ToArray();
        return new(Inventory.Schema, Inventory.Version, check.Status, check.Events.Days,
            check.Events.Status switch { "ok" => "ok", "partial" => "partial", _ => "unavailable" },
            check.Events.Status == "unavailable" ? null : check.Events.Items.Length,
            devices?.Status == "ok" ? devices.Items.Sum(i => (int)(i.Number("count") ?? 0)) : null,
            check.Sensors?.Values.Count(p => p.Value != null), Telemetry.Metrics.Count, missing, groups);
    }

    public string Markdown()
    {
        string Num(int? n) => n?.ToString() ?? "未取得";
        var b = new StringBuilder().AppendLine($"### AmberToolbox v{Version} · 体检摘要").AppendLine();
        b.AppendLine($"- 采集状态　{Status}");
        b.AppendLine($"- 近 {Days} 天匹配事件　{Num(EventCount)}（{LogStatus}）");
        b.AppendLine($"- 设备错误条目　{Num(DeviceErrorCount)}");
        b.AppendLine($"- 传感器读数　{Num(SensorCount)} / {SensorTotal}");
        if (IncompleteSections.Length > 0)
            b.AppendLine("- 未完整采集　" + string.Join(", ", IncompleteSections));
        b.AppendLine().AppendLine("**内置提醒**").AppendLine();
        foreach (var group in Groups)
            b.AppendLine($"- {Reports.Severity(group.Level)} · {group.Category} × {group.Count}");
        if (Groups.Length == 0) b.AppendLine("已采集的数据中没有触发内置提醒。");
        b.AppendLine().Append("未包含设备型号、具体时间、原始日志或自定义规则。采集完成不代表硬件全部正常。");
        return b.ToString();
    }
}

public sealed record IssueGroup(string Category, string Level, int Count);
