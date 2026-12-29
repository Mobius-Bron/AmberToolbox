using AmberToolbox.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AmberToolbox.Tests;

[TestClass]
public class MonitorLayoutTests
{
    [TestMethod]
    public void IndependentListsPreserveOrder()
    {
        var before = new MonitorLayout();
        var after = before with { Overlay = before.Overlay.Move(0, 3) };
        Assert.AreEqual("cpu.loadPct", after.Main.Keys[0]);
        Assert.AreEqual("cpu.loadPct", after.Overlay.Keys[3]);
        Assert.AreEqual("cpu.loadPct", before.Overlay.Keys[0]);
        Assert.AreSame(after.Overlay, after.Overlay.Move(-1, 0));
    }

    [TestMethod]
    public void CorruptOrRetiredFieldsRecover()
    {
        var p = new MonitorLayout
        {
            Main = new(["gone", "gpu.tempC", "gpu.tempC"], 99),
            Overlay = new([], -1),
            Opacity = -1,
            OverlaySize = 30,
            Left = double.NaN,
            Interval = -300,
            Focus = "bad"
        }.Normalize();
        Assert.AreEqual(1, p.Main.Keys.Length);
        Assert.AreEqual("gpu.tempC", p.Focus);
        Assert.AreEqual(4, p.Main.Columns);
        Assert.AreEqual(1, p.Overlay.Columns);
        CollectionAssert.AreEqual(PanelLayout.Floating.Keys, p.Overlay.Keys);
        Assert.AreEqual(0.5, p.Opacity);
        Assert.AreEqual(2, p.OverlaySize);
        Assert.IsNull(p.Left);
        Assert.AreEqual(1000, p.Interval);
    }

    [TestMethod]
    public void LayoutRoundTripsWithoutHardwareData()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{broken");
            Assert.AreEqual(4, MonitorLayout.Load(path).Main.Columns);
            var original = new MonitorLayout
            {
                Overlay = new(["gpu.watts", "storage.tempC", "network.upKiBs"], 3, true),
                Opacity = .77,
                OverlaySize = 2,
                Left = -330,
                Top = 125,
                Topmost = false,
                Main = new(["cpu.clockMHz", "gpu.tempC"], 2),
                Chart = false,
                Statistics = false,
                Dark = true,
                Interval = 500
            };
            original.Save(path);
            var p = MonitorLayout.Load(path);
            CollectionAssert.AreEqual(original.Main.Keys, p.Main.Keys);
            CollectionAssert.AreEqual(original.Overlay.Keys, p.Overlay.Keys);
            Assert.AreEqual(original.Opacity, p.Opacity);
            Assert.AreEqual(original.Left, p.Left);
            Assert.IsTrue(p.Dark && p.Overlay.Sparklines && !p.Chart && !p.Topmost && !p.Statistics);
            Assert.AreEqual(500, p.Interval);
            Assert.IsFalse(File.ReadAllText(path).Contains("samples", StringComparison.OrdinalIgnoreCase));
        }
        finally { File.Delete(path); }
    }
}
