using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AmberToolbox.Core;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private static void ReorderHandle(FrameworkElement handle, FrameworkElement target, string key,
        Action<string> move, string format)
    {
        Point? pressed = null;
        handle.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(handle);
        handle.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        handle.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) { pressed = null; return; }
            if (pressed is not Point origin || (origin - e.GetPosition(handle)).Length < 7) return;
            pressed = null;
            if (handle.IsMouseCaptured) handle.ReleaseMouseCapture();
            DragDrop.DoDragDrop(handle, new DataObject(format, key), DragDropEffects.Move);
        };
        target.AllowDrop = true;
        target.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(format, false) ? DragDropEffects.Move : DragDropEffects.None;
            target.Opacity = e.Effects == DragDropEffects.Move ? .64 : 1;
            e.Handled = true;
        };
        target.DragLeave += (_, _) => target.Opacity = 1;
        target.Drop += (_, e) =>
        {
            target.Opacity = 1;
            if (e.Data.GetData(format, false) is string source && source != key) move(source);
            e.Handled = true;
        };
    }

    private static string Family(string key) => key.Split('.')[0] switch
    {
        "cpu" => "CPU",
        "gpu" => "GPU",
        "memory" => "内存",
        "network" => "网络",
        "storage" => "硬盘",
        _ => "主板"
    };

    private void EditLayout(bool floating)
    {
        var draft = _layout;
        var owner = floating && _overlay != null ? _overlay : this;
        var view = new Window
        {
            Owner = owner,
            Title = "编辑布局 · AmberToolbox",
            Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Width = Math.Min(985, SystemParameters.WorkArea.Width * .97),
            Height = Math.Min(775, SystemParameters.WorkArea.Height * .94),
            MinWidth = 810,
            MinHeight = 520,
            Background = Paint(Ground),
            FontFamily = FontFamily,
            FontSize = 14,
            UseLayoutRounding = true,
            Topmost = _overlay?.Topmost == true
        };
        view.Resources["CardBg"] = Paint(CardBg);
        view.Resources["Ink"] = Paint(Ink);
        view.Resources["Line"] = Paint(Edge);
        var root = new DockPanel { Margin = new Thickness(23, 18, 23, 17) };
        view.Content = root;
        PanelLayout Current() => floating ? draft.Overlay : draft.Main;
        void Apply(PanelLayout cfg) => draft = floating ? draft with { Overlay = cfg } : draft with { Main = cfg };
        var choiceMain = ActionButton("实时面板", () => { });
        var choiceFloat = ActionButton("悬浮窗", () => { });
        var tabs = Row(choiceMain, choiceFloat);
        var header = RowWithTools(Label("编辑布局", 23, true), tabs);
        DockPanel.SetDock(header, System.Windows.Controls.Dock.Top); root.Children.Add(header);
        var keys = Metrics.Keys.ToArray();
        var search = Input("", 145);
        search.ToolTip = "按名称、分类或英文标识搜索";
        AutomationProperties.SetName(search, "搜索指标");
        var available = new CheckBox { Content = "仅有读数", VerticalAlignment = VerticalAlignment.Center, Foreground = Paint(Ink) };
        var catalog = Stack();
        var order = Stack();
        var orderedCount = Label("", 14, true);
        var info = Label("", 12, false, Muted);
        var config = Stack();
        var catalogScroll = new ScrollViewer { Content = catalog, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var orderScroll = new ScrollViewer { Content = order, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var preview = new UniformGrid { Margin = new Thickness(0, 0, 0, 10) };
        var presets = Choice(["默认布局", "游戏", "渲染", "存储与网络", "全部可用"], 0, 128);
        void Preview()
        {
            var cfg = Current();
            preview.Children.Clear();
            preview.Columns = Math.Min(cfg.Columns, cfg.Keys.Length);
            int n = 0;
            foreach (string k in cfg.Keys.Take(preview.Columns * 2))
            {
                var tb = Label(Metrics[k].Label, 11, true, n++ == 0 ? "#171A18" : "#F4F6F5");
                tb.Margin = new Thickness(5, 4, 5, 4); tb.TextWrapping = TextWrapping.NoWrap; tb.TextTrimming = TextTrimming.CharacterEllipsis;
                preview.Children.Add(new Border { Background = Paint(n == 1 ? Gold : "#293032"), Margin = new Thickness(0, 0, 3, 3), Child = tb });
            }
        }
        void Shift(int index, int dest)
        {
            Apply(Current().Move(index, dest)); RenderOrder();
            orderScroll.ScrollToVerticalOffset(Math.Max(0, dest * 43 - orderScroll.ViewportHeight / 2));
        }
        void Toggle(string k)
        {
            var entries = Current().Keys.ToList();
            if (entries.Contains(k))
            {
                if (entries.Count == 1) { info.Text = "至少保留一个指标。"; RenderCatalog(); return; }
                entries.Remove(k);
            }
            else entries.Add(k);
            Apply(Current() with { Keys = entries.ToArray() });
            RenderCatalog(); RenderOrder();
        }
        void RenderCatalog()
        {
            catalog.Children.Clear();
            var selected = Current().Keys;
            string? previous = null;
            foreach (var k in keys)
            {
                var metric = Metrics[k];
                var group = Family(k);
                if (available.IsChecked == true && _latest?.Values.GetValueOrDefault(k) == null) continue;
                if (!(metric.Label + " " + k + " " + group).Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                if (previous != group)
                {
                    var label = Label(group, 12, true, Muted);
                    label.Margin = new Thickness(2, 11, 2, 4);
                    catalog.Children.Add(label); previous = group;
                }
                var tick = new CheckBox
                {
                    IsChecked = selected.Contains(k),
                    Foreground = Paint(Ink),
                    Content = metric.Label,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(8, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Height = 32
                };
                tick.Click += (_, _) => Toggle(k);
                var val = Mono(_latest == null ? "…" : ValueOf(k) == "—" ? "暂无" : ValueOf(k) + " " + metric.Unit, 12, Muted);
                val.Margin = new Thickness(4, 0, 10, 0);
                var row = RowWithTools(tick, val);
                row.ToolTip = k;
                catalog.Children.Add(row);
            }
            if (previous == null) catalog.Children.Add(Label("没有匹配的指标。", 13, false, Muted));
        }
        void RenderOrder()
        {
            order.Children.Clear();
            var entries = Current().Keys;
            orderedCount.Text = $"排列顺序    /    {entries.Length:00}";
            info.Text = "拖动或用箭头排序。布局会保存在本机。";
            for (int i = 0; i < entries.Length; i++)
            {
                var index = i; var k = entries[i];
                Button Tool(string glyph, string action, Action click, bool enabled)
                {
                    var b = ActionButton(glyph, click); b.Height = 27; b.Width = 31; b.Padding = new Thickness(0);
                    b.Margin = new Thickness(3, 0, 0, 0); b.ToolTip = action; b.IsEnabled = enabled;
                    AutomationProperties.SetName(b, action + " " + Metrics[k].Label);
                    return b;
                }
                var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                controls.Children.Add(Tool("↑", "上移", () => Shift(index, index - 1), index > 0));
                controls.Children.Add(Tool("↓", "下移", () => Shift(index, index + 1), index < entries.Length - 1));
                controls.Children.Add(Tool("×", "移除", () => Toggle(k), entries.Length > 1));
                var grip = Label($"⠿    {i + 1:00}    " + Metrics[k].Label, 13, true);
                grip.Cursor = Cursors.SizeAll; grip.Margin = new Thickness(5, 0, 0, 0);
                var line = new Border
                {
                    BorderBrush = Paint(Edge),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Height = 42,
                    Margin = new Thickness(0, 0, 7, 0),
                    Child = RowWithTools(grip, controls),
                    Background = Paint(CardBg)
                };
                ReorderHandle(grip, line, k, src => Shift(Array.IndexOf(entries, src), index), "AmberToolbox.Editor");
                order.Children.Add(line);
            }
            Preview();
        }
        CheckBox Flag(string text, bool val, Action<bool> on)
        {
            var c = new CheckBox
            {
                Content = text,
                IsChecked = val,
                Foreground = Paint(Ink),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Padding = new Thickness(4, 0, 0, 0),
                FontSize = 13
            };
            c.Click += (_, _) => on(c.IsChecked == true); return c;
        }
        void Configure()
        {
            config.Children.Clear();
            var columns = Choice(["1 列", "2 列", "3 列", "4 列"], Current().Columns - 1, 82);
            columns.SelectionChanged += (_, _) => { Apply(Current() with { Columns = columns.SelectedIndex + 1 }); Preview(); };
            var lines = Flag("迷你曲线", Current().Sparklines, on => Apply(Current() with { Sparklines = on }));
            config.Children.Add(Row(Label("每行", 13, false, Muted), columns, lines));
            if (floating)
            {
                var size = Choice(["紧凑", "标准", "大字"], draft.OverlaySize, 93);
                size.SelectionChanged += (_, _) => draft = draft with { OverlaySize = size.SelectedIndex };
                var opacity = new Slider
                {
                    Minimum = 50,
                    Maximum = 100,
                    Value = draft.Opacity * 100,
                    Width = 119,
                    SmallChange = 1,
                    IsSnapToTickEnabled = true,
                    TickFrequency = 5,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var value = Label($"{draft.Opacity:P0}", 12, true);
                opacity.ValueChanged += (_, _) => { draft = draft with { Opacity = opacity.Value / 100 }; value.Text = $"{draft.Opacity:P0}"; };
                AutomationProperties.SetName(opacity, "悬浮窗不透明度");
                config.Children.Add(Row(size, Flag("置顶", draft.Topmost, on => draft = draft with { Topmost = on }),
                    Label("不透明度", 12, false, Muted), opacity, value));
            }
            else config.Children.Add(Row(Flag("趋势大图", draft.Chart, on => draft = draft with { Chart = on }),
                Flag("会话统计", draft.Statistics, on => draft = draft with { Statistics = on })));
        }
        void Refresh()
        {
            choiceMain.Background = Paint(floating ? CardBg : Gold);
            choiceMain.Foreground = Paint(floating ? Ink : "#151616");
            choiceFloat.Background = Paint(floating ? Gold : CardBg);
            choiceFloat.Foreground = Paint(floating ? "#151616" : Ink);
            Configure(); RenderCatalog(); RenderOrder();
        }

        void Reset()
        {
            if (floating) draft = draft with { Overlay = PanelLayout.Floating, OverlaySize = 1, Topmost = true, Opacity = .95, Left = null, Top = null };
            else draft = draft with { Main = PanelLayout.Desktop, Focus = "cpu.loadPct", Chart = true, Statistics = true };
            Refresh();
        }
        void Preset()
        {
            string[] next = presets.SelectedIndex switch
            {
                1 => ["gpu.loadPct", "gpu.tempC", "gpu.watts", "gpu.usedMiB", "cpu.loadPct", "memory.loadPct"],
                2 => ["cpu.loadPct", "cpu.clockMHz", "gpu.loadPct", "gpu.watts", "memory.usedGiB", "gpu.usedMiB"],
                3 => ["storage.tempC", "storage.readMiBs", "storage.writeMiBs", "network.downKiBs", "network.upKiBs"],
                4 => keys.Where(k => _latest?.Values.GetValueOrDefault(k) != null).ToArray(),
                _ => []
            };
            if (presets.SelectedIndex == 0) { Reset(); return; }
            if (next.Length == 0) { info.Text = "等待采样后再选择全部可用指标。"; return; }
            Apply(Current() with { Keys = next, Columns = floating ? 2 : 3 }); RenderCatalog(); RenderOrder(); Configure();
        }
        var apply = ActionButton("保存布局", () => { if (StoreLayout(draft)) view.DialogResult = true; }, true);
        var cancel = ActionButton("取消", () => view.DialogResult = false); cancel.IsCancel = true;
        var bottom = RowWithTools(info, Row(ActionButton("重置当前面板", Reset), cancel, apply));
        bottom.Margin = new Thickness(0, 12, -9, 0);
        DockPanel.SetDock(bottom, System.Windows.Controls.Dock.Bottom);
        root.Children.Add(bottom);
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });
        var left = new DockPanel();
        var filters = Stack(Label("选择指标", 16, true), Row(Label("搜索", 12, true, Muted), search, available));
        DockPanel.SetDock(filters, System.Windows.Controls.Dock.Top);
        left.Children.Add(filters); left.Children.Add(catalogScroll);
        var right = new DockPanel();
        var tools = Stack(Row(presets, ActionButton("应用预设", Preset)), config, preview, orderedCount);
        DockPanel.SetDock(tools, System.Windows.Controls.Dock.Top);
        right.Children.Add(tools); right.Children.Add(orderScroll);
        var a = Box(left); var b = Box(right);
        a.Margin = new Thickness(0, 0, 7, 0); b.Margin = new Thickness(7, 0, 0, 0);
        Grid.SetColumn(b, 1); split.Children.Add(a); split.Children.Add(b); root.Children.Add(split);
        choiceMain.Click += (_, _) => { floating = false; Refresh(); };
        choiceFloat.Click += (_, _) => { floating = true; Refresh(); };
        search.TextChanged += (_, _) => RenderCatalog(); available.Click += (_, _) => RenderCatalog();
        Refresh();
        if (view.ShowDialog() != true) return;
        _buildLive?.Invoke();
        if (_overlay != null) BuildOverlay(_overlay);
    }
}
