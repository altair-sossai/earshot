using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Earshot.Core.Configuration;
using Earshot.Core.Detection;
using Earshot.Core.Pipeline;

namespace Earshot.Tests.Support;

/// <summary>Meeting apps as the microphone usage source reports them.</summary>
internal static class TestApps
{
    public static MicUsage Teams => MicUsage.FromRegistryKey("MSTeams_8wekyb3d8bbwe", true);

    public static MicUsage Zoom => MicUsage.FromRegistryKey("C:#x#zoom.exe", false);

    public static MicUsage Chrome => MicUsage.FromRegistryKey("C:#x#chrome.exe", false);
}

/// <summary>
/// A <see cref="RecordingEngine"/> running for one test: started when created, given 30 seconds at most. <see cref="StopAsync"/>
/// stops it and passes on anything <see cref="RecordingEngine.RunAsync"/> threw; disposing stops it too when a test failed first.
/// </summary>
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

    public RecordingEngine Engine { get; }

    public FakeMicSource Mic { get; }

    /// <summary>Cancelled when the test runs out of time or the engine is stopped.</summary>
    public CancellationToken Token => _cts.Token;

    /// <summary>Every transcript written so far, in order.</summary>
    public IReadOnlyCollection<string> Written => _written;

    /// <summary>The settings these tests start from: folders in <paramref name="temp"/>, a one-second poll and no grace period.</summary>
    public static EarshotOptions Options(TempDirectory temp, TriggerMode mode = TriggerMode.MicActivity, int minSession = 0)
    {
        var options = TestOptions.In(temp);
        options.Output.FileNameTemplate = "{app}-{time:HHmmss}";
        options.Trigger.Mode = mode;
        options.Trigger.PollSeconds = 1;
        options.Trigger.GraceSeconds = 0;
        options.Trigger.MinSessionSeconds = minSession;
        options.Trigger.ChunkMinutes = 1;
        return options;
    }

    public static EngineHarness Start(RecordingEngine engine, FakeMicSource mic) => new(engine, mic);

    /// <summary>Polls every 50 ms until <paramref name="condition"/> holds; when time runs out, says which condition never did.</summary>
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

    public Task WaitUntil(Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string? expression = null) =>
        WaitUntil(condition, Token, expression);

    /// <summary>
    /// Waits until the engine has run <paramref name="count"/> whole polls from now: what it would do by itself in that
    /// time (start a meeting, end a pause...) is done. Each poll reads the microphone once, before it acts on what it
    /// read, so the read after the last of them means that one has finished. Polls of the microphone trigger only.
    /// </summary>
    public Task WaitForPolls(int count)
    {
        var target = Mic.Polls + count + 1;
        return WaitUntil(() => Mic.Polls >= target, $"{count} poll(s) of the engine");
    }

    /// <summary>The next transcript the engine writes (the first one, the first time).</summary>
    public async Task<string> NextTranscriptAsync() => await _transcripts.Reader.ReadAsync(Token);

    /// <summary><paramref name="app"/> takes the microphone; returns once the engine records.</summary>
    public Task StartMeeting(MicUsage app)
    {
        Mic.Active = [app];
        return WaitUntil(() => Engine.Status.State == EngineState.Recording);
    }

    /// <summary>Every app lets go of the microphone.</summary>
    public void EndMeeting() => Mic.Active = [];

    public async Task StopAsync()
    {
        _stopped = true;
        await _cts.CancelAsync();
        await _run;
    }

    public async ValueTask DisposeAsync()
    {
        if (!_stopped)
        {
            // The test failed before stopping the engine: stop it, and keep the test's own failure.
            _stopped = true;
            await _cts.CancelAsync();
            try
            {
                await _run;
            }
            catch (Exception)
            {
            }
        }

        _cts.Dispose();
    }
}
