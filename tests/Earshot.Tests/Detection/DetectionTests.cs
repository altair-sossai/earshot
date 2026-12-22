using Earshot.Core.Detection;
using Earshot.Tests.Support;

namespace Earshot.Tests.Detection;

public class MicUsageTests
{
    [Theory]
    [InlineData("MSTeams_8wekyb3d8bbwe", true, "MSTeams")]
    [InlineData("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", true, "WhatsAppDesktop")]
    [InlineData("C:#Program Files#Google#Chrome#Application#chrome.exe", false, "chrome")]
    [InlineData("C:#Program Files#Zoom#Zoom.exe", false, "Zoom")]
    public void Derives_friendly_names(string key, bool packaged, string expected) =>
        Assert.Equal(expected, MicUsage.FromRegistryKey(key, packaged).AppName);

    [Fact]
    public void Non_packaged_keys_map_to_executable_paths()
    {
        var usage = MicUsage.FromRegistryKey("C:#Apps#tool.exe", isPackaged: false);
        Assert.Equal(@"C:\Apps\tool.exe", usage.ExecutablePath);
        Assert.Null(MicUsage.FromRegistryKey("MSTeams_x", isPackaged: true).ExecutablePath);
    }

    [Theory]
    [InlineData(100L, 0L, true)]
    [InlineData(100L, 200L, false)]
    [InlineData(null, 0L, false)]
    [InlineData(0L, 0L, false)]
    public void In_use_only_when_started_and_not_stopped(long? start, long? stop, bool expected) =>
        Assert.Equal(expected, RegistryMicUsageSource.IsInUse(start, stop));
}

public class MicUsageSourceTests
{
    [Fact]
    public void Composite_merges_sources_without_duplicates()
    {
        var chrome = MicUsage.FromRegistryKey("C:#a#chrome.exe", false);
        var chromeAgain = MicUsage.FromRegistryKey("D:#b#Chrome.exe", false);
        var teams = MicUsage.FromRegistryKey("MSTeams_x", true);

        var active = new CompositeMicUsageSource(new FakeMicSource { Active = [chrome] }, new FakeMicSource { Active = [chromeAgain, teams] }).GetActive();

        Assert.Equal(2, active.Count);
        Assert.Contains(active, u => u.AppName == "MSTeams");
    }

    [Fact]
    public void Describes_a_running_process_by_its_executable()
    {
        var usage = AudioSessionMicUsageSource.Describe(Environment.ProcessId);
        Assert.NotNull(usage);
        Assert.Equal(Path.GetFileNameWithoutExtension(Environment.ProcessPath), usage.AppName, ignoreCase: true);
        Assert.Equal(Environment.ProcessPath, usage.ExecutablePath, ignoreCase: true);
    }

    [Fact]
    public void Unknown_process_ids_are_skipped() => Assert.Null(AudioSessionMicUsageSource.Describe(int.MaxValue));

    [Fact]
    public void Outputs_are_matched_to_the_capturing_app_by_executable()
    {
        var teams = MicUsage.FromExecutablePath(@"C:\Apps\Teams\ms-teams.exe") with { DeviceId = "{headset-mic}" };
        var zoom = MicUsage.FromExecutablePath(@"C:\Apps\Zoom\Zoom.exe");
        var player = MicUsage.FromExecutablePath(@"C:\Apps\Music\player.exe");
        var described = new Dictionary<int, MicUsage>
        {
            [20] = teams, // another WebView2 process of Teams: plays where the capturing one does not
            [30] = player,
        };
        var describes = 0;

        var active = AudioSessionMicUsageSource.WithOutputs(
            new Dictionary<int, MicUsage> { [10] = teams, [11] = zoom },
            [
                new(20, "{headphones}", Sounding: false), new(30, "{speakers}", Sounding: true), new(10, "{headphones}", Sounding: true),
                new(20, "{HEADPHONES}", Sounding: true), new(20, "{monitor}", Sounding: false), new(40, "{speakers}", Sounding: true),
            ],
            processId => { describes++; return described.GetValueOrDefault(processId); });

        var teamsNow = Assert.Single(active, u => u.AppName == "ms-teams");
        Assert.Equal(["{headphones}", "{monitor}"], teamsNow.OutputDeviceIds);
        Assert.Equal(["{headphones}"], teamsNow.SoundingOutputDeviceIds);
        Assert.Equal("{headset-mic}", teamsNow.DeviceId);
        Assert.Empty(Assert.Single(active, u => u.AppName == "Zoom").OutputDeviceIds);

        // A capturing process is not described again, and each other process only once.
        Assert.Equal(3, describes);
    }

