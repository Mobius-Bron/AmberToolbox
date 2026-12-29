using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AmberToolbox.Core;

public sealed record Field(string Key, string Label, string Format = "text");

public sealed record Item(string Name, Dictionary<string, object?> Values)
{
    public long? Number(string key) => Values.GetValueOrDefault(key) is IConvertible v && v is not string
        ? v.ToInt64(CultureInfo.InvariantCulture) : null;
    public string Text(string key) => Values.GetValueOrDefault(key)?.ToString() ?? "未提供";
}

public sealed record Module(string Key, string Title, string Source, Field[] Fields,
    [property: JsonIgnore] Func<Section> Read)
{
    public Item Row(string name, params object?[] values)
    {
        if (values.Length != Fields.Length) throw new ArgumentException($"Field count mismatch in {Key}.");
        return new Item(name, Fields.Select((field, i) => (field.Key, values[i]))
            .ToDictionary(pair => pair.Key, pair => pair.Item2));
    }

    public string Display(Item item, string key) =>
        Inventory.Format(Fields.First(f => f.Key == key), item.Values.GetValueOrDefault(key));
}

// Collection status describes access to the data, never a hardware health verdict.
public sealed record Section(Item[] Items, string Status = "ok", string? Message = null)
{
    public static Section Missing(string reason) => new([], "unavailable", reason);
}

public sealed record Snapshot(string SchemaVersion, string Version, DateTimeOffset CapturedAt,
    long ElapsedMs, Dictionary<string, Section> Sections)
{
    public string Status => Sections.Values.All(s => s.Status == "ok") ? "complete" :
        Sections.Values.All(s => s.Status == "unavailable") ? "unavailable" : "partial";
}

public static class Inventory
{
    public const string Schema = "1";
    public static string? SafeHardwareId(string? deviceId)
    {
        // Never export the instance/serial suffix of a PnP ID.
        var match = Regex.Match(deviceId?.ToUpperInvariant() ?? "",
            @"^(?:PCI\\VEN_[\dA-F]{4}&DEV_[\dA-F]{4}|USB\\VID_[\dA-F]{4}&PID_[\dA-F]{4}|ACPI\\[A-Z0-9]{4,8}(?=\\|$))");
        return match.Success ? match.Value : null;
    }
    public static string Version { get; } = typeof(Inventory).Assembly.GetName().Version!.ToString(3);
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions SingleLine = new(JsonOptions) { WriteIndented = false };
    public static string Json<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
    public static string Line<T>(T value) => JsonSerializer.Serialize(value, SingleLine);

    public static void SaveNew(string file, string content)
    {
        // CreateNew is atomic with respect to other writers and never truncates a user's file.
        using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.WriteLine(content);
    }

    public static async Task<Snapshot> ScanAsync(IEnumerable<Module> modules, int timeoutSeconds = 20,
        CancellationToken cancellation = default)
    {
        var timer = Stopwatch.StartNew();
        var tasks = modules.Select(async module =>
        {
            Section result;
            try
            {
                result = await Task.Run(module.Read, cancellation)
                    .WaitAsync(TimeSpan.FromSeconds(timeoutSeconds), cancellation).ConfigureAwait(false);
                if (result is { Items.Length: 0, Status: "ok" } && module.Key is not ("devices" or "battery" or "peripherals" or "server" or "drivers"))
                    result = Section.Missing("系统没有返回该类设备。");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { result = Section.Missing(Reason(ex)); }
            return (module.Key, result);
        });
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return new(Schema, Version, DateTimeOffset.Now, timer.ElapsedMilliseconds,
            results.ToDictionary(p => p.Key, p => p.result));
    }

    public static string Reason(Exception ex) => ex switch
    {
        TimeoutException => "采集超时，请稍后重试。",
        UnauthorizedAccessException or System.Security.SecurityException => "访问被拒绝，请检查设备查询权限。",
        System.Management.ManagementException m when m.ErrorCode == System.Management.ManagementStatus.AccessDenied
            => "Windows 拒绝访问该硬件提供程序。",
        _ => $"系统接口未返回有效数据 (0x{ex.HResult:X8})。"
    };

    public static string Format(Field f, object? value)
    {
        if (value == null) return "未提供";
        string S(double n, string unit) => FormattableString.Invariant($"{n:0.##} {unit}").Trim();
        if (value is string text) return text;
        if (value is double or decimal) return S(Convert.ToDouble(value, CultureInfo.InvariantCulture), f.Format);
        var v = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        return f.Format switch
        {
            "bytes" => v >= 1L << 40 ? S(v / (double)(1L << 40), "TiB") :
                v >= 1L << 30 ? S(v / (double)(1L << 30), "GiB") : S(v / 1048576d, "MiB"),
            "diskBytes" => v >= 1_000_000_000_000 ? S(v / 1e12, "TB") : S(v / 1e9, "GB"),
            "bps" => v >= 1_000_000_000 ? S(v / 1e9, "Gbps") : S(v / 1e6, "Mbps"),
            "seconds" => $"{v / 86400} 天 {v / 3600 % 24} 小时 {v / 60 % 60} 分钟",
            "deviceCode" => v == 0 ? "正常" : $"代码 {v}",
            "integer" => v.ToString(CultureInfo.InvariantCulture),
            _ => S(v, f.Format)
        };
    }

    public static string Summary(Snapshot snapshot)
    {
        var output = new StringBuilder();
        output.AppendLine($"AmberToolbox {snapshot.Version}  |  {snapshot.CapturedAt:yyyy-MM-dd HH:mm:ss zzz}  |  {snapshot.Status}");
        foreach (var (key, section) in snapshot.Sections)
        {
            var module = Catalog.Get(key);
            output.AppendLine().AppendLine($"[{key}] {module.Title}");
            if (section.Message is not null) output.AppendLine("  " + section.Message);
            if (key == "devices" && section is { Items.Length: 0, Status: "ok" })
                output.AppendLine("  未发现带错误代码的在用设备。");
            foreach (var device in section.Items)
            {
                output.AppendLine("  " + device.Name);
                foreach (var field in module.Fields)
                    output.AppendLine($"    {field.Label}  {module.Display(device, field.Key)}");
            }
        }
        return output.ToString().TrimEnd();
    }
}
