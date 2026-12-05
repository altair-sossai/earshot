using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.App.Views;
using Earshot.Core.Configuration;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>
/// Every page and window is built and laid out with the app's real styles, in both themes and with other accents: a broken style or
/// binding target in the XAML only shows up at run time, so it fails here instead of in front of a user.
/// </summary>
public sealed class ViewsTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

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

        var settings = new SettingsService(new ConfigStore(Path.Combine(_temp.Path, "config.json")));
        settings.Load();
        settings.Edit(o => o.Output.TranscriptsDir = Path.Combine(_temp.Path, "transcripts"));
        var day = Directory.CreateDirectory(Path.Combine(_temp.Path, "transcripts", "2026-12-04")).FullName;
        File.WriteAllText(Path.Combine(day, "0900-teams-planning.md"), """
            ---
            app: teams
            title: "Planning"
            start: 2026-12-04T09:00:00-03:00
            end: 2026-12-04T09:30:00-03:00
            duration: 00:30:00
            generator: Earshot 0.1.27
            ---

            # Transcript

            **[00:00:01] Me:** Hello.

            """);
        File.WriteAllText(Path.Combine(day, "0900-teams-planning.summary.md"), "---\nsubject: Sprint planning\ntags: [Braskem, \"Progress Tracker\"]\npeople: [Ana, Bob]\nsummary: \"Planned the sprint.\"\n---\n# Planning\n");
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());

        // A binding to a property that does not exist only writes to the trace: here it fails the test.
        var bindingErrors = new BindingErrors();
        System.Diagnostics.PresentationTraceSources.Refresh();
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
        var notifier = new Notifier();
        var monitor = new StatusMonitor(new StoppedEngine(), poll: false);
        var dialogs = new NoDialogs();
        var preferences = new AppPreferences();

        // Both palettes, each with an accent of its own: every page, the window and the first-run window.
        foreach (var look in new[]
        {
            new AppPreferences { Theme = ThemeChoice.Dark, Accent = AccentChoice.Purple },
            new AppPreferences { Theme = ThemeChoice.Light, Accent = AccentChoice.Orange },
        })
        {
            ThemeService.Apply(application, look);
            var window = (System.Windows.Media.SolidColorBrush)application.Resources["E.Window"];
            Assert.Equal(look.Theme == ThemeChoice.Dark ? "#FF232325" : "#FFF4F5F7", window.Color.ToString());
            Assert.Single(application.Resources.MergedDictionaries, d => ThemeService.IsPalette(d.Source));

            var home = new HomeViewModel(settings, notifier, monitor, dialogs);
            Show(new HomeView { DataContext = home });
            var meetings = new MeetingsViewModel(settings);
            var loading = meetings.LoadAsync();
            while (!loading.IsCompleted)
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => Thread.Sleep(5), System.Windows.Threading.DispatcherPriority.Background);
            }

            var meeting = Assert.Single(meetings.Items);
            Assert.Equal("Sprint planning", meeting.Title); // the subject from the agent's summary
            Assert.Equal(["Braskem", "Progress Tracker"], meeting.Tags);
            Assert.Equal("Ana, Bob", meeting.PeopleText);
            Assert.Contains("teams: Planning", meeting.Detail, StringComparison.Ordinal);
            Show(new MeetingsView { DataContext = meetings });
            Show(new RecordingView { DataContext = new RecordingViewModel(settings, notifier, monitor.Engine) }, AssertEveryRowHasHelp);
            Show(new TranscriptionView { DataContext = new TranscriptionViewModel(settings, notifier) }, AssertEveryRowHasHelp);
            var people = new PeopleViewModel(settings, notifier, dialogs, new ModelsViewModel(settings, notifier));
            people.Load();
            Show(new PeopleView { DataContext = people }, AssertEveryRowHasHelp);
            Show(new ModelsView { DataContext = new ModelsViewModel(settings, notifier) }, AssertEveryRowHasHelp);
            Show(new AiView { DataContext = new AiViewModel(settings, notifier, new DetailsService()) }, AssertEveryRowHasHelp);
            // With an AI provider: its key and its models (a vault of the test's own, which stays empty).
            var vault = new Earshot.Core.Platform.ApiKeyVault("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);
            var withProvider = new AiViewModel(settings, notifier, new DetailsService(), vault) { Provider = "anthropic" };
            Show(new AiView { DataContext = withProvider }, AssertEveryRowHasHelp);
            withProvider.Provider = "local";
            Show(new FilesView { DataContext = new FilesViewModel(settings, notifier, dialogs) }, AssertEveryRowHasHelp);
            Show(new PreferencesView { DataContext = new PreferencesViewModel(settings, notifier, preferences) }, AssertEveryRowHasHelp);
            Show(new AboutView { DataContext = new AboutViewModel() });
            AssertSharedStyles();

            var main = new MainWindow { DataContext = new MainViewModel(settings, monitor, notifier, dialogs, preferences) };
            Layout(main);
            // Screen readers say each page by its title.
            var pages = Descendants<ListBox>(main).First(l => l.ItemsSource is IEnumerable<NavItem>);
            var spoken = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(pages).GetChildren().Select(c => c.GetName());
            Assert.Equal(((MainViewModel)main.DataContext).Pages.Select(p => p.Title), spoken);

            foreach (var page in ((MainViewModel)main.DataContext).Pages)
            {
                ((MainViewModel)main.DataContext).Selected = page;
                Layout(main);
            }

            main.Close();
            var setup = new SetupWindow { DataContext = new SetupViewModel(settings, new StoppedEngine(), dialogs) };
            Layout(setup);
            setup.Close();
        }

        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
        Assert.Empty(bindingErrors.Lines);
    });

    /// <summary>A busy ring shows only while something runs; an icon label shows its icon, then its text, and is not a Tab stop.</summary>
    private static void AssertSharedStyles()
    {
        var ring = new MahApps.Metro.Controls.ProgressRing { Style = (Style)Application.Current.FindResource("E.Busy"), IsActive = false };
        var label = new Earshot.App.Controls.IconLabel { Kind = MahApps.Metro.IconPacks.PackIconMaterialKind.Play, Text = "Start", IconSize = 13 };
        var window = new Window { Content = new StackPanel { Children = { ring, new Button { Content = label } } } };
        Layout(window);

        Assert.Equal(Visibility.Collapsed, ring.Visibility);
        ring.IsActive = true;
        Assert.Equal(Visibility.Visible, ring.Visibility);
        Assert.Same(Application.Current.FindResource("E.Accent"), ring.Foreground);
        ring.IsActive = false;
        Assert.Equal(Visibility.Collapsed, ring.Visibility);

        var icon = Descendants<MahApps.Metro.IconPacks.PackIconMaterial>(label).Single();
        Assert.Equal(MahApps.Metro.IconPacks.PackIconMaterialKind.Play, icon.Kind);
        Assert.Equal(13, icon.Width);
        Assert.Equal(13, icon.Height);
        Assert.Single(Descendants<TextBlock>(label), t => t.Text == "Start");
        Assert.False(label.Focusable);
        Assert.False(label.IsTabStop);
        window.Close();
    }

    /// <summary>The binding errors WPF reports while the pages are shown.</summary>
    private sealed class BindingErrors : System.Diagnostics.TraceListener
    {
        public List<string> Lines { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (message is not null)
            {
                Lines.Add(message);
            }
        }
    }

    /// <summary>Each row of a settings page shows a "?" with what the setting does, read by screen readers too.</summary>
    private static void AssertEveryRowHasHelp(Control view)
    {
        var rows = Descendants<Earshot.App.Controls.SettingRow>(view).ToList();
        Assert.NotEmpty(rows);
        foreach (var row in rows)
        {
            Assert.False(string.IsNullOrWhiteSpace(row.Info), row.Label);
            var help = Descendants<Earshot.App.Controls.HelpButton>(row).Single();
            Assert.Equal(Visibility.Visible, help.Visibility);
            Assert.Equal(row.Info, System.Windows.Automation.AutomationProperties.GetHelpText(help));
            Assert.Contains(row.Label, System.Windows.Automation.AutomationProperties.GetName(help), StringComparison.Ordinal);
            var tip = Assert.IsType<ToolTip>(help.ToolTip);
            Assert.NotNull(tip.Content);
            Assert.True(tip.StaysOpen); // WPF refuses a tooltip with StaysOpen = false when the mouse rests on it
        }

        // A click (or Enter) opens the help.
        var first = Descendants<Earshot.App.Controls.HelpButton>(rows[0]).Single();
        ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(first).GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Assert.True(((ToolTip)first.ToolTip).IsOpen);
        ((ToolTip)first.ToolTip).IsOpen = false;
    }

    /// <summary>Every button a person can reach has a name a screen reader can say (icon buttons included).</summary>
    private static void AssertEveryButtonHasAName(Control view)
    {
        foreach (var button in Descendants<System.Windows.Controls.Primitives.ButtonBase>(view))
        {
            if (button.Name.StartsWith("PART_", StringComparison.Ordinal) || !button.IsVisible || Ancestors(button).Any(a => a is System.Windows.Controls.Primitives.ScrollBar))
            {
                continue;
            }

            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(button);
            Assert.False(string.IsNullOrWhiteSpace(peer.GetName()), $"{view.GetType().Name}: a {button.GetType().Name} without a name ({button.Content})");
        }
    }

    /// <summary>Items of lists and drop-downs are said by what they show, not by their type ("AccentOption { Value = ... }").</summary>
    private static void AssertEveryItemHasAName(Control view)
    {
        foreach (var list in Descendants<System.Windows.Controls.Primitives.Selector>(view))
        {
            foreach (var item in list.Items.Cast<object>().Where(i => i is not string))
            {
                var name = item.ToString() ?? "";
                Assert.False(name.Length == 0 || name == item.GetType().FullName || name.StartsWith(item.GetType().Name + " {", StringComparison.Ordinal), $"{view.GetType().Name}: an item read as \"{name}\"");
            }
        }
    }

    private static IEnumerable<DependencyObject> Ancestors(DependencyObject child)
    {
        for (var parent = System.Windows.Media.VisualTreeHelper.GetParent(child); parent is not null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    private static void Show(Control view, Action<Control>? check = null)
    {
        var window = new Window { Content = view, Width = 900, Height = 700, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Left = -10000 };
        Layout(window);
        AssertEveryButtonHasAName(view);
        AssertEveryItemHasAName(view);
        check?.Invoke(view);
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
}
