using AmberToolbox.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace AmberToolbox.App;

public partial class MainWindow
{
    private readonly Dictionary<string, int> _inspection = new();
    private void InspectMachine(HealthCheck check)
    {
        var win = new Window
        {
            Owner = this,
            Title = "验机清单 · AmberToolbox",
            Width = 780,
            Height = 680,
            Background = Paint(_dark ? "#101A2C" : "#F5F7FA"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        string[] groups = ["机箱与接口外观", "配置与卖家说明", "屏幕、坏点与漏光", "键盘和鼠标", "耳机与左右声道", "摄像头与麦克风", "有线或无线网络", "USB 接口", "风扇与异常噪音", "电池与电源适配器"];
        string[] labels = ["未检查", "通过", "需复核", "不适用"];
        var content = Stack(Label("验机清单", 22, true), Label("下列结论由验机人填写。关闭后保留在本次会话，导出为独立文本。", 13, false, Muted));
        content.Margin = new Thickness(24);
        var status = Label("", 15, true);
        void Update() => status.Text = $"已填写 {groups.Count(g => _inspection.GetValueOrDefault(g) > 0)} / {groups.Length}     ·     体检提醒 {check.Findings.Length} 项";
        Update(); content.Children.Add(status);
        foreach (var group in groups)
        {
            var choice = Choice(labels, _inspection.GetValueOrDefault(group), 140);
            choice.SelectionChanged += (_, _) => { _inspection[group] = choice.SelectedIndex; Update(); };
            var name = Label(group); name.Width = 225;
            content.Children.Add(Row(name, choice));
        }
        var hint = Label("", 12, false, Muted);
        var save = ActionButton("导出验机记录", () =>
        {
            var file = new SaveFileDialog { Filter = "文本|*.txt", FileName = $"inspection-{DateTime.Now:yyyyMMdd-HHmmss}.txt", OverwritePrompt = false };
            if (file.ShowDialog(win) != true) return;
            var notes = groups.Select(g => g + "    " + labels[_inspection.GetValueOrDefault(g)]);
            var config = check.Hardware with
            {
                Sections = check.Hardware.Sections.Where(p => p.Key is not ("peripherals" or "drivers"))
                .ToDictionary(p => p.Key, p => p.Value)
            };
            Inventory.SaveNew(file.FileName, "AmberToolbox 验机清单    " + DateTimeOffset.Now.ToString("O") +
                "\n\n手工检查\n" + string.Join("\n", notes) + "\n\n自动提醒\n" +
                string.Join("\n", check.Findings.Select(f => f.Title + "    " + f.Evidence)) + "\n\n" + Inventory.Summary(config));
            hint.Text = "已保存 " + file.SafeFileName;
        }, true);
        content.Children.Add(Row(save, ActionButton("关闭", win.Close), hint));
        win.Content = new ScrollViewer { Content = content }; win.ShowDialog();
    }
}
