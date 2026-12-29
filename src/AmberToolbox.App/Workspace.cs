using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using AmberToolbox.Core;
using Microsoft.Win32;
using System.Text.Json;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private CancellationTokenSource _pageLife = new();
    private HealthCheck? _last;
    private Window? _overlay;
    private int _period = 1000, _days = 30;
    private double _alarm = 80;
    private Rule[] _rules = [];
    private bool _dark;
    private bool _peripheralView;
    private void ApplyTheme(bool dark)
    {
        _dark = dark;
        Resources["Ink"] = Paint(Ink);
        Resources["Muted"] = Paint(Muted);
        Resources["CardBg"] = Paint(CardBg);
        Resources["Line"] = Paint(Edge);
        Foreground = Paint(Ink);
        Background = Paint(Ground);
    }
    private static Brush Paint(string s) => (Brush)new BrushConverter().ConvertFromString(s)!;
    private string Ink => _dark ? "#F1F3F0" : "#181C1C";
    private string Ground => _dark ? "#111415" : "#ECEEEB";
    private string Muted => _dark ? "#B0B9B7" : "#565F61";
    private string CardBg => _dark ? "#202526" : "#FFFFFF";
    private string Edge => _dark ? "#394042" : "#CED2CF";
    private const string Gold = "#FFCA25";

    private StackPanel PageHeading(MenuItem page)
    {
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        heading.Children.Add(new Border { Width = 5, Background = Paint(Gold), Margin = new Thickness(0, 5, 11, 5) });
        var title = Label(page.Label, 27, true);
        title.Margin = new Thickness(0);
        title.FontWeight = FontWeights.Bold;
        var code = Label(page.Caption, 12, true, Muted);
        code.FontFamily = new FontFamily("Consolas");
        code.Margin = new Thickness(14, 6, 0, 0);
        heading.Children.Add(title); heading.Children.Add(code);
        return heading;
    }
    private TextBlock Label(string s, double size = 14, bool bold = false, string? color = null)
        => new()
        {
            Text = s,
            Foreground = Paint(color ?? Ink),
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
            VerticalAlignment = VerticalAlignment.Center
        };
    private static StackPanel Stack(params UIElement[] children)
    {
        var panel = new StackPanel();
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }
    private static WrapPanel Row(params UIElement[] children)
    {
        var result = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
        {
            if (child is FrameworkElement element) element.Margin = new Thickness(0, 0, 10, 9);
            result.Children.Add(child);
        }
        return result;
    }
    private Border Box(UIElement child, string? bg = null) => new()
    {
        Child = child,
        Background = Paint(bg ?? CardBg),
        CornerRadius = new CornerRadius(2),
        BorderBrush = Paint(Edge),
        BorderThickness = new Thickness(1),
        Margin = new Thickness(0, 0, 0, 14),
        Padding = new Thickness(20, 17, 20, 13)
    };
    private Button ActionButton(string name, Action action, bool primary = false)
    {
        var button = new Button { Content = name, Style = (Style)FindResource("Action"), Height = 36, Padding = new Thickness(15, 0, 15, 0) };
        if (primary) { button.Background = button.BorderBrush = Paint(Gold); button.Foreground = Paint("#191B16"); }
        button.Click += (_, _) => { try { action(); } catch (Exception ex) { ShowProblem(ex); } };
        return button;
    }
    private Button AsyncButton(string name, Func<Task> run, bool primary = false)
    {
        var button = ActionButton(name, () => { }, primary);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await run(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { ShowProblem(ex); }
            finally { button.IsEnabled = true; }
        };
        return button;
    }
    private void ShowProblem(Exception e)
    {
        if (IsVisible) MessageBox.Show(this, e is IOException ? "未能写入文件。请使用新的文件名并检查权限。" :
            e is ArgumentException or InvalidOperationException ? e.Message : Inventory.Reason(e),
            "AmberToolbox", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    private static ComboBox Choice(string[] choices, int active = 0, double width = 180)
        => new()
        {
            ItemsSource = choices,
            SelectedIndex = active,
            Width = width,
            Height = 35,
            Padding = new Thickness(10, 5, 6, 4),
            VerticalContentAlignment = VerticalAlignment.Center,
            Foreground = Paint("#182538")
        };
    private static TextBox Input(string value, int width = 220) => new()
    {
        Text = value,
        Width = width,
        Height = 35,
        Padding = new Thickness(8, 4, 8, 4),
        VerticalContentAlignment = VerticalAlignment.Center,
        Foreground = Paint("#182538"),
        BorderBrush = Paint("#BECBDC")
    };
    private DataGrid Table(double height) => new()
    {
        Height = height,
        IsReadOnly = true,
        CanUserAddRows = false,
        CanUserDeleteRows = false,
        AutoGenerateColumns = false,
        HeadersVisibility = DataGridHeadersVisibility.Column,
        RowHeight = 32,
        ColumnHeaderHeight = 35,
        Background = Paint(CardBg),
        Foreground = Paint(Ink),
        RowBackground = Paint(CardBg),
        BorderThickness = new Thickness(0),
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
        HorizontalGridLinesBrush = Paint(Edge),
        ColumnHeaderStyle = HeaderStyle(),
        AlternatingRowBackground = Paint(_dark ? "#262C2C" : "#F6F7F5"),
        FontSize = 13,
        SelectionUnit = DataGridSelectionUnit.FullRow,
        EnableRowVirtualization = true,
        CanUserResizeRows = false
    };
    private Style HeaderStyle()
    {
        var s = new Style(typeof(DataGridColumnHeader));
        s.Setters.Add(new Setter(BackgroundProperty, Paint(_dark ? "#333939" : "#E6EAE7")));
        s.Setters.Add(new Setter(ForegroundProperty, Paint(Ink)));
        s.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold));
        s.Setters.Add(new Setter(PaddingProperty, new Thickness(6, 0, 4, 0)));
        s.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
        return s;
    }
    private static void Column(DataGrid grid, string name, string key, double width = 1)
        => grid.Columns.Add(new DataGridTextColumn
        {
            Header = name,
            Binding = new System.Windows.Data.Binding(key),
            Width = new DataGridLength(width, DataGridLengthUnitType.Star),
            MinWidth = 65
        });
    private async void Navigate()
    {
        _pageLife.Cancel();
        _pageLife = new();
        var token = _pageLife.Token;
        _drawLive = null;
        _buildLive = null;
        if (_model.Selected.Key != "live" && _overlay == null) StopMonitor();
        Page.ScrollToTop();
        Workspace.Content = null;
        if (_model.IsClassic) return;
        var panel = new StackPanel { Margin = new Thickness(32, 24, 32, 26) };
        Workspace.Content = new ScrollViewer
        {
            Content = panel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent
        };
        var selected = _model.Selected;
        if (selected.Key == "live") { Live(panel); return; }
        panel.Children.Add(PageHeading(selected));
        var sub = Label(selected.Key switch
        {
            "check" => "关联硬件快照、设备管理器与系统事件，结果只保留在本机。",
            "smart" => "NVMe SMART 与 Windows 存储计数。寿命消耗为设备估值，不能预测故障时间。",
            "extra" => "查询当前设备驱动、硬件外设、电池和服务器平台。仅查看，不自动修改驱动。",
            "bench" => "定量测量本机性能，或在温度保护下进行限时稳定性测试。",
            "tools" => "检查连接质量、屏幕和输入设备。外部连接及声音测试均由你主动发起。",
            "history" => "只保存手动选择留存的快照。可对比最近两份记录。",
            _ => "设置外观和采样间隔，载入本地规则，查看自动化用法。"
        }, 13, false, Muted);
        sub.Margin = new Thickness(0, 0, 0, 20);
        panel.Children.Add(sub);
        try
        {
            switch (selected.Key)
            {
                case "check": await CheckView(panel, token); break;
                case "extra": case "smart": await Extra(panel, selected.Key == "smart", token); break;
                case "history": Timeline(panel); break;
                case "bench": Lab(panel, token); break;
                case "tools": await Devices(panel, token); break;
                case "options": Settings(panel); break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) panel.Children.Add(Box(Label(Inventory.Reason(ex)))); }
    }

    private async Task CheckView(StackPanel panel, CancellationToken token)
    {
        var content = Stack();
        var note = Label("", 13, false, Muted);
        var indicator = new ProgressBar
        {
            IsIndeterminate = true,
            Visibility = Visibility.Collapsed,
            Height = 4,
            Margin = new Thickness(0, 0, 0, 14),
            Foreground = Paint("#D98C09"),
            BorderThickness = new Thickness(0)
        };
        async Task RefreshCheck()
        {
            note.Text = "正在采集并分析最近 " + _days + " 天的数据…";
            indicator.Visibility = Visibility.Visible;
            content.IsEnabled = false;
            try
            {
                var report = await Diagnosis.Run(_days, token, _rules);
                token.ThrowIfCancellationRequested();
                _last = report;
                Render(report);
            }
            finally
            {
                indicator.Visibility = Visibility.Collapsed;
                content.IsEnabled = true;
            }
        }
        void Render(HealthCheck check)
        {
            content.Children.Clear();
            note.Text = $"{check.Hardware.CapturedAt:yyyy-MM-dd HH:mm:ss}    ·    近 {check.Events.Days} 天    ·    {check.Status}";
            var save = ActionButton("保存至历史", () => { History.Save(check); note.Text = "已保存至本地历史记录。"; });
            content.Children.Add(Row(ActionButton("导出报告", () => ExportReport(check), true), ActionButton("分享摘要", () => PreviewSummary(check)), save, ActionButton("历史对比", () => _model.Go("history")), ActionButton("验机清单", () => InspectMachine(check))));
            content.Children.Add(Box(Stack(Label($"发现 {check.Findings.Length} 项提醒", 20, true),
                Label($"优先处理  {check.Findings.Count(f => f.Level == "high")}     /     需检查  {check.Findings.Count(f => f.Level == "warning")}     /     留意  {check.Findings.Count(f => f.Level == "notice")}         ·         匹配系统事件  {check.Events.Items.Length} 条", 14, false, Muted))));
            var model = Input("");
            var answer = Label("仅向本机 Ollama 发送内置提醒类别，模型输出仅供参考。", 13, false, Muted);
            var prompt = new Expander { Header = "可选 · 本地 AI 解读", Foreground = Paint(Ink), Margin = new Thickness(0, 0, 0, 15) };
            prompt.Content = Stack(Row(Label("本机模型名称"), model, AsyncButton("生成解读", async () =>
            {
                answer.Text = "正在请求本机模型…";
                try { answer.Text = await LocalAdvice.Explain(check, model.Text.Trim(), token); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { answer.Text = ex.Message; }
            })), answer);
            content.Children.Add(prompt);
            foreach (var pair in check.Hardware.Sections.Where(p => p.Value.Message != null))
                content.Children.Add(Label(Catalog.Get(pair.Key).Title + "   " + pair.Value.Message, 13, false, Muted));
            if (check.Events.Message != null) content.Children.Add(Label(check.Events.Message));
            if (check.Sensors == null) content.Children.Add(Label("传感器快照不可用。"));
            foreach (var f in check.Findings)
            {
                string c = f.Level switch { "high" => "#CC5342", "warning" => "#B36C0F", _ => "#178378" };
                content.Children.Add(Box(Stack(Label(Reports.Severity(f.Level) + "    /    " + f.Title, 16, true, c),
                    Label(f.Evidence, 13, false, Muted), Label(f.Action))));
            }
            if (check.Events.Items.Length > 0)
            {
                var events = Table(290);
                Column(events, "发生时间", "Time", 1.6); Column(events, "来源", "Provider", 2); Column(events, "事件 ID", "Id"); Column(events, "端口", "Port");
                events.ItemsSource = check.Events.Items.Select(e => new { Time = e.At.ToString("yyyy-MM-dd HH:mm:ss"), e.Provider, e.Id, e.Port }).ToArray();
                content.Children.Add(Box(Stack(Label("事件时间线", 16, true), events)));
            }
        }
        var btn = AsyncButton("重新体检", RefreshCheck, true);
        panel.Children.Add(Row(btn, note)); panel.Children.Add(indicator); panel.Children.Add(content);
        if (_last != null) { Render(_last); return; }
        btn.IsEnabled = false;
        try { await RefreshCheck(); } finally { btn.IsEnabled = true; }
    }

    private void PreviewSummary(HealthCheck check)
    {
        var dialog = new Window
        {
            Owner = this,
            Title = "分享前预览",
            Width = 680,
            Height = 540,
            MinWidth = 480,
            MinHeight = 310,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paint(CardBg)
        };
        var body = new DockPanel { Margin = new Thickness(24) };
        var caption = Label("摘要仅包含分类和计数。复制前请核对内容，程序不会自动发布。", 14, false, Muted);
        DockPanel.SetDock(caption, Dock.Top);
        body.Children.Add(caption);
        var preview = new TextBox
        {
            Text = IssueSummary.From(check).Markdown(),
            IsReadOnly = true,
            Background = Paint(_dark ? "#101A2C" : "#F5F7FA"),
            Foreground = Paint(Ink),
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderBrush = Paint(Edge),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 10, 0, 15),
            FontSize = 14,
            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI")
        };
        var feedback = Label("", 12, false, Muted);
        var actions = Row(ActionButton("复制 Markdown", () =>
        {
            try { Clipboard.SetText(preview.Text); feedback.Text = "已复制"; }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                preview.SelectAll(); preview.Focus(); feedback.Text = "剪贴板忙，请按 Ctrl+C 重试。";
            }
        }, true), ActionButton("关闭", dialog.Close), feedback);
        DockPanel.SetDock(actions, Dock.Bottom);
        body.Children.Add(actions);
        body.Children.Add(preview);
        dialog.Content = body;
        dialog.ShowDialog();
    }

    private async void ExportReport(HealthCheck check)
    {
        var picker = new SaveFileDialog
        {
            FileName = $"Amber-{check.Hardware.CapturedAt:yyyyMMdd-HHmmss}",
            Filter = "网页报告|*.html|PDF 报告|*.pdf|JSON 数据|*.json|Markdown|*.md|纯文本|*.txt|CSV|*.csv",
            OverwritePrompt = false,
            AddExtension = true,
            Title = "导出体检报告（新文件）"
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var path = picker.FileName;
            var fmt = Reports.Formats[picker.FilterIndex - 1];
            if (!Path.GetExtension(path).Equals("." + fmt, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请让文件扩展名和选中的导出格式一致。");
            await Task.Run(() => Reports.Export(check, fmt, path));
            if (IsVisible) MessageBox.Show(this, "已导出到 " + path, "AmberToolbox");
        }
        catch (Exception ex) { ShowProblem(ex); }
    }

    private void Timeline(StackPanel panel)
    {
        var items = History.List();
        panel.Children.Add(Row(ActionButton("前往体检", () => _model.Go("check"), true), ActionButton("刷新", Navigate)));
        if (items.Length < 2) panel.Children.Add(Box(Label("在「一键体检」中保存两份快照后，此处会显示配置与告警的变动。")));
        if (items.Length >= 2)
        {
            var changes = History.Compare(items[1], items[0]);
            var diff = Label(changes.Length > 0 ? string.Join("\n", changes) : "未发现变化。", 13, false, Muted);
            panel.Children.Add(Box(Stack(Label($"最近两次对比   ·   {changes.Length} 项差异", 18, true), diff)));
        }
        foreach (var item in items)
        {
            var more = new Expander { Header = "查看快照", Foreground = Paint(Ink) };
            more.Expanded += (_, _) => more.Content ??= Label(string.Join("\n", item.Facts.Select(p => p.Key + "    " + p.Value)), 13, false, Muted);
            panel.Children.Add(Box(Stack(Label($"{item.At:yyyy-MM-dd HH:mm:ss}    ·    {item.Alerts.Length} 项提醒", 16, true),
                Label(string.Join("  /  ", item.Alerts), 13, false, Muted), more)));
        }
    }

    private async Task Extra(StackPanel panel, bool smart, CancellationToken token)
    {
        var modules = smart ? Catalog.Extra.Take(1).ToArray() : Catalog.Extra.Skip(1).ToArray();
        var picker = Choice(modules.Select(m => m.Title).ToArray(), !smart && _peripheralView ? 1 : 0);
        _peripheralView = false;
        var query = Input("");
        AutomationProperties.SetName(query, "筛选设备");
        var info = Label("正在读取…", 13, false, Muted);
        var list = Stack();
        Snapshot? snap = null;
        void Render()
        {
            if (snap == null || picker.SelectedIndex < 0) return;
            var module = modules[picker.SelectedIndex];
            var section = snap.Sections[module.Key];
            list.Children.Clear();
            var items = section.Items.Where(i => (i.Name + " " + string.Join(" ", i.Values.Values)).Contains(query.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
            info.Text = $"{items.Length} 条记录    ·    {section.Message ?? module.Source}";
            if (items.Length == 0) list.Children.Add(Box(Label("未找到匹配记录。")));
            if (module.Key is "drivers" or "peripherals" && items.Length > 0)
            {
                var grid = Table(460); Column(grid, "设备", "Name", 2.6);
                for (int i = 0; i < module.Fields.Length; i++) Column(grid, module.Fields[i].Label, $"Data[{i}]", i == 0 ? 1 : 1.2);
                grid.ItemsSource = items.Select(r => new { Name = r.Name, Data = module.Fields.Select(f => module.Display(r, f.Key)).ToArray() }).ToArray();
                var selected = Label("选中一行查看完整字段", 13, false, Muted);
                grid.SelectionChanged += (_, _) =>
                {
                    if (grid.SelectedItem == null) return;
                    dynamic row = grid.SelectedItem;
                    selected.Text = row.Name + "\n" + string.Join("   /   ", (string[])row.Data);
                };
                list.Children.Add(Box(Stack(grid, selected))); return;
            }
            foreach (var item in items)
            {
                var fields = new UniformGrid { Columns = 3 };
                foreach (var field in module.Fields)
                {
                    var pair = Stack(Label(field.Label, 12, false, Muted), Label(module.Display(item, field.Key), 16, true));
                    pair.Margin = new Thickness(0, 7, 12, 7); fields.Children.Add(pair);
                }
                list.Children.Add(Box(Stack(Label(item.Name, 19, true), fields)));
            }
        }
        async Task Read()
        {
            info.Text = "正在读取…";
            snap = await Inventory.ScanAsync(modules, 25, token);
            token.ThrowIfCancellationRequested(); Render();
        }
        query.TextChanged += (_, _) => Render();
        picker.SelectionChanged += (_, _) => Render();
        var refresh = AsyncButton("刷新", Read, true);
        panel.Children.Add(smart ? Row(refresh, ActionButton("查看物理硬盘", () => _model.Go("storage")), ActionButton("查看分区", () => _model.Go("volumes"))) :
            Row(picker, Label("筛选", 13, false, Muted), query, refresh));
        panel.Children.Add(info); panel.Children.Add(list);
        refresh.IsEnabled = false;
        try { await Read(); } finally { refresh.IsEnabled = true; }
    }
}