    [Fact]
    public void Finds_the_parent_process()
    {
        var parent = AudioSessionMicUsageSource.GetParentProcessId(Environment.ProcessId);
        Assert.NotNull(parent);
        Assert.True(parent > 0);
        Assert.NotEqual(Environment.ProcessId, parent);
    }

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\131.0\msedgewebview2.exe", true)]
    [InlineData(@"C:\Program Files\WindowsApps\WhatsApp\WhatsApp.Root.exe", false)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", false)]
    public void Recognizes_generic_webview_hosts(string path, bool expected) =>
        Assert.Equal(expected, AudioSessionMicUsageSource.IsGenericHost(path));

    [Fact]
    public void A_child_process_leads_back_to_its_parent()
    {
        Assert.Null(AudioSessionMicUsageSource.GetParentProcessId(int.MaxValue));
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            Assert.Equal(Environment.ProcessId, AudioSessionMicUsageSource.GetParentProcessId(child.Id));
            Assert.Equal(Environment.ProcessPath, AudioSessionMicUsageSource.FindOwnerApp(child.Id), ignoreCase: true); // the first parent that is not a generic host
        }
        finally
        {
            child.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public void A_desktop_app_is_known_by_its_executable_path()
    {
        var usage = MicUsage.FromExecutablePath(@"C:\Program Files\Google\Chrome\Application\chrome.exe");

        Assert.Equal(MicUsage.FromRegistryKey("C:#Program Files#Google#Chrome#Application#chrome.exe", isPackaged: false), usage);
        Assert.Equal("chrome", usage.AppName);
        Assert.Equal(@"C:\Program Files\Google\Chrome\Application\chrome.exe", usage.ExecutablePath);
    }

    [Fact]
    public void Resolves_executable_path_with_limited_access()
    {
        Assert.Equal(Environment.ProcessPath, AudioSessionMicUsageSource.GetExecutablePath(Environment.ProcessId), ignoreCase: true);
        Assert.Null(AudioSessionMicUsageSource.GetExecutablePath(int.MaxValue));
    }

    [Fact]
    public void Audio_session_enumeration_does_not_throw() =>
        Assert.NotNull(new AudioSessionMicUsageSource().GetActive());
}

public class MicActivityTrackerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly MicUsage Chrome = MicUsage.FromRegistryKey("C:#Program Files#Google#Chrome#Application#chrome.exe", false);
    private static readonly MicUsage Teams = MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true);
    private static readonly MicUsage Handy = MicUsage.FromRegistryKey("C:#Users#someone#AppData#Local#Handy#handy.exe", false);

    private static MicActivityTracker Create(TimeSpan? grace = null, string[]? only = null, string? own = null) =>
        new(["handy", "earshot"], only ?? [], grace ?? TimeSpan.FromSeconds(20), own);

