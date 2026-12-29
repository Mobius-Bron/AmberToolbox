using System.Text.Json;

namespace AmberToolbox.Core;

public sealed record PanelLayout(string[] Keys, int Columns, bool Sparklines = true)
{
    public static PanelLayout Desktop => new(["cpu.loadPct", "memory.loadPct", "gpu.loadPct", "storage.tempC"], 4);
    public static PanelLayout Floating => new(["cpu.loadPct", "memory.loadPct", "gpu.loadPct", "gpu.tempC"], 2, false);

    public PanelLayout Normalize(PanelLayout fallback)
    {
        var valid = (Keys ?? []).Where(k => k is not null && Telemetry.Metrics.ContainsKey(k))
            .Distinct(StringComparer.Ordinal).ToArray();
        return this with
        {
            Keys = valid.Length == 0 ? fallback.Keys.ToArray() : valid,
            Columns = Math.Clamp(Columns, 1, 4)
        };
    }

    public PanelLayout Move(int from, int to)
    {
        var keys = Keys.ToList();
        if (from < 0 || to < 0 || from >= keys.Count || to >= keys.Count || from == to) return this;
        var key = keys[from];
        keys.RemoveAt(from);
        keys.Insert(to, key);
        return this with { Keys = keys.ToArray() };
    }
}

public sealed record MonitorLayout
{
    public PanelLayout Main { get; init; } = PanelLayout.Desktop;
    public PanelLayout Overlay { get; init; } = PanelLayout.Floating;
    public bool Chart { get; init; } = true;
    public bool Statistics { get; init; } = true;
    public string Focus { get; init; } = "cpu.loadPct";
    public double Opacity { get; init; } = 0.95;
    public int OverlaySize { get; init; } = 1;
    public bool Topmost { get; init; } = true;
    public double? Left { get; init; }
    public double? Top { get; init; }
    public bool Dark { get; init; }
    public int Interval { get; init; } = 1000;

    public MonitorLayout Normalize()
    {
        var main = (Main ?? PanelLayout.Desktop).Normalize(PanelLayout.Desktop);
        return this with
        {
            Main = main,
            Overlay = (Overlay ?? PanelLayout.Floating).Normalize(PanelLayout.Floating),
            Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, .50, 1) : .95,
            OverlaySize = Math.Clamp(OverlaySize, 0, 2),
            Focus = main.Keys.Contains(Focus) ? Focus : main.Keys[0],
            Left = Left is > -100000 and < 100000 ? Left : null,
            Top = Top is > -100000 and < 100000 ? Top : null,
            Interval = Interval is 500 or 1000 or 2000 ? Interval : 1000
        };
    }

    public static string DefaultFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmberToolbox", "monitor-layout.json");

    public static MonitorLayout Load(string? path = null)
    {
        path ??= DefaultFile;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 65536) return new();
            return JsonSerializer.Deserialize<MonitorLayout>(File.ReadAllText(path), Inventory.JsonOptions)?.Normalize() ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string? path = null)
    {
        path = Path.GetFullPath(path ?? DefaultFile);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Inventory.SaveNew(temp, Inventory.Json(Normalize()));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
