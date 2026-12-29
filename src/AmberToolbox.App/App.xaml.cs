using System.Windows;

namespace AmberToolbox.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        // The packaging check loads the same XAML and icon as a normal launch,
        // without opening a visible window or starting a hardware scan.
        if (e.Args is ["--verify-launch"])
        {
            Shutdown(window.Icon is { Width: > 0, Height: > 0 } ? 0 : 1);
            return;
        }
        window.Show();
    }
}
