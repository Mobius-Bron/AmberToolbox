using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using AmberToolbox.Core;
using Microsoft.Win32;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private async Task Live(StackPanel panel, CancellationToken token)
    {
        var history = new Queue<Sample>();
        var trends = new Trends();
        var labels = Telemetry.Metrics;
        string[] ids = labels.Keys.ToArray();
        var select = Choice(ids.Select(k => labels[k].Label + "   /   " + labels[k].Unit).ToArray(), 0, 175);
        var summary = Label("正在读取传感器…", 13, false, Muted);
        var alert = Label("", 13, true, "#C76322");
        var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(-5, 0, -5, 0) };
        string[] featured = ["cpu.loadPct", "memory.loadPct", "gpu.loadPct", "storage.tempC"];
        var values = new Dictionary<string, TextBlock>();
        foreach (var key in featured)
        {
            var text = Label("—", 24, true); values[key] = text;
            var card = Box(Stack(Label(labels[key].Label, 13, false, Muted), text));
            card.Margin = new Thickness(5, 0, 5, 13);
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) => select.SelectedIndex = Array.IndexOf(ids, key);
            tiles.Children.Add(card);
        }

        var canvas = new Canvas { Height = 148, ClipToBounds = true, Margin = new Thickness(0, 7, 0, 3) };
        var graphNote = Label("等待采样", 12, false, Muted);
        var table = Table(339);
        Column(table, "传感器", "Label", 1.7); Column(table, "当前", "Current"); Column(table, "最小", "Low");
        Column(table, "平均", "Avg"); Column(table, "最大", "High"); Column(table, "单位", "Unit", .75);
        var status = Label("", 13, false, Muted);
        var overlayText = Label("", 14, true, "#FFFFFF");
        overlayText.Margin = new Thickness(16, 10, 16, 10);
        void Overlay()
        {
            if (_overlay != null) { _overlay.Close(); return; }
            _overlay = new Window
            {
                Title = "AmberToolbox · 监控",
                Owner = this,
                Topmost = true,
                Background = Paint("#16263B"),
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = overlayText
            };
            _overlay.Closed += (_, _) => { if (_overlay != null) _overlay.Content = null; _overlay = null; };
            _overlay.Show();
        }
        bool paused = false;
        var pause = ActionButton("暂停", () => { }, true);
        pause.Click += (_, _) => { paused = !paused; pause.Content = paused ? "继续" : "暂停"; };
        void Save()
        {
            if (history.Count == 0) return;
            var dialog = new SaveFileDialog { Title = "导出最近 3600 个采样点", Filter = "CSV|*.csv|JSON|*.json", FileName = $"monitor-{DateTime.Now:yyyyMMdd-HHmmss}", OverwritePrompt = false };
            if (dialog.ShowDialog(this) != true) return;
            string content = dialog.FilterIndex == 2 ? Inventory.Json(history) :
                "at," + string.Join(',', ids) + "\r\n" + string.Join("\r\n", history.Select(s => s.At.ToString("O") + "," +
                    string.Join(',', ids.Select(k => s.Values[k]?.ToString(CultureInfo.InvariantCulture) ?? ""))));
            Inventory.SaveNew(dialog.FileName, content);
        }
        void Chart()
        {
            if (history.Count == 0 || select.SelectedIndex < 0) return;
            string key = ids[select.SelectedIndex];
            var data = history.TakeLast(60).Select(s => s.Values[key]).ToArray();
            double max = Math.Max(1, Math.Ceiling((data.Max() ?? 0) * 1.15));
            if (labels[key].Unit == "%") max = Math.Min(100, Math.Max(10, max));
            double width = canvas.ActualWidth, h = canvas.Height;
            canvas.Children.Clear();
            for (int n = 0; n <= 4; n++) canvas.Children.Add(new Line { X1 = 0, X2 = width, Y1 = n * h / 4, Y2 = n * h / 4, Stroke = Paint(Edge), StrokeThickness = 1 });
            Polyline? line = null;
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] is not double v) { line = null; continue; }
                var x = data.Length == 1 ? width - 4 : 4 + (width - 8) * i / (data.Length - 1);
                var y = Math.Clamp(h - v / max * h, 2, h - 2);
                if (line == null)
                {
                    line = new Polyline { Stroke = Paint("#188981"), StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round };
                    canvas.Children.Add(line);
                }
                line.Points.Add(new Point(x, y));
                if (i == data.Length - 1)
                {
                    var dot = new Ellipse { Width = 8, Height = 8, Fill = Paint("#FBAC2E") };
                    Canvas.SetLeft(dot, x - 4); Canvas.SetTop(dot, y - 4); canvas.Children.Add(dot);
                }
            }
            graphNote.Text = data.All(v => v == null) ? "该传感器当前不可用，未填入零值。" :
                $"最近 {data.Length} 个采样点     ·     纵轴 0 – {max} {labels[key].Unit}     ·     当前 {data[^1]?.ToString("0.##") ?? "—"} {labels[key].Unit}";
        }
        select.SelectionChanged += (_, _) => Chart();
        canvas.SizeChanged += (_, _) => Chart();
        panel.Children.Add(Row(pause, ActionButton("悬浮窗", Overlay), ActionButton("导出采样", Save), summary));
        panel.Children.Add(tiles); panel.Children.Add(Box(Stack(Row(select, alert), canvas, graphNote)));
        panel.Children.Add(Box(Stack(Label("本次会话统计", 16, true), table, status)));
        panel.Children.Add(Label("CPU 温度、风扇与电压优先读取本机已有的 LibreHardwareMonitor / OpenHardwareMonitor WMI 数据。横线代表未取得读数。", 12, false, Muted));
        var display = new Progress<Sample>(sample =>
        {
            if (token.IsCancellationRequested || paused) return;
            history.Enqueue(sample); if (history.Count > 3600) history.Dequeue();
            trends.Add(sample);
            var stats = trends.Result();
            string Val(string k) => sample.Values[k]?.ToString("0.##") ?? "—";
            foreach (var k in featured) values[k].Text = Val(k) + (sample.Values[k] == null ? "" : " " + labels[k].Unit);
            summary.Text = $"{sample.At:HH:mm:ss}   ·   {sample.Values.Count(v => v.Value != null)} / {ids.Length} 项有读数";
            status.Text = "统计忽略缺失值。当前目标采样间隔 " + _period + " ms。";
            var high = sample.Values.Where(p => p.Key.EndsWith(".tempC", StringComparison.Ordinal) && p.Value >= _alarm);
            alert.Text = string.Join("   ", high.Select(p => $"{labels[p.Key].Label} {p.Value} °C  超过提醒值"));
            table.ItemsSource = ids.Select(key => new
            {
                Label = labels[key].Label,
                Current = Val(key),
                Low = stats.GetValueOrDefault(key)?.Min.ToString("0.##") ?? "—",
                Avg = stats.GetValueOrDefault(key)?.Avg.ToString("0.##") ?? "—",
                High = stats.GetValueOrDefault(key)?.Max.ToString("0.##") ?? "—",
                labels[key].Unit
            }).ToArray();
            overlayText.Text = $"CPU  {Val("cpu.loadPct")}%     RAM  {Val("memory.loadPct")}%\nGPU  {Val("gpu.loadPct")}%     {Val("gpu.tempC")} °C     {Val("gpu.watts")} W";
            Chart();
        });
        await Task.Run(async () =>
        {
            using var probe = new Telemetry();
            await Task.Delay(250, token);
            while (!token.IsCancellationRequested)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                if (!Volatile.Read(ref paused)) ((IProgress<Sample>)display).Report(probe.Next());
                await Task.Delay(Math.Max(1, _period - (int)sw.ElapsedMilliseconds), token);
            }
        }, token);
    }
}
