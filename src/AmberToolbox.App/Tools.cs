using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using AmberToolbox.Core;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private bool _testing;
    private void Lab(StackPanel panel, CancellationToken token)
    {
        var picker = Choice(["CPU 整数运算", "内存读写校验", "GPU 计算与显存", "磁盘临时文件"], 0, 217);
        var duration = Choice(["10 秒", "30 秒", "60 秒", "120 秒", "300 秒"], 1, 115);
        var target = Choice(["CPU", "内存", "GPU", "CPU + GPU"], 0, 160);
        var info = Label("点击测试后才会产生工作负载。", 14, false, Muted);
        var log = Stack();
        CancellationTokenSource? run = null;
        var stop = ActionButton("停止测试", () => run?.Cancel());
        stop.IsEnabled = false;
        async Task Start(bool stress)
        {
            if (_testing) { info.Text = "已有测试正在运行或停止，请稍后重试。"; return; }
            var test = stress ? new[] { "cpu", "memory", "gpu", "combined" }[target.SelectedIndex] :
                new[] { "cpu", "memory", "gpu", "disk" }[picker.SelectedIndex];
            int seconds = new[] { 10, 30, 60, 120, 300 }[duration.SelectedIndex];
            if (stress && MessageBox.Show(this, $"将启动 {test} 压力测试，最长 {seconds} 秒。请保存工作并保持散热。检测到过热或传感器缺失会停止。是否继续？", "启动限时压力测试",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (test == "disk" && MessageBox.Show(this, "将在系统临时目录写入 32 MiB 测试文件，随后自动清理。是否继续？", "磁盘短测",
                MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _testing = true;
            stop.IsEnabled = true;
            run = CancellationTokenSource.CreateLinkedTokenSource(token);
            info.Text = "正在准备 " + test + " 测试…";
            try
            {
                var result = await Benchmarks.Run(test, stress, seconds, stress, run.Token, new Progress<string>(s => { if (_testing) info.Text = s; }));
                info.Text = "测试已结束。结果只反映本次工作负载。";
                log.Children.Insert(0, Box(Stack(Label(result.Test.ToUpperInvariant() + "    /    " + result.Status, 17, true),
                    Label(result.Note, 13, false, Muted), Label(string.Join("\n", result.Results.Select(m => $"{m.Name}    {m.Value} {m.Unit}")), 15, true),
                    ActionButton("保存结果", () =>
                    {
                        var dlg = new SaveFileDialog { FileName = $"test-{DateTime.Now:yyyyMMdd-HHmmss}.json", Filter = "JSON|*.json", OverwritePrompt = false };
                        if (dlg.ShowDialog(this) == true) Inventory.SaveNew(dlg.FileName, Inventory.Json(result));
                    }))));
            }
            catch (OperationCanceledException) { info.Text = "测试已取消。"; }
            finally { run.Dispose(); run = null; _testing = false; stop.IsEnabled = false; }
        }
        panel.Children.Add(Box(Stack(Label("短时性能测试", 18, true), Label("CPU 使用最多 32 个工作线程。内存测试使用 32 MiB，GPU 需要兼容 CUDA，磁盘短测仅写入独立临时文件。", 13, false, Muted),
            Row(picker, AsyncButton("开始短测", () => Start(false), true), ActionButton("3D 帧时间", SceneTest)))));
        panel.Children.Add(Box(Stack(Label("限时压力测试", 18, true), Label("温度保护上限为 CPU 85 °C、GPU 82 °C。读取不到目标温度时不会运行。离开本页会取消测试。", 13, false, Muted),
            Row(target, duration, AsyncButton("启动压力测试", () => Start(true))))));
        panel.Children.Add(Row(stop, info)); panel.Children.Add(log);
    }

    private async Task Devices(StackPanel panel, CancellationToken token)
    {
        var host = Input("", 265);
        AutomationProperties.SetName(host, "单个主机名或 IP");
        var info = Label("正在查询本机网卡…", 14, false, Muted);
        async Task Inspect()
        {
            info.Text = "正在检测…";
            var destination = host.Text.Trim();
            var data = await Task.Run(() => Connection.Inspect(destination, token), token);
            info.Text = data.Text();
        }
        panel.Children.Add(Box(Stack(Label("网络诊断", 18, true),
            Label("留空只读本机。输入单个主机名或 IP 后点击检测，将查询解析时间并发送 4 次 Ping。", 13, false, Muted),
            Row(host, AsyncButton("检测", Inspect, true), ActionButton("网卡参数", () => _model.Go("network"))), info)));
        panel.Children.Add(Box(Stack(Label("显示与输入", 18, true),
            Label("屏幕测试用空格切换色块，Esc 退出。键鼠测试只显示测试窗口内的按键和鼠标事件。", 13, false, Muted),
            Row(ActionButton("屏幕纯色与渐变", DisplayTest), ActionButton("键鼠与手柄", InputTest), ActionButton("外设清单", () => { _peripheralView = true; _model.Go("extra"); })))));
        panel.Children.Add(Box(Stack(Label("声音与摄像头", 18, true), Label("声道测试会播放 0.6 秒低振幅测试音，请先调低音量。麦克风和相机由 Windows 管理。", 13, false, Muted),
            Row(AsyncButton("左声道", () => Tone(true)), AsyncButton("右声道", () => Tone(false)),
                ActionButton("麦克风测试", MicTest), ActionButton("声音设置", () => Launch("ms-settings:sound")), ActionButton("打开系统相机", () => Launch("microsoft.windows.camera:"))))));
        await Inspect();
    }
    private static void Launch(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException("系统未注册该应用。"); }
    }
    private static Task Tone(bool left) => Task.Run(() =>
    {
        const int hz = 44100, n = hz * 3 / 5;
        using var data = new MemoryStream();
        using var w = new BinaryWriter(data, Encoding.ASCII, true);
        w.Write("RIFF"u8); w.Write(36 + n * 4); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
        w.Write(hz); w.Write(hz * 4); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(n * 4);
        for (int i = 0; i < n; i++)
        {
            short val = (short)(1800 * Math.Sin(2 * Math.PI * 440 * i / hz) * Math.Min(1, Math.Min(i, n - i) / 480d));
            w.Write(left ? val : (short)0); w.Write(left ? (short)0 : val);
        }
        data.Position = 0;
        using var sound = new SoundPlayer(data); sound.PlaySync();
    });

    private void DisplayTest()
    {
        Brush[] colors = [Brushes.White,Brushes.Black,Brushes.Red,Brushes.Lime,Brushes.Blue,Brushes.Gray,
            new LinearGradientBrush(Colors.Black,Colors.White,0)];
        int n = 0;
        var win = new Window
        {
            Owner = this,
            Title = "屏幕测试 · Esc 退出",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            WindowState = WindowState.Maximized,
            Background = colors[0],
            Cursor = Cursors.None
        };
        void Next() => win.Background = colors[++n % colors.Length];
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); else if (e.Key is Key.Space or Key.Right) Next(); };
        win.MouseLeftButtonDown += (_, _) => Next(); win.MouseRightButtonDown += (_, _) => win.Close();
        win.ShowDialog();
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("xinput1_4.dll")]
    private static extern int XInputGetState(uint index, [Out] byte[] data);

    private void InputTest()
    {
        var key = Label("等待按键", 21, true);
        var mouse = Label("移动、单击、双击或滚动", 17, true);
        var pad = Label("等待 XInput 手柄", 14, false, Muted);
        var win = new Window
        {
            Owner = this,
            Title = "输入设备测试",
            Width = 645,
            Height = 475,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paint(_dark ? "#111415" : "#ECEEEB")
        };
        var surface = Stack(Label("仅接收本窗口输入    ·    Esc 返回", 14, false, Muted),
            Box(Stack(Label("键盘", 13, false, Muted), key)), Box(Stack(Label("鼠标", 13, false, Muted), mouse)),
            Box(Stack(Label("手柄 / 摇杆与扳机原始值", 13, false, Muted), pad)));
        surface.Margin = new Thickness(24); win.Content = surface;
        var down = new HashSet<Key>();
        win.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { win.Close(); return; }
            down.Add(e.Key == Key.System ? e.SystemKey : e.Key); key.Text = string.Join(" + ", down);
        };
        win.PreviewKeyUp += (_, e) => down.Remove(e.Key == Key.System ? e.SystemKey : e.Key);
        win.Deactivated += (_, _) => down.Clear();
        string last = ""; int events = 0;
        win.MouseDown += (_, e) => { last = $"{e.ChangedButton}   连击 {e.ClickCount}"; mouse.Text = last; };
        win.MouseWheel += (_, e) => { last = "滚轮 " + e.Delta; mouse.Text = last; };
        win.MouseMove += (_, e) => { var p = e.GetPosition(win); mouse.Text = $"{last}    X {p.X:0}   Y {p.Y:0}    移动事件 {++events}"; };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            var data = new byte[16];
            try
            {
                for (uint i = 0; i < 4; i++) if (XInputGetState(i, data) == 0)
                {
                    pad.Text = $"手柄 {i + 1}     按钮 0x{BitConverter.ToUInt16(data, 4):X4}     LT {data[6]}   RT {data[7]}\n" +
                        $"左摇杆 {BitConverter.ToInt16(data, 8)}, {BitConverter.ToInt16(data, 10)}       右摇杆 {BitConverter.ToInt16(data, 12)}, {BitConverter.ToInt16(data, 14)}"; return;
                }
                pad.Text = "未连接 XInput 手柄";
            }
            catch (DllNotFoundException) { timer.Stop(); pad.Text = "未提供 XInput。"; }
        };
        win.Closed += (_, _) => timer.Stop(); timer.Start(); win.ShowDialog();
    }

    private void Settings(StackPanel panel)
    {
        var period = Choice(["500 ms", "1000 ms", "2000 ms"], Array.IndexOf(new[] { 500, 1000, 2000 }, _period), 125);
        var days = Choice(["7 天", "30 天", "90 天"], Array.IndexOf(new[] { 7, 30, 90 }, _days), 110);
        var alarm = Choice(["70 °C", "80 °C", "90 °C"], Array.IndexOf(new[] { 70d, 80d, 90d }, _alarm), 110);
        period.SelectionChanged += (_, _) => StoreLayout(_layout with { Interval = new[] { 500, 1000, 2000 }[period.SelectedIndex] });
        days.SelectionChanged += (_, _) => { _days = new[] { 7, 30, 90 }[days.SelectedIndex]; _last = null; };
        alarm.SelectionChanged += (_, _) => _alarm = new[] { 70d, 80d, 90d }[alarm.SelectedIndex];
        panel.Children.Add(Box(Stack(Label("显示与采样", 18, true), Row(Label("采样间隔"), period, Label("日志范围"), days, Label("温度提醒"), alarm),
            Row(ActionButton(_dark ? "切换浅色" : "切换深色", () => { StoreLayout(_layout with { Dark = !_dark }); ApplyTheme(_layout.Dark); Navigate(); }), ActionButton("English overview", English)),
            Label("主题、采样间隔和布局自动保存在本机。日志范围与提醒温度仅在本次会话生效。", 13, false, Muted))));
        var count = Label("已加载 " + _rules.Length + " 条本地规则", 13, false, Muted);
        panel.Children.Add(Box(Stack(Label("诊断规则扩展", 18, true),
            Label("载入 JSON 指标阈值，不执行脚本。选择后在下一次体检中生效。", 13, false, Muted), Row(ActionButton("选择规则文件", () =>
            {
                var file = new OpenFileDialog { Filter = "规则文件|*.json" };
                if (file.ShowDialog(this) == true) { _rules = Rule.Read(file.FileName); _last = null; count.Text = "已加载 " + _rules.Length + " 条本地规则"; }
            }, true), ActionButton("清空规则", () => { _rules = []; _last = null; count.Text = "已清空会话规则"; }), count))));
        panel.Children.Add(Box(Stack(Label("CMD 与 AI 自动化", 18, true), Label("将以下命令用于本地进程调用。JSON 流最后一行是本次监控摘要。", 13, false, Muted),
            new TextBox
            {
                FontFamily = new FontFamily("Consolas"),
                Text = "amber describe --json\namber scan --section cpu,gpu,smart --json\namber check --days 30 --json\namber monitor --interval 1000 --duration 60 --json",
                IsReadOnly = true,
                Background = Paint("#171B1C"),
                Foreground = Paint("#F4F8FF"),
                Padding = new Thickness(15),
                BorderThickness = new Thickness(0)
            },
            Label("历史目录    " + History.DirectoryPath, 12, false, Muted))));
        panel.Children.Add(Box(Row(new Image { Source = Icon, Width = 36, Height = 36 },
            Label($"AmberToolbox v{Inventory.Version}", 16, true),
            ActionButton("开源许可与声明", ShowNotices))));
    }

    private void ShowNotices()
    {
        var assembly = typeof(MainWindow).Assembly;
        const string prefix = "AmberToolbox.Notices.";
        var names = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).Order().ToArray();
        var file = Choice(names.Select(n => n[prefix.Length..]).ToArray(), 0, 310);
        var text = new TextBox
        {
            FontFamily = new FontFamily("Consolas"),
            IsReadOnly = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12)
        };
        void Read()
        {
            if (file.SelectedIndex < 0) return;
            using var reader = new StreamReader(assembly.GetManifestResourceStream(names[file.SelectedIndex])!);
            text.Text = reader.ReadToEnd();
            text.ScrollToHome();
        }
        file.SelectionChanged += (_, _) => Read();
        Read();
        var panel = new DockPanel { Margin = new Thickness(16) };
        var bar = Row(file, Label("MPL-2.0    ·    github.com/Mobius-Bron/AmberToolbox", 12, false, Muted));
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(text);
        new Window
        {
            Owner = this,
            Title = "AmberToolbox · 开源许可与声明",
            Width = 830,
            Height = 530,
            Content = panel,
            Background = Paint(CardBg),
            Icon = Icon,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        }.ShowDialog();
    }

    private void English()
    {
        if (_model.Current is not { } snapshot) return;
        var body = Stack(Label("Hardware inventory", 23, true), Label(snapshot.CapturedAt.ToString("O"), 13, false, Muted));
        foreach (var (id, section) in snapshot.Sections)
        {
            var details = Stack(Label(id.ToUpperInvariant() + "   /   " + section.Status, 16, true));
            foreach (var device in section.Items)
            {
                details.Children.Add(Label(device.Name, 15, true));
                details.Children.Add(Label(string.Join("     ·     ", device.Values.Select(p => p.Key + "  " + (p.Value ?? "—"))), 13, false, Muted));
            }
            body.Children.Add(Box(details));
        }
        body.Margin = new Thickness(26);
        new Window
        {
            Owner = this,
            Title = "AmberToolbox • English inventory",
            Width = 860,
            Height = 630,
            Background = Paint(_dark ? "#111415" : "#ECEEEB"),
            Content = new ScrollViewer { Content = body },
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        }.ShowDialog();
    }
}
