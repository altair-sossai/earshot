# Tests

[← Agent skill](../03-modules/agent-skill.md) · [Home](../README.md) · Next: [Build and publish →](../05-operations/01-build-and-publish.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> 📖 **From scratch:** [Automated tests](../08-concepts/automated-tests.md) (unit, integration, fakes, xUnit
> facts and theories) and, for the WPF part, [Message loop and STA](../08-concepts/message-loop-and-sta.md).

Folders: [`tests/Earshot.Tests`](../../../../tests/Earshot.Tests) and
[`tests/Earshot.App.Tests`](../../../../tests/Earshot.App.Tests)

```
tests/
├── Earshot.Tests/                       ← Core and command line: 475 [Fact]/[Theory] + 2 [LocalModelFact]
│   ├── Earshot.Tests.csproj             ← references Earshot.Core and Earshot.Cli (so earshot.exe is built next to the tests)
│   ├── Support/
│   │   ├── AudioFactory.cs              ← synthetic audio: sine tones, "words", silence, as 16 kHz WAV files
│   │   ├── CliRunner.cs                 ← runs the real earshot.exe in a private EARSHOT_HOME, reads its output as text
│   │   ├── EngineHarness.cs             ← starts a RecordingEngine for one test, waits for polls and transcripts, stops it
│   │   ├── FakeFileServer.cs            ← one file on localhost, served like a model download: ranges, drops, pauses
│   │   ├── FakeHttpServer.cs            ← an HttpListener on localhost that records requests (fake AI provider)
│   │   ├── Fakes.cs                     ← fake microphone source, recorder, transcribers, diarizer, window titles, clock
│   │   ├── TempDirectory.cs             ← a unique temp folder, deleted at the end (shared with the app tests)
│   │   ├── TestSessions.cs              ← TestOptions (settings in a temp folder) and silent recorded sessions
│   │   ├── TestSetup.cs                 ← module initializer: logs go to %TEMP%\earshot-tests\logs
│   │   └── TestVault.cs                 ← a Credential Manager vault with a random prefix, emptied at the end
│   ├── Audio/ Cli/ Configuration/ Details/ Detection/ Diagnostics/ Diarization/
│   ├── Output/ Pipeline/ Platform/ Retention/ Screenshots/ TaskDetection/ Transcription/ Updates/
│   └── DurationsTests.cs
└── Earshot.App.Tests/                   ← the WPF app: 92 [Fact]/[Theory]
    ├── Earshot.App.Tests.csproj         ← UseWPF, references Earshot.Core and Earshot.App, links TempDirectory.cs
    ├── Support/
    │   ├── Fakes.cs                     ← StoppedEngine, StartingEngine, RecordingCli (no recorder is ever started), NoDialogs (every dialog says "no")
    │   └── WpfApp.cs                    ← one WPF Application on an STA thread of its own, with the app's real styles
    ├── TestSetup.cs                     ← module initializer: logs go to %TEMP%\earshot-app-tests\logs
    └── *Tests.cs                        ← agent links, details, models, engine client, executables, front window, localization,
                                           settings, setup, state, tasks, theme, views
```

| Outside the test folders | Role in testing |
|---|---|
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | Test packages: `xunit` 2.9.3, `xunit.runner.visualstudio` 4.0.1, `Microsoft.NET.Test.Sdk` 18.12.0, `coverlet.collector` 10.1.1, `Spectre.Console.Testing` 0.57.2 |
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml) | Runs `dotnet test Earshot.slnx -c Release` on every push and pull request ([CI and release](../05-operations/02-ci-and-release.md)) |
| [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Runs the tests again before publishing a release |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md) | The rule: "Tests must not need a microphone, a GPU, the network or real meetings" |
| [`config.example.json`](../../../../config.example.json), [`skills/analyze-meeting/SKILL.md`](../../../../skills/analyze-meeting/SKILL.md) | Repository files that tests read and check against the code |

---

## What it is for

Earshot is a program that is hard to test the obvious way. Its real inputs are a **microphone**, a **meeting app
holding it**, the **sound card**, a **GPU** running Whisper, the **internet** (models, updates, AI providers) and a
**real person's meetings**, which are private. None of that can be in a test that runs on a GitHub runner in a
few minutes, or on a contributor's laptop while their own Earshot is recording.

So the test suite follows four rules:

1. **No microphone, GPU, network or real meetings.** Audio is synthetic (sine tones in WAV files), Whisper is
   replaced by scripted fakes, the microphone by a list the test sets, the AI providers by a local HTTP server,
   GitHub by fake `HttpMessageHandler`s.
2. **Never touch the user's real Earshot.** Every test that reaches something shared on the machine uses its own
   name for it: a temp folder as `EARSHOT_HOME`, its own kernel object names, its own Credential Manager prefix,
   its own start-with-Windows entry name, its own log folder.
3. **Test the real thing where it is cheap.** The command-line tests run the real `earshot.exe`; the API tests
   go through the providers' real SDKs; the WPF tests build every real page with the real styles.
4. **Wait for conditions, never for time.** Engine tests wait until the engine has *polled* N times, or until a
   transcript appears, never `Task.Delay(2000)`. Commit `7ab7612` (2026-12-05): "engine tests wait for polls
   instead of fixed delays".

```mermaid
flowchart LR
    subgraph Real["What Earshot uses in production"]
        M[Microphone / WASAPI]
        R[Registry mic usage]
        W[Whisper on GPU]
        S[sherpa-onnx diarizer]
        H[api.anthropic.com ...]
        G[GitHub Releases]
        V[Credential Manager: Earshot/...]
        LM[Language model that finds tasks]
        SH[Shell: codex:// claude:// links]
    end
    subgraph Test["What the tests use instead"]
        FR[FakeRecorder: writes 1 s of silence]
        FM[FakeMicSource: Active = the test's list]
        ST[ScriptedTranscriber / LiveFakeTranscriber]
        SD[StubDiarizer]
        FH[FakeHttpServer on localhost]
        RH[StubHandler / RoutingHandler]
        TV[TestVault: EarshotTests.random/...]
        FMOD[FakeModel: scripted JSON answers]
        OL[OpenLink / CopyText: lists]
    end
    M -.-> FR
    R -.-> FM
    W -.-> ST
    S -.-> SD
    H -.-> FH
    G -.-> RH
    V -.-> TV
    LM -.-> FMOD
    SH -.-> OL
```

This works because the production code was written with **seams**: `RecordingEngine` takes an
`IMicUsageSource`, a `Func<IAudioRecorder>` and a `Func<ITranscriber>`; `UpdateService` takes an `HttpClient`;
`ApiDetails` takes an `ApiConnection` (a vault and a test server URL); `FrontWindow.Name` and
`DashboardWindow.Name` can be changed; `RecordingEngine.Companion` takes any `IMeetingCompanion`; `TaskDetector`
takes the model's factory (`ITaskModel`), the "why can't it run" check and a `TimeProvider`; the app's
`TasksViewModel` takes `OpenLink`, `CopyText` and `IsInstalled`, so no test opens a real app or touches the
clipboard. See each module page for the interfaces.

