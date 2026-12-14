# App shell and services

[← Screenshots](cli-screenshots.md) · [Modules](README.md) · [Home](../README.md) · Next: [App pages →](app-pages.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

Folder: [`src/Earshot.App/`](../../../../src/Earshot.App/) (everything except `ViewModels/` and `Views/`, which
are on [App pages](app-pages.md))

```
src/Earshot.App/
├── App.xaml                  ← the Application: shutdown mode and the five merged resource dictionaries
├── App.xaml.cs               ← startup: one-window rule, settings, first run or main window, open on a page asked for, reopen after update/language change
├── app.manifest              ← asInvoker, Windows 10/11, per-monitor DPI awareness (PerMonitorV2)
├── Earshot.App.csproj        ← WinExe + WPF, single-file publish (not trimmed), MahApps, IconPacks, CommunityToolkit.Mvvm
├── Controls/
│   ├── Converters.cs         ← InverseBoolToVisibilityConverter, NotConverter
│   ├── HelpButton.cs         ← the round "?" that shows a setting's help (mouse, click, Tab+Enter, Esc) and names itself for screen readers
│   ├── IconLabel.cs          ← a button's content: icon then text, never a Tab stop
│   └── SettingRow.cs         ← SettingRow (one setting: name, "?", description, control; a named UI Automation group), PageHeader, SettingsCard
├── Localization/
│   ├── Loc.cs                ← AppLanguage, LanguageChoice, Loc (language choice, T/F/Optional, culture), TExtension ({l:T key})
│   └── Strings.cs            ← the 593 texts, each in English, Portuguese (Brazil) and Spanish
├── Services/
│   ├── AppPreferences.cs     ← ThemeChoice, AccentChoice, AppPreferences (app.json: theme, accent, language)
│   ├── AppUpdater.cs         ← "Check for updates": ask GitHub, run "earshot update", detect that the app on disk is newer
│   ├── DetailsService.cs     ← writes meeting details from the app, one batch at a time, with progress and cancel
│   ├── Dialogs.cs            ← IDialogs (confirm, alert, folder and file pickers) and its MahApps implementation
│   ├── DownloadEstimate.cs   ← how much longer a download takes, and its size in words
│   ├── DownloadProblem.cs    ← why a download failed, in the app's language, saying what to do
│   ├── EngineClient.cs       ← talks to the recorder: status.json, start, stop, pause, skip, retry, run the CLI
│   ├── ModelSetup.cs         ← downloads what a configuration needs (Whisper, VAD, speaker models, local LLM)
│   ├── SettingsService.cs    ← SaveResult, SettingsService: edit config.json like "earshot config set"
│   └── ThemeService.cs       ← light/dark and accent following Windows, accent brushes kept at WCAG AA contrast
└── Themes/
    ├── Dark.xaml             ← the dark palette (E.* brushes)
    ├── Light.xaml            ← the light palette (same keys)
    └── Styles.xaml           ← every shared style and template (buttons, rows, cards, nav items, model rows...)
```

**Pieces outside the folder that take part:**

| Piece | Where | Role here |
|---|---|---|
| `FrontWindow` | [Core platform](core-platform.md) (`Platform/FrontWindow.cs`) | The "one Earshot window" mutex and its show/close events, shared with the CLI dashboard |
| `AppPageRequest` | [Core platform](core-platform.md) (`Platform/AppPageRequest.cs`) | The page the tray asks the app to show (`open-page.txt` in `EarshotPaths.LocalDir`, ignored after a minute), taken once at startup or when the window is brought to the front |
| `EngineControl` | [Core platform](core-platform.md) | The recorder's lock and its named events (stop, pause, skip, retry) that `EngineClient` signals |
| `Executables` | [Core platform](core-platform.md) | Finds `earshot.exe` next to the app (`FindCli`, `EARSHOT_CLI`) and the installed name of an updated `.old` file |
| `StartupRegistration`, `Shell`, `ApiKeyVault` | [Core platform](core-platform.md) | Start-with-Windows, opening files/folders, API keys in the Credential Manager |
| `StatusFile`, `StatusSnapshot`, `PauseState` | [Core pipeline](core-pipeline.md) | What the recorder publishes every second, and the pause file |
| `ConfigStore`, `ConfigValidator`, `LiveConfig`, `EarshotOptions`, `EarshotPaths` | [Core configuration](core-configuration.md) | Reading, validating and saving `config.json`; which changes need a restart |
| `UpdateService` | [Core updates](core-updates.md) | `CheckAsync` for "Check for updates"; `CleanUpOldVersion` at startup |
| `ModelRequirements`, `ModelDownloader`, `ModelCatalog`, `DetailsSetup`, `DetailsGenerator` | [Core transcription](core-transcription.md), [Core details](core-details.md) | What is missing, and the downloads |
| `Log`, `AppInfo` | [Core shared](core-shared.md) | Logging; the app's version |
| `DashboardWindow`, `TrayIcon.ShowStatus`, `TrayIcon.ShowForPage` | [CLI background and tray](cli-background-and-tray.md) | The other side of the one-window rule; the tray's "Open Earshot" opens the app; a task balloon opens it on Tasks |
| `TaskStore`, `AgentHandoff`, `TaskDetectionOptions` | [Core task detection](core-task-detection.md) | What the Tasks and AI tasks pages read, write and open |
| Tests | `tests/Earshot.App.Tests/` | `ThemeTests`, `LocalizationTests`, `SettingsTests`, `EngineClientTests`, `FrontWindowTests`, `ExecutablesTests`, `ViewsTests` (see [Tests](#tests)) |
| User guide | [`docs/manual.md`](../../../manual.md) | What the user sees: first run, *Help on every option*, Preferences |
| README | [The app and the command line](../../../../README.md) | The five rules (one recorder, one window, same settings, updated together, language and look) |

## What it is for

> 📖 **From scratch:** [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md) and
> [Named kernel objects](../08-concepts/named-kernel-objects.md), [Data binding](../08-concepts/data-binding.md),
> [Accessibility and UI Automation](../08-concepts/accessibility-and-ui-automation.md),
> [Color contrast (WCAG)](../08-concepts/color-contrast-wcag.md),
> [Localization and cultures](../08-concepts/localization-and-cultures.md).

`earshot-app.exe` is a **window over a recorder that runs somewhere else**. The recorder is always
`earshot.exe run --background` (the icon near the clock). The app:

1. must never record by itself, or a meeting could be recorded twice;
2. must be the only Earshot window — the terminal dashboard (`earshot run`) and the app share one "Earshot
   window" role;
3. edits the same `config.json` as `earshot config set`, so neither program is the "owner" of the settings;
4. speaks three languages and follows Windows' light/dark mode and accent color, keeping text readable whatever
   accent Windows offers;
5. works for keyboard and screen-reader users.

This page is the **shell** (startup and lifetime), the **services** the pages use, and the **shared look**
(controls, palettes, styles, texts). The pages themselves are on [App pages](app-pages.md).

## How the app starts

```mermaid
sequenceDiagram
    participant W as Windows
    participant A as App.OnStartup
    participant F as FrontWindow (mutex)
    participant S as SettingsService
    participant E as EngineClient
    participant R as earshot.exe (recorder)
    W->>A: earshot-app.exe
    A->>A: UpdateService.CleanUpOldVersion()
    A->>A: Loc.Language = Resolve(prefs.Language)
    A->>A: ThemeService.Apply(prefs)
    A->>F: RequestClose() (ask an open dashboard to close)
    A->>F: TryClaim(bringToFront, wait)
    alt another app window holds the role
        F-->>A: false (it was asked to come forward)
        A->>A: Shutdown()
    else the role is ours
        A->>E: CliPath (earshot.exe next to the app?)
        A->>S: Load() config.json
        alt no config.json yet
            A->>A: ShowSetup (SetupWindow)
        else
            A->>E: IsRunning?
            E-->>A: no
            A->>R: Task.Run(engine.Start) → "earshot run --background"
            A->>A: ShowMain (MainWindow + MainViewModel)
        end
    end
```

---

## App

Files: [`App.xaml`](../../../../src/Earshot.App/App.xaml), [`App.xaml.cs`](../../../../src/Earshot.App/App.xaml.cs).

**What it is.** The WPF `Application`. `App.xaml` declares `ShutdownMode="OnExplicitShutdown"` and the merged
dictionaries (Earshot's dark palette first, MahApps' controls, fonts and `Dark.Blue` theme, then Earshot's
`Styles.xaml`). Why each choice is made is explained in
[WPF and MVVM → Inside: the Application object](../02-fundamentals/08-wpf-and-mvvm.md#inside-the-application-object-and-shutdown).

**State.**

| Member | Meaning |
|---|---|
| `HandoverVariable = "EARSHOT_APP_HANDOVER"` | Set to `1` in the environment of a new app process started to replace this one (after an update or a language change) |
| `PageVariable = "EARSHOT_APP_PAGE"` | The key of the page the replacing window opens on (e.g. `preferences`); without it, the page the tray asked for (`AppPageRequest.Take()`) |
| `_preferences` | `AppPreferences.Load()` — `app.json`, read when the `App` object is created |
| `_main` | The `MainWindow`, once shown |
| `_reopening` | Guard so a replacement window is started only once |

### OnStartup, line by line

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    DispatcherUnhandledException += OnUnhandledException;
    new UpdateService(executablePath: Environment.ProcessPath).CleanUpOldVersion();
    Loc.Language = Loc.Resolve(_preferences.Language);
    ThemeService.Apply(this, _preferences);
```

1. `DispatcherUnhandledException` — any exception on the UI thread is logged and shown instead of killing the
   window (`OnUnhandledException`, below).
2. `CleanUpOldVersion()` — an update renames the running `earshot-app.exe` to `earshot-app.exe.old` (a running
   file cannot be overwritten, but it can be renamed) and puts the new file in its place. The next start
   deletes the leftover (see [Core updates](core-updates.md)).
3. The language is fixed **before any window is created**, because every `{l:T key}` in XAML reads it once when
   the element loads.
4. The theme is applied before any window too, so the first frame already has the right colors.

```csharp
    if (!ClaimWindow())
    {
        Shutdown();
        return;
    }
```

5. **The one-window rule.** If another app window already holds the role, it has just been asked to come to
   the front, and this process quits. Nothing was shown, so a plain `Shutdown()` is enough.

```csharp
    var settings = new SettingsService();
    var engine = new EngineClient();
    if (engine.CliPath is null)
    {
        MessageBox.Show(Loc.T("app.nocli"), "Earshot", MessageBoxButton.OK, MessageBoxImage.Error);
        ExitApp(1);
        return;
    }
```

6. Without `earshot.exe` next to it, the app cannot record anything: it says "Reinstall Earshot" and exits
   (`ExitApp` also releases the window role).

```csharp
    if (!TryLoadSettings(settings))
    {
        ExitApp(1);
        return;
    }

    if (!settings.Exists)
    {
        ShowSetup(settings, engine);
        return;
    }
```

7. A broken `config.json` (invalid JSON) is explained and the user is offered to open it in the default editor.
   The app does **not** silently replace it with defaults: that would discard the user's settings.
8. No `config.json` at all means the first run: the setup window.

```csharp
    if (!engine.IsRunning)
    {
        // The recorder normally starts with Windows; when it is not running, opening the app starts it.
        _ = Task.Run(engine.Start);
    }

    ShowMain(settings, engine);
}
```

9. Starting the recorder can take up to 20 s (`EngineClient.Start` waits for its lock). It runs on a pool thread,
   so the window appears at once and shows "Starting…" until the recorder publishes its status.

### The other methods

| Method | What it does |
|---|---|
| `TryLoadSettings(settings)` | `settings.Load()`; on `InvalidOperationException` (how `ConfigStore` reports invalid JSON) shows `app.badconfig` with Yes/No; Yes opens the file with `Shell.Open`. Returns false. |
| `ShowSetup(settings, engine)` | Creates `SetupViewModel` and `SetupWindow`, makes it `MainWindow`. On `Completed` it shows the main window **then** closes the setup window, starts the download of the summaries' model when the user asked for summaries (3 GB, while Earshot is already in use) and shows the setup's `Notice`, if any (an assistant that could not be connected). On `Closed`, if no main window exists (the user closed setup), exits with 0. |
| `ShowMain(settings, engine)` | Creates `Notifier`, `StatusMonitor(engine)`, the `MainViewModel`; wires `RestartAppRequested` (update) and `Preferences.ReopenRequested` (language) to `Reopen`; navigates to `EARSHOT_APP_PAGE`, or else to the page the tray asked for (`AppPageRequest.Take()`), and clears that variable; shows the window; closing it exits the app. |
| `ClaimWindow()` | See below. |
| `BringToFront()` | First, if the tray asked for a page (`AppPageRequest.Take()`, e.g. `tasks` from a task balloon), navigates to it. Then restores a minimized window, `Show()`, `Activate()`, then `Topmost = true; Topmost = false;` — a common trick to force the window above others when Windows' focus rules would only flash the taskbar button. |
| `Reopen(reason, page)` | See below. |
| `ExitApp(code)` | `FrontWindow.Release()` then `Shutdown(code)`. |
| `OnUnhandledException` | `Log.Error`, a message box with the exception's message, `e.Handled = true`. |

### ClaimWindow: the shared "Earshot window" role

```csharp
private bool ClaimWindow()
{
    var handover = Environment.GetEnvironmentVariable(HandoverVariable) == "1";
    var dashboardClosing = FrontWindow.RequestClose();
    var wait = handover ? TimeSpan.FromSeconds(10) : dashboardClosing ? TimeSpan.FromSeconds(5) : TimeSpan.Zero;
    return FrontWindow.TryClaim(() => Dispatcher.BeginInvoke(BringToFront), onCloseRequested: null, wait);
}
```

`FrontWindow` (in Core) is a named **mutex** plus two named **events**, `.Show` and `.Close`
([Named kernel objects](../08-concepts/named-kernel-objects.md)). The holder of the mutex is "the Earshot
window".

- `RequestClose()` sets the `.Close` event. Only a holder that registered a close handler listens to it — the
  CLI's live dashboard does; the app does not. It returns `true` if somebody listens, i.e. a dashboard is open.
- The **wait** covers a window that is in the middle of leaving: 10 s when this process *is* the replacement of
  an older app window (that one is still exiting), 5 s when a dashboard was just asked to close, otherwise 0 (a
  holder that does not leave at once is another app window: ask it to come forward).
- `TryClaim(bringToFront, onCloseRequested: null, wait)`. Passing `null` for the close handler is deliberate: a
  second app cannot make the first app close (the test `TheAppDoesNotCloseWhenAskedToGiveWay` checks it). The
  `bringToFront` callback runs on `FrontWindow`'s own background thread, so it is wrapped in
  `Dispatcher.BeginInvoke` to reach the UI thread.

When `TryClaim` fails it has already called `AskToShow()`, so the open window comes forward.

> ⚠️ **Watch out.** `TryClaim` blocks the calling thread until the holder thread has the mutex or the wait ran
> out. During startup that is fine (nothing is on screen yet), but it is the reason the wait values are small.

### Reopen: replacing the window by a new process

```csharp
private void Reopen(string reason, string? page = null)
{
    if (_reopening || Environment.ProcessPath is not { } running)
    {
        return;
    }

    var exe = Executables.InstalledPath(running); // not the ".old" file this window still runs from

    _reopening = true; // the status is read twice a second: start the new window only once
    Log.Info(reason);
    var info = new ProcessStartInfo(exe) { UseShellExecute = false };
    info.Environment[HandoverVariable] = "1";
    if (page is not null)
    {
        info.Environment[PageVariable] = page;
    }

    FrontWindow.AllowAnyToTakeForeground();
    Process.Start(info);
    ExitApp(0);
}
```

Two reasons to reopen:

- **After an update.** `MainViewModel` notices that the recorder runs a newer version and that the app file on
  disk changed (`AppUpdater.AppOnDiskIsNewer`), or the user installed an update from the footer. The running
  process is the old code; only a new process runs the new code.
- **After a language change.** All texts were read once when the window was built; the simplest correct way to
  show another language is a new window. The new process opens on `preferences`, where the user was.

Line by line:

- `Executables.InstalledPath(running)` — after an update, Windows still reports the running image as
  `earshot-app.exe.old` (or `.old2`...). The replacement must start the *installed* name, `earshot-app.exe`.
- `_reopening` — `Refresh` runs on every status poll (600 ms); without the flag, a slow exit could start
  several new windows.
- `EARSHOT_APP_HANDOVER=1` makes the new process wait up to 10 s for this one to release the mutex.
- `AllowAnyToTakeForeground()` calls `AllowSetForegroundWindow(ASFW_ANY)`: Windows only lets a process steal the
  foreground if the foreground process allows it. This process has the foreground (the user just clicked), so
  it hands that right on.
- `ExitApp(0)` releases the mutex and shuts down.

---

## app.manifest and Earshot.App.csproj

[`app.manifest`](../../../../src/Earshot.App/app.manifest) asks for `asInvoker` (never elevated), declares
Windows 10/11 and per-monitor DPI v2 (explained in
[WPF and MVVM → Inside: the manifest and DPI](../02-fundamentals/08-wpf-and-mvvm.md#inside-the-manifest-and-dpi)).

[`Earshot.App.csproj`](../../../../src/Earshot.App/Earshot.App.csproj), the parts that matter:

```xml
<!-- Single-file publishing, like earshot.exe. WPF does not support trimming, so this one is not trimmed. -->
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <!-- WPF's DirectWriteForwarder is a mixed (C++/CLI) assembly that cannot load from inside the bundle. -->
  <IncludeAllContentForSelfExtract>true</IncludeAllContentForSelfExtract>
  <EnableCompressionInSingleFile>true</EnableCompressionInSingleFile>
</PropertyGroup>
```

- **Single file**: one `earshot-app.exe` to download and replace in an update. See
  [.NET publishing](../02-fundamentals/06-dotnet-publishing.md).
- **Not trimmed**: WPF relies on reflection (XAML, bindings), which the trimmer cannot follow.
- **`IncludeAllContentForSelfExtract`**: normally a single-file app loads managed assemblies straight from the
  bundle. A **mixed-mode** assembly (managed + native code, C++/CLI) like WPF's `DirectWriteForwarder` must be a
  real file on disk, so everything is extracted to a temporary folder at first start.
- `ApplicationIcon` reuses the CLI's `favicon.ico`; `assets/favicon.png` is embedded as the WPF resource
  `Assets/logo.png` (used by the window icons and the About page through
  `pack://application:,,,/earshot-app;component/Assets/logo.png`).
- `InternalsVisibleTo Earshot.App.Tests` lets tests call `internal` members such as `ThemeService.Contrast`,
  `SetupViewModel.UseLabelsFor` and `AiViewModel.TestKey`.

---

## Controls

Small custom controls used by every page. Their look is in `Styles.xaml` (implicit styles keyed by type); the
C# holds dependency properties and accessibility.

### InverseBoolToVisibilityConverter and NotConverter

File: [`Controls/Converters.cs`](../../../../src/Earshot.App/Controls/Converters.cs).

| Class | `Convert` | `ConvertBack` | Resource key | Typical use |
|---|---|---|---|---|
| `InverseBoolToVisibilityConverter` | `true` → `Collapsed`, else `Visible` | `Visible` → `false` | `InverseBoolToVisibility` | "No meetings yet" card when `HasRecent` is false; "Get a key" when `Key.HasKey` is false |
| `NotConverter` | `value is not true` | same | `Not` | `IsEnabled="{Binding IsWorking, Converter={StaticResource Not}}"` on the setup window |

Note `value is true`: a `null` (binding not resolved yet) counts as false, so the element is visible / enabled
rather than throwing.

### HelpButton

File: [`Controls/HelpButton.cs`](../../../../src/Earshot.App/Controls/HelpButton.cs). Added in `3bff4b4` ("a ?
with clear help next to every option").

**What it is.** A `Button` subclass drawn as a round "?" icon (`HelpCircleOutline`). It shows a tooltip with the
setting's name in bold and its help text. It can be opened by **resting the mouse**, **clicking**, or **Tab +
Enter/Space**, and closed by moving away, moving focus or **Esc**. Screen readers get the same text.

**Who uses it.** The `SettingRow` template (`InfoIcon`, bound to the row's `Label` and `Info`), the Meetings
search box, the "Who writes them" header of the AI page, and the *Other tools*, *Projects* and *Prompt sent to the
agent* headers of the AI tasks page.

**Dependency properties.** `Title` (the setting's name) and `Text` (the help). Both have `OnTextChanged`, which
calls `Build()`.

**Constructor, line by line.**

```csharp
// A tooltip set as ToolTip must keep StaysOpen = true (WPF refuses otherwise): it is closed below instead.
private readonly ToolTip _tip = new() { Placement = PlacementMode.Bottom };

public HelpButton()
{
    _tip.PlacementTarget = this;
    ToolTip = _tip;
    ToolTipService.SetInitialShowDelay(this, 150);
    ToolTipService.SetShowDuration(this, 60_000);
    LostKeyboardFocus += (_, _) => _tip.IsOpen = false;
    MouseLeave += (_, _) => _tip.IsOpen = false;
    PreviewKeyDown += (_, e) =>
    {
        if (e.Key == System.Windows.Input.Key.Escape && _tip.IsOpen)
        {
            _tip.IsOpen = false;
            e.Handled = true;
        }
    };
    Build();
}
```

- One `ToolTip` object is created and kept. Using the same object for hover (WPF's tooltip service) and for
  click (`IsOpen = true` by hand) means both show identical content.
- Initial delay 150 ms (faster than WPF's default) and up to 60 s on screen, so long help can be read.
- The comment explains a WPF rule: a tooltip assigned to `ToolTip` cannot have `StaysOpen = false`; a test
  (`AssertEveryRowHasHelp`) checks `tip.StaysOpen` is true. Closing on "click elsewhere" is done with
  `LostKeyboardFocus` instead.
- `Esc` closes the tip and marks the key handled, so it does not also close a dialog or the window.

```csharp
protected override void OnClick()
{
    base.OnClick();
    _tip.IsOpen = !_tip.IsOpen;
}
```

A click (or `Enter`/`Space`, which `Button` turns into a click) toggles the tip.

**`Build()`**:

```csharp
var panel = new StackPanel();
if (Title is { Length: > 0 } title)
{
    panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
}

panel.Children.Add(new TextBlock { Text = Text ?? "", TextWrapping = TextWrapping.Wrap, LineHeight = 18 });
_tip.Content = panel;
AutomationProperties.SetName(this, Title is { Length: > 0 } t ? $"{Loc.T("common.help")}: {t}" : Loc.T("common.help"));
AutomationProperties.SetHelpText(this, Text ?? "");
```

The tooltip content is rebuilt whenever `Title` or `Text` changes. For screen readers the button is named
"Help: *setting name*" (so a list of buttons does not say "Help, Help, Help") and its **help text** is the
setting's explanation.

**Its style** (`Styles.xaml`, `TargetType="c:HelpButton"`): 22×22, transparent circle, accent color and border on
hover/focus, and a **style trigger that collapses the button when `Text` is `null`** — a row without help shows
no "?".

### IconLabel

File: [`Controls/IconLabel.cs`](../../../../src/Earshot.App/Controls/IconLabel.cs). Added in `11d758f`.

A lookless `Control` with three dependency properties: `Kind` (`PackIconMaterialKind`, default `None`), `Text`
(`""`) and `IconSize` (`14.0`). Its template (`Styles.xaml`) is a horizontal `StackPanel` with a
`PackIconMaterial` and a `TextBlock`. The style sets `Focusable=False` and `IsTabStop=False`: the **button** that
contains it is the Tab stop. The doc comment says "the button keeps its own accessible name": a button whose
content is a control (not a string) has no automatic name, so every such button sets
`AutomationProperties.Name` in XAML (checked by `AssertEveryButtonHasAName`).

### SettingRow

File: [`Controls/SettingRow.cs`](../../../../src/Earshot.App/Controls/SettingRow.cs). Its accessibility was
reworked by commit `f83b4a4` ("screen readers hear each setting's name: a setting row is a group
named after it, with what it does as help, and its control without text of its own takes the same name").

**What it is.** A `ContentControl` for one line of a settings card. Properties:

| Dependency property | Default | Shown as |
|---|---|---|
| `Label` | `""` | The setting's name, semibold, on the left |
| `Info` | `null` | The "?" (`HelpButton`) next to the name; no "?" when `null` |
| `Description` | `null` | A short grey line under the name (a path, a state); hidden when `null` or `""` |
| `Content` (inherited) | — | The control on the right (switch, combo box, number box, button...) |

The template (`Styles.xaml`) is a `Border` (top divider line) holding a two-column `Grid`: label + "?" +
description on the left (`MaxWidth="330"`), the `ContentPresenter` on the right. Template triggers collapse the
`InfoIcon` when `Info` is null and the `DescriptionText` when `Description` is null or empty. A style trigger
removes the divider on the first row of a card (`ItemsControl.AlternationIndex = 0`).

#### OnContentChanged: naming the control after the row

```csharp
protected override void OnContentChanged(object oldContent, object newContent)
{
    base.OnContentChanged(oldContent, newContent);
    if (oldContent is DependencyObject old && BindingOperations.GetBinding(old, AutomationProperties.NameProperty)?.Source == this)
    {
        BindingOperations.ClearBinding(old, AutomationProperties.NameProperty);
    }

    if (newContent is UIElement control && newContent is not ContentControl { Content: string { Length: > 0 } } &&
        string.IsNullOrEmpty(AutomationProperties.GetName(control)))
    {
        BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding(nameof(Label)) { Source = this });
    }
}
```

The problem: a `ComboBox` or a `ToggleSwitch` has no text of its own. A screen reader that lands on it would say
only "combo box". The row's label, visually next to it, is not connected to it.

1. If the **old** content had a name binding that *this row* created, remove it (content can be replaced).
2. If the **new** content is a control, **and** it is not a content control with its own text (a `Button`
   whose `Content` is the string "Change…" already has a name), **and** nobody set a name on it, bind its
   `AutomationProperties.Name` to the row's `Label`.

Using a **binding** (not a copy) means the name follows the label if the label changes; the test changes a
label to Portuguese and checks the combo box's name follows. Most views also set an explicit
`AutomationProperties.Name` on their controls; an explicit name is never overwritten.

#### SettingRowAutomationPeer: the row as a named group

```csharp
protected override AutomationPeer OnCreateAutomationPeer() => new SettingRowAutomationPeer(this);

private sealed class SettingRowAutomationPeer(SettingRow row) : FrameworkElementAutomationPeer(row)
{
    protected override string GetNameCore() => AutomationProperties.GetName(row) is { Length: > 0 } name ? name : row.Label;

    protected override string GetHelpTextCore() => AutomationProperties.GetHelpText(row) is { Length: > 0 } help ? help : row.Info ?? row.Description ?? "";

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

    protected override string GetClassNameCore() => nameof(SettingRow);
}
```

An **automation peer** is the object WPF hands to UI Automation to describe an element
([Accessibility and UI Automation](../08-concepts/accessibility-and-ui-automation.md)). The custom peer says:

- **Name**: an explicit `AutomationProperties.Name` if set, otherwise the `Label`.
- **Help text**: an explicit one, otherwise `Info` (the "?" text), otherwise `Description`.
- **Control type**: `Group` — a screen reader announces "Meeting language, group" when entering the row, then
  the control inside it.
- **Class name**: `SettingRow`, useful to automation tools.

### PageHeader

In `SettingRow.cs`. A lookless `Control` with `Title` and `Text`. Its template is the page title
(`E.PageTitle`, 20 pt semibold) above a one-sentence description. Every settings page starts with one (commit
`d11ef56`, "every settings page opens with its name and what it is for"). `Focusable=False`.

### SettingsCard

In `SettingRow.cs`. An `ItemsControl` whose constructor sets `AlternationCount = int.MaxValue`. Its template is a
rounded card `Border` around an `ItemsPresenter`, with a vertical `StackPanel` as panel. Because the children are
`UIElement`s (`SettingRow`s), each child **is its own item container**, so it receives
`ItemsControl.AlternationIndex` directly — which is how the `SettingRow` style knows it is first (index 0) and drops
its top line.

---

## Localization

### AppLanguage and LanguageChoice

File: [`Localization/Loc.cs`](../../../../src/Earshot.App/Localization/Loc.cs).

- `AppLanguage { English, Portuguese, Spanish }` — the languages the app can actually speak.
- `LanguageChoice { System, English, Portuguese, Spanish }` — what the user picked in Preferences
  (`System` = "Same as Windows"). Saved in `app.json`.

Two enums because a *choice* (`System`) is not a *language*: `Loc.Resolve` turns the first into the second.

### Loc

A static class: the current language, the lookup of texts, and the culture used for dates and numbers. Full
background in [Localization and cultures](../08-concepts/localization-and-cultures.md).

```csharp
public const string Variable = "EARSHOT_LANG";

public static AppLanguage Language { get; set; } = Resolve(LanguageChoice.System);

public static CultureInfo Culture => CultureFor(Language);
```

**`Resolve` — who wins:**

```csharp
public static AppLanguage Resolve(LanguageChoice choice) =>
    FromCode(Environment.GetEnvironmentVariable(Variable)) ?? choice switch
    {
        LanguageChoice.English => AppLanguage.English,
        LanguageChoice.Portuguese => AppLanguage.Portuguese,
        LanguageChoice.Spanish => AppLanguage.Spanish,
        _ => FromCode(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? AppLanguage.English,
    };
```

1. `EARSHOT_LANG=en|pt|es` (for tests and screenshots) beats everything.
2. Then the user's explicit choice.
3. Then Windows' **display** language (`CurrentUICulture`), if it is one of the three.
4. Otherwise English (a German Windows gets English: test `WindowsInAnotherLanguageMeansEnglish`).

`FromCode` trims and lower-cases (`" en "`, `"PT"` work) and returns `null` for anything else. `Code` gives
the two-letter code back (`"pt"`), used by the setup window to suggest the meetings' language and by the two task
pages to write the agent's prompt in the app's language when the meetings' language has no default prompt
(`AgentHandoff.PromptLanguage`).

**`T` — a text:**

```csharp
public static string T(string key)
{
    if (!Strings.Table.TryGetValue(key, out var text))
    {
        return key;
    }

    var value = Language switch
    {
        AppLanguage.Portuguese => text.Pt,
        AppLanguage.Spanish => text.Es,
        _ => text.En,
    };
    return value.Length > 0 ? value : text.En;
}
```

- A **missing key shows the key itself** ("home.titel" on screen) rather than crashing; a test fails the build
  first (`EveryKeyUsedByTheAppIsTranslated`).
- An empty translation falls back to English.

| Member | What it does |
|---|---|
| `F(key, args)` | `string.Format(Culture, T(key), args)` — placeholders like `{0}` formatted with the app's culture |
| `Optional(key)` | The text if the key exists *and* is non-empty in the current language, else `null`. Used for model descriptions: `model.base` is empty in English (the catalog's English description is used instead), translated in pt and es |
| `CultureFor(language)` (private) | If Windows' **format** culture (`CurrentCulture`) is in the same language (pt-PT, es-MX), use it; else `pt-BR`, `es-ES` or `en-US` |

### TExtension

`{l:T key}` and `{l:T key, Upper=True}` in XAML (section headers are upper-case: "GENERAL"). Upper-casing uses
`Loc.Culture`, not the invariant culture, because casing rules differ by language. `ProvideValue` runs once per
element; see [WPF and MVVM](../02-fundamentals/08-wpf-and-mvvm.md#xaml-markup-that-becomes-objects).

### Strings

File: [`Localization/Strings.cs`](../../../../src/Earshot.App/Localization/Strings.cs). An `internal static`
class with one field:

```csharp
public static readonly IReadOnlyDictionary<string, (string En, string Pt, string Es)> Table = new Dictionary<string, (string En, string Pt, string Es)>
{
    // ---- Navigation, banners and footer ----
    ["nav.title"] = ("Pages", "Páginas", "Páginas"),
    ["nav.home"] = ("Home", "Início", "Inicio"),
    // ...
```

593 entries in sections (navigation, common, states, one per page, setup, task detection). Keys are `page.thing`;
a `.info` key (92 of them) is the help behind a "?". The three translations sit **on the same line**, so a change to one is
visibly a change to all three in review.

| Prefix | Entries | Prefix | Entries |
|---|---|---|---|
| `tasks.*` (both task pages) | 113 | | |
| `people.*` | 58 | `about.*` | 15 |
| `details.*` | 53 | `setup.*` | 58 |
| `recording.*`, `prefs.*` | 31 each | `nav.*` | 14 |
| `files.*` | 29 | `state.*` / `model.*` | 12 / 11 |
| `ai.*` | 34 | `download.*` | 8 |
| `meetings.*`, `home.*` | 23 each | `common.*` | 7 |
| `transcription.*` | 22 | `update.*`, `footer.*`, `banner.*`, `restart.*`, `phase.*`, `app.*`, `settings.*`, `language.*` | 31 together |
| `models.*` | 20 | | |

Some keys are built at run time: `"prefs.accent." + accent`, `"details.tier." + tier`, `"model." + name`,
`"details.model." + name`, `"tasks.sensitivity." + value`, `"tasks.notify." + value`. The localization test finds keys with a regex over literal `Loc.T("...")`/`Loc.F("...")`
and `{l:T ...}`, so these composed keys are not covered by it (see
[What if...?](#what-if)).

---

## Services

### ThemeChoice, AccentChoice and AppPreferences

File: [`Services/AppPreferences.cs`](../../../../src/Earshot.App/Services/AppPreferences.cs). Added in
`d964d9e`.

- `ThemeChoice { System, Light, Dark }`.
- `AccentChoice { System, Blue, Teal, Green, Purple, Pink, Red, Orange, Graphite }`.
- `AppPreferences` — the **app's own** preferences (look and language), "kept apart from the recorder's
  configuration": the recorder has no use for them, and `config.json` stays about recording.

```csharp
private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

public ThemeChoice Theme { get; set; } = ThemeChoice.System;
public AccentChoice Accent { get; set; } = AccentChoice.System;
public LanguageChoice Language { get; set; } = LanguageChoice.System;

public static string FilePath => Path.Combine(EarshotPaths.LocalDir, "app.json");
```

- Enums are saved **as names** (`"Spanish"`, not `3`): readable, and robust if an enum gains a member in the
  middle (test `ChoicesAreRemembered` checks the file contains `"Spanish"`).
- The file is `app.json` in `EarshotPaths.LocalDir` (`%LOCALAPPDATA%\Earshot`, or `EARSHOT_HOME`).
- `Load(path)` returns defaults when the file is missing **or damaged** (`JsonException`, `IOException`,
  `UnauthorizedAccessException`): a broken look preference must never stop the app (test
  `ADamagedFileMeansTheDefaults`).
- `Save(path)` creates the folder and writes; on `IOException`/`UnauthorizedAccessException` it only logs a
  warning.

### AppUpdater

File: [`Services/AppUpdater.cs`](../../../../src/Earshot.App/Services/AppUpdater.cs). Introduced in `e6dd80a`
("updating from the window goes through AppUpdater, the command line runs through EngineClient").

A static class with three jobs.

| Member | What it does |
|---|---|
| `StartedFrom` (static readonly) | The installed app file's `(LastWriteTimeUtc, Length)` **when this window started**. `MainViewModel`'s constructor touches it (`_ = AppUpdater.StartedFrom;`) to force the static initializer to run early, before an update can replace the file. |
| `CheckAsync(cli, updates)` | `new UpdateService(executablePath: cli).CheckAsync(repository, includePrereleases, AppInfo.ParsedVersion ?? 0.0, ...)` — asks GitHub Releases for a newer version. It passes the **CLI's** path because the CLI is what `earshot update` will replace. Throws when it cannot ask (caught by `MainViewModel.CheckUpdates`). |
| `InstallAsync(engine)` | `Task.Run(() => engine.RunCli("update"))` — the CLI does the download, SHA-256 check and file swap for both programs. |
| `AppOnDiskIsNewer(recorderVersion)` | True when the recorder reports a newer version than this window **and** the installed app file's stamp differs from `StartedFrom`. |
| `Stamp()` (private) | `FileInfo(Executables.InstalledPath(Environment.ProcessPath))` → `(LastWriteTimeUtc, Length)`, or `null`. |

Why a stamp and not the file's version? The comment answers it: *"Its version cannot be read from here: Windows
answers with the version of the image this window runs, even once an update replaced the file; a different file
is enough."* Requiring **both** conditions avoids reopening when only the CLI was updated (no app file change),
which would loop forever.

### DetailsService

File: [`Services/DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs).

**What it is.** An `ObservableObject` that writes **meeting details** (subject, tags, people, short summary —
see [Core details](core-details.md)) from the app, for older meetings or one meeting again. The recorder writes
them by itself after each new meeting; this service is for the app's buttons. One instance is created by
`MainViewModel` and **shared** by the Meetings page (one meeting) and the AI summaries page (all meetings), so
both see the same `IsRunning` and progress.

| Member | Meaning |
|---|---|
| `IsRunning` (`[ObservableProperty]`) | A batch is in progress |
| `ProgressText` (`[ObservableProperty]`) | "3 of 18 meetings…" (`details.progress`), `null` when idle |
| `Described` event | Raised after each meeting whose details were written (the Meetings page reloads its list) |
| `Ready(options, vault)` | `DetailsGenerator.Problem(options, vault) is null` — the local model is downloaded, or the provider has a key |
| `Cancel()` | Cancels the running batch |

**`RunAsync(options, transcripts)`**, line by line:

```csharp
if (IsRunning || transcripts.Count == 0)
{
    return (0, 0, null);
}

IsRunning = true;
_cancel = new CancellationTokenSource();
var written = 0;
var failed = 0;
ProgressText = Loc.F("details.progress", 0, transcripts.Count);
```

One batch at a time; a second call while busy does nothing.

```csharp
await DetailsGenerator.DescribeAllAsync(options, transcripts, result =>
{
    if (result.Details is null) { failed++; }
    else { written++; Described?.Invoke(result.TranscriptPath); }
    ProgressText = Loc.F("details.progress", written + failed, transcripts.Count);
}, _cancel.Token);
return (written, failed, null);
```

The callback runs after each meeting. Because Core does not use `ConfigureAwait(false)`, the continuations come
back to the UI thread that awaited, so updating `ProgressText` and raising `Described` there is safe.

```csharp
catch (OperationCanceledException) { return (written, failed, null); }
catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or HttpRequestException or UnauthorizedAccessException)
{
    Log.Warning($"Could not write meeting details from the app: {ex.Message}");
    return (written, failed, ex.Message);
}
finally
{
    _cancel.Dispose(); _cancel = null; IsRunning = false; ProgressText = null;
}
```

Cancel is not an error. Expected failures (the local `llama-server` would not start, the provider timed out...)
return their message to the caller, which shows it. The `finally` always frees the service.

### IDialogs and Dialogs

File: [`Services/Dialogs.cs`](../../../../src/Earshot.App/Services/Dialogs.cs).

`IDialogs` is the only interface of the app. It exists so tests can answer questions without a screen
(`NoDialogs` in `tests/Earshot.App.Tests/Support/Fakes.cs` answers "no" and cancels pickers).

| Method | `Dialogs` implementation |
|---|---|
| `ConfirmAsync(title, message, yes)` | MahApps `ShowMessageAsync` **inside** the main `MetroWindow`, with `yes` and "Cancel", **focus on Cancel** (`DefaultButtonFocus = Negative`: Enter does not confirm a destructive action by accident), no animations. Falls back to a Windows `MessageBox` when there is no `MetroWindow` yet. |
| `AlertAsync(title, message)` | Same, with one "OK" button. |
| `PickFolder(initial)` | WPF's `OpenFolderDialog` (new in .NET 8), starting in `initial` if it exists. |
| `PickFile(filter)` | `OpenFileDialog` with `CheckFileExists = true`. |

### EngineClient

File: [`Services/EngineClient.cs`](../../../../src/Earshot.App/Services/EngineClient.cs).

**What it is.** The app's only door to the recorder. It never records; it reads what the recorder publishes and
sends it the same signals as the CLI and the tray menu. All members are `virtual` so tests can replace it
(`StoppedEngine` returns "not running, no CLI").

```mermaid
flowchart LR
    App["EngineClient (app)"] -- "Mutex.TryOpenExisting(Run lock)" --> Lock[("Local\\Earshot.Run")]
    App -- "StatusFile.Read()" --> Status[("status.json")]
    App -- "Set named events: Stop, Pause, Skip, Retry" --> Rec["earshot run --background"]
    App -- "PauseState.Write / Clear" --> Pause[("pause file")]
    App -- "Process.Start" --> Rec
    Rec -- "holds" --> Lock
    Rec -- "writes every second" --> Status
```

| Member | How |
|---|---|
| `BackgroundVariable = "EARSHOT_BACKGROUND"` | Marks the started process as the background recorder (same as `BackgroundMode.Variable` in the CLI) |
| `CliPath` | `Executables.FindCli()` — `EARSHOT_CLI` if set and the file exists, else `earshot.exe` next to the app, else `null` |
| `IsRunning` | `EngineControl.IsRunningElsewhere()`: can the recorder's named mutex be opened? |
| `Status()` | `null` if not running; else `StatusFile.Read()`, and `null` too if the snapshot is **stale** (older than 5 s: the recorder hung or died without cleaning up) |
| `Start()` | See below |
| `RunCli(params args)` | Runs `earshot.exe` with the arguments, no window, waits **up to 10 minutes**, true if it exited with 0. Used for `update` and `connect`. |
| `Stop()` | `!EngineControl.RequestStop() \|\| WaitUntilStopped(30 s)` — if nobody listens to "stop", it is already stopped (true) |
| `Restart()` | `Stop() && Start()` — so settings that need a restart take effect |
| `Pause(duration)` | Writes the pause-until time (`PauseState.Write`) and signals the recorder to reload it |
| `Resume()` | Clears the pause file and signals |
| `Skip()` | `EngineControl.RequestSkip()` — "Discard": stop and delete the meeting being recorded |
| `RetryFailed()` | `EngineControl.RequestRetry()` — transcribe failed meetings again |
| `IsBusy(status)` (static) | Recording, transcribing, or meetings in the queue: a restart now would interrupt work |

**`Start()`**:

```csharp
var info = new ProcessStartInfo(cli)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    WorkingDirectory = Path.GetDirectoryName(cli) ?? Environment.CurrentDirectory,
};
info.ArgumentList.Add("run");
info.ArgumentList.Add("--background");
info.Environment[BackgroundVariable] = "1";
try
{
    using var process = Process.Start(info);
    return process is not null && EngineControl.WaitUntilRunning(TimeSpan.FromSeconds(20));
}
catch (System.ComponentModel.Win32Exception ex) { Log.Error("Could not start the recorder.", ex); return false; }
```

- `ArgumentList` (not a single `Arguments` string) avoids quoting bugs.
- `CreateNoWindow` + `EARSHOT_BACKGROUND=1`: the CLI starts without a console and knows it is the background
  recorder (it shows only the tray icon). This mirrors `BackgroundMode.CreateStartInfo` in the CLI.
- It does not wait for the process to *exit* (it runs for days); it waits until the recorder **holds its lock**
  (polling up to 20 s), which means it really started.
- Disposing the `Process` object only frees the handle; the recorder keeps running.

How the signals work across processes is explained in
[Inter-process communication](../08-concepts/inter-process-communication.md).

### ModelSetup

File: [`Services/ModelSetup.cs`](../../../../src/Earshot.App/Services/ModelSetup.cs).

Downloads what a configuration needs, "like the command line does". The rule of *what* is needed lives in Core
(`ModelRequirements.Missing`, commit `a224991` "one rule for which models a configuration still needs"), so the
app's banner, the setup window and the CLI agree.

| Member | What it does |
|---|---|
| `Missing(options)` | `ModelRequirements.Missing(options)`: Whisper and VAD when transcribing, speaker models when diarizing, the local language model when this computer writes details |
| `Step(options, model)` | The step name reported with progress: the Whisper model's name, `"vad"`, `"diarization"` or `"details"` |
| `DownloadModelAsync(options, model, progress, ct)` | Creates the folder, `ModelDownloader.DownloadAsync` with a `(received, total)` callback turned into 0–1 progress (only when the size is known), logs |
| `DownloadMissingAsync(options, progress, ct)` | For each missing item: report its step at 0, download (VAD, diarization, details via `DetailsSetup.DownloadMissingAsync`, Whisper via `DownloadModelAsync`), report it at 1. Each report is a `DownloadProgress(Step, Value, Received, Total)`; the bytes are there for Whisper, the big one |

Progress uses `IProgress<T>` / `Progress<T>`: a `Progress<T>` created on the UI thread posts its callbacks back to
the UI thread, so the setup window's progress bar can be updated from a download running on any thread.

### DownloadProblem and DownloadEstimate

Files: [`Services/DownloadProblem.cs`](../../../../src/Earshot.App/Services/DownloadProblem.cs),
[`Services/DownloadEstimate.cs`](../../../../src/Earshot.App/Services/DownloadEstimate.cs).

An exception's message is in English or in Windows' language and says what broke, not what to do. `Describe(ex)` logs
it and returns one of six sentences in the app's language: the server refused (with its status), no connection (also
`DownloadInterruptedException`), a damaged file, a full disk, a file in use, or a file that could not be saved. `Is(ex)`
tells a failed download from a bug, which still surfaces. The setup, the models page, the AI page and the footer's
download all use it.

`DownloadEstimate` keeps the last 15 seconds of `(time, bytes)` and divides what is left by that speed; it says nothing
in the first two seconds. `Describe` gives "about 5 min left" or "less than a minute left", `Size` gives "1.1 GB" or
"574 MB" with the language's decimal separator.

### SaveResult and SettingsService

File: [`Services/SettingsService.cs`](../../../../src/Earshot.App/Services/SettingsService.cs).

`SaveResult(bool Saved, IReadOnlyList<string> Errors, bool NeedsRestart)` — what happened to a change.

`SettingsService` "reads and writes the same configuration file as `earshot config set`". It holds two copies of
the options:

| Field | Meaning |
|---|---|
| `Options` | What the pages read and edit (public, replaced on reload) |
| `_saved` | A deep copy of what is on disk, to compare and to undo |

```mermaid
flowchart TB
    E["Edit(edit)"] --> A["edit(Options)"]
    A --> V{"ConfigValidator.Validate(Options)"}
    V -- errors --> U["Options = Clone(_saved); Reloaded()"] --> R1["SaveResult(false, errors, false)"]
    V -- ok --> C["changed = LiveConfig.Changed(_saved, Options)"]
    C --> W["ConfigStore.Save(Options) (atomic)"]
    W --> S["_saved = Clone(Options)"]
    S --> R2["SaveResult(true, [], changed.Any(IsRestartOnly))"]
```

| Member | What it does |
|---|---|
| `Path`, `Exists` | The config file (`EARSHOT_CONFIG`, else `%APPDATA%\Earshot\config.json`, or `EARSHOT_HOME`) and whether it exists |
| `Load()` | `Options = store.Load()`; `_saved = Clone(Options)`; raise `Reloaded` |
| `ReloadIfChanged()` | Loads the file; if `LiveConfig.Changed(onDisk, _saved)` is empty, does nothing. A file being written or broken by hand (`InvalidOperationException`, `IOException`) is ignored — "keep what we have". Otherwise `Load()`. Called each time a page is selected, so a change made with `earshot config set` shows up. |
| `Save()` | Validate; on errors return them **without touching the file**; else compute changed keys, save, update `_saved`, report whether any changed key is restart-only (`LiveConfig.IsRestartOnly`: `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots.*`, `Updates.*`) |
| `Edit(edit)` | Apply, `Save()`; if not saved, restore `Options` from `_saved` and raise `Reloaded` so every page re-reads |
| `Preview(edit)` | A copy with the edit applied and the validator's errors, neither kept nor saved: how the setup checks the answers, and knows what to download, before `config.json` exists |
| `Clone` (private) | Serialize with `ConfigStore.Serialize` and deserialize: a deep copy using exactly the file's JSON rules |

The `Reloaded` event is how the whole app stays consistent: `SettingsPage` subscribes with
`OnPropertyChanged(string.Empty)` (every binding re-reads), `TranscriptionViewModel` reloads its vocabulary list,
`HomeViewModel` reloads recent meetings, `AiViewModel` reloads its sections, `TasksViewModel` reads the task files
again, `TaskSettingsViewModel` reloads its projects, tools and send buttons, `MainViewModel` refreshes the models.

### ThemeService

File: [`Services/ThemeService.cs`](../../../../src/Earshot.App/Services/ThemeService.cs). From `d964d9e`: "Theme
and accent follow Windows' app mode and accent color (and change with them) until the user picks their own. Any
accent stays readable: the fill, the text on it and the accent as text keep WCAG AA contrast."

**State.** `EarshotBlue = #1784B4`; `Presets` (Blue = Earshot blue, Teal `#00838F`, Green `#2E8B57`, Purple
`#7B4FC9`, Pink `#C23B80`, Red `#C73E3A`, Orange `#C86A10`, Graphite `#5D6B7A`); `_current` (the preferences being
followed); `DarkCard = #2B2B2E` and `LightWindow = #F4F5F7` (copied from the palettes, see below).

| Member | What it does |
|---|---|
| `IsDark(choice)` | `Dark` → true, `Light` → false, `System` → `WindowsUsesDarkApps()` |
| `AccentColor(choice)` | `System` → `WindowsAccent() ?? EarshotBlue`; a preset → its color |
| `Apply(app, preferences)` | See below |
| `AccentBrushes(accent, dark)` | The three accent colors, contrast-adjusted |
| `Readable(color, toward, against)` | Mix `color` toward `toward` in 5 % steps until contrast ≥ 4.5 |
| `IsPalette(uri)` | Is this merged dictionary Earshot's `Dark.xaml`/`Light.xaml`? |
| `Contrast(a, b)`, `Luminance(color)` | WCAG 2 formulas |
| `Mix(color, with, amount)` | Linear mix per channel, rounded |
| `Follow(app, preferences)` | Subscribe once to Windows' preference changes |
| `WindowsUsesDarkApps()` | Registry `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`, `AppsUseLightTheme == 0` |
| `WindowsAccent()` | Registry `HKCU\Software\Microsoft\Windows\DWM`: `AccentColor` (ABGR), else `ColorizationColor` (ARGB), else `null` |

**`Apply`, line by line:**

```csharp
var dark = IsDark(preferences.Theme);
var accent = AccentColor(preferences.Accent);
var theme = ThemeManager.Current.AddTheme(RuntimeThemeGenerator.Current.GenerateRuntimeTheme(dark ? "Dark" : "Light", accent)!);
ThemeManager.Current.ChangeTheme(app, theme);
```

1. MahApps/ControlzEx builds a complete theme (all of MahApps' own brushes) from a base (`Dark`/`Light`) and any
   color, and swaps it into the application. This recolors MahApps' controls (toggle switches, combo boxes,
   progress rings).

```csharp
var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/earshot-app;component/Themes/{(dark ? "Dark" : "Light")}.xaml") };
var merged = app.Resources.MergedDictionaries;
var old = merged.FirstOrDefault(d => IsPalette(d.Source));
if (old is not null) { merged[merged.IndexOf(old)] = palette; }
else { merged.Insert(0, palette); }
```

2. Earshot's own palette replaces the previous one **at the same position**. `IsPalette` must recognize both
   spellings: `App.xaml` names it `"Themes/Dark.xaml"` (relative), a later switch uses the full `pack://` URI.
   Commit `d964d9e` notes "Switching theme now replaces the palette App.xaml loads"; the test
   `ThePaletteIsFoundHoweverItIsNamed` reads the actual `App.xaml` to keep the two in sync, and
   `The_palette_follows_the_theme` checks exactly one palette is merged.

```csharp
foreach (var (key, color) in AccentBrushes(accent, dark))
{
    var brush = new SolidColorBrush(color);
    brush.Freeze();
    app.Resources[key] = brush;
}

Follow(app, preferences);
```

3. The accent brushes go **directly** into `app.Resources`, which are searched *before* merged dictionaries; so
   they override the `E.Accent`, `E.AccentFill` and `E.OnAccent` values of the palette files. Every view uses
   `DynamicResource`, so replacing the entry recolors the open window. `Freeze()` makes the brush immutable and
   cheaper (no change tracking, shareable across threads).
4. `Follow` keeps watching Windows.

**`AccentBrushes`:**

```csharp
var fill = Readable(accent, Colors.Black, Colors.White);
var text = dark ? Readable(accent, Colors.White, DarkCard) : Readable(accent, Colors.Black, LightWindow);
yield return ("E.AccentFill", fill);
yield return ("E.OnAccent", Colors.White);
yield return ("E.Accent", text);
```

| Key | Used for | Rule |
|---|---|---|
| `E.AccentFill` | Accent buttons, the selected sidebar item, "In use" badge | Darkened until **white** text on it reaches 4.5:1 |
| `E.OnAccent` | Text on the fill | Always white |
| `E.Accent` | Accent used *as text or icon* on the window (logo text, links, focus borders, rings) | Dark theme: lightened until 4.5:1 against the darkest card; light theme: darkened until 4.5:1 against the lightest window |

Real values (computed with the code's formulas): Earshot blue `#1784B4` has only 4.20:1 against white, so the
fill becomes `#167DAB` (one 5 % step toward black, 4.61:1). As text on dark cards it becomes `#459DC3`
(20 % toward white); on the light window `#1577A2`. A pale yellow `#FFD700` becomes a fill of `#806C00`. The
derivation step by step is on [Color contrast (WCAG)](../08-concepts/color-contrast-wcag.md).

**`Follow`:**

```csharp
var subscribed = _current is not null;
_current = preferences;
if (subscribed) { return; }

SystemEvents.UserPreferenceChanged += (_, e) =>
{
    if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle &&
        _current is { } current && (current.Theme == ThemeChoice.System || current.Accent == AccentChoice.System))
    {
        app.Dispatcher.BeginInvoke(() => Apply(app, current));
    }
};
```

- Subscribes **once** for the process; later calls only replace `_current`.
- Windows reports a change of app mode or accent color as a `General` (or `Color`/`VisualStyle`) preference
  change. Re-applying only matters if something follows Windows.
- `BeginInvoke` because `SystemEvents` may raise the event on its own thread.
- (`is A or B or C && ...` parses as `(is A or B or C) && ...`: pattern combinators bind tighter than `&&`.)

---

## Themes

### Dark.xaml and Light.xaml

[`Themes/Dark.xaml`](../../../../src/Earshot.App/Themes/Dark.xaml), [`Themes/Light.xaml`](../../../../src/Earshot.App/Themes/Light.xaml).
Same 19 keys in both, all `SolidColorBrush`:

| Key | Dark | Light | Used for |
|---|---|---|---|
| `E.Window` | `#232325` | `#F4F5F7` | Window background |
| `E.Sidebar` | `#1E1E20` | `#ECEDF0` | Sidebar, footer, title bar |
| `E.Card` | `#2B2B2E` | `#FFFFFF` | Cards |
| `E.CardBorder` | `#3A3A3E` | `#E0E2E6` | Card and input borders, window glow |
| `E.Divider` | `#343438` | `#ECEDF0` | Lines between rows; meter background |
| `E.Text` | `#ECECEE` | `#1F2328` | Main text |
| `E.SubText` | `#A3A3AA` | `#5C636E` | Secondary text, icons |
| `E.Header` | `#8E8E96` | `#6B7280` | Section headers (GENERAL) |
| `E.Hover` | `#303034` | `#E4E6EA` | Mouse-over background |
| `E.Accent`, `E.AccentFill`, `E.OnAccent` | `#12B9F8`, `#1784B4`, white | `#0E9BD6`, `#1784B4`, white | Overridden at startup by `ThemeService` (see above) |
| `E.Input` | `#252528` | `#FFFFFF` | Text boxes, buttons |
| `E.Recording`, `E.Working`, `E.Ok`, `E.Idle` | `#F0504A`, `#F5A524`, `#3CC47C`, `#8E8E96` | `#D93A33`, `#C98200`, `#1E9E5A`, `#8A9099` | State dot and icons |
| `E.Banner`, `E.BannerBorder` | `#3A3220`, `#6B5A2A` | `#FFF6DD`, `#E8CF8A` | Banners and notices |

`ThemeService.DarkCard` and `LightWindow` are copies of `E.Card` (dark) and `E.Window` (light): the comment says so,
and changing one without the other would break the contrast guarantee.

### Styles.xaml

[`Themes/Styles.xaml`](../../../../src/Earshot.App/Themes/Styles.xaml), 621 lines. Everything below is shared by
every page:

| Key / target | Kind | What it is |
|---|---|---|
| `BoolToVisibility`, `InverseBoolToVisibility`, `Not` | Converters | See [Controls](#inversebooltovisibilityconverter-and-notconverter) |
| `E.SectionHeader`, `E.PageTitle`, `E.TextStyle`, `E.SubTextStyle`, `E.CardTitle`, `E.NoteText` | `TextBlock` styles | Type scale: 11.5 / 20 / 13 / 12 / 14 / 12.5 pt |
| `c:PageHeader` | Implicit style + template | Title + one sentence |
| `E.CardStyle`, `E.BannerCard`, `E.Notice` | `Border` styles | Card (8 px corners), banner card, soft note box |
| `E.PageBody` | `StackPanel` style | The same margins (`24,6,24,24`) and `MaxWidth="780"` on every page |
| `E.Busy` | `ProgressRing` style | Accent ring, collapsed while `IsActive` is false |
| `c:IconLabel`, `c:SettingsCard`, `c:SettingRow`, `c:HelpButton` | Implicit styles + templates | See [Controls](#controls) |
| `E.NavItem` | `ListBoxItem` style | Sidebar entry: optional section title above (`{Binding Section}`), hover background, accent fill when selected |
| `E.Button`, `E.AccentButton`, `E.Tag`, `E.IconButton`, `E.LinkButton` | `Button` styles | Every one with its own **keyboard-focus** trigger (`6aefd0d`); the accent button draws a ring *inside* in the text color, because an accent border would not show on the accent fill |
| `ToolTip` (implicit) | `BasedOn MahApps.Styles.ToolTip` | `MaxWidth 380`, padding, and a `DataTemplate` for `string` content that **wraps** |
| `E.Toggle`, `E.Combo`, `E.TextBox`, `E.Number` | MahApps control styles | No On/Off text, 32 px high, 6 px corners, `E.Input` background |
| `E.ChoiceList`, `E.ChoiceCard`, `E.ChoiceRow` | `ListBox` / item styles | A list laid out in the page; cards with an accent border and check when selected (provider); rows with a radio-like ring and dot (models) |
| `E.Meter` | `ProgressBar` style | 6 px level meter, 0–1 |
| `E.ModelRow` | `DataTemplate` | A downloadable model row: name, size, "In use", description, progress, Download / Use / check |

---

## What if...?

| Situation | What happens |
|---|---|
| The app is opened while it is already open | `TryClaim` fails, the open window is asked to come forward (`.Show` event → `BringToFront`), the new process exits. |
| The app is opened while the terminal dashboard is open | `RequestClose()` makes the dashboard close (the recorder keeps going); the app waits up to 5 s for the role. |
| The dashboard is opened while the app is open | The dashboard's own `TryClaim` fails and asks the app to come forward. The app never registers a close handler, so it cannot be closed this way. |
| `earshot.exe` is missing next to the app | "earshot.exe was not found next to the app. Reinstall Earshot." and exit code 1. `EARSHOT_CLI` can point a development build to a CLI elsewhere. |
| `config.json` has invalid JSON | A message with the parser's error, an offer to open the file, exit code 1. The file is not overwritten. |
| `config.json` is changed by `earshot config set` while the app is open | The next page selection calls `ReloadIfChanged()`; pages re-read through `Reloaded`. |
| A value typed in the app is invalid | `ConfigValidator` rejects it, the file is untouched, `Options` is restored, the page shows the old value, and the footer says "This value was not saved:" with the validator's (English) message. |
| The setup window is closed during the download | `config.json` does not exist yet, so the next start shows the setup again and the download continues where it stopped. |
| The recorder dies or hangs | `status.json` gets older than 5 s, `Status()` returns `null`; with the lock gone `IsRunning` is false and the "Earshot is not running" banner appears with a Start button. |
| An update replaced `earshot-app.exe` while the window is open | The window keeps running the old code from `earshot-app.exe.old`. When the recorder (restarted on the new version) reports a newer version and the file stamp changed, `Reopen` starts the installed file and exits. |
| Windows switches to dark mode | If theme or accent follow Windows, `UserPreferenceChanged` → `Apply` on the UI thread; every `DynamicResource` brush updates in place. |
| Windows offers a very pale or very dark accent | `AccentBrushes` darkens or lightens it until 4.5:1 is reached; `AnyAccentStaysReadable` tests white, black, yellow, navy and others. |
| `app.json` is damaged | Defaults (follow Windows), no error shown. |
| A task balloon by the clock is clicked | The tray writes `tasks` with `AppPageRequest.Write` and opens the app. A new window navigates to it in `ShowMain`; an open one in `BringToFront`. `Take()` deletes the file, and a request older than a minute is ignored. |
| A translation key is missing | The key itself is shown; `EveryKeyUsedByTheAppIsTranslated` fails in CI for literal keys. Keys composed at run time (`prefs.accent.*`, `details.tier.*`) are not covered by that test. |
| An exception escapes a command | `OnUnhandledException` logs it and shows its message; the window stays open. |

## Settings that affect this module

**App preferences (`app.json`, not `config.json`):**

| Key | Values | Default | Applied |
|---|---|---|---|
| `Theme` | `System`, `Light`, `Dark` | `System` | At once (`ThemeService.Apply`) |
| `Accent` | `System`, `Blue`, `Teal`, `Green`, `Purple`, `Pink`, `Red`, `Orange`, `Graphite` | `System` | At once |
| `Language` | `System`, `English`, `Portuguese`, `Spanish` | `System` | The window reopens on Preferences |

**Environment variables** ([Environment variables](../08-concepts/environment-variables.md)):

| Variable | Effect here |
|---|---|
| `EARSHOT_LANG` | `en`/`pt`/`es`: overrides the language choice and Windows |
| `EARSHOT_CLI` | Path of the `earshot.exe` the app drives (development builds, tests) |
| `EARSHOT_HOME` | Relocates `app.json`, `config.json` and the kernel object names (a test copy does not see the installed one) |
| `EARSHOT_CONFIG` | Path of `config.json` |
| `EARSHOT_APP_HANDOVER`, `EARSHOT_APP_PAGE` | Internal: set by `Reopen` for the replacing process |
| `EARSHOT_BACKGROUND` | Internal: set by `EngineClient.Start` for the recorder process |

**`EarshotOptions` keys the services read:** `Updates.Repository` and `Updates.IncludePrereleases`
(`AppUpdater.CheckAsync`), `Details.*` and `Model.*` (`DetailsService`, `ModelSetup`). Which keys need a recorder
restart is `LiveConfig.RestartOnly` (above); the app shows the "Some changes take effect after Earshot restarts"
banner for them.

## Tests

All in [`tests/Earshot.App.Tests/`](../../../../tests/Earshot.App.Tests/). See also [Tests](../04-tests/01-tests.md).

| Test class | Methods | What it proves |
|---|---|---|
| `ThemeTests` | `EverythingFollowsWindowsUntilTheUserPicks`, `ChoicesAreRemembered`, `ADamagedFileMeansTheDefaults` | `AppPreferences` defaults, round trip with enum names, damaged file → defaults |
| | `AnyAccentStaysReadable` (8 colors × dark/light) | Fill vs white text and accent text vs background are ≥ 4.5:1 for any accent |
| | `ContrastMatchesWcag`, `PresetAccentsAreTheirOwnColors` | The formula gives 21:1 for black/white and 1:1 for equal colors; presets are distinct |
| | `ThePaletteIsFoundHoweverItIsNamed` | `IsPalette` recognizes the palette as `App.xaml` really names it, and the `pack://` form; not MahApps' theme |
| `LocalizationTests` | `EveryKeyUsedByTheAppIsTranslated` | Every literal key in `.xaml` and `.cs` exists in `Strings.Table` |
| | `EveryStringHasAllThreeLanguagesAndTheSamePlaceholders` | No empty pt/es text (en may be empty only for `model.*`); `{0}`, `{1}`... match across languages |
| | `EveryModelHasADescriptionInEveryLanguage`, `ModelDescriptionsFallBackToTheCatalogInEnglish` | `model.<name>` exists for every catalog model; `Optional` returns null in English |
| | `LanguageFollowsTheSwitch`, `LanguageCodes`, `AChosenLanguageWinsOverWindows`, `WindowsInAnotherLanguageMeansEnglish` | `T`/`F` per language; missing key returns the key; `FromCode`; `Resolve` order |
| | `AFailedDownloadIsSaidInTheAppLanguageWithoutGaps`, `WhyAVoiceWasNotLearnedIsSaidInTheWindowsLanguage` | Composite messages have no English fragments or double spaces (commit `95eeb31`) |
| `SettingsTests` | `AValidChangeIsSaved`, `AnInvalidChangeIsUndoneAndNotSaved`, `SomeChangesNeedARestart`, `ChangesMadeByTheCommandLineAreReloaded` | `SettingsService.Edit`, validation and undo, `NeedsRestart`, `ReloadIfChanged` |
| `EngineClientTests` | `Running_the_command_line_says_whether_it_ended_well`, `Without_the_command_line_nothing_runs`, `Installing_an_update_runs_earshot_update` | `RunCli` exit codes (with `cmd.exe` in place of `earshot.exe`); `AppUpdater.InstallAsync` runs `update` |
| `FrontWindowTests` | `OpeningAgainBringsTheOpenWindowForward`, `TheAppCanAskTheDashboardToGiveWay`, `WithoutAnOpenWindowNothingIsSignaled`, `TheAppDoesNotCloseWhenAskedToGiveWay` | The one-window rule, with **test-only kernel object names** so a real Earshot is never touched |
| `SetupDownloadTests` | `TheDownloadSaysHowMuchAndHowLong`, `EachProblemHasItsOwnWords` | `DownloadEstimate` and `DownloadProblem`, in the app's language |
| `ExecutablesTests` | `AnUpdatedWindowFindsItsInstalledFile`, `FindsTheOtherProgramNextToIt` | `.exe.old`, `.exe.old2` → installed name (`.exe.older` is not); app and CLI find each other |
| `ViewsTests` | `The_palette_follows_the_theme`, `The_shared_styles_work` | One palette after `Apply`; `E.Busy` collapses; `IconLabel` is not a Tab stop; **`SettingRow` is named after its label with `Info` as help, its combo box takes the label as name and follows a label change, a "Change…" button keeps its words**; every button style has a keyboard-focus trigger |
| `TestSetup` | (module initializer) | Logs go to `%TEMP%\earshot-app-tests\logs`, not the user's folder (`e900061`) |

## Self-check

1. Why does the app pass `onCloseRequested: null` to `FrontWindow.TryClaim`, while the CLI dashboard passes a handler?
   <details><summary>Answer</summary>Only the dashboard should give way: opening the app closes an open dashboard.
   With no close handler, the app never listens to the `.Close` event, so a second app (or anything else) cannot make
   it close; a second app instead asks it to come forward and exits.</details>
2. After `earshot update`, why can't the app simply read the version resource of `earshot-app.exe` to know it was
   updated?
   <details><summary>Answer</summary>Windows answers with the version of the image the window is running, even after
   the file was replaced. So `AppUpdater` compares the installed file's time and size with the stamp taken at startup,
   and also requires the recorder to report a newer version.</details>
3. The user selects "Red" as accent while in dark mode. Which resources change, and why do open controls update?
   <details><summary>Answer</summary>`ThemeService.Apply` regenerates the MahApps runtime theme from red, re-merges
   `Dark.xaml` at the palette's index, and writes new frozen brushes for `E.AccentFill`, `E.OnAccent` and `E.Accent`
   into `app.Resources` (contrast-adjusted). All views reference brushes with `DynamicResource`, which re-resolves when
   the entry is replaced.</details>
4. A setting is changed to an invalid value. Walk through what `SettingsService` does and what the user sees.
   <details><summary>Answer</summary>`Edit` applies the change to `Options`, `Save` runs `ConfigValidator`; there are
   errors, so nothing is written. `Edit` restores `Options` from `_saved` and raises `Reloaded`; `SettingsPage.Save`
   shows "This value was not saved:" plus the errors in the footer, and `OnPropertyChanged` makes the control show the
   old value.</details>
5. What does a screen reader announce when Tab reaches the language combo box of a settings row, and which code makes
   that happen?
   <details><summary>Answer</summary>The row is a `Group` named after its label with the "?" text as help
   (`SettingRowAutomationPeer`), and the combo box is named after the label too — either from its explicit
   `AutomationProperties.Name` in XAML or from the binding `SettingRow.OnContentChanged` adds when it has no name.</details>
6. Why does `Loc.T` return the key instead of throwing when a key is missing?
   <details><summary>Answer</summary>A missing text must not crash a window in front of a user; showing the key makes
   the mistake visible, and the test `EveryKeyUsedByTheAppIsTranslated` catches literal keys before release.</details>
7. Why does `EngineClient.Start` wait for `EngineControl.WaitUntilRunning` instead of `process.WaitForExit`?
   <details><summary>Answer</summary>The recorder is meant to run for days, so it never exits; what matters is that it
   reached the point of holding its lock (it really started). The wait is capped at 20 s.</details>
