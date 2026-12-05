using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.App.ViewModels;
using Earshot.App.Views;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;
using Earshot.Core.Updates;

namespace Earshot.App;

/// <summary>
/// The Earshot app. One window at a time, shared with the command line's dashboard ("earshot run"): opening
/// the app closes an open dashboard, and opening either again brings the open window forward. Recording is
/// always done by earshot.exe in the background (icon near the clock), so the app and the command line can
/// never record the same meeting twice; closing this window does not stop recording.
/// </summary>
public partial class App : Application
{
    /// <summary>Set when this process replaces an older app window (after an update).</summary>
    private const string HandoverVariable = "EARSHOT_APP_HANDOVER";

    private readonly AppPreferences _preferences = AppPreferences.Load();
    private MainWindow? _main;
    private bool _reopening;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        new UpdateService(executablePath: Environment.ProcessPath).CleanUpOldVersion();
        ThemeService.Apply(this, _preferences.Theme);

        if (!ClaimWindow())
        {
            Shutdown();
            return;
        }

        var settings = new SettingsService();
        var engine = new EngineClient();
        if (engine.CliPath is null)
        {
            MessageBox.Show(Loc.T("app.nocli"), "Earshot", MessageBoxButton.OK, MessageBoxImage.Error);
            ExitApp(1);
            return;
        }

        try
        {
            settings.Load();
        }
        catch (InvalidOperationException ex)
        {
            if (MessageBox.Show(Loc.F("app.badconfig", ex.Message), "Earshot", MessageBoxButton.YesNo, MessageBoxImage.Error) == MessageBoxResult.Yes)
            {
                Shell.Open(settings.Path);
            }

            ExitApp(1);
            return;
        }

        if (!settings.Exists)
        {
            var setup = new SetupViewModel(settings, engine, new Dialogs());
            var window = new SetupWindow { DataContext = setup };
            MainWindow = window;
            setup.Completed += () =>
            {
                ShowMain(settings, engine);
                window.Close();
            };
            window.Closed += (_, _) =>
            {
                if (_main is null)
                {
                    ExitApp(0);
                }
            };
            window.Show();
            BringToFront();
            return;
        }

        if (!engine.IsRunning)
        {
            // The recorder normally starts with Windows; when it is not running, opening the app starts it.
            _ = Task.Run(engine.Start);
        }

        ShowMain(settings, engine);
    }

    private void ShowMain(SettingsService settings, EngineClient engine)
    {
        var notifier = new Notifier();
        var monitor = new StatusMonitor(engine);
        var model = new MainViewModel(settings, monitor, notifier, new Dialogs(), _preferences);
        model.RestartAppRequested += ReopenAsNewVersion;
        _main = new MainWindow { DataContext = model };
        _main.Closed += (_, _) => ExitApp(0);
        MainWindow = _main;
        _main.Show();
        BringToFront();
    }

    /// <summary>
    /// Takes the "one Earshot window" role: an open command-line dashboard is asked to close; another app
    /// window is brought forward instead (and this process exits).
    /// </summary>
    private bool ClaimWindow()
    {
        var handover = Environment.GetEnvironmentVariable(HandoverVariable) == "1";
        var dashboardClosing = FrontWindow.RequestClose();
        var wait = handover ? TimeSpan.FromSeconds(10) : dashboardClosing ? TimeSpan.FromSeconds(5) : TimeSpan.Zero;
        return FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), onCloseRequested: null, wait);
    }

    private void BringToFront()
    {
        var window = MainWindow;
        if (window is null)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Show();
        window.Activate();
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }

    /// <summary>The app on disk was updated with the recorder: open the new version in this window's place.</summary>
    private void ReopenAsNewVersion()
    {
        if (_reopening || Environment.ProcessPath is not { } running)
        {
            return;
        }

        var exe = Executables.InstalledPath(running); // not the ".old" file this window still runs from

        _reopening = true; // the status is read twice a second: start the new window only once
        Log.Info("The app was updated; reopening the window as the new version.");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false };
        info.Environment[HandoverVariable] = "1";
        FrontWindow.AllowAnyToTakeForeground();
        Process.Start(info);
        ExitApp(0);
    }

    private void ExitApp(int code)
    {
        FrontWindow.Release();
        Shutdown(code);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled error in the app.", e.Exception);
        MessageBox.Show(e.Exception.Message, "Earshot", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
