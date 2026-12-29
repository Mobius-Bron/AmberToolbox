using AmberToolbox.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AmberToolbox.Tests;

[TestClass]
public class ReleaseTests
{
    private static HealthCheck Demo()
    {
        var now = DateTimeOffset.Parse("2025-03-04T10:20:30Z");
        var devices = Catalog.Get("devices");
        return new("1", new("1", "1.1.0", now, 8, new()
        {
            ["devices"] = new([devices.Row("HIDDEN",28,4,"HIDDEN","HIDDEN"),
                devices.Row("HIDDEN",28,2,"HIDDEN","HIDDEN")]),
            ["drivers"] = new([Catalog.Get("drivers").Row("HIDDEN<script>", "abc", "abc", "1", "x", "x", "x")]),
            ["board"] = Section.Missing("HIDDEN")
        }), new(now, new() { ["gpu.tempC"] = 42, ["board.tempC"] = null }),
        new("ok", 7, [new(now, "HIDDEN", 129, 2)], null),
        [
            new("device.28","warning","HIDDEN","HIDDEN","HIDDEN"),
            new("custom.HIDDEN","notice","HIDDEN","HIDDEN","HIDDEN")
        ]);
    }

    [TestMethod]
    public void SummaryUsesSafeFieldsOnly()
    {
        var summary = IssueSummary.From(Demo());
        Assert.AreEqual(6, summary.DeviceErrorCount);
        Assert.AreEqual(1, summary.SensorCount);
        Assert.HasCount(1, summary.Groups);
        foreach (var output in new[] { summary.Markdown(), Inventory.Json(summary) })
        {
            Assert.IsFalse(output.Contains("HIDDEN", StringComparison.Ordinal));
            Assert.IsFalse(output.Contains("2025-03-04", StringComparison.Ordinal));
            StringAssert.Contains(output, "驱动缺失");
        }
    }

    [TestMethod]
    public void UnavailableCountersRemainNull()
    {
        var example = Demo();
        example.Hardware.Sections["devices"] = Section.Missing("HIDDEN");
        var summary = IssueSummary.From(example with { Sensors = null, Events = new("unavailable", 30, [], "HIDDEN") });
        Assert.IsNull(summary.DeviceErrorCount);
        Assert.IsNull(summary.SensorCount);
        Assert.IsNull(summary.EventCount);
        StringAssert.Contains(summary.Markdown(), "未取得");
    }

    [TestMethod]
    public void LongListsAreCollapsedAndEscaped()
    {
        string html = Reports.Render(Demo(), "html");
        StringAssert.Contains(html, "<details><summary>");
        StringAssert.Contains(html, "</details>");
        StringAssert.Contains(html, "HIDDEN&lt;script&gt;");
        Assert.IsFalse(html.Contains("<script>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void CorruptHistoryDoesNotHideOlderValidEntries()
    {
        var folder = Directory.CreateTempSubdirectory("amber-history-test-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "snapshot-3.json"), "{");
            File.WriteAllText(Path.Combine(folder.FullName, "snapshot-2.json"), Inventory.Json(History.Capture(Demo())));
            File.WriteAllText(Path.Combine(folder.FullName, "snapshot-1.json"), Inventory.Json(History.Capture(Demo())));
            Assert.HasCount(2, History.ReadDirectory(folder.FullName, 2));
            Assert.IsEmpty(History.ReadDirectory(folder.FullName, 0));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("snapshot-*.json")) file.Delete();
            folder.Delete();
        }
    }
}