---

## The two test projects

### `Earshot.Tests`

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\..\src\Earshot.Core\Earshot.Core.csproj" />
  <ProjectReference Include="..\..\src\Earshot.Cli\Earshot.Cli.csproj" />
</ItemGroup>
<ItemGroup>
  <PackageReference Include="coverlet.collector" />
  <PackageReference Include="Microsoft.NET.Test.Sdk" />
  <PackageReference Include="Spectre.Console.Testing" />
  <PackageReference Include="xunit" />
  <PackageReference Include="xunit.runner.visualstudio" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
</ItemGroup>
```

- It references **`Earshot.Cli`**, an executable project. That gives the tests access to `internal` CLI classes
  (`InternalsVisibleTo Earshot.Tests` in the CLI project) **and** copies `earshot.exe` into the test output,
  which `CliRunner` starts as a real process.
- `Spectre.Console.Testing` provides `TestConsole`, a fake terminal that records output and accepts scripted
  keys (used by `ConfigWizardTests`).
- `coverlet.collector` lets `dotnet test --collect:"XPlat Code Coverage"` produce a coverage report. Coverage
  is not enforced in CI.
- `<Using Include="Xunit" />`: a global using, so test files do not repeat `using Xunit;`.
- It inherits everything from [`Directory.Build.props`](../../../../Directory.Build.props): `net11.0-windows`,
  `win-x64`, nullable, **warnings as errors** (a test with a warning fails the build).

### `Earshot.App.Tests`

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
  <UseWPF>true</UseWPF>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\..\src\Earshot.Core\Earshot.Core.csproj" />
  <ProjectReference Include="..\..\src\Earshot.App\Earshot.App.csproj" />
</ItemGroup>
<!-- ... same test packages, minus Spectre.Console.Testing ... -->
<ItemGroup>
  <!-- The temporary folder class of the core tests, shared rather than copied. -->
  <Compile Include="..\Earshot.Tests\Support\TempDirectory.cs" Link="Support\TempDirectory.cs" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
  <Using Include="System.IO" />
</ItemGroup>
```

