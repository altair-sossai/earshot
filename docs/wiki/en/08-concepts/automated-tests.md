# Automated tests

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** an automated test is a small program that runs a piece of your code with known inputs and
> checks the result, so a machine can tell you, in seconds and after every change, whether the code still does
> what it should.

## The problem it solves

Earshot has hundreds of rules: "a meeting shorter than 60 s is discarded", "`steam` must not hide Teams", "a
failed transcription is retried 3 times", "an uninstall gives PATH back exactly". Each change risks breaking
one of them silently. Checking them by hand would take hours, need a real meeting, a microphone, a GPU... and
would not be done before each of the many daily releases.

Automated tests turn each rule into code that runs in CI on every push. Because every green push to `main` is
**released automatically** ([CI and release](../05-operations/02-ci-and-release.md)), the test suite is the
only thing standing between a mistake and every user's PC.

## Analogy

> 💡 **Analogy.** Tests are the checklist a pilot runs before every flight. Each item is quick and specific
> ("flaps: set"), and the plane does not take off until all are green. Nobody trusts the pilot's memory instead.
> The analogy stops at coverage: a pre-flight checklist is fixed, while a test suite grows each time a bug is
> found — a good bug fix arrives with the test that would have caught it.

## How it works

### Anatomy: Arrange, Act, Assert

Every test does three things. A real one from Earshot
([`DetectionTests`](../../../../tests/Earshot.Tests/Detection/DetectionTests.cs)):

```csharp
[Fact]
public void Steam_in_the_ignore_list_does_not_hide_teams()
{
    // Arrange: apps as Windows reports them, and a tracker that ignores "steam" and "whatsapp"
    var newTeams = MicUsage.FromRegistryKey(@"C:#Program Files#WindowsApps#MSTeams_26304.1210.5430.7982_x64__8wekyb3d8bbwe#ms-teams.exe", false);
    var game = MicUsage.FromRegistryKey(@"E:#Steam#steamapps#common#Left 4 Dead 2#left4dead2.exe", false);
    var steamHelper = MicUsage.FromRegistryKey(@"C:#Program Files (x86)#Steam#bin#cef#cef.win64#steamwebhelper.exe", false);
    var tracker = new MicActivityTracker(["steam", "whatsapp"], [], TimeSpan.FromSeconds(20), null);

    // Act + Assert
    Assert.True(tracker.IsRelevant(newTeams));
    Assert.True(tracker.IsRelevant(Teams));
    Assert.False(tracker.IsRelevant(game));
    Assert.False(tracker.IsRelevant(steamHelper));
    // ...
}
```

(The comments are added here.) The name is a sentence describing the behavior; when it fails, the name alone
says what broke. This one was added with the fix in commit `e4925b2` ("Stop 'steam' from hiding Teams").

### xUnit: the framework Earshot uses

**xUnit** (version 2.9.3 here) finds and runs tests. The vocabulary:

| xUnit concept | Meaning | Earshot example |
|---|---|---|
| `[Fact]` | A test with no parameters | The test above |
| `[Theory]` + `[InlineData(...)]` | The same test, once per data row | Below |
| `Assert.Equal/True/Throws...` | A check; a failed one throws and fails the test | `Assert.Equal(expected, ...)` |
| Test class | A plain class; **a new instance per test**, so fields never leak between tests | `DurationsTests` |
| `IDisposable` on the class | Cleanup after each test | Classes using a `TempDirectory` |
| Class fixture (`IClassFixture<T>`) | One object shared by all tests of a class | The WPF `WpfApp` |
| Collection (`[Collection("Name")]`) | Tests in the same collection never run in parallel | `[Collection("Language")]` for tests that change the global UI language |
| Parallelism | By default, **different classes run in parallel**; tests inside one class run one after another | Why shared state needs collections |

A theory, from [`DurationsTests`](../../../../tests/Earshot.Tests/DurationsTests.cs):

