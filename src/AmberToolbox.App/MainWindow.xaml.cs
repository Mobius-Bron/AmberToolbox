using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AmberToolbox.Core;
using Microsoft.Win32;

namespace AmberToolbox.App;

public partial class MainWindow : Window
{
    private readonly Dashboard _model = new();
    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
        _model.PageChanged += Navigate;
        _layout = MonitorLayout.Load();
        _period = _layout.Interval;
        ApplyTheme(_layout.Dark);
        Closed += (_, _) => { _pageLife.Cancel(); _overlay?.Close(); StopMonitor(); };
        Width = Math.Min(Width, SystemParameters.WorkArea.Width * .96);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height * .96);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) => await _model.Refresh();
    private async void Scan(object sender, RoutedEventArgs e) => await _model.Refresh();
    private void OnPageChanged(object sender, SelectionChangedEventArgs e) => Page?.ScrollToTop();
    private void OpenSection(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key }) _model.Go(key);
    }

    private async void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            e.Handled = true;
            if (_model.IsClassic) await _model.Refresh();
            else { if (_model.Selected.Key == "check") _last = null; Navigate(); }
        }
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        { e.Handled = true; if (_model.IsClassic) Save(); else if (_model.Selected.Key == "check" && _last != null) ExportReport(_last); }
        else if (e.Key == Key.Escape) { e.Handled = true; _model.Go("home"); }
    }

    private void Export(object sender, RoutedEventArgs e) => Save();

    private void Save()
    {
        if (!_model.CanSave || _model.Current is not { } capture) return;
        var dialog = new SaveFileDialog
        {
            Title = "导出完整硬件快照（请选择新文件）",
            Filter = "JSON 文件|*.json",
            FileName = $"amber-{capture.CapturedAt:yyyyMMdd-HHmmss}.json",
            AddExtension = true,
            DefaultExt = ".json",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) != true) return;
        try { Inventory.SaveNew(dialog.FileName, Inventory.Json(capture)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, "未能保存。请使用新的文件名，并检查文件夹的写入权限。", "导出 JSON",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
