using AmberToolbox.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace AmberToolbox.Tests;

[TestClass]
public sealed class HealthTests
{
    private static HealthCheck Demo()
    {
        var now = DateTimeOffset.Now;
        var disk = DriveHealth.Parse(new byte[512], "Disk <script>alert(0)</script>", 0, 2);
        var snapshot = new Snapshot("1", "demo", now, 100, new()
        {
            ["smart"] = new([disk]),
            ["devices"] = new([Catalog.Get("devices").Row("Test",28,8,"未安装",null),
                              Catalog.Get("devices").Row("Test",28,1,"未安装",null)])
        });
        return new("1", snapshot, new(now, new() { { "cpu.tempC", null }, { "gpu.tempC", 56d } }),
            new("ok", 30, [new(now, "stornvme", 129, 2), new(now.AddHours(-1), "stornvme", 129, 2)], null), []);
    }

    [TestMethod]
    public void AdviceUsesOnlyBuiltInCategories()
    {
        var report = Demo() with
        {
            Findings = [
            new Finding("disk.media","high","PrivateHardware","Serial","Action"),
            new Finding("custom.secret","notice","PrivateRule","PrivateRule","PrivateRule")
        ]
        };
        var prompt = LocalAdvice.Prompt(report);
        StringAssert.Contains(prompt, "disk.media");
        Assert.IsFalse(prompt.Contains("Private", StringComparison.Ordinal));
        Assert.IsFalse(prompt.Contains("secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public void MissingRuleThresholdRejected()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """[{"id":"test","metric":"cpu.loadPct","title":"x","op":"gt","action":"y"}]""");
            Assert.ThrowsExactly<ArgumentException>(() => Rule.Read(file));
        }
        finally { File.Delete(file); }
    }

    [TestMethod]
    public void SmartOffsetsAndCounterWidth()
    {
        var b = new byte[512]; b[0] = 2; b[3] = 98; b[5] = 11;
        BitConverter.GetBytes((ushort)309).CopyTo(b, 1);
        BitConverter.GetBytes(51234567890L).CopyTo(b, 128);
        BitConverter.GetBytes(1953125L).CopyTo(b, 48);
        var disk = DriveHealth.Parse(b, "test", 1, 0);
        Assert.AreEqual(11L, disk.Number("wear"));
        Assert.AreEqual(36L, disk.Number("temperature"));
        Assert.AreEqual(2L, disk.Number("warning"));
        Assert.AreEqual(51234567890L, disk.Number("hours"));
        Assert.AreEqual(1d, (double)disk.Values["writtenTB"]!);
        Assert.ThrowsExactly<ArgumentException>(() => DriveHealth.Parse([0], "x", 1, 0));
    }

    [TestMethod]
    public void BadCounterNeverWrapsToZero()
    {
        var b = new byte[512]; b[168] = 1;
        var disk = DriveHealth.Parse(b, "Test", 1, null);
        Assert.IsNull(disk.Number("mediaErrors"));
        Assert.IsNull(disk.Number("temperature"));
    }

    [TestMethod]
    public void GoodSmartDoesNotSuppressResetHistory()
    {
        var items = Diagnosis.Analyze(Demo(), []);
        Assert.AreEqual(2, items.Length);
        StringAssert.Contains(items[0].Evidence, "2 次");
        StringAssert.Contains(items[0].Evidence, "RaidPort2");
        StringAssert.Contains(items[1].Evidence, "9 个条目");
        Assert.IsFalse(items.Any(f => f.Id == "disk.media"));
    }

    [TestMethod]
    public void OnlyKnownTemperatureTriggersRules()
    {
        var r = new Rule("test", "cpu.tempC", "lt", 10, "Low", "Check");
        var s = Demo();
        Assert.IsFalse(r.Matches(s.Sensors));
        Assert.IsTrue((r with { Metric = "gpu.tempC", Op = "gt", Threshold = 50 }).Matches(s.Sensors));
        Assert.IsFalse((r with { Metric = "gpu.tempC", Op = "gt", Threshold = 56 }).Matches(s.Sensors));
    }

    [TestMethod]
    public void MissingSamplesAreExcluded()
    {
        var trends = new Trends();
        foreach (double? v in new double?[] { null, 0, 30, 60 }) trends.Add(new(DateTimeOffset.Now, new() { { "test", v } }));
        Assert.AreEqual(new Statistics(0, 30, 60, 3), trends.Result()["test"]);
    }

    [TestMethod]
    public void RenderAndEscape()
    {
        var r = Demo();
        var html = Reports.Render(r, "html");
        Assert.IsFalse(html.Contains("<script>", StringComparison.Ordinal));
        StringAssert.Contains(html, "&lt;script&gt;");
        StringAssert.Contains(Reports.Render(r, "md"), "# AmberToolbox");
        StringAssert.Contains(Reports.Render(r, "txt"), "stornvme");
        StringAssert.StartsWith(Reports.Render(r, "csv"), "level,text");
        using var doc = JsonDocument.Parse(Reports.Render(r, "json"));
        Assert.AreEqual("1", doc.RootElement.GetProperty("schemaVersion").GetString());
    }

    [TestMethod]
    public void HistoryDiff()
    {
        var a = History.Capture(Demo());
        Assert.IsEmpty(History.Compare(a, a));
        var b = a with { Alerts = ["New"] };
        Assert.HasCount(1, History.Compare(a, b));
    }

    [TestMethod]
    public async Task StressCannotRunUnconfirmed()
    {
        foreach (var key in new[] { "cpu", "memory", "gpu", "combined" })
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => Benchmarks.Run(key, true, 30, false, default));
    }
    [TestMethod]
    public async Task DurationAndDiskAreGuarded()
    {
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Benchmarks.Run("cpu", true, 301, true, default));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Benchmarks.Run("disk", true, 10, true, default));
    }
    [TestMethod]
    public void EveryModuleHasAUniqueShape()
    {
        Assert.AreEqual(Catalog.Extended.Length, Catalog.Extended.Select(x => x.Key).Distinct().Count());
        foreach (var m in Catalog.Extended) Assert.AreEqual(m.Fields.Length, m.Fields.Select(f => f.Key).Distinct().Count());
        Assert.AreEqual(21, Telemetry.Metrics.Count);
    }
    [TestMethod]
    public void ReadOnlyNetworkDoesNotClaimZeroLoss()
    {
        var empty = new Connection([], null, [], null);
        Assert.IsNull(empty.LossPercent);
        Assert.IsNull(empty.AverageMs);
        var test = new Connection([], null, [10, 15, null, 20], null);
        Assert.AreEqual(25d, test.LossPercent);
        Assert.AreEqual(15d, test.AverageMs);
    }
}
