using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Earshot.App.Services;
using Earshot.App.ViewModels;
using Earshot.App.Views;
using Earshot.Core.Configuration;

namespace Earshot.App.Tests;

/// <summary>
/// Every page and window is built and laid out with the app's real styles, in both themes: a broken style or
/// binding target in the XAML only shows up at run time, so it fails here instead of in front of a user.
/// </summary>
public sealed class ViewsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "earshot-app-tests", Guid.NewGuid().ToString("N"));

    public ViewsTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void EveryPageAndWindowLoads() => OnUiThread(() =>
    {
        var application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var dictionary in new[]
        {
            "pack://application:,,,/earshot-app;component/Themes/Dark.xaml",
            "pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml",
            "pack://application:,,,/MahApps.Metro;component/Styles/Fonts.xaml",
            "pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Blue.xaml",
            "pack://application:,,,/earshot-app;component/Themes/Styles.xaml",
        })
        {
            application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(dictionary) });
        }

        var settings = new SettingsService(new ConfigStore(Path.Combine(_directory, "config.json")));
        settings.Load();
        settings.Edit(o => o.Output.TranscriptsDir = Path.Combine(_directory, "transcripts"));
        var notifier = new Notifier();
        var monitor = new StatusMonitor(new StoppedEngine(), poll: false);
        var dialogs = new NoDialogs();
        var preferences = new AppPreferences();

        Show(new GeneralView { DataContext = new GeneralViewModel(settings, notifier, monitor, dialogs) });
        var meetings = new MeetingsViewModel(settings);
        Show(new MeetingsView { DataContext = meetings });
        var voices = new VoicesViewModel(settings, notifier, dialogs);
        voices.Load();
        Show(new VoicesView { DataContext = voices });
        Show(new ModelsView { DataContext = new ModelsViewModel(settings, notifier) });
        Show(new AdvancedView { DataContext = new AdvancedViewModel(settings, notifier, preferences) });
        Show(new AboutView { DataContext = new AboutViewModel() });

        var main = new MainWindow { DataContext = new MainViewModel(settings, monitor, notifier, dialogs, preferences) };
        Layout(main);
        foreach (var page in ((MainViewModel)main.DataContext).Pages)
        {
            ((MainViewModel)main.DataContext).Selected = page;
            Layout(main);
        }

        main.Close();
        var setup = new SetupWindow { DataContext = new SetupViewModel(settings, new StoppedEngine(), dialogs) };
        Layout(setup);
        setup.Close();
    });

    private static void Show(Control view)
    {
        var window = new Window { Content = view, Width = 900, Height = 700, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -10000 };
        Layout(window);
        window.Close();
    }

    private static void Layout(Window window)
    {
        window.Left = -10000;
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        window.Show();
        window.UpdateLayout();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private static void OnUiThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new Xunit.Sdk.XunitException(Describe(error));
        }
    }

    private static string Describe(Exception error)
    {
        var text = "";
        for (var e = error; e is not null; e = e.InnerException)
        {
            text += $"{e.GetType().Name}: {e.Message}" + (e is XamlParseException x ? $" (line {x.LineNumber}, {x.BaseUri})" : "") + "\n";
        }

        return text + error.StackTrace;
    }

    private sealed class StoppedEngine : EngineClient
    {
        public override string? CliPath => null;

        public override bool IsRunning => false;

        public override bool Start() => false;
    }

    private sealed class NoDialogs : IDialogs
    {
        public Task<bool> ConfirmAsync(string title, string message, string yes) => Task.FromResult(false);

        public Task AlertAsync(string title, string message) => Task.CompletedTask;

        public string? PickFolder(string? initial) => null;

        public string? PickFile(string filter) => null;
    }
}