```csharp
[Theory]
[InlineData(0, "00:00")]
[InlineData(59, "00:59")]
[InlineData(61, "01:01")]
[InlineData(3599, "59:59")]
[InlineData(3600, "1:00:00")]
[InlineData(3723, "1:02:03")]
[InlineData(25 * 3600 + 61, "25:01:01")] // the hours keep counting past a day
[InlineData(-65, "01:05")] // a clock that moved back
public void A_length_reads_in_minutes_and_hours(int seconds, string expected) =>
    Assert.Equal(expected, Durations.Short(TimeSpan.FromSeconds(seconds)));
```

Eight cases, one method. The last two rows document edge cases a reader of `Durations.Short` might not guess.

### Kinds of tests

```mermaid
flowchart TB
    U["Unit tests<br/>one class, in memory, milliseconds<br/>e.g. Durations, EchoFilter, ContainsWord"]
    I["Integration tests<br/>several real classes together, temp files, fakes at the edges<br/>e.g. RecordingEngine with a FakeMicSource"]
    E["End-to-end tests<br/>the real earshot.exe as a process<br/>e.g. CliRunner commands; the installer test in CI"]
    U --> I --> E
```

The higher, the more realistic and the slower. A healthy suite has many unit tests and fewer, carefully chosen
ones above. Earshot has all three: pure functions tested directly, the recording engine run with fake
inputs, and the real command line started as a process in a sandbox ([Tests](../04-tests/01-tests.md)).

### Test doubles: fakes at the edges

Code that talks to hardware (microphone, GPU), the network or the clock cannot be tested reliably as is. The
technique: the production code depends on an **interface**, and the test passes a **double** that behaves as
scripted.

| Double | What it is | Earshot example |
|---|---|---|
| **Fake** | A working, simplified implementation | `FakeMicSource`: "the apps using the microphone: whatever the test sets"; `FakeRecorder` writes one second of silence per track |
| **Stub** | Returns canned answers | `ScriptedTranscriber` returns the segments the test scripted instead of running Whisper |
| **Fake server** | A real HTTP server on localhost | `FakeHttpServer` plays an AI provider |
| **Mock** | A double that also records and verifies calls | Not used: Earshot has no mocking library; fakes count calls themselves (`FakeMicSource.Polls`) |

```csharp
/// <summary>The apps using the microphone: whatever the test sets.</summary>
internal sealed class FakeMicSource : IMicUsageSource
{
    private int _polls;

    public volatile IReadOnlyList<MicUsage> Active = [];

    /// <summary>How many times the engine has looked at the microphone: once at the start of each of its polls.</summary>
    public int Polls => Volatile.Read(ref _polls);

    public IReadOnlyList<MicUsage> GetActive()
    {
        Interlocked.Increment(ref _polls);
        return Active;
    }
}
```

A test sets `Active = [Teams]`, waits for the engine's next poll, and checks that a session started. No
microphone, no Teams.

### Rules that make a suite trustworthy

| Rule | How Earshot follows it |
|---|---|
| **Deterministic**: same result every run | Synthetic audio only (`AudioFactory`), fake clocks and sources; waits on conditions (`WaitUntil`, `WaitForPolls`) instead of fixed sleeps |
| **Isolated**: no test depends on another or on the machine | A `TempDirectory` per test; `EARSHOT_HOME` sandboxes for the CLI; logs redirected by a `[ModuleInitializer]` |
| **Safe**: never touches the developer's real data | CONTRIBUTING: "Tests must not need a microphone, a GPU, the network or real meetings." Own kernel object names, own Credential Manager prefix |
| **Fast** | Hundreds of tests in one `dotnet test`; slow real-model tests are opt-in (`[LocalModelFact]`) |
| **Fails loudly** | WPF binding errors are turned into test failures ([Tests](../04-tests/01-tests.md)) |

### Running them

