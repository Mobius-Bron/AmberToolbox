using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmberToolbox.Core;
using Microsoft.Win32;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private MonitorLayout _layout = new();
    private readonly Queue<Sample> _samples = new();
    private Trends _trends = new();
    private CancellationTokenSource? _monitor;
    private Action? _drawLive, _drawOverlay, _buildLive;
    private bool _paused;
    private string? _sensorFailure;
    private Sample? _latest;
    private static readonly Dictionary<string, Metric> Metrics = Telemetry.Metrics;
    private bool StoreLayout(MonitorLayout layout, bool quiet = false)
    {
        var normalized = layout.Normalize();
        try { normalized.Save(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            if (!quiet) ShowProblem(new InvalidOperationException("布局未保存。请检查本地应用数据目录的写入权限。"));
            return false;
        }
        _layout = normalized;
        _period = normalized.Interval;
        return true;
    }
    private void StopMonitor()
    {
        _monitor?.Cancel();
        _monitor = null;
    }

    private void EnsureMonitor()
    {
        if (_paused || _monitor != null || (_model.Selected.Key != "live" && _overlay == null)) return;
        var life = new CancellationTokenSource();
        _monitor = life;
        _sensorFailure = null;
        _ = RunMonitor(life);
    }

    private async Task RunMonitor(CancellationTokenSource life)
    {
        var token = life.Token;
        try
        {
            await Task.Run(async () =>
            {
                using var probe = new Telemetry();
                await Task.Delay(250, token);
                while (!token.IsCancellationRequested)
                {
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var sample = probe.Next();
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (token.IsCancellationRequested || _monitor != life) return;
                        _latest = sample;
                        _samples.Enqueue(sample);
                        if (_samples.Count > 3600) _samples.Dequeue();
                        _trends.Add(sample);
                        _drawLive?.Invoke();
                        _drawOverlay?.Invoke();
                    }, System.Windows.Threading.DispatcherPriority.Background, token);
                    await Task.Delay(Math.Max(10, Volatile.Read(ref _period) - (int)timer.ElapsedMilliseconds), token);
                }
            }, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || Dispatcher.HasShutdownStarted) { }
        catch (Exception ex)
        {
            if (_monitor == life)
            {
                _sensorFailure = Inventory.Reason(ex);
                _paused = true; _latest = null;
                _drawLive?.Invoke(); _drawOverlay?.Invoke();
            }
        }
        finally { if (_monitor == life) _monitor = null; life.Dispose(); }
    }
    private void TogglePause()
    {
        _paused = !_paused;
        if (_paused) StopMonitor(); else EnsureMonitor();
        _drawOverlay?.Invoke(); _drawLive?.Invoke();
    }
    private string ValueOf(string key) => _latest?.Values.GetValueOrDefault(key)?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—";
    private static DockPanel RowWithTools(UIElement fill, UIElement right)
    {
        var dock = new DockPanel();
        DockPanel.SetDock(right, System.Windows.Controls.Dock.Right);
        dock.Children.Add(right); dock.Children.Add(fill); return dock;
    }
    private TextBlock Mono(string value, int size, string color)
    {
        var t = Label(value, size, false, color); t.FontFamily = new FontFamily("Consolas");
        t.Margin = new Thickness(0); return t;
    }
    private void ExportMonitor()
    {
        if (_samples.Count == 0) return;
        var dialog = new SaveFileDialog
        {
            Title = "保存最近 3600 个采样点",
            FileName = $"monitor-{DateTime.Now:yyyyMMdd-HHmmss}",
            Filter = "已选指标 CSV|*.csv|已选指标 JSON|*.json|全部指标 CSV|*.csv|全部指标 JSON|*.json",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        string[] ids = dialog.FilterIndex <= 2 ? _layout.Main.Keys : Metrics.Keys.ToArray();
        var samples = _samples.Select(sample => new Sample(sample.At, ids.ToDictionary(k => k, k => sample.Values.GetValueOrDefault(k)))).ToArray();
        var content = dialog.FilterIndex % 2 == 0 ? Inventory.Json(samples) :
            "at," + string.Join(',', ids) + "\r\n" + string.Join("\r\n", samples.Select(s => s.At.ToString("O") + "," +
                string.Join(',', ids.Select(k => s.Values[k]?.ToString(CultureInfo.InvariantCulture) ?? ""))));
        Inventory.SaveNew(dialog.FileName, content);
    }
}
