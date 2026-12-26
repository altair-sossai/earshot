using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Earshot.App.Services;
using Earshot.App.Tests.Support;
using Earshot.App.ViewModels;
using Earshot.App.Views;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Tests.Support;

namespace Earshot.App.Tests;

/// <summary>
/// Every page and window is built and laid out with the app's real styles, in both themes and with other accents: a broken style or
/// binding target in the XAML only shows up at run time, so it fails here instead of in front of a user.
/// </summary>
[Collection("Language")]
public sealed class ViewsTests(WpfApp app) : IClassFixture<WpfApp>, IDisposable
{
    private readonly TempDirectory _temp = new();

    /// <summary>Both palettes, each with an accent of its own.</summary>
    public static TheoryData<ThemeChoice, AccentChoice> Looks => new()
    {
        { ThemeChoice.Dark, AccentChoice.Purple },
        { ThemeChoice.Light, AccentChoice.Orange },
    };

    public void Dispose() => _temp.Dispose();

    [Theory]
    [MemberData(nameof(Looks))]
    public void The_palette_follows_the_theme(ThemeChoice theme, AccentChoice accent) => InLook(theme, accent, application =>
    {
        var window = (System.Windows.Media.SolidColorBrush)application.Resources["E.Window"];
        Assert.Equal(theme == ThemeChoice.Dark ? "#FF232325" : "#FFF4F5F7", window.Color.ToString());
        Assert.Single(application.Resources.MergedDictionaries, d => ThemeService.IsPalette(d.Source));
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public void Every_page_loads(ThemeChoice theme, AccentChoice accent) => InLook(theme, accent, _ =>
    {
        var settings = Settings();
        var notifier = new Notifier();
        var monitor = new StatusMonitor(new StoppedEngine(), poll: false);
        var dialogs = new NoDialogs();

        Show(new HomeView { DataContext = new HomeViewModel(settings, notifier, monitor, dialogs) });
        Show(new MeetingsView { DataContext = LoadedMeetings(settings) });
        Show(new RecordingView { DataContext = new RecordingViewModel(settings, notifier, monitor.Engine) }, AssertEveryRowHasHelp);
        Show(new AppsView { DataContext = new AppsViewModel(settings, notifier, monitor) }, AssertEveryRowHasHelp);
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
        var tasks = new TasksViewModel(settings, notifier, monitor) { IsInstalled = _ => true };
        tasks.Refresh();
        Show(new TasksView { DataContext = tasks });
        Show(new TaskSettingsView { DataContext = new TaskSettingsViewModel(settings, notifier, monitor, dialogs) { IsInstalled = _ => true } }, AssertEveryRowHasHelp);
        Show(new FilesView { DataContext = new FilesViewModel(settings, notifier, dialogs) }, AssertEveryRowHasHelp);
        Show(new PreferencesView { DataContext = new PreferencesViewModel(settings, notifier, new AppPreferences()) }, AssertEveryRowHasHelp);
        Show(new AboutView { DataContext = new AboutViewModel() });
    });

    [Fact]
    public void A_meeting_shows_what_the_agent_summary_says() => InLook(ThemeChoice.Dark, AccentChoice.Purple, _ =>
    {
        var meeting = Assert.Single(LoadedMeetings(Settings()).Items);

        Assert.Equal("Sprint planning", meeting.Title); // the subject from the agent's summary
        Assert.Equal(["Braskem", "Progress Tracker"], meeting.Tags);
        Assert.Equal("Ana, Bob", meeting.PeopleText);
        Assert.Contains("Microsoft Teams: Planning", meeting.Detail, StringComparison.Ordinal);
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public void The_shared_styles_work(ThemeChoice theme, AccentChoice accent) => InLook(theme, accent, _ => AssertSharedStyles());

    [Theory]
    [MemberData(nameof(Looks))]
    public void The_main_window_shows_every_page_and_says_its_title(ThemeChoice theme, AccentChoice accent) => InLook(theme, accent, _ =>
    {
        var monitor = new StatusMonitor(new StoppedEngine(), poll: false);
        var main = new MainWindow { DataContext = new MainViewModel(Settings(), monitor, new Notifier(), new NoDialogs(), new AppPreferences()) };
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
    });

    [Theory]
    [InlineData("99.0.0", true)]
    [InlineData("0.0.1", false)] // this window is already newer than what the recorder found
    [InlineData(null, false)]
    public void A_version_found_by_the_recorder_is_offered_in_a_banner(string? found, bool offered) => InLook(ThemeChoice.Light, AccentChoice.Blue, _ =>
    {
        var engine = new PublishingEngine
        {
            Published = new StatusSnapshot(
                AppInfo.Version, 1, DateTimeOffset.Now, EngineState.Listening, TriggerMode.MicActivity, null, 0, 0, 0, 0, null, 0, null, null,
                "base", "pt", "C:\\t", [], AvailableUpdate: found),
        };
        var monitor = new StatusMonitor(engine, poll: false);
        var model = new MainViewModel(Settings(), monitor, new Notifier(), new NoDialogs(), new AppPreferences());
        var window = new MainWindow { DataContext = model };
        monitor.Refresh();
        Layout(window);

        var button = Descendants<Button>(window).Single(b => Equals(b.Content, Earshot.App.Localization.Loc.T("banner.update.button")));
        var banner = Descendants<Border>(window).Single(b => b.Child is DockPanel panel && panel.Children.Contains(button));
        Assert.Equal(offered ? Visibility.Visible : Visibility.Collapsed, banner.Visibility);
        Assert.Same(model.CheckUpdatesCommand, button.Command);
        Assert.Equal(offered, model.UpdateAvailableText.Contains("99.0.0", StringComparison.Ordinal));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Looks))]
    public void The_first_run_window_loads(ThemeChoice theme, AccentChoice accent) => InLook(theme, accent, _ =>
    {
        var setup = new SetupViewModel(Settings(), new StoppedEngine(), new NoDialogs())
        {
            Download = (_, _, _) => Task.CompletedTask,
            Connector = new Earshot.Core.Agents.AgentConnector(_temp.Path, isolated: true),
            SavePreferences = _ => { },
        };
        var window = new SetupWindow { DataContext = setup };
        Layout(window);
        AssertEveryRowHasHelp(window);
        for (var step = 0; step <= 2; step++)
        {
            setup.Step = step;
            Layout(window);
            AssertEveryButtonHasAName(window);
            Assert.Equal(step, Descendants<StackPanel>(window).Where(p => p.Style?.BasedOn is { } style && style == ((FrameworkElement)window.Content).Resources["Step"]).ToList().FindIndex(p => p.Visibility == Visibility.Visible));
        }

        window.Close();
    });

    [Fact]
    public void The_first_run_window_changes_its_language_at_once() => InLook(ThemeChoice.Light, AccentChoice.Blue, _ =>
    {
        var before = Earshot.App.Localization.Loc.Language;
        try
        {
            Earshot.App.Localization.Loc.Language = Earshot.App.Localization.AppLanguage.English;
            var setup = new SetupViewModel(Settings(), new StoppedEngine(), new NoDialogs())
            {
                Connector = new Earshot.Core.Agents.AgentConnector(_temp.Path, isolated: true),
                SavePreferences = _ => { },
            };
            var window = new SetupWindow { DataContext = setup };
            Layout(window);
            var boxes = Descendants<ComboBox>(window).ToList();
            Assert.Contains("Language of the app", Descendants<TextBlock>(window).Select(t => t.Text));

            boxes[0].SelectedValue = Earshot.App.Localization.LanguageChoice.Portuguese; // what a click in the list does
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Layout(window);

            Assert.Equal("Configurar o Earshot", window.Title);
            Assert.Contains("Idioma do aplicativo", Descendants<TextBlock>(window).Select(t => t.Text));
            boxes = Descendants<ComboBox>(window).ToList();
            Assert.Equal(Earshot.App.Localization.LanguageChoice.Portuguese, boxes[0].SelectedValue);
            Assert.Equal("pt", boxes[1].SelectedValue);
            Assert.Equal("pt", setup.Language);
            window.Close();
        }
        finally
        {
            Earshot.App.Localization.Loc.Language = before;
        }
    });

    /// <summary>
    /// Runs <paramref name="test"/> on the app's UI thread with <paramref name="theme"/> and <paramref name="accent"/> applied.
    /// A binding to a property that does not exist only writes to the trace: here it fails the test.
    /// </summary>
    private void InLook(ThemeChoice theme, AccentChoice accent, Action<Application> test) => app.Run(application =>
    {
        var bindingErrors = new BindingErrors();
        System.Diagnostics.PresentationTraceSources.Refresh();
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
        try
        {
            ThemeService.Apply(application, new AppPreferences { Theme = theme, Accent = accent });
            test(application);
        }
        finally
        {
            System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
        }

        Assert.Empty(bindingErrors.Lines);
    });

    /// <summary>Settings of the test's own, with one meeting (and the summary an agent wrote of it) in its transcripts folder.</summary>
    private SettingsService Settings()
    {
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
        return settings;
    }

    /// <summary>The Meetings page with its list loaded (the UI thread keeps running while it loads).</summary>
    private static MeetingsViewModel LoadedMeetings(SettingsService settings)
    {
        var meetings = new MeetingsViewModel(settings);
        var loading = meetings.LoadAsync();
        while (!loading.IsCompleted)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => Thread.Sleep(5), DispatcherPriority.Background);
        }

        loading.GetAwaiter().GetResult();
        return meetings;
    }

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

        // Screen readers hear each setting's name: the row's, and the control's when it has no text of its own.
        var combo = new ComboBox();
        var change = new Button { Content = "Change…" };
        var rows = new StackPanel
        {
            Children =
            {
                new Earshot.App.Controls.SettingRow { Label = "Meeting language", Info = "The language spoken.", Content = combo },
                new Earshot.App.Controls.SettingRow { Label = "Transcripts folder", Content = change },
            },
        };
        var rowsWindow = new Window { Content = rows };
        Layout(rowsWindow);
        var row = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(rows.Children[0]);
        Assert.Equal("Meeting language", row.GetName());
        Assert.Equal("The language spoken.", row.GetHelpText());
        Assert.Equal("Meeting language", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(combo).GetName());
        Assert.Equal("Transcripts folder", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(rows.Children[1]).GetName());
        Assert.Equal("Change…", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(change).GetName());
        ((Earshot.App.Controls.SettingRow)rows.Children[0]).Label = "Idioma da reunião"; // the app's language changed
        Assert.Equal("Idioma da reunião", System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(combo).GetName());
        rowsWindow.Close();

        // No style draws the system's dotted focus rectangle, so each one shows keyboard focus itself.
        foreach (var key in new[] { "E.Button", "E.AccentButton", "E.Tag", "E.IconButton", "E.LinkButton" })
        {
            var template = (ControlTemplate)((Style)Application.Current.FindResource(key)).Setters.OfType<Setter>().Single(s => s.Property == Control.TemplateProperty).Value;
            Assert.True(template.Triggers.OfType<Trigger>().Any(t => t.Property == UIElement.IsKeyboardFocusedProperty && t.Setters.Count > 0), $"{key} shows no keyboard focus");
        }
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
}
