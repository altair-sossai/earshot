using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;

namespace Earshot.Core.Pipeline;

/// <summary>
/// Transcribes the meeting being recorded, a little behind, into each track's <see cref="ChunkCache"/>, so that
/// when the meeting ends only its last minutes are left. One pass at a time; the model stays loaded until
/// <see cref="StopAsync"/>.
/// </summary>
internal sealed class LiveTranscription(SessionInfo session, Func<ITranscriber> transcriberFactory)
{
    private const int MaxFailures = 3;

    private readonly CancellationTokenSource _stop = new();
    private ITranscriber? _transcriber;
    private Task _pass = Task.CompletedTask;
    private int _failures;

    public string SessionId => session.Id;

    /// <summary>How much was recorded when the last pass started; null before the first.</summary>
    public TimeSpan? LastPass { get; private set; }

    /// <summary>How far every track is transcribed already.</summary>
    public TimeSpan Covered { get; private set; }

    public int Passes { get; private set; }

    /// <summary>Starts a pass unless one is running, it was stopped, or it failed too often.</summary>
    public bool TryStartPass(TimeSpan recorded)
    {
        if (!_pass.IsCompleted || _stop.IsCancellationRequested || _failures >= MaxFailures)
        {
            return false;
        }

        LastPass = recorded;
        _pass = Task.Run(PassAsync);
        return true;
    }

    private async Task PassAsync()
    {
        try
        {
            _transcriber ??= transcriberFactory();
            var covered = TimeSpan.MaxValue;
            foreach (var track in session.Tracks)
            {
                var path = Path.Combine(session.Directory, track.FileName);
                if (!File.Exists(path))
                {
                    continue;
                }

                var upTo = await _transcriber.PretranscribeAsync(path, _stop.Token);
                covered = upTo < covered ? upTo : covered;
            }

            Covered = covered == TimeSpan.MaxValue ? TimeSpan.Zero : covered;
            Passes++;
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // Nothing is lost: what is not transcribed now is transcribed when the meeting ends.
            _failures++;
            Log.Warning($"Could not transcribe {session.Id} while recording ({ex.Message}); " +
                        (_failures >= MaxFailures ? "it is transcribed when the meeting ends." : "trying again in a moment."));
        }
    }

    /// <summary>Cancels the running pass, waits for it and unloads the model.</summary>
    public async Task StopAsync()
    {
        await _stop.CancelAsync();
        try
        {
            await _pass;
        }
        catch (Exception ex)
        {
            Log.Debug($"Live transcription of {session.Id} ended with: {ex.Message}");
        }

        _transcriber?.Dispose();
        _transcriber = null;
        _stop.Dispose();
        if (Passes > 0)
        {
            Log.Info($"Transcribed {Covered:hh\\:mm\\:ss} of {session.Id} while recording.");
        }
    }
}
