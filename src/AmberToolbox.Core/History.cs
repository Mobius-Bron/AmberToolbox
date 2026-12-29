using System.Text.Json;
namespace AmberToolbox.Core;

public sealed record RecordEntry(DateTimeOffset At, Dictionary<string, string> Facts, string[] Alerts);
public static class History
{
    public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmberToolbox", "History");
    public static RecordEntry Capture(HealthCheck check)
    {
        var facts = new Dictionary<string, string>();
        foreach (var (key, s) in check.Hardware.Sections)
        {
            var m = Catalog.Get(key);
            for (int n = 0; n < s.Items.Length; n++)
            {
                var item = s.Items[n]; string prefix = $"{m.Title} {n + 1} / ";
                facts[prefix + "名称"] = item.Name;
                foreach (var field in m.Fields.Where(f => f.Key is not ("uptimeSeconds" or "bootTime" or "freeMemoryBytes")))
                    facts[prefix + field.Label] = m.Display(item, field.Key);
            }
        }
        return new(check.Hardware.CapturedAt, facts, check.Findings.Select(f => f.Title).ToArray());
    }
    public static void Save(HealthCheck check)
    {
        Directory.CreateDirectory(DirectoryPath);
        var item = Capture(check);
        Inventory.SaveNew(Path.Combine(DirectoryPath, $"snapshot-{item.At.UtcDateTime:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.json"), Inventory.Json(item));
    }
    public static RecordEntry[] List(int max = 50) => ReadDirectory(DirectoryPath, max);

    public static RecordEntry[] ReadDirectory(string directory, int max)
    {
        if (max <= 0) return [];
        var result = new List<RecordEntry>();
        if (Directory.Exists(directory))
            foreach (string file in Directory.EnumerateFiles(directory, "snapshot-*.json").OrderDescending(StringComparer.Ordinal))
            {
                try
                {
                    if (new FileInfo(file).Length > 8_000_000) continue;
                    var value = JsonSerializer.Deserialize<RecordEntry>(File.ReadAllText(file), Inventory.JsonOptions);
                    if (value is not { Facts: not null, Alerts: not null } || value.At == default) continue;
                    result.Add(value);
                    if (result.Count == max) break;
                }
                catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            }
        return result.ToArray();
    }
    public static string[] Compare(RecordEntry before, RecordEntry after)
    {
        var keys = before.Facts.Keys.Union(after.Facts.Keys);
        return keys.Select(k => (k, before.Facts.GetValueOrDefault(k, "—"), after.Facts.GetValueOrDefault(k, "—")))
            .Where(p => p.Item2 != p.Item3).Select(p => $"{p.k}   {p.Item2}  →  {p.Item3}")
            .Concat(after.Alerts.Except(before.Alerts).Select(x => "新增提醒   " + x))
            .Concat(before.Alerts.Except(after.Alerts).Select(x => "不再出现   " + x)).ToArray();
    }
}