    [Fact]
    public void Ignoring_an_app_by_one_of_its_names_ignores_the_others()
    {
        // Windows reports the new Teams twice: by its process (ms-teams) and by its package (MSTeams).
        var process = MicUsage.FromExecutablePath(@"C:\Program Files\WindowsApps\MSTeams_25.1.0.0_x64__8wekyb3d8bbwe\ms-teams.exe");
        var tracker = new MicActivityTracker(["ms-teams"], [], TimeSpan.FromSeconds(20), ownExecutable: null);

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [process, Teams]));
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0, [process, Teams, Chrome]));
        Assert.Equal("chrome", tracker.CurrentApp);
    }

    [Theory]
    [InlineData("ms-teams", "Microsoft Teams")]
    [InlineData("MSTeams", "Microsoft Teams")]
    [InlineData("chrome", "Google Chrome")]
    [InlineData("msedge", "Microsoft Edge")]
    [InlineData("WhatsAppDesktop", "WhatsApp")]
    [InlineData("WhatsApp.Root", "WhatsApp")]
    [InlineData("ZOOM", "Zoom")]
    [InlineData("some-new-app", "some-new-app")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Shows_the_name_people_know_an_app_by(string? app, string shown) =>
        Assert.Equal(shown, AppNames.Display(app));

    [Theory]
    [InlineData("ms-teams", "Work calls")] // the user's name wins over the known one
    [InlineData("MS-Teams", "Work calls")]
    [InlineData("some-new-app", "New app")]
    [InlineData("chrome", "Google Chrome")] // a blank name is no name
    [InlineData("Zoom", "Zoom")]
    [InlineData(null, "")]
    public void Shows_the_name_the_user_gave_an_app(string? app, string shown)
    {
        var chosen = new Dictionary<string, string>
        {
            ["ms-teams"] = "Work calls",
            ["some-new-app"] = "New app",
            ["chrome"] = " ",
        };

        Assert.Equal(shown, AppNames.Display(app, chosen));
    }

    [Fact]
    public void Starts_when_an_app_uses_the_mic_and_ends_after_the_grace_period()
    {
        var tracker = Create();

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, []));
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0.AddSeconds(2), [Chrome]));
        Assert.Equal("chrome", tracker.CurrentApp);
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(4), [Chrome]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(10), []));
        Assert.Equal(MicActivityEvent.Ended, tracker.Update(T0.AddSeconds(24), []));
        Assert.False(tracker.IsActive);
    }

    [Fact]
    public void Ending_reports_when_the_mic_was_released_not_when_the_grace_period_ran_out()
    {
        var tracker = Create();

        tracker.Update(T0, [Teams]);
        tracker.Update(T0.AddSeconds(30), [Teams]);
        Assert.Null(tracker.ReleasedAt);
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(32), []));
        Assert.Null(tracker.ReleasedAt);

        Assert.Equal(MicActivityEvent.Ended, tracker.Update(T0.AddSeconds(52), []));
        Assert.Equal(T0.AddSeconds(30), tracker.ReleasedAt);

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(54), []));
        Assert.Null(tracker.ReleasedAt); // only with the Ended event
    }

    [Fact]
    public void Short_mic_drops_do_not_split_the_session()
    {
        var tracker = Create();
        tracker.Update(T0, [Teams]);
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(15), []));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(16), [Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(30), []));
        Assert.True(tracker.IsActive);
    }

    [Fact]
    public void Ignored_apps_never_start_a_session()
    {
        var tracker = Create();
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [Handy]));
        Assert.False(tracker.IsActive);
    }

    [Fact]
    public void Own_process_is_ignored()
    {
        var self = MicUsage.FromRegistryKey("D:#Tools#recorder.exe", false);
        var tracker = Create(own: @"D:\Tools\recorder.exe");
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [self]));
    }

    [Fact]
    public void Only_apps_filter_restricts_triggers()
    {
        var tracker = Create(only: ["teams"]);
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [Chrome]));
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0.AddSeconds(2), [Chrome, Teams]));
        Assert.Equal("MSTeams", tracker.CurrentApp);
    }

    [Fact]
    public void Remembers_the_device_of_the_triggering_app()
    {
        var tracker = Create();
        tracker.Update(T0, [Handy with { DeviceId = "{dictation}" }, Chrome with { DeviceId = "{usb-headset}" }]);
        Assert.Equal("{usb-headset}", tracker.CurrentDeviceId);
        tracker.Update(T0.AddMinutes(1), []);
        Assert.Null(tracker.CurrentDeviceId);
    }

    [Fact]
    public void Follows_the_triggering_app_to_another_microphone()
    {
        var tracker = Create();
        tracker.Update(T0, [Teams with { DeviceId = "{laptop-mic}" }]);

        // Another app opening a different microphone does not move the meeting.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(2), [Teams with { DeviceId = "{laptop-mic}" }, Chrome with { DeviceId = "{usb}" }]));
        Assert.Equal("{laptop-mic}", tracker.CurrentDeviceId);

        // The user picks the headset in Teams: same meeting, new microphone.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(4), [Teams with { DeviceId = "{headset}" }]));
        Assert.Equal("{headset}", tracker.CurrentDeviceId);

        // A source that does not know the device (registry) keeps the last known one.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(6), [Teams]));
        Assert.Equal("{headset}", tracker.CurrentDeviceId);
    }

    [Fact]
    public void Remembers_the_output_of_the_triggering_app()
    {
        var tracker = Create();
        tracker.Update(T0, [Handy with { OutputDeviceIds = ["{speakers}"] }, Chrome with { OutputDeviceIds = ["{headphones}"] }]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);
        tracker.Update(T0.AddMinutes(1), []);
        Assert.Null(tracker.CurrentOutputDeviceId);
    }

    [Fact]
    public void Follows_the_triggering_app_to_another_output()
    {
        var tracker = Create();
        tracker.Update(T0, [Teams with { OutputDeviceIds = ["{speakers}"] }]);
        Assert.Equal("{speakers}", tracker.CurrentOutputDeviceId);

        // Another app playing elsewhere does not move the meeting.
        tracker.Update(T0.AddSeconds(2), [Teams with { OutputDeviceIds = ["{speakers}"] }, Chrome with { OutputDeviceIds = ["{headphones}"] }]);
        Assert.Equal("{speakers}", tracker.CurrentOutputDeviceId);

        // Playing on two outputs for a moment (a ringtone): the current one stays.
        tracker.Update(T0.AddSeconds(4), [Teams with { OutputDeviceIds = ["{headphones}", "{speakers}"] }]);
        Assert.Equal("{speakers}", tracker.CurrentOutputDeviceId);

        // The user picks the headphones in Teams: same meeting, new output.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(6), [Teams with { OutputDeviceIds = ["{headphones}"] }]));
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);

        // The app plays nowhere for a moment: the last output is kept.
        tracker.Update(T0.AddSeconds(8), [Teams]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);
    }

    [Fact]
    public void Playing_on_two_outputs_the_one_with_sound_is_chosen()
    {
        var tracker = Create();

        // Teams plays on the speakers (notifications) and on the headset (the call), and no one speaks yet:
        // no choice, so the Windows default is recorded meanwhile.
        tracker.Update(T0, [Teams with { OutputDeviceIds = ["{speakers}", "{headphones}"] }]);
        Assert.Null(tracker.CurrentOutputDeviceId);

        // Someone speaks: the call is on the headset.
        tracker.Update(T0.AddSeconds(1), [Teams with { OutputDeviceIds = ["{speakers}", "{headphones}"], SoundingOutputDeviceIds = ["{headphones}"] }]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);
    }

    [Fact]
    public void A_short_sound_on_another_output_does_not_move_the_recording()
    {
        var tracker = Create();
        var both = Teams with { OutputDeviceIds = ["{speakers}", "{headphones}"] };
        tracker.Update(T0, [both with { SoundingOutputDeviceIds = ["{headphones}"] }]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);

        // A notification on the speakers in a quiet moment of the call, then the call again.
        tracker.Update(T0.AddSeconds(1), [both with { SoundingOutputDeviceIds = ["{speakers}"] }]);
        tracker.Update(T0.AddSeconds(3), [both with { SoundingOutputDeviceIds = ["{speakers}"] }]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);
        tracker.Update(T0.AddSeconds(4), [both with { SoundingOutputDeviceIds = ["{headphones}"] }]);

        // Sound only on the speakers for a while: the call went there.
        var since = T0.AddSeconds(5);
        tracker.Update(since, [both with { SoundingOutputDeviceIds = ["{speakers}"] }]);
        tracker.Update(since + MicActivityTracker.OutputSettle - TimeSpan.FromSeconds(1), [both with { SoundingOutputDeviceIds = ["{speakers}"] }]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);
        tracker.Update(since + MicActivityTracker.OutputSettle, [both with { SoundingOutputDeviceIds = ["{speakers}"] }]);
        Assert.Equal("{speakers}", tracker.CurrentOutputDeviceId);
    }

    [Fact]
    public void Leaving_the_recorded_output_moves_at_once()
    {
        var tracker = Create();
        tracker.Update(T0, [Teams with { OutputDeviceIds = ["{speakers}"] }]);

        // The user picks the headset in Teams: it closes the speakers right away.
        tracker.Update(T0.AddSeconds(1), [Teams with { OutputDeviceIds = ["{headphones}"] }]);
        Assert.Equal("{headphones}", tracker.CurrentOutputDeviceId);
    }

    [Fact]
    public void Zero_grace_ends_immediately()
    {
        var tracker = Create(grace: TimeSpan.Zero);
        tracker.Update(T0, [Chrome]);
        Assert.Equal(MicActivityEvent.Ended, tracker.Update(T0.AddSeconds(1), []));
    }

    [Fact]
    public void Start_delay_waits_until_the_mic_has_been_held_long_enough()
    {
        var tracker = new MicActivityTracker([], [], TimeSpan.FromSeconds(20), null, TimeSpan.FromSeconds(6));

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(4), [Teams]));
        Assert.False(tracker.IsActive);
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0.AddSeconds(6), [Teams]));
        Assert.True(tracker.IsActive);
        Assert.Equal("MSTeams", tracker.CurrentApp);
    }

    [Fact]
    public void A_start_delay_set_while_running_applies_to_the_next_session()
    {
        var tracker = new MicActivityTracker([], [], TimeSpan.FromSeconds(20), null);
        tracker.Configure([], [], TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(6));

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [Teams]));
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0.AddSeconds(6), [Teams]));
    }

    [Fact]
    public void A_mic_test_shorter_than_the_start_delay_never_starts_a_session()
    {
        var tracker = new MicActivityTracker([], [], TimeSpan.FromSeconds(20), null, TimeSpan.FromSeconds(6));

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0, [Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(4), []));

        // The delay counts again from the next time the mic is used.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(8), [Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(12), [Teams]));
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0.AddSeconds(14), [Teams]));
    }

    [Fact]
    public void Steam_in_the_ignore_list_does_not_hide_teams()
    {
        var newTeams = MicUsage.FromRegistryKey(@"C:#Program Files#WindowsApps#MSTeams_26304.1210.5430.7982_x64__8wekyb3d8bbwe#ms-teams.exe", false);
        var game = MicUsage.FromRegistryKey(@"E:#Steam#steamapps#common#Left 4 Dead 2#left4dead2.exe", false);
        var steamHelper = MicUsage.FromRegistryKey(@"C:#Program Files (x86)#Steam#bin#cef#cef.win64#steamwebhelper.exe", false);
        var tracker = new MicActivityTracker(["steam", "whatsapp"], [], TimeSpan.FromSeconds(20), null);

        Assert.True(tracker.IsRelevant(newTeams));
        Assert.True(tracker.IsRelevant(Teams));
        Assert.False(tracker.IsRelevant(game));
        Assert.False(tracker.IsRelevant(steamHelper));
        Assert.False(tracker.IsRelevant(MicUsage.FromRegistryKey("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", true)));
    }

    [Theory]
    [InlineData("MSTeams", "teams", true)]
    [InlineData("MSTeams", "steam", false)]
    [InlineData("ms-teams", "teams", true)]
    [InlineData("WindowsSoundRecorder", "SoundRecorder", true)]
    [InlineData("WindowsSoundRecorder", "Windows", true)]
    [InlineData("steamwebhelper", "steam", true)]
    [InlineData("left4dead2", "dead", true)]
    [InlineData("Discord", "cord", false)]
    [InlineData("zoom", "ZOOM", true)]
    public void Patterns_match_at_the_start_of_a_word(string text, string pattern, bool expected) =>
        Assert.Equal(expected, MicActivityTracker.ContainsWord(text, pattern));

    [Fact]
    public void Leaving_one_meeting_and_joining_another_starts_a_new_session()
    {
        var tracker = Create();
        Assert.Equal(MicActivityEvent.Started, tracker.Update(T0, [Chrome]));

        // Teams opens the mic (pre-join) while the browser meeting is still on: same session.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(2), [Chrome, Teams]));
        Assert.Equal("chrome", tracker.CurrentApp);

        // The browser lets go; within the grace period it could still be a mic drop.
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(4), [Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(20), [Teams]));

        Assert.Equal(MicActivityEvent.Switched, tracker.Update(T0.AddSeconds(22), [Teams with { DeviceId = "{headset}" }]));
        Assert.Equal("MSTeams", tracker.CurrentApp);
        Assert.Equal("{headset}", tracker.CurrentDeviceId);
        Assert.True(tracker.IsActive);

        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(24), [Teams]));
        Assert.Equal(MicActivityEvent.Ended, tracker.Update(T0.AddSeconds(50), []));
    }

    [Fact]
    public void A_short_drop_of_the_meeting_app_while_another_app_uses_the_mic_does_not_switch()
    {
        var tracker = Create();
        tracker.Update(T0, [Chrome, Teams]);
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(10), [Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(15), [Chrome, Teams]));
        Assert.Equal(MicActivityEvent.None, tracker.Update(T0.AddSeconds(30), [Teams]));
        Assert.Equal("chrome", tracker.CurrentApp);
    }
}

