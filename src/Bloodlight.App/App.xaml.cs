using System.IO;
using System.Windows;

namespace Bloodlight.App;

public partial class App : System.Windows.Application
{
    private LauncherWindow? _launcher;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var log = Path.Combine(Path.GetTempPath(), "bloodlight_error.log");
                File.WriteAllText(log, args.Exception.ToString());
            }
            catch { }
        };

        base.OnStartup(e);
        _launcher = new LauncherWindow();
        if (e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
        {
            _launcher.OpenSettings();
        }
        else
        {
            _launcher.ShowSpotlight();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _launcher?.Cleanup();
        base.OnExit(e);
    }
}
