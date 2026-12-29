using AmberToolbox.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace AmberToolbox.Tests;

[TestClass]
public sealed class InventoryTests
{
    private static Module Fake(string key, Func<Section> query) =>
        new(key, "测试", "fake", [new Field("value", "测试值", "integer")], query);

    [TestMethod]
    public void DescribeHasUniqueKeysAndNoExecutableMembers()
    {
        Assert.AreEqual(10, Catalog.All.Length);
        Assert.AreEqual(Catalog.All.Length, Catalog.All.Select(m => m.Key).Distinct().Count());
        foreach (var m in Catalog.All)
            Assert.AreEqual(m.Fields.Length, m.Fields.Select(f => f.Key).Distinct().Count());
        using var docs = JsonDocument.Parse(Inventory.Json(Catalog.All));
        Assert.IsFalse(docs.RootElement[0].TryGetProperty("read", out _));
    }

    [TestMethod]
    public async Task DeviceErrorDoesNotMeanFailedScan()
    {
        var section = new Section([Catalog.Get("devices").Row("Test", 28L, 5, "未安装", null)]);
        var s = await Inventory.ScanAsync([Fake("devices", () => section)]);
        Assert.AreEqual("complete", s.Status);
        using var doc = JsonDocument.Parse(Inventory.Json(s));
        var fields = doc.RootElement.GetProperty("sections").GetProperty("devices")
            .GetProperty("items")[0].GetProperty("values");
        Assert.AreEqual(28, fields.GetProperty("deviceCode").GetInt32());
        Assert.AreEqual(JsonValueKind.Null, fields.GetProperty("hardware").ValueKind);
    }

    [TestMethod]
    public async Task IsolatedFailureRetainsHealthyModules()
    {
        var s = await Inventory.ScanAsync([Fake("cpu", () => throw new UnauthorizedAccessException("secret")),
            Fake("devices", () => new([]))]);
        Assert.AreEqual("partial", s.Status);
        Assert.AreEqual("unavailable", s.Sections["cpu"].Status);
        Assert.AreEqual("ok", s.Sections["devices"].Status);
        Assert.IsFalse(Inventory.Json(s).Contains("secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task EmptyHardwareIsNotAHealthVerdict()
    {
        var s = await Inventory.ScanAsync([Fake("storage", () => new([]))]);
        Assert.AreEqual("unavailable", s.Status);
    }

    [TestMethod]
    public async Task SlowProviderReturnsTimeout()
    {
        using var gate = new ManualResetEventSlim();
        try
        {
            var s = await Inventory.ScanAsync([Fake("cpu", () => { gate.Wait(5000); return new([]); })], 1);
            Assert.AreEqual("unavailable", s.Status);
            StringAssert.Contains(s.Sections["cpu"].Message!, "超时");
        }
        finally { gate.Set(); }
    }

    [TestMethod]
    public async Task AlreadyCancelledStopsScan()
    {
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Inventory.ScanAsync([Fake("cpu", () => new([]))], cancellation: new CancellationToken(true)));
    }

    [TestMethod]
    public void RawValuesRemainPrecise()
    {
        var gpu = Catalog.Get("gpu");
        var card = gpu.Row("显卡", 12878610432L, "1.2", null, null, 0);
        Assert.AreEqual(12878610432L, card.Number("vramBytes"));
        Assert.AreEqual("11.99 GiB", gpu.Display(card, "vramBytes"));
        Assert.AreEqual("未提供", gpu.Display(card, "refreshHz"));
        Assert.AreEqual("100 Mbps", Inventory.Format(new Field("", "", "bps"), 100000000L));
        Assert.AreEqual("1 TB", Inventory.Format(new Field("", "", "diskBytes"), 1000000000000L));
    }

    [TestMethod]
    public void InstanceIdsDoNotLeak()
    {
        Assert.AreEqual(@"PCI\VEN_1234&DEV_5AB0", Inventory.SafeHardwareId(@"PCI\VEN_1234&DEV_5AB0&SUBSYS_1111\secret"));
        Assert.AreEqual(@"USB\VID_1234&PID_0001", Inventory.SafeHardwareId(@"USB\VID_1234&PID_0001\secret"));
        Assert.IsNull(Inventory.SafeHardwareId(@"UNKNOWN\secret"));
        Assert.IsNull(Inventory.SafeHardwareId(null));
    }

    [TestMethod]
    public void SaveNeverOverwritesOrAddsBom()
    {
        string path = Path.Combine(Path.GetTempPath(), $"AmberToolbox-test-{Guid.NewGuid():N}.json");
        try
        {
            Inventory.SaveNew(path, "{}");
            Assert.ThrowsExactly<IOException>(() => Inventory.SaveNew(path, "bad"));
            Assert.AreEqual((byte)'{', File.ReadAllBytes(path)[0]);
            Assert.AreEqual("{}", File.ReadAllText(path).Trim());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