public class MeetingTitleTests
{
    [Theory]
    [InlineData("ms-teams", "Sprint Review | Microsoft Teams", "Sprint Review")]
    [InlineData("ms-teams", "(2) Daily do time | Microsoft Teams", "Daily do time")]
    [InlineData("ms-teams", "Chat | Microsoft Teams", null)]
    [InlineData("ms-teams", "Chat | Ana Silva | Microsoft Teams", null)]
    [InlineData("ms-teams", "Activity | Microsoft Teams", null)]
    [InlineData("ms-teams", "Meeting compact view | Sprint Review | Microsoft Teams", "Sprint Review")]
    [InlineData("ms-teams", "Calendar | Calendar | Microsoft Teams", null)]
    [InlineData("ms-teams", "Microsoft Teams", null)]
    [InlineData("chrome", "Meet - Planejamento Q1 - Google Chrome", "Planejamento Q1")]
    [InlineData("chrome", "Meet – abc-defg-hij - Google Chrome", null)]
    [InlineData("chrome", "Inbox (3) - Gmail - Google Chrome", null)]
    [InlineData("msedge", "Meet - Revisão do contrato and 2 other pages - Microsoft\u200B Edge", "Revisão do contrato")]
    [InlineData("chrome", "Kickoff do projeto | Microsoft Teams - Google Chrome", "Kickoff do projeto")]
    [InlineData("Zoom", "Zoom Meeting", null)]
    [InlineData("Zoom", "Zoom Workplace", null)]
    [InlineData("slack", "", null)]
    public void Reads_the_meeting_name_from_a_window_title(string app, string window, string? expected) =>
        Assert.Equal(expected, MeetingTitle.FromWindowTitle(app, window));

