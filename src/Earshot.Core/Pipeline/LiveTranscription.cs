using Earshot.Core.Diagnostics;
using Earshot.Core.Diarization;
using Earshot.Core.Transcription;

namespace Earshot.Core.Pipeline;

/// <summary>
/// Transcribes the meeting being recorded, a little behind, into each track's <see cref="ChunkCache"/>, and
/// diarizes the tracks that tell speakers apart (<see cref="ISpeakerDiarizer.Prediarize"/>), so that when the
/// meeting ends only its last minutes are left. One pass at a time; the model stays loaded until
/// <see cref="StopAsync"/>.
/// </summary>
/// <param name="diarizePaths">The tracks to diarize, asked at each pass (the settings may change during a meeting).</param>
internal sealed class LiveTranscription(
    SessionInfo session,
    Func<ITranscriber> transcriberFactory,
    Func<ISpeakerDiarizer>? diarizerFactory = null,
    Func<IReadOnlyList<string>>? diarizePaths = null)
{
    private const int MaxFailures = 3;

    private readonly CancellationTokenSource _stop = new();
    private ITranscriber? _transcriber;
    private ISpeakerDiarizer? _diarizer;
    private Task _pass = Task.CompletedTask;
    private Task _diarizing = Task.CompletedTask;
    private int _failures;
    private int _diarizationFailures;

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
            var covered = new List<TimeSpan>();
            foreach (var track in session.Tracks)
            {
                var path = session.TrackPath(track);
                if (!File.Exists(path))
                {
                    continue;
                }

                covered.Add(await _transcriber.PretranscribeAsync(path, _stop.Token));
            }

            Covered = MinCovered(covered);
            Passes++;
            StartDiarizing();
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

    /// <summary>
    /// How far every track is done: the least of how far each one is (the meeting is only done as far as its
    /// slowest track), or zero when there is no track.
    /// </summary>
    internal static TimeSpan MinCovered(IReadOnlyCollection<TimeSpan> tracks)
    {
        var least = tracks.Count == 0 ? TimeSpan.MaxValue : tracks.Min();
        return least == TimeSpan.MaxValue ? TimeSpan.Zero : least;
    }

    /// <summary>How far every diarized track is diarized already.</summary>
    public TimeSpan Diarized { get; private set; }

    /// <summary>The diarization running beside the passes (it runs on the CPU, Whisper on the GPU).</summary>
    internal Task Diarizing => _diarizing;

    /// <summary>Diarizes what is recorded of the tracks that tell speakers apart, unless that is running already.</summary>
    private void StartDiarizing()
    {
        if (diarizerFactory is null || diarizePaths is null || !_diarizing.IsCompleted ||
            _stop.IsCancellationRequested || _diarizationFailures >= MaxFailures)
        {
            return;
        }

        var paths = diarizePaths().Where(File.Exists).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        var token = _stop.Token;
        _diarizing = Task.Run(() => Diarize(paths, token));
    }

    private void Diarize(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        try
        {
            _diarizer ??= diarizerFactory!();
            Diarized = MinCovered(paths.Select(path => _diarizer.Prediarize(path, cancellationToken)).ToList());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // Nothing is lost: what is not diarized now is diarized when the meeting ends.
            _diarizationFailures++;
            Log.Warning($"Could not tell the speakers of {session.Id} apart while recording ({ex.Message}); " +
                        (_diarizationFailures >= MaxFailures ? "they are told apart when the meeting ends." : "trying again in a moment."));
        }
    }

    /// <summary>
    /// Cancels the running pass, waits for it and unloads the model. A window being diarized cannot be stopped:
    /// it finishes on its own (the final diarization waits for it and uses it) and then frees its model.
    /// </summary>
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
        _ = _diarizing.ContinueWith(
            _ =>
            {
                _diarizer?.Dispose();
                _diarizer = null;
                _stop.Dispose();
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
        if (Passes > 0)
        {
            Log.Info($"Transcribed {Covered:hh\\:mm\\:ss} of {session.Id} while recording" +
                     (Diarized > TimeSpan.Zero ? $"; told its speakers apart up to {Diarized:hh\\:mm\\:ss}." : "."));
        }
    }
}