`dotnet test` builds the test projects, discovers tests through the **test adapter**
(`xunit.runner.visualstudio`) and the **test host** (`Microsoft.NET.Test.Sdk`), runs them and reports. Filters
select a subset:

```powershell
dotnet test --filter "FullyQualifiedName~DurationsTests"
dotnet test --filter "DisplayName~steam"
```

## Where it appears in Earshot

| Place | Role |
|---|---|
| [`tests/Earshot.Tests`](../../../../tests/Earshot.Tests) | Core and CLI tests: unit, engine integration, CLI end-to-end |
| [`tests/Earshot.App.Tests`](../../../../tests/Earshot.App.Tests) | WPF app tests: view models, views on an STA thread, localization |
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | xUnit 2.9.3, the test SDK, coverlet, Spectre.Console.Testing |
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml), [`release.yml`](../../../../.github/workflows/release.yml) | `dotnet test` on every push, PR and release |
| [`installer/build.ps1`](../../../../installer/build.ps1) | An end-to-end test of the installer, outside xUnit |
| `CONTRIBUTING.md`, PR template | "Add or update tests for behavior changes"; "`dotnet test` passes" |
| [Tests](../04-tests/01-tests.md) | The full catalog of Earshot's tests |

## 🧪 Try it

Run one small class and see the theory rows as separate results (tests use temp folders and synthetic data, so
they do not touch your Earshot; the `DurationsTests` class touches nothing at all):

```powershell
cd D:\path\to\earshot     # your clone
dotnet test tests/Earshot.Tests --filter "FullyQualifiedName~DurationsTests" --logger "console;verbosity=normal"
```

Then break it on purpose: change `"00:59"` to `"00:58"` in one `InlineData`, run again, read the failure
message (expected vs actual and the row's values), and undo the change.

## Going deeper

- 📚 [Unit testing in .NET](https://learn.microsoft.com/dotnet/core/testing/)
- 📚 [Unit testing best practices](https://learn.microsoft.com/dotnet/core/testing/unit-testing-best-practices)
- 📚 [xUnit.net documentation](https://xunit.net/) · [Running tests in parallel](https://xunit.net/docs/running-tests-in-parallel) · [Shared context (fixtures, collections)](https://xunit.net/docs/shared-context)
- 📚 [`dotnet test` and filters](https://learn.microsoft.com/dotnet/core/testing/selective-unit-tests)
- 📚 Martin Fowler, [Test doubles](https://martinfowler.com/bliki/TestDouble.html)
- In this wiki: [Tests](../04-tests/01-tests.md), [GitHub Actions](github-actions.md).

## Self-check

1. What are the three parts of a test, and where are they in `Steam_in_the_ignore_list_does_not_hide_teams`?
   <details><summary>Answer</summary>Arrange (build the app usages and the tracker), Act (call <code>IsRelevant</code>) and Assert (<code>Assert.True/False</code>). Here act and assert share lines.</details>
2. When would you use a `[Theory]` instead of several `[Fact]`s?
   <details><summary>Answer</summary>When the same behavior is checked with different inputs and expected outputs, like the eight duration rows.</details>
3. Why does xUnit create a new instance of the test class for each test?
   <details><summary>Answer</summary>So no field state leaks from one test to the next; each test starts clean.</details>
4. Two test classes both change the app's global language. What can go wrong, and what is the fix?
   <details><summary>Answer</summary>Classes run in parallel, so one could see the other's language mid-test. Putting both in the same <code>[Collection]</code> makes them run one at a time.</details>
5. What is the difference between a fake and a mock?
   <details><summary>Answer</summary>A fake is a simplified working implementation; a mock also records calls and verifies expectations about them. Earshot uses fakes (and counts calls in them where needed).</details>
6. Why is the test suite more important for Earshot than for a project with manual releases?
   <details><summary>Answer</summary>Every green push to <code>main</code> is released and installed automatically; the tests are the only gate.</details>