- `UseWPF` because the tests create WPF windows, brushes and automation peers.
- `System.IO` is added back as a global using (the WPF SDK removes it; see
  [.NET publishing](../02-fundamentals/06-dotnet-publishing.md#8-the-app-earshotappcsproj)).
- `TempDirectory.cs` is **compiled from the other project's folder** (`Link`), so the class lives once.

---

## The support code

### `TempDirectory`

```csharp
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "earshot-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
```

Every test that writes files does `using var temp = new TempDirectory();`. A new GUID per test means tests can
run in parallel without sharing folders. Deletion errors are swallowed: a file still held by a background
thread must not turn a passing test into a failure (the folder stays in `%TEMP%\earshot-tests`).

### `TestSetup` (one per project): keep logs out of the user's folder

```csharp
internal static class TestSetup
{
    /// <summary>Keeps test runs out of the real user's log folder.</summary>
    [ModuleInitializer]
    internal static void Initialize() =>
        Log.Configure(Path.Combine(Path.GetTempPath(), "earshot-tests", "logs"));
}
```

`[ModuleInitializer]` makes the runtime call this method **once, before any other code of the test assembly
runs**. Without it, every `Log.Info` in the code under test would append to
`%LOCALAPPDATA%\Earshot\logs\earshot-<date>.log`, the real user's log. The app tests have their own copy
(`earshot-app-tests\logs`), added by commit `e900061` because key-vault tests were writing "Saved the ... API key"
into the real log.

### `AudioFactory`: synthetic audio only

| Method | What it makes |
|---|---|
| `Sine(sampleRate, duration, amplitude = 0.5, frequency = 440)` | A `float[]` sine wave |
| `ToFloatStereoBytes(mono)` | The same samples as interleaved 32-bit float stereo bytes (what WASAPI delivers), to test conversion |
| `WriteSpeechLikeWav(path, leadingSilence, tone, trailingSilence)` | A 16 kHz mono 16-bit WAV: silence, a tone, silence (for the speech detectors) |
| `WriteWordsWav(path, duration, from, to, amplitude = 0.1)` | Silence except between `from` and `to`: 0.35 s "words" of 220 Hz every 0.5 s, like speech with pauses |
| `WriteSilentWav(path, duration)` | Pure silence |

The class comment says it all: "Synthetic audio only: tests never use real recordings."

### `Fakes.cs`: the production interfaces, scripted

| Fake | Replaces | Behaviour |
|---|---|---|
| `FakeMicSource : IMicUsageSource` | Registry / audio-session detection | `Active` is the list of apps "using the microphone", set by the test. Counts `Polls` (each `GetActive` call), which `EngineHarness.WaitForPolls` uses |
| `FakeRecorder : IAudioRecorder` | `DualTrackRecorder` (WASAPI) | `Start` returns two tracks `me.wav` and `others.wav`; `Stop` writes one second of silence to each. `fail: true` throws "no microphone"; `elapsed:` fakes a recording already going on. Records the devices it was started with (`LastMicDeviceId`, `LastOutputDeviceId`) and the `SwitchMicrophone` / `SwitchOutput` calls (`Switches`, `OutputSwitches`) |
| `ScriptedTranscriber : ITranscriber` | `WhisperTranscriber` | Answers each track from a script `(fileName, speaker) → segments`. Reports 50 % then 100 % progress; can wait on a `Gate` task so a test can hold a transcription "in progress". `Meeting()` gives "Me" one line at 1 s and "Others" one at 2 s |
| `LiveFakeTranscriber : ITranscriber` | `WhisperTranscriber` during live transcription | Writes every live pass, final pass and dispose into a shared event list, tagged with an instance number, so a test can check the order |
| `StubDiarizer : ISpeakerDiarizer` | sherpa-onnx diarization | Returns the same turns for every track (or throws "model broken") and notes each track it got |
| `FakeTitles : IMeetingTitleSource` | Window-title reading | Returns `Titles`, set by the test |
| `JumpingTime : TimeProvider` | The system clock | The real clock plus `Offset`: simulates a laptop that slept or a pause that ran out |

`TestApps` (in `EngineHarness.cs`) builds the `MicUsage` values the detector would produce for Teams, Zoom and
Chrome from realistic registry keys (`MSTeams_8wekyb3d8bbwe`, `C:#x#zoom.exe`...).

### `EngineHarness`: one recording engine per test

The pipeline tests drive a real [`RecordingEngine`](../03-modules/core-pipeline.md) with fakes around it. Before
commit `e459852` each of 23 tests started, waited on and stopped the engine by hand; the harness now does it:

```csharp
internal sealed class EngineHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));
    private readonly Channel<string> _transcripts = Channel.CreateUnbounded<string>();
    private readonly ConcurrentQueue<string> _written = new();
    private readonly Task _run;
    private bool _stopped;

    private EngineHarness(RecordingEngine engine, FakeMicSource mic)
    {
        Engine = engine;
        Mic = mic;
        engine.TranscriptWritten += path =>
        {
            _written.Enqueue(path);
            _transcripts.Writer.TryWrite(path);
        };
        _run = engine.RunAsync(_cts.Token);
    }
    // ...
}
```

Line by line:

- `new CancellationTokenSource(TimeSpan.FromSeconds(30))`: **every engine test has a 30-second budget**. If
  the engine hangs, the token cancels, `RunAsync` ends, and `WaitUntil` turns the cancellation into a
  `TimeoutException` naming the condition that never held.
- The `TranscriptWritten` event feeds a `Channel<string>`, so `NextTranscriptAsync()` can `await` the next
  transcript instead of polling the folder.
- `RunAsync` starts in the constructor: the engine runs on its own while the test acts.

The helpers:

```csharp
public static async Task WaitUntil(
    Func<bool> condition, CancellationToken cancellationToken, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    try
    {
        while (!condition())
        {
            await Task.Delay(50, cancellationToken);
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw new TimeoutException($"Gave up waiting for: {expression}");
    }
}
```

`[CallerArgumentExpression]` makes the compiler pass the **source text** of the lambda (for example
`"Engine.Status.State == EngineState.Recording"`), so a timeout message says exactly what never became true.

```csharp
public Task WaitForPolls(int count)
{
    var target = Mic.Polls + count + 1;
    return WaitUntil(() => Mic.Polls >= target, $"{count} poll(s) of the engine");
}
```

Why `+ 1`: the engine reads the microphone **at the start** of each poll and then acts on what it read. Seeing
poll N+1 begin proves poll N has finished acting. Waiting for `count + 1` reads therefore means "the engine
has completed `count` whole polls from now". This is how a test asserts that something did *not* happen ("no
recording started") without sleeping.

| Helper | Does |
|---|---|
| `Options(temp, mode, minSession)` | Settings in the temp folder, a 1-second poll, no grace period, 1-minute chunks, file names `{app}-{time:HHmmss}` |
| `StartMeeting(app)` | Sets `Mic.Active = [app]` and waits until the engine state is `Recording` |
| `EndMeeting()` | Empties `Mic.Active` |
| `NextTranscriptAsync()` | Awaits the next `TranscriptWritten` |
| `StopAsync()` | Cancels, awaits `RunAsync` and **re-throws** what it threw |
| `DisposeAsync()` | If the test failed before stopping: stops the engine and swallows its error, so the test's own failure is the one reported |

### `CliRunner`: the real command line in a sandbox

```csharp
public CliResult Run(params string[] args)
{
    var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "earshot.exe"))
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        RedirectStandardInput = true,
        StandardOutputEncoding = System.Text.Encoding.UTF8, // what the command line writes, not the console code page
        StandardErrorEncoding = System.Text.Encoding.UTF8,
        UseShellExecute = false,
        CreateNoWindow = true,
    };
    foreach (var arg in args)
    {
        start.ArgumentList.Add(arg);
    }

    start.Environment[EarshotPaths.HomeVariable] = Home;
    start.Environment.Remove(EarshotPaths.ConfigVariable);
    start.Environment["EARSHOT_STARTUP_NAME"] = StartupName;
    start.Environment["EARSHOT_LANG"] = "en";
    start.Environment["NO_COLOR"] = "1";
    start.Environment["COLUMNS"] = "240";

    using var process = Process.Start(start)!;
    process.StandardInput.Close();
    // ... read both streams, wait at most 2 minutes, kill the tree on timeout ...
    // Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
    return new CliResult(process.ExitCode, Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
}
```

What each environment variable guarantees:

| Variable | Effect |
|---|---|
| `EARSHOT_HOME = <temp>` | Settings, recordings, transcripts, logs, status file **and** kernel object names and key-vault prefix are all derived from this folder ([`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)), so the test copy never sees the installed Earshot, its lock or its `earshot stop` |
| `EARSHOT_CONFIG` removed | A developer's own `EARSHOT_CONFIG` cannot leak into the test |
| `EARSHOT_STARTUP_NAME = EarshotTests.<guid>` | The start-with-Windows registry value gets a unique name ([`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs)) |
| `EARSHOT_LANG = en` | Fixed language for texts |
| `NO_COLOR = 1`, `COLUMNS = 240` | No colors, wide tables: output that tests can search |

Two fixes are recorded in history: commit `7a1f5b2` (read output as UTF-8, read a table cell across wrapped
lines) and commit `f4e2434` (strip ANSI codes, because Spectre writes bold as escape codes when it detects a CI:
"This is what broke the models list test on GitHub Actions; reproduced locally with `GITHUB_ACTIONS=true`").

`Configure(edit)` writes a `config.json` starting from defaults, with folders inside the sandbox and
`Updates.AutoCheck = false` (no network).

### `FakeHttpServer`: a fake AI provider on localhost

An `HttpListener` on `http://localhost:<free port>/` that records every request (path, headers, JSON body) and
answers with whatever the test's function returns. The constructor loops up to 10 times: it finds a free port
with a `TcpListener` on port 0, closes it, then starts an `HttpListener` there; if another process took the port
in between, it creates a **new** listener and tries again (commit `1cfdddf`: reusing a failed listener threw
`ObjectDisposedException` "and failed the release run"). With `EARSHOT_TEST_DUMP` set, it appends every request
to that file, to inspect what an SDK really sends.

How a request reaches it: `ApiDetails` takes an `ApiConnection(vault, testServer)`. Its `Guard` handler still
checks that the SDK addressed a provider host over HTTPS, and only then rewrites the URI to the fake server.
So a test proves both "the request went to `api.anthropic.com`" and "this is what it contained". See
[Meeting details](../03-modules/core-details.md).

`FakeFileServer` (its own file, same way of finding a port) serves one file like Hugging Face does, with ranges. It can
drop the connection halfway, hold the answer back, or ignore ranges, so `ModelDownloaderTests` covers a resumed, a shared
and a restarted download without the network.

### `TestVault`

```csharp
internal sealed class TestVault : IDisposable
{
    public ApiKeyVault Vault { get; } = new("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);

    public void Dispose()
    {
        foreach (var provider in ApiCatalog.Providers)
        {
            Vault.Remove(provider.Id);
        }
    }
}
```

These tests use the **real Windows Credential Manager** (to prove keys really go there), under a random
prefix (`EarshotTests.1a2b3c4d5e6f/anthropic`, *illustrative*), and remove their entries at the end.

### `TestOptions` and `TestSessions`

`TestOptions.In(temp)` returns default settings with `AudioDir = temp\audio` and `TranscriptsDir =
temp\transcripts`. `TestSessions.Create(store, app, startedAt, length, tracks...)` creates a saved session with
one second of silence per track, for retention, retry and status tests.

### App tests: `StoppedEngine` and `NoDialogs`

```csharp
/// <summary>An engine that is not running and never starts: nothing reaches a real Earshot.</summary>
internal sealed class StoppedEngine : EngineClient
{
    public override string? CliPath => null;
    public override bool IsRunning => false;
    public override bool Start() => false;
}

/// <summary>Dialogs a test never sees: every question is answered "no", every picker cancelled.</summary>
internal sealed class NoDialogs : IDialogs { /* ... */ }
```

The app's view-models talk to the recorder through `EngineClient` and to the user through `IDialogs`. These two
make every page safe to build in a test: no process is started, no modal window blocks the run. `StartingEngine` (says it
started) and `RecordingCli` (writes down the commands it was asked to run, and answers what the test says) serve the first
run and the *Connect* buttons.

### `WpfApp`: WPF on an STA thread

WPF has two hard requirements: its objects must be created and used on an **STA thread** (single-threaded
apartment, a COM threading model), and that thread must run a **dispatcher** (WPF's message loop). xUnit runs
tests on thread-pool threads, which are MTA and have no dispatcher. And a process can have **only one**
`System.Windows.Application`. `WpfApp` solves all three:

```csharp
public WpfApp()
{
    using var ready = new ManualResetEventSlim();
    _thread = new Thread(() =>
    {
        try
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
            _application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var dictionary in Dictionaries)
            {
                _application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(dictionary) });
            }
        }
        catch (Exception ex)
        {
            _startError = ex;
        }
        finally
        {
            ready.Set();
        }

        Dispatcher.Run();
    })
    {
        IsBackground = true,
        Name = "WPF views tests",
    };
    _thread.SetApartmentState(ApartmentState.STA);
    _thread.Start();
    ready.Wait();
}
```

1. A dedicated thread, set to **STA** before it starts (`SetApartmentState` only works before `Start`).
2. On that thread: get its dispatcher, install a `DispatcherSynchronizationContext` (so `await` inside a test
   continues on the UI thread), create the one `Application` with `OnExplicitShutdown` (closing a test window
   must not end the application).
3. Merge the app's **real** resource dictionaries: Earshot's `Themes/Dark.xaml`, MahApps' controls, fonts and
   `Dark.Blue` theme, and Earshot's `Themes/Styles.xaml`, by `pack://` URIs.
4. Signal `ready`, then `Dispatcher.Run()`: the thread now pumps messages until shutdown.
5. Any start error is kept and re-thrown by the first `Run`.

```csharp
public void Run(Action<Application> action)
{
    Exception? error = _startError;
    if (error is null)
    {
        _dispatcher!.Invoke(() =>
        {
            try { action(_application!); }
            catch (Exception ex) { error = ex; }
        });
    }

    if (error is not null)
    {
        throw new Xunit.Sdk.XunitException(Describe(error));
    }
}
```

`Dispatcher.Invoke` runs the test body **on the UI thread** and blocks the xUnit thread until it finishes. The
exception is caught there and re-thrown on the xUnit thread, with `Describe` adding the XAML line number and file
of any `XamlParseException` in the chain. `Dispose` calls `InvokeShutdown` and joins the thread.

`ViewsTests` receives it as a **class fixture** (`IClassFixture<WpfApp>`): xUnit creates one `WpfApp` for the
whole class and passes it to the constructor (`ViewsTests(WpfApp app)`), so all view tests share the one
`Application`, one at a time.

> ⚠️ **Watch out.** Only `ViewsTests` uses `WpfApp`. Other app tests (settings, details, theme...) test
> view-models and services, which do not need the UI thread. If you add a test that creates a `Window` or a
> control, put it in `ViewsTests` or give it the fixture; creating WPF objects on an xUnit thread throws
> "The calling thread must be STA".

---

## Parallelism and collections

xUnit 2 runs **test classes in parallel** (each class is its own *collection*) and the tests inside one class one
after another. Tests that share global state must be put in the same collection, or in one that runs alone:

| Collection | Classes | Why |
|---|---|---|
| `"Static console"` (`StaticConsoleCollection`, `DisableParallelization = true`) | `ConfigWizardTests` | They replace `AnsiConsole.Console`, which every command writes to; they must run alone, with nothing else in parallel |
| `"Language"` | `LocalizationTests`, `StateTests`, `SetupDownloadTests`, `AgentLinkTests`, `DetailsTests`, `DownloadableModelTests`, `ViewsTests` | They change or depend on the app's current language (`Loc`), a static: they must not run at the same time |
| `nameof(FrontWindowTests)` | `FrontWindowTests` | Changes the static `FrontWindow.Name`; each test uses its own `Local\Earshot.Test.<guid>` name |
| class fixture `WpfApp` | `ViewsTests` | One WPF `Application` per process |

---

## Catalog of test classes

Counts are `[Fact]`/`[Theory]` attributes per class (a `[Theory]` with several `[InlineData]` rows counts once
here but runs once per row). Total: **567** (475 in `Earshot.Tests`, 92 in `Earshot.App.Tests`), plus 2
`[LocalModelFact]` that are skipped unless configured.

### Audio ([module](../03-modules/core-audio.md))

| Class (file) | Tests | What it proves |
|---|---|---|
| `SampleConverterTests` (`Audio/AudioTests.cs`) | 3 | Float stereo is downmixed; PCM16 and PCM24 are converted; `WAVE_FORMAT_EXTENSIBLE` float is recognized |
| `TrackWriterTests` (`Audio/AudioTests.cs`) | 3 | 48 kHz stereo becomes 16 kHz mono; gaps are filled with silence to stay aligned with the clock; a new input format mid-track is accepted |
| `WavFileTests` (`Audio/AudioTests.cs`) | 11 | Truncate keeps the start; a header left unfinished by a crash is repaired (skipping other chunks and their padding, counting whole samples only); unreadable files are left alone; reading by time clamps and rounds down to whole samples; Whisper tracks must be 16 kHz; any WAV converts to 16 kHz mono; a clip of a recording is written |
| `RestartBudgetTests` (`Audio/RestartBudgetTests.cs`) | 3 | A capture that keeps dropping right away is given up; a long meeting survives drops far apart; a failed restart counts as one in a row (commit `6809ce5`) |
| `AudioDevicesTests` (`Audio/AudioDevicesTests.cs`) | 1 (theory ×2) | On **real** devices: a device found stays usable after the lookup (its enumerator is released, commit `0ef35d3`). Returns early where there are no devices (CI) |

### Detection ([module](../03-modules/core-detection.md))

| Class | Tests | What it proves |
|---|---|---|
| `MicUsageTests` (`Detection/DetectionTests.cs`) | 3 | Friendly names from registry keys (packaged apps and `C:#...#exe` paths); in use only when started and not stopped |
| `MicUsageSourceTests` | 10 | Composite source merges without duplicates; a running process is described by its executable; unknown PIDs are skipped; parent process lookup; generic WebView hosts recognized; a child process leads back to its parent; limited-access path resolution; audio session enumeration does not throw (real system); outputs matched to the capturing app by executable (another process of the same app counts), and the ones it makes sound on |
| `MicActivityTrackerTests` | 24 | Session starts and ends after the grace period; short drops do not split; ignored apps and Earshot itself never trigger; `OnlyApps`; follows the triggering app's device and output (the output is remembered, kept through a ringtone on two outputs and a moment playing nowhere; playing on two outputs, the one with sound is chosen; a short sound on another output does not move it, `OutputSettle` of sound only there does; leaving the recorded output moves at once); start delay; `steam` does not hide `MSTeams`; patterns match at the start of a word; switching meetings starts a new session |
| `MeetingTitleTests` | 5 | Meeting names read from Teams, Meet (Chrome/Edge) and Zoom window titles (and generic windows rejected); safe slugs; long titles cut at a word; the most seen name wins; windows belong to the app by executable |

### Configuration ([module](../03-modules/core-configuration.md))

| Class | Tests | What it proves |
|---|---|---|
| `ConfigPathTests` (`Configuration/ConfigurationTests.cs`) | 4 | `config set` parses each type, clears optional strings, rejects unknown keys and bad values; `config list` exposes every section |
| `ConfigValidatorTests` | 7 | Defaults are valid; updates are looked for but not installed by default; details default to the local model and each provider starts with its best model; bad languages, runtimes, template tokens and repository rejected; problems listed in settings order; every numeric range checked at both ends |
| `ConfigStoreTests` | 3 | Missing file → defaults; round trip with comments; invalid JSON gives a readable error |
| `FileNameTemplateTests` | 5 | Default template; tokens without format; invalid characters and `..` sanitized; unknown token throws; `MakeUnique` appends a counter |
| `KernelObjectNameTests` | 2 | The installed copy keeps `Local\Earshot.Run`; each `EARSHOT_HOME` gets its own names |
| `TitleTemplateTests` | 2 | `{title}` adds the meeting name or disappears; the old default template follows the new one |
| `LiveConfigTests` (`Configuration/LiveConfigTests.cs`) | 5 | Which settings changed; which need a restart; live sections are swapped while restart-only values keep their running value |
| `ConfigReloaderTests` | 3 | A valid change is applied once; an invalid file keeps the current config; a restart-needed change is reported once |
| `OutputFoldersTests` | 2 | Folders expand `%VARIABLES%`; the expanded folders are not settings |
| `ConfigExampleTests` | 2 | `config.example.json` is valid, **lists every key**, and its values equal the code defaults (the CONTRIBUTING rule, enforced) |

### Transcription ([module](../03-modules/core-transcription.md))

| Class | Tests | What it proves |
|---|---|---|
| `SpeechRegionsTests` (`Transcription/TranscriptionTests.cs`) | 5 | Close ranges merge, distant ones stay apart; max length respected and long ranges split; empty ranges ignored; padding clamps to the audio |
| `EnergySpeechDetectorTests` | 2 | Silence has no speech; a loud region is found at its offset |
| `HallucinationFilterTests` | 3 | Known Whisper hallucinations dropped, real speech kept, normalization of accents/case/punctuation |
| `TranscriptMergerTests` | 2 | Tracks interleaved by time, consecutive segments of a speaker joined; blank segments dropped |
| `EchoFilterTests` | 3 | A "Me" segment repeating "Others" at the same time is dropped; similar text at another time or different overlapping speech is kept |
| `ModelCatalogTests` | 3 | Models found by name or file name; explicit path wins; download URLs point to the official repository |
| `ModelDownloaderTests` | 8 | A dropped download continues where it stopped, checked whole when its hash is known; it starts over when the server does not continue or the file on disk is too large; a second download of the same file waits for the first, and takes over if that one gives up; a server error is not saved as the model |
| `ModelRecommendationTests` | 1 | The model suits the graphics card |
| `TranscriptLanguageTests` | 3 | Configured language wins; `auto` reports the majority language; `auto` without detection stays `auto` |
| `AccuracyAndGpuTests` | 10 | Prompt = initial prompt then vocabulary; greedy and automatic GPU are defaults; beam/device validation; GPUs read from the whisper log and a dedicated GPU preferred; vocabulary add/remove; warning for a too-long prompt; **CUDA runtime matches the Whisper.net version in `Directory.Packages.props`**, lives where Whisper.net looks, moves with the models |
| `ChunkCacheTests` | 5 | Windows and chunks kept for the same settings, dropped for others or when unreadable; key depends on every setting and is stable across versions; written only on change; a track can be read while recorded |
| `ModelRequirementsTests` | 6 | What a configuration still has to download, in download order, only what is switched on |
| `ModelStorageTests` | 7 | Default models folder; custom folder expands variables; model files recognized; moving models (identical copies reused, CUDA and llama.cpp taken along, same folder = no-op) |

### Diarization ([module](../03-modules/core-diarization.md))

| Class | Tests | What it proves |
|---|---|---|
| `SpeakerAssignerTests` (`Diarization/DiarizationTests.cs`) | 4 | Segments labeled by largest overlap and numbered by first appearance; dominant speaker wins; nearby turn used when boundaries do not overlap; no turns → no change |
| `SessionDiarizationTests` | 6 | Other participants get individual labels; disabled by default; known voices named, others numbered; prints kept; recognition or diarization failure keeps the transcript |
| `VoiceTests` | 8 | Voices kept by name; similarity = cosine to the average print; each person names one speaker; prints from the longest turns (≥ 1 s); order of first talk; fewer threads beside a meeting |
| `VoiceTeacherTests` | 6 | Teaching a voice from a past meeting: speech with pauses found; silent lines and missing speakers explained; saved print reused; the user known in older transcripts |
| `SpeakerLinkerTests` (`Diarization/WindowedDiarizationTests.cs`) | 5 | Same voice joined across windows, never two speakers of one window; threshold; a known speaker count; speakers without a print stay alone |
| `DiarizationWindowsTests` | 5 | Ten-minute windows (last one shorter); `0` = whole track; link threshold follows the clustering threshold; cache by exact bounds and settings; in-memory cache writes nothing |
| `LiveDiarizationTests` | 3 | Diarized after each live pass; stopping does not wait for a window in progress; nothing to diarize → nothing done |

### Pipeline ([module](../03-modules/core-pipeline.md))

| Class | Tests | What it proves |
|---|---|---|
| `RecordingEngineLifecycleTests` | 9 | Records while the mic is in use and writes a merged transcript; kept audio linked; switching apps writes two transcripts; screenshots saved and keep short meetings; too-short sessions discarded; stopping mid-recording leaves the session pending; continuous mode; transcript named after the meeting window; recorder failures reported without crashing |
| `RecordingEngineMicrophoneTests` | 5 | Records from the microphone and (with `Audio.FollowAppOutput` on) the output the meeting app uses; follows each to another one without a new session; by default the output stays the Windows default |
| `RecordingEnginePauseTests` | 8 | Sleep ends the meeting where the pause began; the end of a meeting is cut at the microphone's release only with `CutAfterRelease`, before the transcription, and the next meeting is recorded meanwhile; discarding deletes the meeting; pausing keeps what was recorded; a pause ends by itself (with `JumpingTime`) |
| `RecordingEngineRetryTests` | 3 | Sessions interrupted by a crash resume; a meeting that keeps crashing is marked failed instead of retried forever; retry transcribes failed meetings again |
| `RecordingEngineLiveTranscriptionTests` | 2 | A long meeting is transcribed while recording and the model is unloaded before the final pass; no live pass when off or short |
| `RecordingEngineHandOffTests` | 3 | Record-only mode saves compressed tracks and runs the hook; the hook gets the transcript; details written after the transcript when asked |
| `RecordingEngineCompanionTests` (`Pipeline/RecordingEngineCompanionTests.cs`) | 3 | With a companion's pace, live passes start at once and every 15 s, even with `WhileRecording` off, and the companion hears each pass, the end and the transcript; a `null` pace keeps the engine's own (no pass under 2 min); a companion that throws never stops the recording or the transcript |
| `QueueProgressTests` | 10 | Progress shares per phase; live pass as far as its slowest track; time-left estimate; phases in order; queue listed; queue survives the status file and older status files still read; dashboard bars |
| `MeetingTitleSamplerTests` | 4 | Window titles read at most every 10 s; nothing without app/source/readable windows; most seen name kept; a new meeting reads again at once |
| `SessionStoreTests` | 7 | Create/save/find unfinished; find failed only; screenshots persisted (and the 0.1.10 relative layout); clashing folder names numbered; invalid metadata ignored; moving recordings relinks transcripts |
| `SessionInfoTests` | 2 | A track is in the session folder; the session file holds only what it held before |
| `SessionHookTests` | 6 | Hand-off off by default; start-delay range; no command = nothing; exit code returned, never throws; meeting passed as environment variables; no transcript → variable not set |
| `StatusFileTests` (`Pipeline/StatusFileTests.cs`) | 3 | Snapshot round trip; missing or corrupt reads as null; delete tolerates absence |
| `BackgroundModeTests` | 2 | The background process starts hidden and marked; startup registration uses background mode |

### Output ([module](../03-modules/core-output.md))

| Class | Tests | What it proves |
|---|---|---|
| `TranscriptWriterTests` | 5 | Markdown has front matter and speaker lines; screenshots placed before the next spoken line in both formats; empty transcripts say so; time format; template used and nothing overwritten |
| `TranscriptFormatTests` | 6 | Every spoken line read back (Markdown and text); screenshot lines are not speech; header parsing; YAML values quoted only when needed |
| `TranscriptAudioTests` | 13 | Meeting audio saved next to the transcript, mixed on one clock, as long as the longest track, MP3 much smaller than WAV; kinds parsed and validated; positions parsed (`12:34`, `1:02:34`...) and invalid ones rejected; links written once; retention deletes the audio of old transcripts only |
| `TranscriptFilesTests` | 2 | `.md`/`.txt` listed in every folder; only retention skips hidden files |
| `TranscriptLibraryTests` (`Output/TranscriptLibraryTests.cs`) | 7 | Headers with less in them, foreign files ignored; newest first; search needs every term, ignores accents, reads summaries; **reads only transcripts inside the folder**; dates and periods parsed |
| `McpServerTests` | 5 | Initializes and lists **read-only** tools; search/list/read; errors reported without stopping; recorder status; one answer per line |

### Task detection ([module](../03-modules/core-task-detection.md))

| Class | Tests | What it proves |
|---|---|---|
| `TaskDetectorTests` (`TaskDetection/TaskDetectorTests.cs`) | 13 | With a `FakeModel`: a task found in the new lines is written with its project folder; only lines not read yet are sent, and a task is not listed twice; at the end the lines the live passes had not reached are read and the file moves next to the transcript; a task sent while the meeting is transcribed stays sent and is found once its file moved; `12:34` is minutes and seconds; **the log never holds what was said**; off it does nothing; without a usable model no faster pace; a meeting paused in its file is no longer read; the shortcut adds a card and reads the minute before again; "same task?" check (theory ×2); the answer is read even with text around it; with the local model the final reading waits its turn on the graphics card (a fake `localTurn`, given back after it), live checks never do, and with a provider there is no turn (theory ×2) |
| `AgentHandoffTests` | 9 | The default prompt has the task, the questions and its id; it is in the meetings' language when there is one, else the app's (theory ×6); the model is told the meetings' language by name; a template of the settings wins; links open Codex in the folder and Claude in its Code tab or a chat; the folders Codex trusts are read; what the model wrote is never taken for a placeholder; a long prompt is shortened without splitting an emoji; marking a task sent keeps where it went |
| `TaskToolsTests` | 5 | The main button comes first and hidden ones are left out; a tool's link gets the prompt, folder and title encoded; **only links with `{prompt}` and a scheme are allowed** (theory ×7: a path, a program, `file:` and an empty link refused); the settings check the tools; the task shortcut cannot be the screenshot one |
| `TaskMcpTests` | 2 | The task tools are listed (and callable) only while detection is on; `get_task` gives the task with the meeting lines around it, `list_tasks` lists it, `live_transcript` reads `live.md` (also its last minutes only) |

### Details ([module](../03-modules/core-details.md))

| Class | Tests | What it proves |
|---|---|---|
| `MeetingDetailsTests` (`Details/DetailsTests.cs`) | 6 | Agent front matter read; missing or unclosed front matter = none; values cleaned and capped; agent details win; library searches details; retention deletes them |
| `DetailsPromptTests` | 7 | Transcript compacted; long ones split at line breaks; answer cleaned (no generic labels, no people not said); prompt names language and vocabulary; a transcript is prepared once for local and API |
| `DetailsSettingsTests` | 3 | Defaults; unknown model rejected, changes live; **every download pinned (SHA-256, HTTPS, size)** and only llama-server files kept |
| `ApiDetailsTests` | 12 | Each provider through its real SDK against `FakeHttpServer` (path, headers, schema, no key in the body, no file paths); refused requests explained without the key; declined answers give no details; no key → nothing sent; key test and model listing (paged, ≤ 500); **environment variables cannot send the key elsewhere**; key never logged or saved; redaction; host allow-list |
| `ApiSettingsTests` | 8 | Keys in the Credential Manager per provider (with `TestVault`); bad keys refused; a copy with its own home has its own vault; catalog sanity; config never holds a key |
| `LlamaServerTests` | 1 | A server that cannot start is cleaned up and reports the error (commit `6660627`) |
| `LocalModelTests` | 2 `[LocalModelFact]` | Runs the **real** language model; skipped unless `EARSHOT_TEST_LLM_DIR` points to a models folder with llama.cpp and the default model |

`LocalModelFactAttribute` is a custom attribute: a `FactAttribute` whose constructor sets `Skip` when the
variable is missing, so these tests show as *skipped* (not silently passing) in every normal run (commit
`7ab7612`: "the real-model tests show as skipped").

### Updates ([module](../03-modules/core-updates.md))

| Class | Tests | What it proves |
|---|---|---|
| `HashedDownloadTests` (`Updates/HashedDownloadTests.cs`) | 4 | Saves the body and returns size and SHA-256, a megabyte at a time; stops before writing past the limit; a file that must be new is never overwritten; a download that goes silent fails instead of hanging |
| `UpdateServiceTests` | 18 | Picks the newest eligible release (prereleases only when opted in); versions and `sha256sum` output parsed; download → verify → install by rename; **rejects a checksum mismatch, a missing or unreadable checksum, a checksum not served over HTTPS**; cleanup of `.old` files; second update while `.old` is in use; the app next to the CLI updated too, never blocking the CLI update; running from source cannot self-update |
| `AfterUpdateTests` | 2 | The `--after-update <pid>` marker is stripped, other arguments untouched |

### Platform, retention, screenshots, small helpers

| Class | Tests | What it proves |
|---|---|---|
| `SafeFileTests` (`Platform/SafeFileTests.cs`) | 7 | Quiet deletes (present, absent, in use), folder delete, `Try`, atomic UTF-8 write without BOM and without leftovers, tried again while somebody is reading the file ([atomic file writes](../08-concepts/atomic-file-writes.md)) |
| `ShellTests` | 1 | Opening something missing is logged, not thrown |
| `StartupRegistrationTests` | 1 | The installed Earshot keeps the `Earshot` entry; a copy with its own home gets `Earshot.<hash>`; the test override name (commit `ffd3ac5`) |
| `RetentionTests` (`Retention/RetentionTests.cs`) | 13 | Old transcripts deleted, recent kept; files Earshot did not write never touched; pending/failed recordings never deleted; companions go with their transcript; dry run counts the same; `0` days keeps everything; 30-day defaults, and a new install that keeps the texts and deletes only old audio; an older version's configuration means the same as before; task lists go after their own days (`TaskDetection.KeepDays`) even when the transcripts stay |
| `HotkeyTests` (`Screenshots/ScreenshotTests.cs`) | 3 | Shortcut parsing and rejection; validated only when screenshots are enabled |
| `ScreenshotTranscriptTests` | 5 | Screenshots placed and linked (angle brackets for spaces), copied next to the transcript, deleted with old transcripts |
| `ToneTests` | 1 | Feedback sounds are short valid WAV files |
| `LogMessageTests` (`Diagnostics/LogMessageTests.cs`) | 2 | Log lines that other parts read back (model load, engine messages) are written and recognized in one place |
| `DurationsTests` | 2 | Lengths read as `mm:ss` / `h:mm:ss`, fractions dropped |

### Command line ([module](../03-modules/cli-program-and-commands.md), [tray](../03-modules/cli-background-and-tray.md))

| Class | Tests | What it proves |
|---|---|---|
| `CommandTests` (`Cli/CommandTests.cs`) | 15 | With `CliRunner`: `status` output; `recordings export` validation; startup status reads its own registry value; `models list`; wrong input reported like other errors (commit `b66799f`); **a mistyped option stops the command** (commit `95406e0`: `cleanup --dryrun` no longer deletes for real); control commands without a recorder succeed; `details key/models/run`; moving models and recordings |
| `ConfigWizardTests` | 3 | The wizard asks each question in order (scripted keys on a `TestConsole`), marks downloaded models, moves models only once the answers are valid |
| `ConnectTests` | 9 | `earshot connect` in a pretend user folder: Claude's and Codex's settings get Earshot and keep everything else; settings that cannot be read or changed are left alone; removing undoes it; Claude Code is connected with its own command |
| `RetentionTextTests` | 1 | What `earshot status` says is deleted, for each combination of the settings |
| `CtrlCCancellationTests` | 3 | Ctrl+C cancels the current scope, a second press ends the process, outer tokens cancel too |
| `DashboardWindowTests` | 2 | One dashboard window at a time (test kernel object name); an older recorder never makes it reopen |
| `RunCommandTests` | 3 | The live status loop redraws after each wait and once at the end |
| `SkillInstallTests` | 11 | Embedded skill front matter valid; **repository copy equals the embedded one**; description fits every agent; agents map to folders; installed agents detected; removing takes out only what Earshot wrote, and this version's skill is on the list that says so |
| `StaMessageLoopTests` | 4 | The message-loop thread is STA, background, named, and ends on dispose; the tray icon starts and goes away; a screenshot shortcut already taken is reported without waiting |
| `TrayIconTests` | 12 | Badge, step and tooltip for each state (pure function `TrayIcon.Describe`); menu items; tooltip cut to Windows' limit; balloons announced in order, nothing announced about the initial state |

### App ([shell and services](../03-modules/app-shell-and-services.md), [pages](../03-modules/app-pages.md))

| Class | Tests | What it proves |
|---|---|---|
| `ViewsTests` | 7 (5 theories ×2 looks + 2 facts) | Every page and window (*Tasks* and *AI tasks* included) is built and laid out with the real styles in dark/purple and light/orange; **any WPF binding error fails the test**; every setting row has help; every button and list item has a screen-reader name; the palette follows the theme; shared styles (busy ring, icon label, focus visuals) work; the first run changes its language at once |
| `LocalizationTests` | 10 | Every key used in XAML or C# exists; every string has English, Portuguese and Spanish with the same placeholders; language codes; the chosen language wins over Windows |
| `ThemeTests` | 7 | Follows Windows until the user picks; choices remembered; damaged file → defaults; any accent stays readable; contrast matches WCAG |
| `SettingsTests` | 10 | Valid changes saved, invalid ones undone; restart banner; reload of changes made by the CLI; audio choices map to the config |
| `DetailsTests` | 6 | The meeting list reads details as configured; tags searchable; provider key stays in the vault only |
| `DownloadableModelTests` | 6 | Model rows: buttons, the check, progress, failures explained per exception type, other errors not swallowed |
| `EngineClientTests` | 3 | Running the CLI reports success; without it nothing runs; "install update" runs `earshot update` (with `cmd.exe` standing in) |
| `ExecutablesTests` | 2 | An updated window (`.old`, `.old2`) finds its installed file; the app and CLI find each other |
| `FrontWindowTests` | 4 | One Earshot window at a time across processes, with test kernel object names |
| `SetupTests` | 4 | First run writes speaker names in the meetings' language |
| `SetupDownloadTests` | 14 | The first run, with a fake download: settings saved only after it; failures said and tried again; what is kept, the assistant and the languages become the right settings; texts of the progress, of each failure and of the missing files' banner |
| `AgentLinkTests` | 4 | The *Connect* / *Disconnect* button of Claude and Codex, and Claude connected in one place only |
| `StateTests` | 4 | How the status file is shown; the pages that show what changes (*Tasks* and *AI tasks* among them) refresh when opened |
| `AppsTests` | 6 | The Apps page: which apps are listed, names saved and cleared, the switch, wider entries ("steam"), `OnlyApps` |
| `TasksTests` | 11 | A check that changes nothing shown keeps the cards; the tasks of recent meetings shown as cards; the prompt is written in the meetings' language whatever the app's; sending opens the chosen app with the prompt, copies it and marks the task sent; the second button sends to the other app; the buttons follow the settings, the main one first; a tool of the user's becomes a button that opens its link with the prompt; without the app only the prompt is copied; dismissing and restoring is saved; off it says so and turning it on is saved; a project is saved once it has a name and a folder |

---

## Inside: how a binding error becomes a test failure

A wrong `{Binding Path=Titel}` in XAML does not throw: WPF writes a line to a trace source and shows nothing.
`ViewsTests.InLook` turns those lines into failures:

```csharp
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
```

`BindingErrors` is a `TraceListener` that keeps each line. Each page is shown in a borderless window at
`Left = -10000` (off screen, not in the taskbar, not activated), laid out, and the dispatcher is drained to
`ApplicationIdle` so deferred bindings run before the assertions.

---

## How to run the tests

```powershell
dotnet test                                   # everything (both projects)
dotnet test tests/Earshot.Tests               # one project
dotnet test --filter "FullyQualifiedName~Earshot.Tests.Updates"          # a namespace (folder)
dotnet test --filter "FullyQualifiedName~UpdateServiceTests"             # a class
dotnet test --filter "FullyQualifiedName~Rejects_a_download_whose_checksum_does_not_match"   # one test
dotnet test --filter "FullyQualifiedName~ViewsTests|FullyQualifiedName~ThemeTests"          # two classes
dotnet test --collect:"XPlat Code Coverage"   # with a coverage file (coverlet)
```

`--filter` is the VSTest filter syntax: `~` means "contains", `|` means "or", `&` means "and".

To run the real-model tests:

```powershell
$env:EARSHOT_TEST_LLM_DIR = "$env:LOCALAPPDATA\Earshot\models"   # a folder with llama.cpp and the default model
dotnet test tests/Earshot.Tests --filter "FullyQualifiedName~LocalModelTests"
```

> ⚠️ **Watch out.** A few tests do touch the machine, always under their own names: the Credential Manager
> (`EarshotTests.<random>/...`, removed at the end), localhost ports (`FakeHttpServer`), kernel objects
> (`Local\Earshot.Test.<guid>`), a tray icon and a global hotkey (`Ctrl+Alt+Shift+F24`) for a moment, and your real
> audio devices (read only, nothing is captured). One exception to the own-names rule: the task-file tests write
> only in temp folders but run without `EARSHOT_HOME`, so `TaskStore` takes the installed Earshot's mutex
> `Local\Earshot.Tasks`; at worst one waits for the other. They are written so that your installed Earshot keeps recording
> while you run them.

---

## What if...?

| Situation | What happens / what to do |
|---|---|
| An engine test hangs | The harness's 30-second token cancels it; the failure says `Gave up waiting for: <condition>` |
| A test fails before stopping the engine | `DisposeAsync` stops it and hides the engine's error, so you see the test's own assertion |
| A CLI test fails only on CI | Check ANSI codes and wrapping first (commits `f4e2434`, `7a1f5b2`); reproduce with `$env:GITHUB_ACTIONS = "true"` |
| A port is taken during `FakeHttpServer` start | It retries with a new listener up to 10 times |
| You add a setting | `ConfigExampleTests` fails until `config.example.json` lists it with its default |
| You add a text to the app | `LocalizationTests` fails until it exists in the three languages with the same placeholders |
| You add a XAML binding with a typo | `ViewsTests` fails with the binding error line |
| You log something about a task found | `TaskDetectorTests.The_log_never_holds_what_was_said` fails if words of the meeting (a title, a quote) reach the log |
| You bump Whisper.net | `AccuracyAndGpuTests.Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with` fails until `CudaRuntime.Packages` is updated (URL, hash, size) |
| You edit `skills/analyze-meeting/SKILL.md` | The embedded copy is rebuilt from it; `SkillInstallTests` checks they match, that the description fits every agent and that the new hash is in `SkillRemoveCommand.Published` |

---

## Self-check

1. Why does `Earshot.Tests` reference the `Earshot.Cli` *executable* project?
   <details><summary>Answer</summary>To reach its <code>internal</code> classes, and so that <code>earshot.exe</code> is built into the test output, where <code>CliRunner</code> starts it as a real process.</details>
2. What does `EngineHarness.WaitForPolls(1)` wait for, exactly, and why the `+ 1`?
   <details><summary>Answer</summary>Until the engine has completed one whole poll from now. A poll reads the microphone first and acts afterwards, so seeing the following read start proves the previous poll finished acting.</details>
3. Which three things make `CliRunner` safe to run while the real Earshot is recording?
   <details><summary>Answer</summary><code>EARSHOT_HOME</code> pointing at a temp folder (own data, own kernel object names, own vault prefix), <code>EARSHOT_CONFIG</code> removed, and a unique <code>EARSHOT_STARTUP_NAME</code>.</details>
4. Why can't a WPF test simply create a `Window` inside a `[Fact]`?
   <details><summary>Answer</summary>xUnit runs on MTA thread-pool threads without a dispatcher; WPF needs an STA thread running a dispatcher, and a process may have only one <code>Application</code>. <code>WpfApp</code> provides that thread and application.</details>
5. How does a WPF binding typo fail a test, given that WPF never throws for it?
   <details><summary>Answer</summary><code>InLook</code> attaches a <code>TraceListener</code> to <code>PresentationTraceSources.DataBindingSource</code> at Error level and asserts it collected no lines.</details>
6. Why do `LocalizationTests`, `StateTests` and others share the collection `"Language"`?
   <details><summary>Answer</summary>They all depend on the app's current language, a static; in the same collection they never run at the same time.</details>
7. How do `ApiDetailsTests` prove the key only goes to the provider's host when the request actually lands on localhost?
   <details><summary>Answer</summary>The <code>Guard</code> handler checks the SDK's original URI (HTTPS, allowed host, default port) and only then rewrites it to the fake server. A request that reaches the fake was therefore addressed to an allowed host.</details>

📚 Going deeper:
[xUnit: shared context (fixtures, collections)](https://xunit.net/docs/shared-context) ·
[xUnit: running tests in parallel](https://xunit.net/docs/running-tests-in-parallel) ·
[`dotnet test` filter syntax](https://learn.microsoft.com/dotnet/core/testing/selective-unit-tests) ·
[Spectre.Console testing](https://spectreconsole.net/cli/unit-testing) ·
[WPF threading model](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/threading-model)
