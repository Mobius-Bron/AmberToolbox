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
    private void Live(StackPanel panel)
    {
        void Build()
        {
            panel.Children.Clear();
            var cfg = _layout.Main;
            var state = Mono("", 12, Muted);
            var paused = ActionButton("暂停", TogglePause);
            var save = ActionButton("导出采样", ExportMonitor);
            var overlay = ActionButton("悬浮窗", ToggleOverlay);
            var edit = ActionButton("编辑布局", () => EditLayout(false), true);
            var controls = Row(paused, save, overlay, edit);
            controls.Margin = new Thickness(0, 0, -10, 0);
            panel.Children.Add(RowWithTools(PageHeading(_model.Selected), controls));
            var warning = Label("", 13, true, _dark ? "#FFB483" : "#AC3F0A");
            var status = RowWithTools(state, warning); status.Margin = new Thickness(0, 2, 0, 16);
            panel.Children.Add(status);
            var window = new UniformGrid { Columns = cfg.Columns, Margin = new Thickness(-5, 0, -5, 3) };
            var tiles = new Dictionary<string, (TextBlock Number, SignalPlot Plot, Border Frame)>();
            string selected = _layout.Focus;

            var chart = new SignalPlot(Paint(Gold), false) { Height = 156 };
            var headline = Label("", 16, true, "#FFFFFF");
            var unit = Mono("", 12, "#AAB6B2");
            var statGrid = new UniformGrid { Columns = 1, Width = 153, Margin = new Thickness(24, 0, 0, 0) };
            var readouts = new List<TextBlock>();
            foreach (var title in new[] { "最大值    MAX", "平均值    AVG", "最小值    MIN" })
            {
                var num = Mono("—", 20, "#FAFCF7");
                readouts.Add(num);
                statGrid.Children.Add(Stack(Label(title, 11, false, "#B2BCBB"), num));
            }
            var graphBody = RowWithTools(chart, statGrid);
            graphBody.Margin = new Thickness(0, 6, 0, 0);
            var graph = Box(Stack(RowWithTools(headline, unit), graphBody), "#1B1F20");
            graph.BorderBrush = Paint("#1B1F20");
            graph.Padding = new Thickness(20, 14, 16, 9);
            var grid = new StackPanel();
            var allMetrics = false;
            var statLabels = new Dictionary<string, TextBlock[]>();
            void PrepareRows()
            {
                grid.Children.Clear();
                statLabels.Clear();
                void AddRow(string? id, string[] values)
                {
                    var row = new Grid { Height = id == null ? 34 : 35, Background = Paint(id == null ? Ground : CardBg) };
                    bool heading = id == null;
                    var cells = new List<TextBlock>();
                    for (int idx = 0; idx < values.Length; idx++)
                    {
                        double factor = idx == 0 ? 2.4 : idx == 5 ? .88 : 1.23;
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(factor, GridUnitType.Star) });
                        var cell = heading || idx == 0 ? Label(values[idx], 13, heading, heading ? Muted : Ink) : Mono(values[idx], 14, idx == 1 ? Ink : Muted);
                        cell.Margin = new Thickness(9, 0, 3, 0);
                        cell.TextWrapping = TextWrapping.NoWrap;
                        cell.TextTrimming = TextTrimming.CharacterEllipsis;
                        if (idx == 1) cell.FontWeight = FontWeights.Bold;
                        if (idx != 0 && idx != 5) cell.HorizontalAlignment = HorizontalAlignment.Right;
                        if (idx == 5) cell.Margin = new Thickness(20, 0, 3, 0);
                        if (idx == 0) cell.ToolTip = values[idx];
                        Grid.SetColumn(cell, idx);
                        cells.Add(cell); row.Children.Add(cell);
                    }
                    if (id != null) statLabels[id] = cells.ToArray();
                    grid.Children.Add(new Border { Child = row, BorderBrush = Paint(Edge), BorderThickness = new Thickness(0, 0, 0, 1) });
                }
                AddRow(null, ["传感器", "当前", "最小", "平均", "最大", "单位"]);
                foreach (var id in allMetrics ? Metrics.Keys.ToArray() : cfg.Keys)
                    AddRow(id, [Metrics[id].Label, "—", "—", "—", "—", Metrics[id].Unit]);
            }
            PrepareRows();
            var toggleAll = ActionButton("显示全部", () => { });
            toggleAll.Height = 29;
            toggleAll.Click += (_, _) =>
            {
                allMetrics = !allMetrics; toggleAll.Content = allMetrics ? "仅看已选" : "显示全部"; PrepareRows(); _drawLive?.Invoke();
            };
            var caption = Label("会话统计", 16, true);
            var reset = ActionButton("清空统计", () =>
            {
                if (_samples.Count == 0) return;
                if (MessageBox.Show(this, "清空当前会话的曲线与统计？已导出的文件不受影响。", "实时监控", MessageBoxButton.YesNo,
                        MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _trends = new Trends(); _samples.Clear(); _latest = null; _drawLive?.Invoke(); _drawOverlay?.Invoke();
            });
            reset.Height = 29;
            var statsBox = Box(Stack(RowWithTools(caption, Row(toggleAll, reset)), grid));
            statsBox.Padding = new Thickness(17, 11, 17, 9);

            foreach (var k in cfg.Keys)
            {
                var name = Label(Metrics[k].Label, 13, true);
                name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
                var num = Mono("—", 29, Ink);
                var suffix = Mono(Metrics[k].Unit, 13, Muted); suffix.Margin = new Thickness(7, 8, 0, 0);
                var valueRow = new StackPanel { Orientation = Orientation.Horizontal };
                valueRow.Children.Add(num); valueRow.Children.Add(suffix);
                var plot = new SignalPlot(Paint(_dark ? "#FFCD39" : "#007B78"), true) { Height = 24, Margin = new Thickness(0, 4, 0, 0) };
                var group = Stack(name, new Viewbox
                {
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    Height = 34,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = valueRow
                });
                if (cfg.Sparklines) group.Children.Add(plot);
                var tile = Box(group);
                tile.Padding = new Thickness(15, 11, 15, 10); tile.Margin = new Thickness(0); tile.BorderThickness = new Thickness(1, 3, 1, 1);
                tiles[k] = (num, plot, tile);
                var hit = new Button
                {
                    Content = tile,
                    Style = (Style)FindResource("Click"),
                    Margin = new Thickness(5, 0, 5, 11),
                    ToolTip = Metrics[k].Label + " · 点击查看趋势，拖动卡片调整顺序"
                };
                AutomationProperties.SetName(hit, Metrics[k].Label);
                hit.Click += (_, _) =>
                {
                    selected = k;
                    StoreLayout(_layout with { Focus = k, Chart = true });
                    graph.Visibility = Visibility.Visible;
                    _drawLive?.Invoke();
                };
                ReorderHandle(hit, hit, k, key =>
                {
                    var moved = cfg.Move(Array.IndexOf(cfg.Keys, key), Array.IndexOf(cfg.Keys, k));
                    if (StoreLayout(_layout with { Main = moved })) Build();
                }, "AmberToolbox.Live");
                window.Children.Add(hit);
            }
            window.SizeChanged += (_, _) =>
            {
                var cols = Math.Max(1, Math.Min(Math.Min(cfg.Columns, cfg.Keys.Length), (int)(window.ActualWidth / 152)));
                if (window.Columns != cols) window.Columns = cols;
            };
            panel.Children.Add(window);
            graph.Visibility = _layout.Chart ? Visibility.Visible : Visibility.Collapsed;
            panel.Children.Add(graph);
            if (_layout.Statistics) panel.Children.Add(statsBox);
            panel.Children.Add(Label("点击指标查看趋势，拖动卡片调整顺序。横线代表未取得读数，统计会跳过空值。", 12, false, Muted));

            void Draw()
            {
                var points = _samples.TakeLast(60).ToArray();
                var brief = points.TakeLast(30).ToArray();
                var stats = _trends.Result();
                paused.Content = _paused ? "继续" : "暂停"; save.IsEnabled = _samples.Count > 0;
                overlay.Content = _overlay == null ? "打开悬浮窗" : "关闭悬浮窗";
                state.Text = _sensorFailure != null ? "采集停止  /  " + _sensorFailure : _paused ? "已暂停  /  PAUSED" :
                    _latest == null ? "正在连接传感器…" : $"实时采样   /   {_latest.At:HH:mm:ss}    ·    {_period} ms    ·    {_latest.Values.Count(p => p.Value != null)} / {Metrics.Count} 项有读数";
                warning.Text = _latest == null ? "" : string.Join("    ", _latest.Values.Where(p => p.Key.EndsWith(".tempC", StringComparison.Ordinal) && p.Value >= _alarm)
                    .Select(p => $"{Metrics[p.Key].Label} {p.Value} °C  超温"));
                foreach (var (k, tile) in tiles)
                {
                    bool active = selected == k && graph.Visibility == Visibility.Visible;
                    tile.Frame.BorderBrush = Paint(active ? Gold : Edge);
                    tile.Number.Text = ValueOf(k);
                    tile.Number.Foreground = Paint(ValueOf(k) == "—" ? Muted : Ink);
                    if (cfg.Sparklines) tile.Plot.Update(brief, k);
                }
                if (graph.Visibility == Visibility.Visible)
                {
                    headline.Text = Metrics[selected].Label + "    /    " + Metrics[selected].Unit;
                    unit.Text = $"TREND   ·   {points.Length} / 60";
                    chart.Update(points, selected);
                    var s = stats.GetValueOrDefault(selected);
                    readouts[0].Text = s?.Max.ToString("0.##") ?? "—";
                    readouts[1].Text = s?.Avg.ToString("0.##") ?? "—";
                    readouts[2].Text = s?.Min.ToString("0.##") ?? "—";
                }
                if (!_layout.Statistics) return;
                foreach (var (key, cells) in statLabels)
                {
                    var stat = stats.GetValueOrDefault(key);
                    cells[1].Text = ValueOf(key);
                    cells[2].Text = stat?.Min.ToString("0.##") ?? "—";
                    cells[3].Text = stat?.Avg.ToString("0.##") ?? "—";
                    cells[4].Text = stat?.Max.ToString("0.##") ?? "—";
                }
            }
            _drawLive = Draw;
            Draw();
        }
        _buildLive = Build;
        Build();
        EnsureMonitor();
    }
}
