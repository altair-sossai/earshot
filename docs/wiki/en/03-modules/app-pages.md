# App pages

[← App shell and services](app-shell-and-services.md) · [Modules](README.md) · [Home](../README.md) · Next: [Agent skill →](agent-skill.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folders: [`src/Earshot.App/ViewModels/`](../../../../src/Earshot.App/ViewModels/) and
[`src/Earshot.App/Views/`](../../../../src/Earshot.App/Views/)

```
src/Earshot.App/
├── ViewModels/
│   ├── Common.cs               ← Choice<T>, EngineKind, StatusMonitor (polls status.json), Notifier (toast + restart banner), IPageShown, SettingsPage
│   ├── MainViewModel.cs        ← NavItem, MainViewModel: sidebar, current page, footer, banners, updates, reopen
│   ├── SetupViewModel.cs       ← AssistantChoice, SetupViewModel: first run in three steps, with the download behind them; starts the recorder
│   ├── HomeViewModel.cs        ← QueueItem, HomeViewModel: what Earshot does now, queue, failures, recent meetings
│   ├── MeetingsViewModel.cs    ← FoundLine, MeetingItem, MeetingsViewModel: list and search of past meetings
│   ├── RecordingViewModel.cs   ← start with Windows, trigger, timings, microphone, other people's output, screenshots
│   ├── AppsViewModel.cs        ← the apps of the meetings: the name each one is shown by, recorded or ignored; AppRow.cs is one line
│   ├── TranscriptionViewModel.cs ← transcribe or not, language, live, vocabulary, prompt, VAD, filters
│   ├── DownloadableModel.cs    ← base class of a model row: downloaded / in use / downloading, Download and Use
│   ├── ModelsViewModel.cs      ← ModelItem, ModelsViewModel: Whisper models, GPU/CUDA, speaker models, missing downloads
│   ├── PeopleViewModel.cs      ← diarization settings and names in the text; hosts VoicesViewModel
│   ├── VoicesViewModel.cs      ← VoiceItem, VoicesViewModel: known voices, teach from a meeting or a file, remove
│   ├── AiViewModel.cs          ← LanguageModelItem, ProviderChoice, ApiModelChoice, AiState, KeyCheck, AiViewModel
│   ├── AiSections.cs           ← AiSection, ApiKeySection, ApiModelPicker, LocalModels, DescribeAllSection, AgentsSection
│   ├── AgentLink.cs            ← Claude or Codex: connected or not, and the button that changes it
│   ├── TasksViewModel.cs       ← TasksState, TaskCard, SendButton, TaskMeeting, TasksStatus, TasksViewModel: the cards of detected tasks
│   ├── TaskSettingsViewModel.cs ← ProjectRow, ToolRow, TaskSettingsViewModel: the "AI tasks" settings page
│   ├── FilesViewModel.cs       ← transcripts folder, audio kept, retention, config and logs
│   ├── PreferencesViewModel.cs ← AccentOption, PreferencesViewModel: language, theme, accent, notifications, updates, hook
│   └── AboutViewModel.cs       ← version and links
└── Views/
    ├── MainWindow.xaml(.cs)    ← MetroWindow: sidebar, banners, page area, toast, footer
    ├── SetupWindow.xaml(.cs)   ← the first-run window; makes its content again when the language changes
    ├── SetupView.xaml(.cs)     ← that content: the three steps and the line with the download and the buttons
    ├── HomeView.xaml           ← "Now" card, queue, failures, recent meetings
    ├── MeetingsView.xaml       ← search, period, list of meeting cards
    ├── RecordingView.xaml, TranscriptionView.xaml, ModelsView.xaml, PeopleView.xaml, FilesView.xaml,
    │   PreferencesView.xaml    ← settings pages: PageHeader + section headers + SettingsCards of SettingRows
    ├── AppsView.xaml           ← the page of AppsViewModel: one line per app (name box, switch) and "Ignore another app"
    ├── AiView.xaml(.cs)        ← AI summaries; the code-behind handles the API key PasswordBox
    ├── TasksView.xaml          ← status line, then one block per meeting with its task cards and send buttons
    ├── TaskSettingsView.xaml   ← "AI tasks": detection, who reads, where tasks go, other tools, projects, prompt, speed
    └── AboutView.xaml          ← logo, version, privacy, links, credits
```

Every page's `*.xaml.cs` except `AiView.xaml.cs` contains only `InitializeComponent()`.

**Pieces outside the folders that take part:**

| Piece | Where | Role here |
|---|---|---|
| `SettingsService`, `EngineClient`, `DetailsService`, `ModelSetup`, `AppUpdater`, `IDialogs`, `ThemeService`, `AppPreferences` | [App shell and services](app-shell-and-services.md) | The services every page uses |
| `SettingRow`, `SettingsCard`, `PageHeader`, `HelpButton`, `IconLabel`, `Styles.xaml`, `Loc`/`{l:T}` | [App shell and services](app-shell-and-services.md) | The building blocks of every view |
| `StatusSnapshot`, `QueueEntry`, `TranscriptionProgress`, `PauseState` | [Core pipeline](core-pipeline.md) | What `StatusMonitor` reads |
| `TranscriptLibrary`, `MeetingFilter`, `MeetingEntry`, `RecentTranscripts` | [Core output](core-output.md) | Meetings list and search |
| `VoiceLibrary`, `VoiceTeacher`, `VoiceLesson` | [Core diarization](core-diarization.md) | People page |
| `ModelCatalog`, `ModelDownloader`, `ModelRecommendation`, `CudaRuntime` | [Core transcription](core-transcription.md) | Models page, first run |
| `AgentConnector` | [Agent skill](agent-skill.md#connecting-claude-and-codex-earshot-connect) | AI summaries page, first run: is Claude or Codex here, and connected? |
| `ApiCatalog`, `ApiDetails`, `DetailsCatalog`, `DetailsSetup`, `DetailsGenerator` | [Core details](core-details.md) | AI summaries page |
| `TaskStore`, `TaskFile`, `DetectedTask`, `AgentHandoff`, `TaskModels`, `TaskDetectionStatus` | [Core task detection](core-task-detection.md) | Tasks and AI tasks pages |
| `AudioDevices` | [Core audio](core-audio.md) | Microphone list |
| `StartupRegistration`, `Shell`, `ApiKeyVault`, `Executables` | [Core platform](core-platform.md) | Startup entry, open files, API keys, CLI path |
| `EarshotOptions`, `ConfigValidator`, `LiveConfig` | [Core configuration](core-configuration.md) | Every setting the pages edit |
| Tests | `tests/Earshot.App.Tests/` | `ViewsTests`, `StateTests`, `SettingsTests`, `DetailsTests`, `DownloadableModelTests`, `SetupTests`, `SetupDownloadTests`, `AgentLinkTests`, `LocalizationTests`, `TasksTests` |
| User guide | [`docs/manual.md`](../../../manual.md) | One section per page (Home, Meetings, Recording, Apps, Transcription, Models, People, AI summaries, Task detection for Tasks and AI tasks, Files, Preferences, About) |

## What it is for

> 📖 **From scratch:** [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md),
> [Data binding](../08-concepts/data-binding.md), [Async/await and cancellation](../08-concepts/async-await-and-cancellation.md),
> [Accessibility and UI Automation](../08-concepts/accessibility-and-ui-automation.md).

The recorder (`earshot.exe run --background`) has no screen of its own besides a tray icon. These pages give a
person who prefers clicks to a terminal everything the CLI offers: see what is happening, find past meetings,
change any setting, download models, teach voices, set up AI summaries, hand a task found during a meeting to an
AI agent. Each page is a **view-model** (C#,
testable without a screen) and a **view** (XAML bound to it). Pages never record and never talk to each other
directly: they share the same `SettingsService` (one `config.json`), the same `StatusMonitor` (one reading of
`status.json`) and the same `Notifier` (one message line).

## How the pages are wired

`MainViewModel` builds every page in its constructor and keeps them for the life of the window:

```mermaid
flowchart TB
    App["App.ShowMain"] --> MVM[MainViewModel]
    App --> Mon["StatusMonitor (DispatcherTimer 600 ms)"]
    App --> Not[Notifier]
    MVM --> Home[HomeViewModel]
    MVM --> Meet[MeetingsViewModel]
    MVM --> Rec[RecordingViewModel]
    MVM --> App2[AppsViewModel]
    MVM --> Tra[TranscriptionViewModel]
    MVM --> Mod[ModelsViewModel]
    MVM --> Ai[AiViewModel]
    MVM --> Tas[TasksViewModel]
    MVM --> TSe[TaskSettingsViewModel]
    MVM --> Peo[PeopleViewModel]
    MVM --> Fil[FilesViewModel]
    MVM --> Pre[PreferencesViewModel]
    MVM --> Abo[AboutViewModel]
    Peo --> Voi[VoicesViewModel]
    Peo -. "shares" .-> Mod
    Ai --> Sec["Key · Model · Local · All · Agents"]
    DS[DetailsService] --- Meet
    DS --- Sec
    Mon -- Updated --> MVM
    Mon -- Updated --> Home
    Mon -- Updated --> Tas
    Mon -- Updated --> TSe
```

And this is what happens every 600 ms while the window is open:

```mermaid
sequenceDiagram
    participant T as DispatcherTimer (UI thread)
    participant M as StatusMonitor
    participant E as EngineClient
    participant MV as MainViewModel
    participant H as HomeViewModel
    T->>M: Refresh()
    M->>E: IsRunning (open the recorder's mutex)
    M->>E: Status() (read status.json, drop if > 5 s old)
    M->>M: Running, Status, Kind changed
    M->>MV: Updated → Refresh(): footer, banners, version check
    M->>H: Updated → Refresh(): state card, meters, queue, failures
```

---

## Common.cs

File: [`ViewModels/Common.cs`](../../../../src/Earshot.App/ViewModels/Common.cs).

### Choice&lt;T&gt;

```csharp
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
```

An option of a drop-down: the value saved (`TriggerMode.Continuous`, `"pt"`) and the text shown. Views bind
`DisplayMemberPath="Label" SelectedValuePath="Value" SelectedValue="{Binding X}"`, so the view-model's property
holds the **value** and the combo box shows the **label**. The `ToString()` override is for screen readers: an
item in a list is announced by its `ToString()` when it has no other name. Records print
`Choice { Value = ..., Label = ... }` by default; commit `d58126a` fixed lists that "read each item as its type".

### EngineKind

`Stopped`, `Starting`, `Listening`, `Recording`, `Working`, `Paused` — the six states the footer dot and the
Home card show. It is the app's own simplification of the recorder's `EngineState` plus the queue and pause.

### StatusMonitor

"Reads what the recorder publishes, twice a second, for every page." (The interval is 600 ms, so in fact a
little less than twice a second.)

```csharp
public StatusMonitor(EngineClient engine, bool poll = true)
{
    _engine = engine;
    if (poll)
    {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => Refresh(), Dispatcher.CurrentDispatcher);
        _timer.Start();
    }
}
```

- `poll: false` is for tests (`ViewsTests`), which call nothing on a timer.
- A `DispatcherTimer` ticks **on the UI thread**, so `Refresh` can set properties that views are bound to.

```csharp
public void Refresh()
{
    Running = _engine.IsRunning;
    Status = Running ? _engine.Status() : null;
    OnPropertyChanged(nameof(Kind));
    Updated?.Invoke();
}

public static EngineKind Describe(bool running, StatusSnapshot? status) => (running, status) switch
{
    (false, _) => EngineKind.Stopped,
    (true, null) => EngineKind.Starting,
    (true, { State: EngineState.Recording }) => EngineKind.Recording,
    (true, { PausedUntil: not null }) or (true, { State: EngineState.Paused }) => EngineKind.Paused,
    (true, { TranscribingSession: not null }) or (true, { QueueLength: > 0 }) => EngineKind.Working,
    _ => EngineKind.Listening,
};
```

The **order** of the switch arms is the priority: recording beats paused, paused beats working. Running without
a fresh status is "Starting" (the recorder holds its lock but has not written `status.json` yet). Test
`StateTests.KindFollowsTheRecorder` covers each arm, including "recording with two meetings queued is still
Recording".

### Notifier

The message line at the bottom of the window and the restart banner.

| Member | Meaning |
|---|---|
| `Message` | The text shown; `null` hides the toast (a `DataTrigger` on `{x:Null}` in `MainWindow.xaml`) |
| `IsError` | Red alert icon instead of a green check |
| `RestartPending` | Shows the "Some changes take effect after Earshot restarts" banner |
| `Info(msg)`, `Error(msg)` | Show, and (re)start a 6-second `DispatcherTimer` that clears `Message` |

### IPageShown

```csharp
public interface IPageShown
{
    void OnShown();
}
```

"A page that brings itself up to date each time it is opened." Commit `38016c0` replaced "a switch over the page
types" with this interface: `MainViewModel.OnSelectedChanged` simply calls `OnShown()` on pages that implement
it. Test `ThePagesThatShowWhatChangesAreBroughtUpToDateWhenOpened` pins the list: Home, Meetings, People,
Transcription, Models and AI do; Recording, Files, Preferences and About do not (they only show settings, which
`Reloaded` already refreshes). Tasks and AI tasks implement it too (the task files and the installed apps change
outside the settings); the test does not list them.

### SettingsPage

The base class of Recording, Transcription, Models, People, AI, Tasks, AI tasks, Files and Preferences.

```csharp
protected SettingsPage(SettingsService settings, Notifier notifier)
{
    Settings = settings;
    Notifier = notifier;
    settings.Reloaded += () => OnPropertyChanged(string.Empty);
}

protected internal EarshotOptions O => Settings.Options;

protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
{
    Save(edit);
    OnPropertyChanged(property);
}

protected internal void Save(Action<EarshotOptions> edit)
{
    var result = Settings.Edit(edit);
    if (!result.Saved)
    {
        Notifier.Error(Loc.T("settings.invalid") + " " + string.Join(" ", result.Errors));
    }
    else if (result.NeedsRestart)
    {
        Notifier.RestartPending = true;
    }
}
```

- `O` is a short name for "the options being edited" so properties read like `O.Audio.KeepAudio`.
- `Set` uses `[CallerMemberName]`: in the setter of `KeepAudio`, `property` is `"KeepAudio"`.
- `Save` is separate and `protected internal` so the AI page's sections (which are not `SettingsPage`s) can save
  through the page and say themselves what changed.
- On **any** reload (`Reloaded`, also raised by an invalid edit), `OnPropertyChanged(string.Empty)` makes every
  binding of the page read again.

---

## MainViewModel and MainWindow

Files: [`ViewModels/MainViewModel.cs`](../../../../src/Earshot.App/ViewModels/MainViewModel.cs),
[`Views/MainWindow.xaml`](../../../../src/Earshot.App/Views/MainWindow.xaml).

### NavItem

```csharp
public sealed record NavItem(string Key, string Title, PackIconMaterialKind Icon, object Page, string? Section = null)
{
    public override string ToString() => Title;
}
```

A sidebar entry: a stable key (`"home"`, `"preferences"`, used by `Navigate` and `EARSHOT_APP_PAGE`), the
translated title, the icon, the page's view-model, and an optional small section title shown above it (the
"SETTINGS" title above Recording, from `248f6ef`). `ToString()` returns `Title` so a screen reader says "Meetings",
not the record (test `The_main_window_shows_every_page_and_says_its_title`, from `681388f`).

### MainViewModel

**Constructor.** Creates one `DetailsService` (shared by Meetings and AI), then the thirteen pages, then `Pages`:

| Key | Title key | Icon | View-model | Section |
|---|---|---|---|---|
| `home` | `nav.home` | `HomeOutline` | `HomeViewModel` | |
| `meetings` | `nav.meetings` | `History` | `MeetingsViewModel` | |
| `tasks` | `nav.tasks` | `ClipboardCheckOutline` | `TasksViewModel` (gets the `StatusMonitor`) | |
| `recording` | `nav.recording` | `MicrophoneOutline` | `RecordingViewModel` | SETTINGS |
| `apps` | `nav.apps` | `ApplicationOutline` | `AppsViewModel` | |
| `transcription` | `nav.transcription` | `TextBoxEditOutline` | `TranscriptionViewModel` | |
| `models` | `nav.models` | `Chip` | `ModelsViewModel` | |
| `people` | `nav.people` | `AccountVoice` | `PeopleViewModel` (shares `Models`) | |
| `ai` | `nav.ai` | `CreationOutline` | `AiViewModel` | |
| `tasksettings` | `nav.tasksettings` | `RobotOutline` | `TaskSettingsViewModel` (gets the `StatusMonitor` and `IDialogs`) | |
| `files` | `nav.files` | `FolderOutline` | `FilesViewModel` | |
| `preferences` | `nav.preferences` | `CogOutline` | `PreferencesViewModel` | |
| `about` | `nav.about` | `InformationOutline` | `AboutViewModel` | |

Then it wires cross-page events:

```csharp
Meetings.TeachVoiceRequested += meeting =>
{
    Navigate("people");
    People.Load(meeting.Path);
};
settings.Reloaded += () => Models.Refresh();
_ = AppUpdater.StartedFrom; // read the app file's stamp now, before any update can replace it
monitor.Updated += Refresh;
Refresh();
```

**Properties.**

| Property | Kind | Meaning |
|---|---|---|
| `Selected` | `[ObservableProperty]` | Current page (two-way with the sidebar `ListBox.SelectedItem`) |
| `FooterState` | `[ObservableProperty]` | Title of the current state ("Waiting for a meeting") |
| `Kind` | `[ObservableProperty]` | Drives the footer dot color |
| `UpdateText`, `IsUpdating` | `[ObservableProperty]` | "Check for updates" / "Checking…" / "Installing 0.1.36…" |
| `UpdateAvailable`, `UpdateAvailableText` | `[ObservableProperty]` | Show the "Earshot 0.1.48 is available" banner: the recorder found (`StatusSnapshot.AvailableUpdate`) a version newer than this window |
| `ModelsMissing` | `[ObservableProperty]` | Shows the missing files' banner |
| `ModelsText` | `[ObservableProperty]` | Its line: files needed to transcribe are missing, or only the summaries' language model is (recording and transcribing already work), or what is downloading and how far it is |
| `ModelText` | computed | The Whisper model's name, or "recording only" when transcription is off |
| `IsStopped` | computed | Shows the "Earshot is not running" banner |
| `Version` | computed | `"v" + AppInfo.Version` |
| `Monitor`, `Notifier`, `Home`...`Preferences`, `Pages` | get-only | Exposed for bindings (`Home.StartCommand`, `Notifier.Message`...) |

**`OnSelectedChanged`** reloads `config.json` if it changed on disk and calls `OnShown()` on the page.

**Commands.**

| Command | What it does |
|---|---|
| `NavigateCommand(key)` | `Navigate` is `public` and also a `[RelayCommand]`: views call it with `CommandParameter="meetings"` through `RelativeSource AncestorType=Window`, and `App` calls it with the page from `EARSHOT_APP_PAGE` or from a tray balloon (`AppPageRequest`, see [App shell](app-shell-and-services.md#app)). Unknown keys do nothing. |
| `RestartEngineCommand` | If the recorder is busy (`EngineClient.IsBusy`), asks first ("Restarting now stops the recording and resumes the transcription afterwards"). Then `Task.Run(Engine.Restart)`; `RestartPending` stays true if it failed. |
| `DownloadMissingCommand` | `Models.DownloadMissingAsync()` — the banner's Download button. |
| `CheckUpdatesCommand` | See below. |

**`CheckUpdates`:**

```csharp
var update = await AppUpdater.CheckAsync(cli, _settings.Options.Updates);
if (update is null) { Notifier.Info(Loc.T("footer.update.latest")); return; }
if (!await _dialogs.ConfirmAsync(Loc.T("update.title"), Loc.F("update.message", update.Version), Loc.T("update.yes"))) { return; }

UpdateText = Loc.F("footer.update.installing", update.Version);
if (!await AppUpdater.InstallAsync(Monitor.Engine)) { Notifier.Error(Loc.T("update.failed")); return; }

// The recorder switches to the new version when it restarts; then this window reopens as the new app.
if (Monitor.Running && !EngineClient.IsBusy(Monitor.Status)) { await Task.Run(Monitor.Engine.Restart); }
else if (Monitor.Running) { Notifier.Info(Loc.T("update.later")); }

RestartAppRequested?.Invoke();
```

The CLI (`earshot update`) installs both programs. If the recorder is idle it is restarted now; if a meeting is
being recorded or transcribed, it is left alone ("Earshot restarts with the new version when the current meeting
is done"). Either way the window reopens as the new app. `HttpRequestException`, `IOException`,
`InvalidOperationException` and `JsonException` become a "Could not check for updates" message; `finally` resets
the footer link.

**`Refresh()`** (every status poll):

```csharp
Kind = Monitor.Kind;
FooterState = HomeViewModel.Describe(Kind, Monitor.Status).Title;
RefreshModels(); // ModelsMissing and ModelsText
RefreshUpdate(); // UpdateAvailable and UpdateAvailableText
OnPropertyChanged(nameof(ModelText));
OnPropertyChanged(nameof(IsStopped));
if (Monitor.Status is not { } status || status.Version == _seenRecorderVersion) { return; }

_seenRecorderVersion = status.Version;
if (status.Version == AppInfo.Version) { return; }

var reopen = AppUpdater.AppOnDiskIsNewer(status.Version);
Log.Info(...);
if (reopen) { RestartAppRequested?.Invoke(); }
```

The version check runs once per *new* recorder version (`_seenRecorderVersion`), so a mismatch is logged once,
not twice a second. Reopening needs both a newer recorder and a changed app file (see
[AppUpdater](app-shell-and-services.md#appupdater)).

### MainWindow.xaml

A `MetroWindow` (920×800, min 780×560) whose title bar and glow use the palette brushes.

| Region | XAML | Bound to |
|---|---|---|
| Page templates | `<DataTemplate DataType="{x:Type vm:HomeViewModel}"><v:HomeView /></DataTemplate>` ×12 | — |
| `E.StateDot` style | `Ellipse` with `DataTrigger`s on `Kind` | Stopped/Starting/Paused grey, Recording red, Working orange, else green |
| Sidebar | `ListBox ItemsSource="{Binding Pages}" SelectedItem="{Binding Selected}"`, `ItemContainerStyle="{StaticResource E.NavItem}"`, `AutomationProperties.Name="{l:T nav.title}"` | Icon and title take the `ListBoxItem`'s `Foreground` (white on the accent fill when selected) |
| Banners | Four `E.BannerCard`s | `IsStopped` + `Home.StartCommand`; `ModelsMissing` + `DownloadMissingCommand`; `Notifier.RestartPending` + `RestartEngineCommand`; `UpdateAvailable` + `CheckUpdatesCommand` |
| Page | `ContentControl Content="{Binding Selected.Page}"` | The implicit template picks the view |
| Toast | `Border` collapsed when `Notifier.Message` is null; icon switches on `Notifier.IsError` | `Notifier` |
| Footer | Dot, `FooterState`, `ModelText` on the left; `UpdateText` link (`CheckUpdatesCommand`) and `Version` on the right | `MainViewModel` |

---

## SetupViewModel and SetupWindow

Files: [`ViewModels/SetupViewModel.cs`](../../../../src/Earshot.App/ViewModels/SetupViewModel.cs),
[`Views/SetupWindow.xaml`](../../../../src/Earshot.App/Views/SetupWindow.xaml) and
[`Views/SetupView.xaml`](../../../../src/Earshot.App/Views/SetupView.xaml). Shown by `App` when
`config.json` does not exist. User view: the manual's *The first run* section.

The first run, in three short steps (`Step` 0–2). The speech recognition downloads in the background from the end of the
first one, and "nothing is saved until everything is ready: a setup closed halfway comes back the next time, and its
download continues where it stopped".

| Property | Initial value |
|---|---|
| **1. Languages** | |
| `UiLanguage` | The app's language (Windows' one). Changing it saves `app.json` and shows the window in that language at once |
| `Language` | The language spoken in the meetings: the app's until the user picks one, and `"auto"` with an app in English, "what Windows speaks on many computers whose meetings are in another language" |
| `Model`, `ModelDescription` | Under *Advanced*: `ModelRecommendation.ForThisComputer()`; `Models` lists every catalog model as `"name · size"` |
| `Diarization` | Under *Advanced*: `true` |
| **2. The AI assistant** | |
| `Assistant`, `Assistants` | `none`: "an assistant that can read the meetings is never assumed". Cards (`AssistantChoice`): Claude, Codex, ChatGPT, Another and None, the first two saying whether they are on this computer |
| `AssistantText` | What the choice does, said before it is done |
| `Summaries`, `SummariesText` | `false`; the note says it downloads 3 GB more, and that it is slow here without a strong graphics card |
| **3. What is kept** | |
| `TranscriptsDir` | `options.Output.TranscriptsDir`; `ChooseFolderCommand` opens a folder picker |
| `AudioDays` | 30 (90, 365, or 0 = forever) |
| `KeepTranscripts` | `true`; `false` ("same as the audio") can only be chosen when the audio is deleted (`CanDeleteTranscripts`) |
| `StartWithWindows` | `true` |
| **Below every step** | |
| `FooterText`, `IsDownloading`, `Progress`, `Error` | What will be downloaded, how far it is with the time left ([`DownloadEstimate`](app-shell-and-services.md#downloadproblem-and-downloadestimate)), or that it is ready |
| `IsWorking` | The last button was pressed: waiting for the download, then starting |

**`NextCommand`** starts the download on the way to the next step; on the last step it runs `FinishAsync`:

1. `_settings.Preview(Apply)` checks the answers. Errors are shown and stop here.
2. `DownloadSpeechAsync()`: waits for the download under way, or starts it again when it failed or when the model or the
   speakers' choice changed (the old one is cancelled). Only what transcribes is downloaded: the summaries' 3 GB wait
   for the main window.
3. `_settings.Edit(Apply)` writes every answer. **`config.json` is created only now.**
4. If `StartWithWindows`, `StartupRegistration.Enable(cli)` (the same Run entry as `earshot startup enable`).
5. `Task.Run(_engine.Start)`; failure shows "Earshot did not start. See the logs".
6. Claude or Codex, if chosen and found: `AgentLink.ConnectAsync` runs `earshot connect`. Not working does not stop the
   setup: `Notice` says the AI summaries page can try again.
7. `Completed` → `App` shows the main window, closes this one and, with `Summaries`, starts that download.

A failed download goes through [`DownloadProblem`](app-shell-and-services.md#downloadproblem-and-downloadestimate):
"Download failed: … It continues where it stopped". The button becomes usable again and tries once more.

**`Apply(options)`** writes the languages, model (and clears `Model.Path`), folder, `Details.Generate`, and the
retention: `Days = AudioDays`, recordings and MP3s deleted, texts only when the user said so. Then two static helpers:

- **`UseLabelsFor(options, language)`** (tested by `SetupTests`): if the three transcript labels are still the English
  defaults, switch them to `("Eu", "Outros", "Pessoa {n}")` for `pt` or `("Yo", "Otros", "Persona {n}")` for `es`.
  Labels the user already changed are kept. The language is the meetings', or the app's when it is detected.
- **`UseAssistant(tasks, assistant, isInstalled)`**: the buttons of the detected tasks (detection itself stays off). The
  assistant becomes the main button; Claude's and Codex's buttons show only for the chosen one and for apps that are on
  this computer; ChatGPT is added as a tool that opens `https://chatgpt.com/?q={prompt}`.

**View.** `SetupWindow` is a resizable `MetroWindow` (700×650, never taller than the work area) whose content is a
`SetupView`. `{l:T}` texts are read once, so on `LanguageChanged` the window puts a **new** `SetupView` in place, with the
focus back on the language list (`FocusLanguage`); the answers live in the view model and stay. The view has the logo
with "Step 1 of 3", three `StackPanel`s of which a `DataTrigger` on `Step` shows one, and a bottom bar: `FooterText`, the
meter (visible while `IsDownloading`), the error in red, *Back* and the `E.AccentButton` "Continue" / "Start using it"
(`IsDefault="True"`, so Enter presses it; disabled while `IsWorking`, like the steps). The last step also reminds the user
to tell the people in the meeting that it is being recorded.

---

## HomeViewModel and HomeView

Files: [`ViewModels/HomeViewModel.cs`](../../../../src/Earshot.App/ViewModels/HomeViewModel.cs),
[`Views/HomeView.xaml`](../../../../src/Earshot.App/Views/HomeView.xaml). User view: manual, *Home*.

"What Earshot is doing right now (with the controls that act on it: pause, discard, start), the meetings being
transcribed, and the latest transcripts. No settings: those live on their own pages."

### QueueItem

`record QueueItem(string Title, string Detail, double Progress, bool IsActive)` — one line of the transcription
queue. A record so that `items.SequenceEqual(Queue)` compares by value.

### Properties and commands

| Member | Meaning |
|---|---|
| `StateTitle`, `StateDetail`, `Kind` | From `Describe(Kind, status, downloading)` |
| `MicLevel`, `SystemLevel` | 0–1 levels from the status (the "You" and "Others" meters, shown while recording) |
| `FailedCount`, `HasFailed`, `FailedText` | "2 meeting(s) could not be transcribed. The audio was kept." |
| `LastTranscript` | `status.LastTranscript`, else the newest file in the transcripts folder |
| `Queue`, `HasQueue` | `ObservableCollection<QueueItem>` |
| `Recent`, `HasRecent` | The five latest meetings (`RecentCount = 5`) as `MeetingItem`s |
| `IsRecording`, `IsPaused`, `IsStopped`, `CanPause` | Which buttons are visible |
| `PauseCommand` | `Engine.Pause(TimeSpan.FromHours(1))` |
| `ResumeCommand` | `Engine.Resume()` |
| `SkipCommand` | Confirm ("Discard this recording?"), then `Engine.Skip()` |
| `StartCommand` | "Starting Earshot…", `Task.Run(Engine.Start)`, error if it failed, `Monitor.Refresh()` |
| `RetryCommand` | `Engine.RetryFailed()` and "Transcribing again…" |
| `OpenLastTranscriptCommand`, `OpenTranscriptsFolderCommand` | `Shell.Open`, `Shell.OpenFolder` |

### Refresh, line by line

```csharp
private void Refresh()
{
    var status = _monitor.Status;
    Kind = _monitor.Kind;
    MicLevel = status?.MicLevel ?? 0;
    SystemLevel = status?.SystemLevel ?? 0;
    FailedCount = status?.Failed?.Count ?? 0;
    LastTranscript = status?.LastTranscript ?? RecentTranscripts.Latest(TranscriptsDir);
    (StateTitle, StateDetail) = Describe(Kind, status, Kind == EngineKind.Starting && IsDownloadingModel(_settings.Options));
    UpdateQueue(status);
    OnPropertyChanged(nameof(IsRecording));
    // ... IsPaused, IsStopped, CanPause, HasFailed, FailedText

    // A new transcript: show it in the list.
    if (LastTranscript != _recentFor)
    {
        _recentFor = LastTranscript;
        _ = LoadRecentAsync();
    }
}
```

- `[ObservableProperty]` setters only raise `PropertyChanged` when the value changes, so polling every 600 ms
  does not cause 600 ms re-renders.
- The recent list is reloaded **only when the latest transcript changes** (and when the page is shown, and on
  settings reload).

**`UpdateQueue`** builds one `QueueItem` per `status.Queue` entry: title `"<start time> · <app>"`, detail
`"<phase> · about 3:20 left"`, progress `0` when waiting else `TranscriptionProgress.Overall` (one bar across
transcribing and diarizing phases), and `IsActive` for the first non-waiting entry. If the new list equals the old
one it does nothing, so the `ItemsControl` does not flicker.

**`Describe(kind, status, downloading)`** (internal static, also used for the footer): the title and detail per state, e.g.
`("Recording · ms-teams", "1:02:05")`, `("Transcribing", "Meetings in line: 3")`, `("Paused", "Recording resumes at
15:30.")`, `("Waiting for a meeting", "Recording all the time (continuous mode).")`. Test
`RecordingShowsTheAppAndTheTime` pins these English strings. While the recorder starts and its Whisper model is missing,
the detail says it is downloading the speech recognition, instead of an empty "Starting…" that lasts minutes.

**`LoadRecentAsync`** reads up to five meetings on a pool thread with
`TranscriptLibrary.List(dir, MeetingsViewModel.WithDetails(new MeetingFilter(Limit: 5), options))` and fills
`Recent` after the `await` (on the UI thread). Disk errors leave the list empty.

### HomeView.xaml

- **"NOW" card**: a 40 px circle (`Halo`, 18 % opacity) and an icon whose `Kind` and color come from
  `DataTrigger`s on `Kind` (`EarHearing`, `PowerStandby`, `ProgressClock`, `Pause`, `RecordCircle`,
  `TextBoxEditOutline`); `StateTitle`/`StateDetail`; the two `E.Meter` bars while recording; buttons Discard
  (while recording), Pause 1 h (`CanPause`), Resume and Start (accent). Each button's content is an `IconLabel`
  and each has `AutomationProperties.Name`.
- **Queue card** (when `HasQueue`): an `ItemsControl` of title/detail/progress.
- **Failures banner** (when `HasFailed`) with "Try again".
- Buttons "Open last transcript" and "Open transcripts folder".
- **Recent meetings**: header with "See all" (a link button that calls the window's `NavigateCommand` with
  `meetings`), an empty-state card, and a card listing `Recent` with the first-row divider trick
  (`AlternationCount="100000"`). Each row has an "open summary" icon button when the meeting has one, and Open.

---

## MeetingsViewModel and MeetingsView

Files: [`ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs),
[`Views/MeetingsView.xaml`](../../../../src/Earshot.App/Views/MeetingsView.xaml). User view: manual, *Meetings*.

### FoundLine

`record FoundLine(string Where, string Text)` — a matched line: where (`"00:12:31 Speaker 2"`, or "Summary" when
the hit was in the agent's summary) and its text.

### MeetingItem

A row of the list (also used by Home). Not an `ObservableObject`: it is rebuilt on every load, so nothing in it
changes. It is `partial` only for its `[RelayCommand]`s.

| Member | Value |
|---|---|
| `Title` | The **subject** from the meeting's details, else the window title the meeting app showed, else the app name |
| `Detail` | `"<start> · <app>: <shown title> · <duration>"`, built so the information that became the title is not repeated (see the `switch` on `(Details?.Subject, Title)`) |
| `Lines`, `HasLines`, `MoreText` | Search hits, and "+N more" when there are more matches than lines shown |
| `HasSummary` | An agent's `.summary.md` exists next to the transcript |
| `About`, `HasAbout` | The short summary from the details |
| `Tags`, `HasTags`, `PeopleText`, `HasPeople` | From the details |
| `DetailsSource` | Tooltip: who wrote the details — an AI agent, the local model (`qwen3.5-4b`), or a provider and model (`OpenAI (GPT) · gpt-…`) |
| `ToString()` | `Title, Detail, About` — what a screen reader says for the row (`d58126a`) |
| `OpenCommand`, `RevealCommand`, `OpenSummaryCommand` | `Shell.Open`, `Shell.Reveal` (Explorer with the file selected), open the summary |

Tests: `DetailsTests.AMeetingShowsItsSubjectAndKeepsTheTitleTheAppShowed`, `AMeetingSaysWhichProviderWroteItsDetails`,
`ViewsTests.A_meeting_shows_what_the_agent_summary_says`.

### MeetingsViewModel

| Member | Meaning |
|---|---|
| `Query` (`[ObservableProperty]`) | Search text; `OnQueryChanged` → `LoadAsync(delay: true)` |
| `Period` | `"all"`, `"today"`, `"7d"`, `"30d"` (`Periods` list); `OnPeriodChanged` → `LoadAsync()` |
| `IsLoading`, `IsEmpty`, `Summary` | Busy ring, empty card, "12 meetings" / "3 found" |
| `Items` | `ObservableCollection<MeetingItem>` |
| `Details`, `CanDescribe`, `DescribeError` | The shared `DetailsService`; whether "write details" can run (not running, provider ready) |
| `RefreshCommand`, `OpenFolderCommand` | Reload; open the transcripts folder |
| `SearchTagCommand(tag)` | Puts the tag in the search box, quoted if it has a space (`"Progress Tracker"`) |
| `DescribeCommand(item)` | `Details.RunAsync(options, [item.Meeting.Path])`; shows the error or "failed" |
| `TeachVoiceCommand(item)` | Raises `TeachVoiceRequested` → `MainViewModel` opens People with that meeting |
| `WithDetails(filter, options)` (internal static) | `AgentDetails = ShowInList && FromSummary`, `LocalDetails = ShowInList` — reading details costs disk time, so they are not read when the list does not show them (`DetailsTests.TheListReadsDetailsAsTheSettingsSay`) |

**`LoadAsync(delay)`**, the search-as-you-type pattern:

```csharp
_pending?.Cancel();
var cancel = _pending = new CancellationTokenSource();
try
{
    if (delay)
    {
        await Task.Delay(300, cancel.Token);
    }

    IsLoading = true;
    // ...
    var items = await Task.Run(() => query.Length > 0
        ? TranscriptLibrary.Search(dir, query, filter, linesPerMeeting: 3).Select(...).ToList()
        : TranscriptLibrary.List(dir, filter).Select(m => new MeetingItem(m, [], 0)).ToList(), cancel.Token);
    if (cancel.IsCancellationRequested) { return; }

    Items.Clear();
    foreach (var item in items) { Items.Add(item); }
    Summary = query.Length > 0 ? Loc.F("meetings.found", items.Count) : Loc.F("meetings.count", items.Count);
}
catch (OperationCanceledException) { }
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Summary = ex.Message; }
finally
{
    if (_pending == cancel) { IsLoading = false; OnPropertyChanged(nameof(IsEmpty)); }
}
```

1. Each keystroke **cancels** the previous load and starts a new one.
2. A typed query waits **300 ms** (a *debounce*): typing "budget" quickly runs one search, not six.
3. The search runs on a pool thread; the token passed to `Task.Run` only prevents a not-yet-started task from
   starting — the `IsCancellationRequested` check after the `await` is what drops a result that arrived late.
4. Only the **latest** load turns the busy ring off (`_pending == cancel`).
5. Limits: 50 meetings for a search, 200 for the plain list.

Search syntax (quoted phrases, accents ignored) is `TranscriptLibrary`'s; see [Core output](core-output.md) and
[Text normalization and search](../08-concepts/text-normalization-and-search.md).

### MeetingsView.xaml

A `Grid` with: the section header; a row with the search `TextBox` (`UpdateSourceTrigger=PropertyChanged`,
watermark, clear button, name and help text for screen readers), a `HelpButton` explaining the syntax, the period
`ComboBox` and a folder icon button; then a `DockPanel` with the summary line, the details progress (accent,
while `Details.IsRunning`), the describe error (hidden when `null`), the busy ring, the empty card, and the
`ListBox` of meetings.

The `ListBox` uses an item container template that is only a `ContentPresenter` with a bottom margin (no
selection look). Each item is an `E.CardStyle` card: title and detail; icon buttons "write details"
(`DataContext.DescribeCommand` of the `ListBox`, visible when `CanDescribe`), "open summary", "teach a voice",
"show in folder", and "Open"; the summary (tooltip = `DetailsSource`); people; tags as `E.Tag` buttons in a
`WrapPanel` (click = `SearchTagCommand`); the matched lines as `Run`s with the place in the accent color; and
"+N more".

The commands of the *page* are reached from inside an item template with
`{Binding DataContext.XCommand, RelativeSource={RelativeSource AncestorType=ListBox}}` and the item itself as
`CommandParameter="{Binding}"`.

---

## RecordingViewModel and RecordingView

Files: [`ViewModels/RecordingViewModel.cs`](../../../../src/Earshot.App/ViewModels/RecordingViewModel.cs),
[`Views/RecordingView.xaml`](../../../../src/Earshot.App/Views/RecordingView.xaml). User view: manual,
*Recording*. "When a recording starts and ends, what is recorded, and screenshots during a meeting."

| Property | Setting | Control |
|---|---|---|
| `StartWithWindows` | Not in `config.json`: the HKCU `Run` entry (`StartupRegistration.Enable(cli)` / `Disable()`), re-read after each change | Switch, disabled when `CliAvailable` is false |
| `TriggerMode` | `Trigger.Mode` (`MicActivity` / `Continuous`) — **restart-only** | Combo box |
| `StartSeconds`, `GraceSeconds`, `MinSessionSeconds` | `Trigger.*` (cast to `int`) | `NumericUpDown` 0–600, 0–600, 0–3600 step 5 |
| `CutAfterRelease` | `Trigger.CutAfterRelease` | Switch "Leave this wait out of the recording" (`recording.cut`), right below *Wait before ending*, the wait it is about |
| `Microphone` | `Audio.MicDevice` (`null` = the meeting app's microphone, else the Windows default) | Combo box of `Microphones` |
| `CaptureSystemAudio` | `Audio.CaptureSystemAudio` | Switch |
| `FollowAppOutput` | `Audio.FollowAppOutput` (off = the Windows default output, as before; on = the output the meeting app plays on, followed mid-call) | Switch "Use the meeting app's speakers or headphones" (`recording.appoutput`, `recording.appoutput.info`), under *Record the other people* and disabled when that is off |
| `ScreenshotsEnabled`, `ScreenshotHotkey`, `ScreenshotSound` | `Screenshots.*` — **restart-only** | Switch, text box, switch (the last two disabled when screenshots are off) |

**The microphone list** (constructor). `SafeInputs()` lists input devices with `AudioDevices.List()`, returning an
empty list if COM fails. `Microphones` is "Same as the meeting app" (`recording.mic.default`) plus each device by
name. A device set from the CLI by **id or part of its name** (`earshot config set Audio.MicDevice jabra`) is
resolved to the matching device's full name (`_configuredMic`); if none matches (unplugged), it is **added to the list, marked** ("… (not found)")
instead of silently looking like the default. The getter of `Microphone` maps the configured value to that entry.
From `6894840`; test `AMicrophoneThatIsNotConnectedDoesNotLookLikeTheDefault`.

---

## AppsViewModel, AppRow and AppsView

Files: [`ViewModels/AppsViewModel.cs`](../../../../src/Earshot.App/ViewModels/AppsViewModel.cs),
[`ViewModels/AppRow.cs`](../../../../src/Earshot.App/ViewModels/AppRow.cs),
[`Views/AppsView.xaml`](../../../../src/Earshot.App/Views/AppsView.xaml). User view: manual, *Apps*.

**Which apps are listed** (`ShowApps`): those of the transcripts, the one being recorded now, those with a name of
their own, and the entries of `Trigger.IgnoredApps`; recorded ones first. `LoadAsync` reads the transcripts when the
page is opened, off the UI thread. Audio transcribed by hand is among them under its *file's* name, so an app only
counts when Windows remembers it for the microphone (`RegistryMicUsageSource.GetRemembered`) or `AppNames` knows it.

| `AppRow` | Setting | Control |
|---|---|---|
| `Name` | `Output.AppNames`; empty, or Earshot's own name, removes the entry | Text box |
| `IsRecorded` | Adds the app to `Trigger.IgnoredApps`, or takes it out | Switch |
| `DecidedBy`, `CanSwitch` | Read only: a wider entry ("steam") or `Trigger.OnlyApps` decides for this app, with the same rule as the recorder (`MicActivityTracker.Matches`) | Line under the name; the switch is disabled |

`IgnoreAppCommand` adds what was typed in "Ignore another app". Lines keep their places after a change, so the one
under the mouse does not jump; the order is made again when the page is opened.

---

## TranscriptionViewModel and TranscriptionView

Files: [`ViewModels/TranscriptionViewModel.cs`](../../../../src/Earshot.App/ViewModels/TranscriptionViewModel.cs),
[`Views/TranscriptionView.xaml`](../../../../src/Earshot.App/Views/TranscriptionView.xaml). User view: manual,
*Transcription*.

| Property | Setting |
|---|---|
| `TranscribeMeetings` | `Transcription.Enabled` (off = "recording only"); disables most of the page |
| `Language` | `Transcription.Language`, from `Languages`: `auto` (🌐 detect), pt, en, es, fr, de, it, ja, zh (each in its own language) |
| `WhileRecording` | `Transcription.WhileRecording` (live transcription) |
| `WhileRecordingOnBattery` | `Transcription.WhileRecordingOnBattery` | Switch "Keep transcribing on battery" (`transcription.live.battery`), right below *Transcribe while recording* and disabled when that is off (`TranscribesWhileRecording`) |
| `ModelName` | Read-only: the model name, or the file name of a custom `Model.Path`; "Change…" navigates to Models |
| `Vocabulary`, `NewTerm`, `AddTermCommand`, `RemoveTermCommand` | `Transcription.Vocabulary` (terms that bias Whisper) |
| `InitialPrompt` | `Transcription.InitialPrompt` (empty → `null`) |
| `UseVad` | `Model.UseVad` |
| `FilterHallucinations`, `RemoveEcho` | `Transcription.*` |

`Languages` is a **static** property so `SetupViewModel` reuses the same list. Vocabulary terms are compared
case-insensitively; `Set(..., nameof(Vocabulary))` passes the property name explicitly because the change comes
from a command, not a setter. `LoadVocabulary` copies the configured list into the `ObservableCollection`; it also
runs on `settings.Reloaded`. `OnShown` refreshes `ModelName` (the model may have changed on the Models page).

The view shows the vocabulary as chips in a `WrapPanel`, each with a small "×" icon button
(`DataContext.RemoveTermCommand` of the `UserControl`), and `Enter` in the box runs `AddTermCommand` through a
`KeyBinding`. Background on these settings: [Speech recognition with
Whisper](../02-fundamentals/03-speech-recognition-with-whisper.md), [Hallucinations and echo](../08-concepts/hallucinations-and-echo.md).

---

## DownloadableModel

File: [`ViewModels/DownloadableModel.cs`](../../../../src/Earshot.App/ViewModels/DownloadableModel.cs). From
`4302bed` ("the model rows of the Models and AI summaries pages share one class and one download flow").

An abstract `ObservableObject` for one row of the `E.ModelRow` template. Subclasses: `ModelItem` (Whisper) and
`LanguageModelItem` (local LLM).

| Member | Meaning |
|---|---|
| `IsDownloaded`, `IsInUse`, `IsDownloading`, `Progress` | `[ObservableProperty]`; the first three call `Changed()` from their `On...Changed` hooks |
| `CanDownload` | `!IsDownloaded && !IsDownloading` (Download button) |
| `CanUse` | `IsDownloaded && !IsInUse` (Use button) |
| `IsReady` | `IsDownloaded && IsInUse` (the green check: the chosen model can still be waiting for its download) |
| `Name`, `Description`, `Size` | Abstract |
| `DownloadCommand`, `UseCommand` | Call the abstract `DownloadThisAsync()` / `UseThis()` — "which the page that owns the list carries out" |

**`RunDownloadAsync(model, download, notifier, refresh, downloaded)`** (internal static), the shared flow:

```csharp
model.IsDownloading = true;
model.Progress = 0;
try
{
    await download(new Progress<double>(v => model.Progress = v));
    notifier.Info(Loc.F("models.downloaded", model.Name));
    downloaded?.Invoke();
}
catch (Exception ex) when (DownloadProblem.Is(ex))
{
    notifier.Error(Loc.F("models.download.failed", model.Name, DownloadProblem.Describe(ex)));
}
finally
{
    model.IsDownloading = false;
    refresh();
}
```

Expected failures are explained and the row is freed; **unexpected** exceptions are not swallowed (test
`OtherErrorsAreNotSwallowed`), but the row is still freed and refreshed.

---

## ModelsViewModel and ModelsView

Files: [`ViewModels/ModelsViewModel.cs`](../../../../src/Earshot.App/ViewModels/ModelsViewModel.cs),
[`Views/ModelsView.xaml`](../../../../src/Earshot.App/Views/ModelsView.xaml). User view: manual, *Models*.

### ModelItem

`ModelItem(ModelInfo info, ModelsViewModel owner) : DownloadableModel` — `Name`, `Size` from the catalog;
`Description` is the translated `model.<name>` or the catalog's English one; Download and Use call the owner.

### ModelsViewModel

| Member | Meaning |
|---|---|
| `Models` | One `ModelItem` per `ModelCatalog.Models` |
| `UseGpu` | `Model.UseGpu` |
| `CudaInstalled`, `CudaText` | Whether the CUDA runtime is present; else "… (about N MB)" from `CudaRuntime.DownloadSize` |
| `InstallCudaCommand` | Starts `earshot gpu install` **in its own console window** (`UseShellExecute = true`): "the CUDA download is long (~600 MB) and verbose" |
| `SpeakerModelsPresent`, `SpeakerModelsText`, `DownloadSpeakerModelsCommand` | The speaker (diarization) models — **shown on the People page**, kept here so one class owns all downloads |
| `IsDownloadingExtras` | A non-Whisper download is running (speaker models or "missing" banner); one at a time (`4fa7d97`) |
| `ModelsFolder`, `OpenFolderCommand` | `ModelCatalog.Directory(Model)` |
| `Refresh()` | For each row: downloaded = file exists; in use = no custom `Model.Path` and the name matches. Then raise the computed properties. Runs on show, after downloads and on `settings.Reloaded`. |
| `DownloadAsync(item)` | `RunDownloadAsync` with `ModelSetup.DownloadModelAsync` |
| `Use(item)` | Sets `Model.Name`, clears `Model.Path`, refreshes, "Using …" |
| `DownloadMissingAsync()` | The banner: `ModelSetup.DownloadMissingAsync` with `DownloadText` ("Downloading: … (40%)"), which the banner shows until it ends |
| `DownloadFailed(what, error)` (internal static) | The failure message in the app's language with no English fragment (`95eeb31`); `error` comes from `DownloadProblem.Describe` |

**View.** Header; a card with an `ItemsControl` of `Models` using the shared `E.ModelRow` template; a *Speed* card
with the GPU row (CUDA install button when missing + switch) and the models folder row; a busy ring bound to
`IsDownloadingExtras`.

---

## PeopleViewModel, VoicesViewModel and PeopleView

Files: [`ViewModels/PeopleViewModel.cs`](../../../../src/Earshot.App/ViewModels/PeopleViewModel.cs),
[`ViewModels/VoicesViewModel.cs`](../../../../src/Earshot.App/ViewModels/VoicesViewModel.cs),
[`Views/PeopleView.xaml`](../../../../src/Earshot.App/Views/PeopleView.xaml). User view: manual, *People*.
Background: [Speaker diarization](../02-fundamentals/04-speaker-diarization.md).

### PeopleViewModel

"Everything about who said what, in one place."

| Property | Setting |
|---|---|
| `Diarization` | `Transcription.Diarization`; turning it **on** also starts downloading the speaker models; refreshes `Voices` |
| `Speakers` | `Transcription.Speakers` (rounded to int; 0 = automatic, the validator allows 0–20) |
| `DiarizationThreshold`, `VoiceThreshold` | `Transcription.*` (rounded to 2 decimals); view range 0.30–0.95 |
| `DiarizeMicrophone` | `Transcription.DiarizeMicrophone` |
| `MeLabel`, `OthersLabel`, `SpeakerLabel` | `Output.MeLabel`, `Output.OthersLabel`, `Output.SpeakerLabelTemplate` (trimmed) |
| `Voices` | A `VoicesViewModel`; its `ModelsNeeded` event starts `Models.DownloadSpeakerModels()` |
| `Models` | The **same** `ModelsViewModel` as the Models page; when its `SpeakerModelsPresent` changes, `Voices.Refresh()` |

`OnShown` and `Load(meetingPath)` reload the voices and the meetings list.

### VoiceItem

`record VoiceItem(string Name, string Detail)` — "Ana · 3 samples · added 04/12/2026" style detail.

### VoicesViewModel

| Member | Meaning |
|---|---|
| `Voices`, `HasVoices` | Known voices, sorted by name (`VoiceLibrary.Load()`) |
| `Meetings` | Up to 60 recent meetings **whose audio folder still exists** (a voice is learned from the audio) |
| `Meeting`, `Speakers`, `Speaker` | The chosen meeting; its speaker labels **except the user**; the chosen label |
| `Name`, `IsBusy`, `Result` | The person's name; busy ring; the outcome text |
| `ModelsMissing`, `DiarizationOff` | Notices shown on the page |
| `Load(meetingPath)` | Fills voices and meetings; selects `meetingPath` (from Meetings' "teach a voice") or the first; says "this meeting's audio is not kept" when that meeting is not in the list |
| `OnMeetingChanged` | Fills `Speakers` with `VoiceTeacher.Speakers(path)` minus labels that `VoiceTeacher.IsMe` recognizes; keeps the same speaker selected when the same meeting is reloaded |
| `LearnFromMeetingCommand` | `VoiceTeacher.FromTranscript(options, library, Name, path, speaker)` |
| `LearnFromAudioCommand` | Pick a `.wav/.mp3/.m4a/.aac/.wma/.mp4` file, `VoiceTeacher.FromAudio(...)` |
| `RemoveCommand(voice)` | Confirm, `library.Remove(name)`, `Save()`, reload |
| `DownloadModelsCommand` | Raises `ModelsNeeded` |
| `Describe(lesson)`, `Problem(lesson)` (internal static) | The result in the app's language (see below) |

**`LearnAsync(teach)`**: checks a name was typed and the speaker models exist, sets `IsBusy`, runs `teach` on a pool
thread (`Task.Run`, it computes voice embeddings), shows `Describe(lesson)`, on success a toast and clears the
name; I/O and data errors show their message; `finally` reloads the lists keeping the selected meeting.

**Why `IsMe` matters** (`d785746`): after the user renamed "Me" to "Eu", older meetings still had "Me" (and
"Me / Speaker 1" when the microphone was diarized). The page offered "Me" as somebody to teach. `IsMe` now
recognizes the current label, the defaults and the per-language labels (Me, Eu, Yo). Test
`AnOlderMeetingDoesNotOfferTheUserAsSomeoneToTeach`.

**Messages in the app's language.** `VoiceLesson` comes from Core with an English `Error` (the CLI's text) and a
`VoiceProblem` code. `Problem(lesson)` maps each code to a translated text; for `NoLines` and `NoSpeech` it
extracts the speaker's name from between the quotes of the English message (`Quoted`). `Describe` composes the
success text: samples learned (from the meeting's stored voice prints, or N seconds of speech), a "little speech"
warning, and "sounds like X (0.82)" for similar known voices. Test
`WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` checks every `VoiceProblem` has a text.

### PeopleView.xaml

Four sections: *Telling people apart* (diarization switch; speakers, thresholds and microphone rows disabled when
diarization is off; the speaker-models row with a busy ring and Download, or a green check); *Names in the text*
(three text boxes, voice threshold); *People Earshot knows* (a notice when diarization is off, an empty card or the
voice list with a delete icon per voice); *Teach a voice* (name, meeting, speaker + "Learn", "From a recording…";
the card is disabled while `Voices.IsBusy`). Below: busy ring and `Voices.Result`.

---

## AiViewModel and the AI sections

Files: [`ViewModels/AiViewModel.cs`](../../../../src/Earshot.App/ViewModels/AiViewModel.cs),
[`ViewModels/AiSections.cs`](../../../../src/Earshot.App/ViewModels/AiSections.cs),
[`Views/AiView.xaml`](../../../../src/Earshot.App/Views/AiView.xaml),
[`Views/AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs). User view: manual, *AI summaries*.
Background: [Language models, local and API](../02-fundamentals/05-language-models-local-and-api.md),
[Core details](core-details.md).

History: `248f6ef` gave AI summaries their own page; `fd3bf05` made it step by step ("choose who writes the
summaries, then the key and the model"); `c2bfd9b` split the page's single class into sections: "AiViewModel held
the key, the provider's model, the local models, 'write them all' and the agents in one class. They are now
ApiKeySection (Key.\*), ApiModelPicker (Model.\*), LocalModels (Local.\*), DescribeAllSection (All.\*) and
AgentsSection (Agents.\*); the page keeps the provider, Generate and the state."

### Small types in AiViewModel.cs

| Type | What it is |
|---|---|
| `LanguageModelItem(LanguageModel, LocalModels)` | A `DownloadableModel` row for a local LLM (`details.model.<name>` description, `SizeText`) |
| `ProviderChoice(Value, Label, Note, Icon)` | A "who writes them" card: this computer (`Laptop`) or a provider (`CloudOutline`); `ToString() => Label` |
| `ApiModelChoice(Id, Name, Note, Cost)` | A row of the provider's models: `From(ApiModel)` (tier "Best/Balanced/Cheapest" and "about US$ X per hour of meeting") or `Other()` (`Id = null`, "Another model"); `IsCustom => Id is null` |
| `AiState` | `Off`, `NeedsSetup`, `Ready` — the status line at the top |
| `KeyCheck` | `None`, `Checking`, `Works`, `Failed` — the last key test |

### AiViewModel (the page)

| Member | Meaning |
|---|---|
| `Providers` | "This computer", then one card per `ApiCatalog.Providers` (4 in total in the tests: local + Anthropic, OpenAI, Google) |
| `Provider` | `Details.Provider` (unknown values read as local). Setting it saves, closes the key box, forgets "Another model", refreshes, and if details are on but not ready, says what to do |
| `ApiProvider`, `UsesApi`, `UsesLocal` | The chosen provider or `null` |
| `ConnectTitle`, `PrivacyText` | "Connect Anthropic (Claude)"; what is sent and that it may cost money |
| `Generate`, `ShowInList` | `Details.Generate`, `Details.ShowInList` |
| `Ready`, `State`, `StateText` | `DetailsService.Ready(O, Vault)`; the line "On: Claude Opus 5.5 (Anthropic) writes the details after each meeting." or what is missing |
| `IsContactingProvider` (`[ObservableProperty]`) | A key test or "Load my models" is in progress (one at a time) |
| `Vault` | `ApiKeyVault` (Windows Credential Manager); tests pass their own vault name |
| `TestKey`, `ListModels` (internal) | Delegates defaulting to `ApiDetails.TestAsync` / `ListModelsAsync`; tests replace them "so nothing is sent" |
| `Key`, `Model`, `Local`, `All`, `Agents` | The five sections. `OnShown` also refreshes `Agents`: Claude's or Codex's settings can change outside the app |
| `Refresh()` | Refresh local rows, the key hint, the model list for the provider; forget the key test when local; raise provider-related properties |
| `OnStateChanged()` (internal) | Raise `Ready`, `State`, `StateText` and `All.StateChanged()` |

On `settings.Reloaded` each section's `Reload()` (`OnPropertyChanged(string.Empty)`) and `Refresh()` run.

### AiSection

```csharp
public abstract class AiSection(AiViewModel page) : ObservableObject
{
    protected AiViewModel Page { get; } = page;
    protected EarshotOptions O => Page.O;
    protected Notifier Notifier => Page.Notifier;
    internal void Reload() => OnPropertyChanged(string.Empty);

    protected void Set(Action<EarshotOptions> edit, [CallerMemberName] string? property = null)
    {
        Page.Save(edit);
        OnPropertyChanged(property);
    }
}
```

The same `Set` idea as `SettingsPage`, but saving **through the page** (validation, restart banner and errors stay in
one place). Views bind with a path through the section: `{Binding Key.KeyText}`, `{Binding Model.ApiModels}`.

### ApiKeySection (`Key.*`)

"The AI provider's key. It is typed only in the page's password box, kept only in the Windows Credential Manager
and shown only by its last characters ("…x9F2"); a tiny request tests it (no meeting is sent)."
See [Credential Manager](../08-concepts/credential-manager.md).

| Member | Meaning |
|---|---|
| `KeyHint` | The end of the saved key (`Vault.TryHint`), or `null`; its `On...Changed` raises `HasKey`, `KeyText`, `ShowKeyBox`, `ShowSavedKey` and the page state |
| `IsEditingKey` | "Replace" opened the box over a saved key |
| `HasKey`, `ShowKeyBox` (`!HasKey \|\| IsEditingKey`), `ShowSavedKey` | Which part of the card shows |
| `KeyText` | "Saved in Windows (…x9F2)" or where to get a key |
| `KeyCheck`, `KeyCheckText` | Result of the last test, shown under the key |
| `SaveKeyAsync(key)` | Validate the shape (`ApiKeyVault.Problem`), `Vault.Save`, log (without the key), close the box, update the hint, "saved", then **test it at once** |
| `CheckKeyCommand` | Read the key from the vault, `Page.TestKey(provider, model, key)` → Works ("works with Claude Opus 5.5") or Failed (the provider's explanation) |
| `RemoveKeyCommand` | Confirm, `Vault.Remove`, forget the test, refresh |
| `EditKeyCommand`, `CancelEditKeyCommand`, `OpenKeysPageCommand` | Open/close the box; open the provider's keys page |
| `ReadKey(provider)` (internal) | `Vault.Read`, or `null` with an error toast when the Credential Manager fails (`Win32Exception`) |

### ApiModelPicker (`Model.*`)

| Member | Meaning |
|---|---|
| `ApiModels` | The provider's best-known models, then "Another model" (`Fill(provider)`) |
| `OtherModels` | Models the key can use that are not in the known list ("Load my models") |
| `ApiModel` | The model ID in use for this provider (`Details.ApiModel(id)` / `SetApiModel`) |
| `SelectedApiModel` | The known model matching `ApiModel`, or the last line ("Another model") when the ID is not known **or** the user picked "Another model" (`_customPicked`) |
| `IsCustomModel`, `CustomModel` | Whether "Another model" is in use; the typed ID (used as soon as it is set) |
| `CostText` | "About US$ 0.10 per hour of meeting", or "see the provider's prices" for a custom model |
| `RefreshModelsCommand` | `Page.ListModels(provider, key)`, keep IDs not in the known list, toast "N models, M new" |
| `Changed()` (internal) | Forget a finished key test (it was for another model), raise all, update the page state |

Test `AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly` walks the whole card: pick Anthropic, see three known
models plus "Another model" with costs, reject `"not a key"`, save a key (tested once, the box closes, only
`…Q7rT` shows), switch model (the test result is forgotten), pick "Another model" and type an ID, load models,
check `config.json` has the provider and model **but not the key**, remove the key, go back to local.

### LocalModels (`Local.*`)

The language models that run on this computer (`DetailsCatalog.Models`) as `LanguageModelItem` rows, and
`UseGpu` (`Details.UseGpu`). `DownloadAsync` installs the `llama.cpp` runtime first when missing
(`DetailsSetup.InstallRuntimeAsync`), then the model; after a successful download, "the first model downloaded is
the one used, unless one in use is already there". `Use` sets `Details.Model`.

### DescribeAllSection (`All.*`)

| Member | Meaning |
|---|---|
| `Service` | The shared `DetailsService` (its `IsRunning`/`ProgressText` changes re-raise this section's state) |
| `CanDescribeAll` | Ready and not running |
| `StatusText` | Progress while running; otherwise what the button does, or what is missing |
| `DescribeAllCommand` | `TranscriptLibrary.WithoutDetails(dir, agentDetails: FromSummary)` on a pool thread; none → "every meeting has details"; else `Service.RunAsync` and "N written, M failed" or the error |
| `CancelCommand` | `Service.Cancel()` |

### AgentsSection (`Agents.*`)

`FromSummary` (`Details.FromSummary`: an AI agent's `.summary.md` counts as the meeting's details), then who can search
the meetings:

| Member | Meaning |
|---|---|
| `Claude`, `Codex` | An `AgentLink` each ([`AgentLink.cs`](../../../../src/Earshot.App/ViewModels/AgentLink.cs)): `IsFound`, `IsConnected`, `StatusText` ("Connected", "Connected only in: …", "Not connected", "… was not found on this computer") and `ToggleCommand`, the button *Connect* / *Disconnect*. With `IsPartial` (Claude connected in its app and not in Claude Code, or the other way round), *Connect* does the missing place and a second button, `DisconnectCommand`, undoes the other |
| `McpEntry`, `CopyMcpCommand` | For other tools (Cursor, VS Code...): the JSON entry of Earshot's MCP server, put on the clipboard |

`AgentLink` only looks through `AgentConnector`; to change something it runs `earshot connect <agent>` (`--remove` to
disconnect) without a window, says the result in a toast and looks again. See
[Agent skill](agent-skill.md#connecting-claude-and-codex-earshot-connect) and
[JSON-RPC and MCP](../08-concepts/json-rpc-and-mcp.md).

### AiView and its code-behind

**XAML structure.** Header; a status card (icon by `State`: grey minus, green check, orange alert; `StateText`);
*Meeting details* card (Generate, Show in list, "Write details for all" with ring, Cancel and button); "WHO WRITES
THEM" header with a `HelpButton`; a `ListBox` styled `E.ChoiceList` + `E.ChoiceCard` in a two-column `UniformGrid`
bound to `Providers`/`Provider`; then **either** the provider card (`UsesApi`) **or** the local card (`UsesLocal`);
then *AI agents*.

The provider card: title and privacy notice; step 1 "API key" row (Get a key ↗ when no key; Test, Replace and a
delete icon when saved); the password box row (visible when `ShowKeyBox`); the last test's result (collapsed when
`KeyCheck` is `None`); step 2 "Model" row with cost and "Load my models"; the models `ListBox` (`E.ChoiceRow`,
radio-like). Inside the item template, the "Another model" row contains an **editable `ComboBox`** shown by a
`MultiDataTrigger` only when the row is the custom one *and* it is selected; its `Text` binds to
`DataContext.Model.CustomModel` of the `UserControl` with `UpdateSourceTrigger=LostFocus`.

**Code-behind** ([`AiView.xaml.cs`](../../../../src/Earshot.App/Views/AiView.xaml.cs)):

```csharp
private async void SaveKey_Click(object sender, RoutedEventArgs e)
{
    var key = KeyBox.Password;
    KeyBox.Clear();
    if (key.Length > 0 && Page is { } page)
    {
        await page.SaveKeyAsync(key);
    }
}
```

| Handler | Why it is code-behind |
|---|---|
| `SaveKey_Click` | `PasswordBox.Password` cannot be bound. The key is read, the box is emptied **before** saving, and the string goes straight to the vault; no view-model property ever holds it. `async void` is the accepted form for event handlers. |
| `KeyBox_KeyDown` | Enter saves; Esc cancels when replacing |
| `ReplaceKey_Click` | Clear, `EditKeyCommand`, then focus the box with `Dispatcher.BeginInvoke(..., DispatcherPriority.Input)` — after the binding has made it visible |
| `CancelKey_Click` | Clear the box, `CancelEditKeyCommand` |
| `CustomModel_KeyDown` | Enter pushes the typed ID to the view-model now (`GetBindingExpression(ComboBox.TextProperty).UpdateSource()`) instead of on focus loss |
| `CustomModel_SelectionChanged` | Picking an ID from "Load my models" updates the text *after* the selection; push it at `Background` priority so the new text is sent |

---

## TasksViewModel and TasksView

Files: [`ViewModels/TasksViewModel.cs`](../../../../src/Earshot.App/ViewModels/TasksViewModel.cs),
[`Views/TasksView.xaml`](../../../../src/Earshot.App/Views/TasksView.xaml). User view: manual, *Task detection*.
Where the tasks come from (the detector, `tasks.json`, the links): [Core task detection](core-task-detection.md).

"The tasks found in the meeting being recorded and in recent ones, each one sent to the Codex or Claude app (or a
tool of the user's) only when the user clicks. Its settings are on their own page ("AI tasks")." The page edits no
setting: it reads `TaskDetection.*` and writes only the meetings' task files.

### Small types in TasksViewModel.cs

| Type | What it is |
|---|---|
| `TasksState` | `Off`, `NeedsSetup`, `Ready`, `Listening` — the status line at the top of **both** task pages |
| `TaskCard(owner, filePath, meeting, task)` | A `DetectedTask` as a card. `Title` ("Task marked at 00:12:34" for a shortcut mark with no quote yet), `Meta` ("00:12:34 · asked by Ana · Financeiro · found 18 s after"; "found at the end" for a task of the final reading; "likely" for `Confidence == "medium"`), `Description`, `Quote` (in quotes), `Questions` (one "• " line each), `Folder`, `IsNew`, `IsDismissed`, `StateText` ("Sent to Codex at 10:32", `Sent with "ChatGPT" at …` for a tool, "Set aside"). Commands `CopyPrompt`, `Dismiss`, `Restore`. |
| `SendButton(Text, Tip, IsMain, Command)` | One send button: "Codex", "Claude" or a tool's name, the tip "Send to Codex", and whether it is the main (first) one. A card builds one per `SendTargets()` in its constructor. |
| `TaskMeeting(owner, filePath, file, cards)` | The tasks of one meeting: `Title` (the window title, else the app), `Subtitle` ("Now · 3 tasks", "Now, detection paused · …", or the start date and time; while live, the last check's error), `IsLive` (state not `Done`), `HasNoTasks`, `Following` (two-way; off calls `SetPaused`) |
| `TasksStatus` (internal static) | `Problem(o)`: why detection cannot run — transcription off, no API key for the provider ("save it on the AI summaries page"), or the local model not downloaded (`DetailsCatalog.Missing`); `null` when it can run or is off. `Describe(o, problem, status)`: `Off`; `NeedsSetup` with the problem; `Listening` when `status.Tasks.State` is `listening`, `finishing`, `error` or `paused`; else `Ready`, with the model ID (`TaskModels.ModelId`). |

### TasksViewModel (the page)

A `SettingsPage` (for `O` and `Notifier`) and an `IPageShown`.

| Member | Meaning |
|---|---|
| `Meetings`, `HasMeetings` | `ObservableCollection<TaskMeeting>` |
| `State`, `StateText` (`[ObservableProperty]`) | From `TasksStatus.Describe` |
| `OpenLink`, `CopyText`, `IsInstalled`, `CanOpenToolOverride` (internal) | Default to `AgentHandoff.Open`, `Clipboard.SetText`, `AgentHandoff.IsInstalled` and `AgentHandoff.CanOpen`; tests replace them so nothing opens |
| `SendTargets()`, `DisplayName(target)` (internal) | `TaskDetectionOptions.SendTargets()` (the buttons, main one first); `AgentHandoff.DisplayName` |
| `Refresh()` | Reads the task files again (below). Runs in the constructor, on `settings.Reloaded`, when shown, and after each action |
| `Send`, `Copy`, `SetState`, `SetPaused` (internal) | What the buttons and the meeting's switch do (below) |

**Following the recorder.** The constructor subscribes `OnStatus` to `StatusMonitor.Updated` (every 600 ms).
`OnStatus` compares `(status.Tasks.File, status.Tasks.Revision)` with the last pair seen. Only a new pair calls
`Refresh()`; otherwise only the status line is updated. `status.json` never carries what was said, only paths,
counts and the revision.

**`Refresh()`**, in order:

1. `TaskStore.All(transcriptsDir, status.Tasks.File)` (the live file first), without duplicates. Each file is
   loaded; it is kept if the meeting is not `Done` or started in the last 7 days (`Recent`), up to 12
   (`MaxMeetings`). An `IOException` or `UnauthorizedAccessException` (a disk that was removed) keeps what was read.
2. Live meetings first, then the newest; an ended meeting with no task is left out.
3. `Shown(...)` serializes to JSON what the cards show (path, title, app, state, paused, start, error, tasks), the
   send buttons' names and the app's language. **Only when this key changed** is `Meetings` cleared and every card
   made again (in a meeting: set-aside tasks last, then the latest first). Each check of a meeting bumps the
   revision and rewrites the file; rebuilding then would close a tooltip and lose the focus and the button under the
   mouse every 15 s (test `A_check_that_changes_nothing_shown_keeps_the_cards`).
4. `TasksStatus.Problem` and `Describe` for the status line.

**`Send(card, target)`**, behind each send button:

1. `AgentHandoff.Prompt(task, meeting, options, language)`, copied at once (`TryCopy`: a busy clipboard,
   `ExternalException`, is ignored; the link carries the prompt anyway).
2. For `codex` and `claude`, `IsInstalled(target)`; for a tool, `CanOpenTool(target)`. If not: "Could not find what
   opens "X" on this computer. The prompt was copied", and stop.
3. `AgentHandoff.LinkFor(target, prompt, folder, title, options)`; `null` → an error with `tasks.tools.badlink`.
4. `OpenLink(link)`; a `Win32Exception` or `InvalidOperationException` → "Could not open X (…). The prompt was copied."
5. `Change(..., f => AgentHandoff.MarkSent(f, card.Id, target))`: the task becomes `Sent`, with `SentTo = target`
   and `SentAt = now`, in the file.
6. "Opened in X with the prompt written: read it and send it there. It was copied too." For Codex, when
   `AgentHandoff.CodexTrusts(folder)` is false, a note that Codex will ask to trust the folder. Then `Refresh()`.

The prompt is **written, not sent**: the user reads it in the agent's app and sends it there.

**`Copy`** copies the prompt ("Prompt copied."). **`SetState`** (Dismiss, Restore) sets `TaskState.Dismissed` or
`New`. **`SetPaused`** (the meeting's switch) sets `TaskFile.Paused`; the detector then neither speeds up the live
passes nor checks that meeting. All of them go through `Change(path, meeting, change)` →
`TaskStore.UpdateMeeting(path, sessionId, transcriptsDir, change)`: the file where the page read it, or next to the
transcript when the meeting ended and its file moved meanwhile. `null` → "This meeting's tasks are no longer
there"; an `IOException` or `UnauthorizedAccessException` → its message. A failure is said, never thrown.

### TasksView.xaml

- Header (`nav.tasks`, `tasks.intro`), then a **status card**: an icon chosen by `DataTrigger`s on `State` (grey
  minus for `Off`, green check for `Ready`, red `EarHearing` for `Listening`, orange alert for `NeedsSetup`),
  `StateText`, and a **Settings** button that calls the window's `NavigateCommand` with `tasksettings`.
- "TASKS FOUND", an empty card ("No tasks in the last 7 days…") when `HasMeetings` is false, and an `ItemsControl`
  of meetings. Each meeting: a red dot and the switch "Detect tasks in this meeting" while `IsLive`, title,
  subtitle, a "No task yet" card, and an `ItemsControl` of cards.
- A **card** (`E.CardStyle`, opacity 0.55 when set aside): icon, title, meta, description, the quote in italics, an
  `E.Notice` "The agent will ask you first:" with the questions, the folder. While `IsNew`: the `SendButtons` in a
  `WrapPanel` (each item holds an `E.AccentButton` with the `Send` icon and an `E.Button` with `SendOutline`;
  `IsMain` shows one of them), then Copy and Dismiss. Otherwise: a check, `StateText`, and link buttons "Copy
  prompt" and, when set aside, Restore. Every button has `AutomationProperties.Name` (the send buttons use `Tip`).

---

## TaskSettingsViewModel and TaskSettingsView

Files: [`ViewModels/TaskSettingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/TaskSettingsViewModel.cs),
[`Views/TaskSettingsView.xaml`](../../../../src/Earshot.App/Views/TaskSettingsView.xaml). User view: manual, *Task
detection* (Settings). "AI tasks": "the settings of task detection (off by default: with it off, Earshot works as
without it). Who reads the meeting, which buttons each task shows and where they open it, and how fast."

### ProjectRow and ToolRow

| Type | Members |
|---|---|
| `ProjectRow(owner, TaskProject)` | `Name`, `Path`, `Keywords` (shown as `"a, b"`, split on `,`); each setter trims and calls `owner.SaveProjects()`. `BrowseCommand` (folder picker through `IDialogs`), `RemoveCommand`. |
| `ToolRow(owner, TaskTool)` | `Name`, `Link` (setters trim and call `owner.SaveTools()`); `Problem` (`[ObservableProperty]`, `""` while fine or still empty); `IsComplete`; `RemoveCommand`. |

Rows edit their own copies; the page saves only what is complete:

- **`SaveProjects()`** saves the projects with both a name and a folder; a new row waits until it has both
  (test `A_project_is_saved_once_it_has_a_name_and_a_folder`).
- **`SaveTools()`** checks every row: no name or more than 40 characters (`tasks.tools.noname`), the name of
  another button or of `codex`/`claude` (`TaskDetectionOptions.Targets`, case ignored; `tasks.tools.samename`), a
  link `AgentHandoff.LinkProblem` refuses (`tasks.tools.badlink`). Only rows with no problem are saved; then
  `TargetsChanged()`. At most `TaskDetectionOptions.MaxTools` (5) rows (`CanAddTool`).

### TaskSettingsViewModel

| Property | Setting (`TaskDetection.*`) | Control |
|---|---|---|
| `Enabled` | `Enabled` | Switch |
| `Sensitivity`, `Notify` | `Sensitivity` (`strict`, `normal`, `broad`), `Notify` (`each`, `quiet`, `off`); labels `tasks.sensitivity.<value>`, `tasks.notify.<value>` | Combo boxes |
| `Hotkey` | `Hotkey` (trimmed) | Text box |
| `KeepDays` | `KeepDays` | Number 0–3650 |
| `Provider` | `Provider`: `summaries` ("Same as AI summaries"), `local`, or one per `ApiCatalog.Providers` | Combo box |
| `Model`, `Models`, `UsesApi` | For a provider (`TaskModels.Provider` resolves `summaries`): `AnthropicModel`, `OpenAIModel` or `GoogleModel`; `Models` lists its known models, cheapest first. Locally the model is `Details.Model` and cannot be set here. | Editable combo box, shown only when `UsesApi` |
| `PrivacyText` | What leaves the computer: with a provider, every few seconds, the lines just transcribed and the `ContextMinutes` before them, the meeting's title, the tasks already found and the projects' names and keywords (shown again when `ContextMinutes` changes); locally, nothing | Notice |
| `ShowCodex`, `ShowClaude` | `ShowCodex`, `ShowClaude`; `CodexText`/`ClaudeText` say "Installed" or "Not installed: the prompt is only copied" | Switches |
| `ClaudeApp` | `ClaudeApp` (`code`: the Code tab in the folder; `chat`) | Combo box, disabled while the Claude button is hidden |
| `Target`, `Targets`, `HasTargets`, `TargetText` | `Target`: the main button, among the buttons shown (Codex, Claude, then the tools); `TargetText` warns when none is shown | Combo box |
| `DefaultFolder`, `BrowseFolderCommand` | `DefaultFolder` (empty → `null`) | Text box and Browse |
| `Tools`, `AddToolCommand` / `Projects`, `AddProjectCommand` | `Tools` / `Projects` | Rows (above) |
| `PromptTemplate`, `ResetPromptCommand` | `PromptTemplate`; `null` shows `AgentHandoff.DefaultTemplate(language)`, and saving that text unchanged (or an empty box) stores `null` again | Multi-line text box |
| `IntervalSeconds`, `FastMargin`, `ContextMinutes` | `IntervalSeconds`, `FastMargin`, `ContextMinutes` | Number 5–120 (step 5), switch, number 0–10 |

**The main button follows the buttons shown.** `TargetsChanged()` runs after `ShowCodex`, `ShowClaude` or a tool
changes: when the first of `SendTargets()` is not `Target`, it saves it as `Target` ("when the main one is hidden,
the first shown takes its place"); `LoadTargets()` rebuilds `Targets` only when values or labels changed (test
`The_buttons_follow_the_settings_and_the_main_one_comes_first`).

The status line is the Tasks page's (`TasksStatus`): `RefreshState()` recomputes the problem (constructor,
`Enabled`, `Provider`, reload, shown), `StatusMonitor.Updated` only re-describes it. On `settings.Reloaded`
projects, tools and targets are loaded again; `OnShown` also checks again which apps are installed.

### TaskSettingsView.xaml

Header (`nav.tasksettings`, `tasks.settings.intro`), the same status card as Tasks (without the Settings button),
then: *Detection* (on, sensitivity, notifications, shortcut, keep days); *Who reads the meeting* (an `E.Notice`
with `PrivacyText`, then language model and model); *Where tasks go* (Codex button, Claude button, Claude opens,
main button, default folder); *Other tools* and *Projects* (a header with a `HelpButton` and an "Add" link, then
an empty card or a card of rows with the first-row divider trick; a tool's `Problem` shows in red under it through
the local `ProblemText` style, collapsed while empty); *Prompt sent to the agent* ("Restore the default", a 170 px
multi-line box); *Speed*. The rows' text boxes and the prompt use `UpdateSourceTrigger=LostFocus`: a value is saved
when the field is left, not at every key.

---

## FilesViewModel and FilesView

Files: [`ViewModels/FilesViewModel.cs`](../../../../src/Earshot.App/ViewModels/FilesViewModel.cs),
[`Views/FilesView.xaml`](../../../../src/Earshot.App/Views/FilesView.xaml). User view: manual, *Files*.

| Property / command | Setting |
|---|---|
| `TranscriptsDir`, `ChooseTranscriptsDirCommand`, `OpenTranscriptsCommand` | `Output.TranscriptsDir` (folder picker starts in the expanded path) |
| `TranscriptAudio` | `Output.TranscriptAudio` mapped to one of four choices (below) |
| `KeepAudio` | `Audio.KeepAudio` |
| `RecordingsDir`, `OpenRecordingsCommand` | `Output.ExpandedAudioDir` (read-only here) |
| `RetentionDays`, `DeleteAudio`, `DeleteTranscripts` | `Retention.*` (0–3650 days; 0 = keep forever) |
| `DeleteMp3`, `KeepsTranscripts` | `Retention.DeleteTranscriptAudio`: delete old MP3s even when the texts are kept. On and locked while `DeleteTranscripts` is on, since a deleted transcript takes its MP3 along |
| `ConfigPath`, `OpenConfigCommand`, `LogsDir`, `OpenLogsCommand` | `config.json` and the logs folder |

`TranscriptAudio` turns a list into a choice and back:

```csharp
get => O.Output.TranscriptAudio.Count switch
{
    0 => "none",
    3 => "all",
    1 when O.Output.TranscriptAudio[0] == TranscriptAudioKinds.Meeting => "meeting",
    _ => "tracks",
};
set => Set(o => o.Output.TranscriptAudio = value switch
{
    "none" => [],
    "all" => [.. TranscriptAudioKinds.All],
    "tracks" => [TranscriptAudioKinds.Me, TranscriptAudioKinds.Others],
    _ => [TranscriptAudioKinds.Meeting],
});
```

Tests `AudioNextToTheTextMapsToTheConfiguration` and `AllThreeAudioFiles`. See [Core retention](core-retention.md)
for what clean-up may delete.

---

## PreferencesViewModel and PreferencesView

Files: [`ViewModels/PreferencesViewModel.cs`](../../../../src/Earshot.App/ViewModels/PreferencesViewModel.cs),
[`Views/PreferencesView.xaml`](../../../../src/Earshot.App/Views/PreferencesView.xaml). User view: manual,
*Preferences*.

### AccentOption

`record AccentOption(AccentChoice Value, string Label, Brush Swatch)` with `ToString() => Label` "what a screen
reader says for the item". The combo box's item template draws a 14 px circle filled with `Swatch` and the label.

### PreferencesViewModel

Two kinds of preferences on one page:

| Property | Stored in | Effect |
|---|---|---|
| `UiLanguage` | `app.json` (`AppPreferences.Language`) | Saved; if the resolved language differs from the current one, `ReopenRequested` → `App.Reopen(..., "preferences")` |
| `Theme`, `Accent` | `app.json` | Saved and `ThemeService.Apply` at once (`ApplyLook`) |
| `Notifications` | `config.json` `Output.Notifications` | Windows notifications from the recorder |
| `AutoCheck`, `AutoInstall` | `config.json` `Updates.*` (restart-only) | Automatic updates; *Install automatically* is disabled when checking is off |
| `OnSessionComplete` | `config.json` `Output.OnSessionComplete` | Command after each meeting (empty → `null`) |

`Accents` is built once in the constructor from every `AccentChoice`, with a frozen swatch brush of
`ThemeService.AccentColor(a)` (for "Same as Windows", Windows' accent at that moment). `Languages` lists
"Same as Windows", then each language **in its own name** ("Português (Brasil)", "English", "Español") — a person who
cannot read the current language can still find theirs.

`UiLanguage`'s setter returns early when the value is unchanged; this matters because combo boxes write back the
same value when the page loads.

---

## AboutViewModel and AboutView

Files: [`ViewModels/AboutViewModel.cs`](../../../../src/Earshot.App/ViewModels/AboutViewModel.cs),
[`Views/AboutView.xaml`](../../../../src/Earshot.App/Views/AboutView.xaml).

Not an `ObservableObject` (nothing changes). `Repository` is the project's GitHub URL constant; `Version` is
`AppInfo.Version`; `OpenLinkCommand(url)` opens a full URL, or prefixes a relative one (`/issues/new`,
`/releases`, `/blob/main/docs/manual.md`) with the repository. The user guide link is itself a translated string
(`about.guide.link`), so each language opens its own manual (`manual.md`, `manual.pt-BR.md`, `manual.es.md`).

The view: a card with logo, "Earshot" + version (two `Run`s), tagline and privacy note; a *Help* card of
`SettingRow`s with `Description` instead of `Info` (these rows have no "?"); a *Credits* card with a
`Hyperlink` to the project whose layout inspired the window, bound to `OpenLinkCommand`.

---

## Polling and refresh, in one table

| What | When it is read again |
|---|---|
| Recorder state, levels, queue, failures | Every 600 ms (`StatusMonitor` → `MainViewModel.Refresh`, `HomeViewModel.Refresh`) |
| Recent meetings (Home) | When the latest transcript changes, when Home is shown, on settings reload |
| Meetings list | When shown, on query (300 ms debounce) or period change, after details were written |
| Settings on every page | `config.json` re-read on each page selection if it changed (`ReloadIfChanged`), then `Reloaded` |
| Models, CUDA, speaker models | When Models/AI is shown, after downloads, on settings reload |
| Voices and teachable meetings | When People is shown, after learning or removing |
| Task cards | On a poll whose `status.Tasks` file or revision changed, when Tasks is shown, on settings reload, after each button; the cards are made again only when what they show changed |
| Task status line (both task pages) | Every 600 ms from `status.Tasks`; what blocks detection (`TasksStatus.Problem`) on refresh, shown and reload |
| Codex / Claude installed | When AI tasks is shown |
| App version vs recorder version | Each poll, acted on once per new recorder version |

## What if...?

| Situation | What happens |
|---|---|
| The recorder is stopped | Banner "Earshot is not running…" with Start; Home shows Stopped and a Start button; the footer dot is grey. |
| The recorder started but has not written `status.json` | `Kind` is `Starting` ("Starting…"). |
| The setup window is closed during the download | Nothing was saved, so the next start shows the setup again; the download continues where it stopped. |
| The assistant chosen in the setup cannot be connected | The setup ends all the same, and a message says to click *Connect* on the AI summaries page. |
| A value outside the validator's range is typed (e.g. 99 speakers) | Not saved, the old value comes back, the toast is an error (`AnInvalidValueShowsAnErrorAndKeepsTheOldOne`). The `NumericUpDown` ranges in the views prevent most of these. |
| A restart-only setting changes (trigger mode, screenshots, updates) | Saved; "Some changes take effect after Earshot restarts" with *Restart now* (`ARestartOnlyChangeShowsTheRestartBanner`). Restarting while busy asks first. |
| The configured microphone is unplugged | It stays selected, labelled as not found; the recorder uses the Windows default and logs it. |
| A search is typed quickly | Only the last query runs (cancel + 300 ms debounce); late results are dropped. |
| "Write details" is pressed on two pages | One `DetailsService` is shared; the second call returns at once while `IsRunning`, and both pages hide or disable their buttons. |
| The meeting chosen for "teach a voice" has no audio left | The People page says the audio was not kept (`people.noaudio`). |
| A provider key is wrong | The test shows the provider's explanation under the key; details stay "needs setup" only if no key is saved (`Ready` checks that a key exists, not that it works). |
| The Credential Manager cannot be read | `ReadKey` shows "details.key.error" and returns `null`; no request is sent. |
| The user changes the interface language | The window closes and a new process opens on Preferences in the new language. |
| An update is installed while a meeting is recorded | The recorder is not restarted ("restarts … when the current meeting is done"); the window reopens as the new app. |
| A task is sent to an app that is not installed | The prompt is copied, the toast says what could not be found, and the task stays new (`Without_the_app_only_the_prompt_is_copied`). |
| A task is sent to Codex in a folder Codex does not trust yet | The toast adds that Codex will ask to trust the folder (answer yes to keep the prompt). |
| A card is clicked just as its meeting ends | `TaskStore.UpdateMeeting` finds the file next to the transcript by its session; if it is gone, "This meeting's tasks are no longer there". |
| A meeting is checked again and nothing changed on its cards | The revision changes, the files are read, but the cards are not made again: tooltips and focus stay. |
| Every send button is hidden | Cards show only Copy and Dismiss; AI tasks says "No send button is shown" under Main button. |

## Settings that affect this module

Every page edits `EarshotOptions` through `SettingsService`; the keys, defaults and validation are on
[Core configuration](core-configuration.md). Map of page → keys:

| Page | `config.json` keys |
|---|---|
| Recording | `Trigger.Mode`*, `Trigger.StartSeconds`, `Trigger.GraceSeconds`, `Trigger.CutAfterRelease`, `Trigger.MinSessionSeconds`, `Audio.MicDevice`, `Audio.CaptureSystemAudio`, `Audio.FollowAppOutput`, `Screenshots.Enabled`*, `Screenshots.Hotkey`*, `Screenshots.Sound`* (+ the `Run` registry entry) |
| Apps | `Output.AppNames`, `Trigger.IgnoredApps` |
| Transcription | `Transcription.Enabled`, `.Language`, `.WhileRecording`, `.WhileRecordingOnBattery`, `.Vocabulary`, `.InitialPrompt`, `.FilterHallucinations`, `.RemoveEcho`, `Model.UseVad` |
| Models | `Model.Name`, `Model.Path` (cleared), `Model.UseGpu` |
| People | `Transcription.Diarization`, `.Speakers`, `.DiarizationThreshold`, `.DiarizeMicrophone`, `.VoiceThreshold`, `Output.MeLabel`, `.OthersLabel`, `.SpeakerLabelTemplate` |
| AI summaries | `Details.Generate`, `.ShowInList`, `.Provider`, `.Model`, `.UseGpu`, `.FromSummary`, the per-provider API model |
| Tasks | None (reads `TaskDetection.*` and `Output.TranscriptsDir`; writes the task files) |
| AI tasks | `TaskDetection.Enabled`, `.Sensitivity`, `.Notify`, `.Hotkey`, `.KeepDays`, `.Provider`, `.AnthropicModel`, `.OpenAIModel`, `.GoogleModel`, `.ShowCodex`, `.ShowClaude`, `.ClaudeApp`, `.Target`, `.DefaultFolder`, `.Tools`, `.Projects`, `.PromptTemplate`, `.IntervalSeconds`, `.FastMargin`, `.ContextMinutes` |
| Files | `Output.TranscriptsDir`, `Output.TranscriptAudio`, `Audio.KeepAudio`, `Retention.Days`, `.DeleteAudio`, `.DeleteTranscriptAudio`, `.DeleteTranscripts` |
| Preferences | `Output.Notifications`, `Updates.AutoCheck`*, `Updates.AutoInstall`*, `Output.OnSessionComplete` (+ `app.json`) |
| Setup | `Transcription.Language`, `.Diarization`, `Model.Name`, `Model.Path`, `Output.TranscriptsDir`, the three labels, `Details.Generate`, `Retention.*`, `TaskDetection.ShowClaude`, `.ShowCodex`, `.Tools`, `.Target` (+ the language in `app.json`) |

\* restart-only (`LiveConfig.RestartOnly`).

## Tests

All in [`tests/Earshot.App.Tests/`](../../../../tests/Earshot.App.Tests/).

| Test class / method | What it proves |
|---|---|
| `ViewsTests.Every_page_loads` (dark+purple, light+orange) | Every page builds and lays out with the real styles, with **no binding error** (a `TraceListener` on `PresentationTraceSources.DataBindingSource` fails the test, from `c2bfd9b`); every visible button has an accessible name; no list item reads as its type name; every settings row has a "?" whose name contains the label, whose help text is `Info`, whose tooltip stays open, and which opens on Invoke. The AI page is loaded with and without a provider. |
| `ViewsTests.The_main_window_shows_every_page_and_says_its_title` | Screen readers hear the sidebar entries as the pages' titles; every page can be selected and laid out |
| `ViewsTests.The_first_run_window_loads`, `The_first_run_window_changes_its_language_at_once` | `SetupWindow` lays out in both looks, one step at a time; picking a language shows the window in it, with the answers kept |
| `ViewsTests.A_meeting_shows_what_the_agent_summary_says` | A meeting with an agent `.summary.md` shows its subject, tags and people |
| `StateTests` | `StatusMonitor.Describe`, `HomeViewModel.Describe` strings, `Durations.Short`, which pages implement `IPageShown` |
| `AppsTests` | The Apps page: which apps are listed, names saved and cleared, the switch, wider entries ("steam"), `OnlyApps` |
| `SettingsTests` (page-level) | `FilesViewModel.TranscriptAudio` mapping; invalid `Speakers` is undone with an error; trigger mode raises the restart banner; an unplugged microphone is listed as missing; older meetings do not offer the user as a speaker |
| `DetailsTests` | `WithDetails`; `MeetingItem` titles and sources; tag search quoting; the AI page's switches save and a model must be downloaded; the full provider/key/model flow with a private vault and fake `TestKey`/`ListModels` |
| `DownloadableModelTests` | `CanDownload`/`CanUse`/`IsReady` rules and notifications; commands call the owner; `RunDownloadAsync` success, the expected failures, and unexpected errors re-thrown |
| `SetupTests` | `UseLabelsFor` for pt, es, other languages and labels already changed |
| `SetupDownloadTests` | The setup with a fake download and recorder: settings saved only after the download; a failure keeps the setup open and is tried again; another model stops the download and starts its own; by default only old audio goes and no assistant is connected; the assistant is connected at the end and is the tasks' main button; the meetings follow the app's language. Also the texts of the progress, of each failure and of the missing files' banner |
| `AgentLinkTests` | One button connects and disconnects; a failure is said; Claude connected in one place only; an agent that is not here cannot be connected |
| `TasksTests` | Cards of a recent meeting and the status line in the app's language; a check that changes nothing shown keeps the cards; sending opens `codex://` or `claude://code/new?` with the prompt, copies it and marks the task sent; buttons follow the settings, main one first; a tool of the user's becomes a button only with a valid link; without the app only the prompt is copied; Dismiss and Restore are saved; Off says so and turning it on is saved; a project is saved once it has a name and a folder |

The two task views are not in `Every_page_loads`; they are laid out (with the binding-error check) by
`The_main_window_shows_every_page_and_says_its_title`, which selects every page of the sidebar.

`ViewsTests` runs on one STA thread with its own `Application` (`Support/WpfApp.cs`): "a process can have only one",
so every view test runs on it, one at a time. Views are shown at `Left = -10000`, not in the taskbar and not
activated, so a developer's screen is not disturbed. See [Tests](../04-tests/01-tests.md) and
[Automated tests](../08-concepts/automated-tests.md).

## Self-check

1. Why do Recording, Files, Preferences and About not implement `IPageShown`, while Home and Meetings do?
   <details><summary>Answer</summary>They only show settings, which are refreshed by `SettingsService.Reloaded`
   (raised by `ReloadIfChanged` when a page is selected). Home, Meetings, People, Transcription, Models and AI show
   things that change outside the settings (transcripts, voices, downloaded files), so they reload when shown.</details>
2. You type "budget" in the Meetings search. How many searches run, and why does a slow early search not overwrite
   the final result?
   <details><summary>Answer</summary>Each keystroke cancels the previous `CancellationTokenSource` and waits 300 ms
   before searching, so typically one search runs. A search that already started and finishes late sees its token
   cancelled after the `await` and returns without touching `Items`; only the latest load turns the busy ring off.</details>
3. How does the "teach a voice" icon on a meeting card end up on the People page with that meeting selected?
   <details><summary>Answer</summary>The icon's command is `MeetingsViewModel.TeachVoiceCommand` (reached via the
   `ListBox`'s `DataContext`) with the item as parameter; it raises `TeachVoiceRequested`, which `MainViewModel`
   handles with `Navigate("people")` and `People.Load(meeting.Path)`; `VoicesViewModel.Load` selects that meeting if
   its audio is still kept.</details>
4. Where does the API key live between the moment it is typed and the moment it is used for a test?
   <details><summary>Answer</summary>In the `PasswordBox`, then in a local variable of `SaveKey_Click` (the box is
   cleared at once), then `ApiKeyVault.Save` writes it to the Windows Credential Manager. `CheckKey` reads it back
   from the vault with `ReadKey` for the request. No view-model property and no file holds it; the test checks
   `config.json` does not contain it.</details>
5. Why are the speaker models' state and download in `ModelsViewModel` although they are shown on the People page?
   <details><summary>Answer</summary>So that one object owns all non-Whisper downloads with one busy flag
   (`IsDownloadingExtras`): the speaker models and the "models missing" banner never download at the same time, and
   the busy rings on both pages follow the same flag. `PeopleViewModel` receives the same `ModelsViewModel`
   instance.</details>
6. What does `StatusMonitor.Describe` return when the recorder is recording and two meetings wait in the queue,
   and why?
   <details><summary>Answer</summary>`EngineKind.Recording`: the switch arms are ordered by priority and the
   Recording arm comes before the Working (queue) arm.</details>
7. Why does `MainViewModel` keep `_seenRecorderVersion`?
   <details><summary>Answer</summary>`Refresh` runs on every poll. Without it, a version mismatch would be logged
   and checked against the file stamp every 600 ms; with it, the comparison runs once per new recorder version.</details>
8. During a meeting the detector rewrites `tasks.json` at each check. Why does the mouse not lose the button it is on?
   <details><summary>Answer</summary>`TasksViewModel` reads the files again when `status.Tasks.Revision` changes, but
   makes the cards again only when the `Shown` key (what the cards show, the buttons' names, the language) changed. A
   check that found nothing new leaves the same `TaskCard` objects in place, so tooltips, focus and hover stay.</details>
