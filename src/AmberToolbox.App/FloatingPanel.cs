using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
using AmberToolbox.Core;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private void ToggleOverlay()
    {
        if (_overlay != null) { _overlay.Close(); return; }
        var win = new Window
        {
            Title = "AmberToolbox · 悬浮监控",
            Icon = Icon,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false,
            ShowActivated = false,
            Background = Paint("#141718"),
            FontFamily = FontFamily,
            UseLayoutRounding = true,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        // An owned WPF window would minimize together with the main application.
        _overlay = win;
        win.Closed += (_, _) =>
        {
            _overlay = null;
            _drawOverlay = null;
            if (_model.Selected.Key != "live") StopMonitor();
            _drawLive?.Invoke();
        };
        win.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) win.Close();
            else if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control) EditLayout(true);
        };
        BuildOverlay(win);
        win.Show(); _drawLive?.Invoke(); EnsureMonitor();
    }

    private void BuildOverlay(Window win)
    {
        var cfg = _layout.Overlay;
        win.Opacity = _layout.Opacity;
        win.Topmost = _layout.Topmost;
        var area = SystemParameters.WorkArea;
        int size = _layout.OverlaySize;
        int cellWidth = new[] { 127, 151, 182 }[size];
        int valueSize = new[] { 17, 22, 28 }[size];
        int columns = Math.Clamp(Math.Min(cfg.Keys.Length, cfg.Columns), 1, Math.Max(1, (int)(area.Width - 24) / cellWidth));
        int width = Math.Max(240, columns * cellWidth + 4);
        var panel = new DockPanel { Width = width, MaxHeight = Math.Max(190, area.Height - 28), Background = Paint("#171A1B") };
        var rows = new UniformGrid { Columns = columns, Margin = new Thickness(3) };
        var info = Mono("", 11, Gold);
        info.Margin = new Thickness(9, 0, 0, 0);
        info.TextWrapping = TextWrapping.NoWrap;
        var title = new Border { Background = Paint("#101213"), Cursor = Cursors.SizeAll, Child = info, ToolTip = "拖动移动悬浮窗" };
        title.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            win.DragMove();
            StoreLayout(_layout with { Left = win.Left, Top = win.Top }, true);
        };
        Button Small(string text, string hint, Action task, int w)
        {
            var b = ActionButton(text, task);
            b.Background = Paint("#242829"); b.BorderThickness = new Thickness(0); b.Width = w; b.Height = 30; b.FontSize = 12;
            b.Foreground = Paint("#F4F5F1"); b.Margin = new Thickness(1, 0, 0, 0); b.Padding = new Thickness(0); b.ToolTip = hint;
            AutomationProperties.SetName(b, hint);
            return b;
        }
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        var pause = Small("Ⅱ", "暂停或继续采样", TogglePause, 28);
        controls.Children.Add(pause);
        controls.Children.Add(Small("编辑", "编辑悬浮布局 (Ctrl+E)", () => EditLayout(true), 42));
        controls.Children.Add(Small("×", "关闭悬浮窗", win.Close, 28));
        var header = RowWithTools(title, controls);
        DockPanel.SetDock(header, System.Windows.Controls.Dock.Top); panel.Children.Add(header);
        var areaView = new ScrollViewer
        {
            Content = rows,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        panel.Children.Add(areaView);
        var entries = new Dictionary<string, (TextBlock Value, SignalPlot? Plot)>();
        foreach (string key in cfg.Keys)
        {
            var name = Label(Metrics[key].Label, size == 2 ? 13 : 11, false, "#BEC8C6");
            name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.Margin = new Thickness(0, 0, 0, 2);
            var number = Mono("—", valueSize, "#FFFFFF");
            var unit = Mono(Metrics[key].Unit, 11, "#AAB6B2"); unit.Margin = new Thickness(5, 4, 0, 0);
            var value = new StackPanel { Orientation = Orientation.Horizontal };
            value.Children.Add(number); value.Children.Add(unit);
            var body = Stack(name, new Viewbox
            {
                Height = valueSize + 3,
                Child = value,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left
            });
            SignalPlot? spark = null;
            if (cfg.Sparklines)
            {
                spark = new SignalPlot(Paint("#F7C839"), true) { Height = 19, Margin = new Thickness(0, 3, 0, 0) };
                body.Children.Add(spark);
            }
            var entry = new Border
            {
                Child = body,
                Padding = new Thickness(9, size == 0 ? 4 : 8, 8, size == 0 ? 4 : 8),
                Margin = new Thickness(1),
                Background = Paint("#252A2B"),
                ToolTip = Metrics[key].Label + " · 拖动排序",
                Cursor = Cursors.SizeAll
            };
            ReorderHandle(entry, entry, key, src =>
            {
                var moved = cfg.Move(Array.IndexOf(cfg.Keys, src), Array.IndexOf(cfg.Keys, key));
                if (StoreLayout(_layout with { Overlay = moved })) BuildOverlay(win);
            }, "AmberToolbox.Overlay");
            rows.Children.Add(entry); entries[key] = (number, spark);
        }
        var frame = new Border { BorderBrush = Paint(Gold), BorderThickness = new Thickness(0, 3, 0, 0), Child = panel };
        win.Content = frame;
        void Draw()
        {
            pause.Content = _paused ? "▶" : "Ⅱ";
            info.Text = _sensorFailure != null ? "采集失败" : _paused ? "■  PAUSED" : _latest == null ? "■  AMBER" : $"■  AT / {_latest.At:HH:mm:ss}";
            var points = cfg.Sparklines ? _samples.TakeLast(30).ToArray() : [];
            foreach (var (key, tile) in entries)
            {
                tile.Value.Text = ValueOf(key);
                var n = _latest?.Values.GetValueOrDefault(key);
                tile.Value.Foreground = Paint(n == null ? "#A0A7A5" : key.EndsWith(".tempC", StringComparison.Ordinal) && n >= _alarm ? "#FF9868" : "#FFFFFF");
                tile.Plot?.Update(points, key);
            }
        }
        _drawOverlay = Draw;
        Draw();
        frame.Measure(new Size(width, area.Height));
        double h = frame.DesiredSize.Height;
        double x = _layout.Left ?? (area.Right - width - 22), y = _layout.Top ?? (area.Top + 42);
        if (!VisibleOnMonitor(win, x, y, width, h))
        {
            x = Math.Max(area.Left, area.Right - width - 22);
            y = area.Top + 12;
        }
        win.Left = x; win.Top = y;
    }

    // Keep the title bar reachable after unplugging an external monitor.
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(System.Drawing.Point point, uint flags);
    private static bool VisibleOnMonitor(Window window, double x, double y, double width, double height)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        bool Valid(double a, double b) => MonitorFromPoint(new System.Drawing.Point((int)(a * dpi.DpiScaleX), (int)(b * dpi.DpiScaleY)), 0) != IntPtr.Zero;
        return Valid(x + 8, y + 6) && Valid(x + width - 8, y + 6) && Valid(x + width - 8, y + height - 5);
    }
}