    [Theory]
    [InlineData("Reunião de Alinhamento: Q1", "reuniao-de-alinhamento-q1")]
    [InlineData("  Sprint   Review  ", "sprint-review")]
    [InlineData("???", "")]
    [InlineData(null, "")]
    public void Slugs_are_safe_file_names(string? title, string expected) => Assert.Equal(expected, MeetingTitle.Slug(title));

    [Theory]
    [InlineData("Reunião: Sprint Review - Q1", "Reunião: Sprint Review - Q1")]
    [InlineData("Daily & calc", "Daily calc")]
    [InlineData("Daily\" & calc & rem \"", "Daily calc rem")]
    [InlineData("a|b<c>d^e%PATH%!f!(g)\r\nh", "a b c d e PATH f g h")]
    [InlineData("&&", "")]
    [InlineData(null, null)]
    public void Titles_for_a_command_line_carry_nothing_cmd_acts_on(string? title, string? expected) =>
        Assert.Equal(expected, MeetingTitle.ForCommandLine(title));

    [Fact]
    public void Long_titles_are_cut_at_a_word()
    {
        var slug = MeetingTitle.Slug("Alinhamento semanal da integracao com o sistema de pagamentos e estornos do cliente");
        Assert.True(slug.Length <= 50, slug);
        Assert.False(slug.EndsWith('-'));
    }

    [Fact]
    public void The_most_seen_name_wins() =>
        Assert.Equal("Sprint Review", MeetingTitle.MostSeen(["Chat geral", "Sprint Review", "sprint review", "Chat geral", "Sprint Review"]));

    [Fact]
    public void Windows_belong_to_the_app_by_executable()
    {
        var chrome = MicUsage.FromRegistryKey(@"C:#Program Files#Google#Chrome#Application#chrome.exe", false);
        Assert.True(WindowTitleSource.Belongs(chrome, @"c:\program files\google\chrome\application\chrome.exe"));
        Assert.False(WindowTitleSource.Belongs(chrome, @"C:\Windows\explorer.exe"));
        var packaged = MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true);
        Assert.True(WindowTitleSource.Belongs(packaged, @"C:\Program Files\WindowsApps\MSTeams_1\MSTeams.exe"));
    }
}
