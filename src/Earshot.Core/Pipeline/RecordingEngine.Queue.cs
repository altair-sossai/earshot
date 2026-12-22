using Earshot.Core.Details;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Pipeline;

/// <summary>The transcription queue: recorded meetings are transcribed one at a time, in the background.</summary>
public sealed partial class RecordingEngine
{
    /// <summary>How long a meeting to be cut waits for its tracks before it is transcribed whole.</summary>
    private static readonly TimeSpan ReleaseTimeout = TimeSpan.FromMinutes(3);

    private void RecoverUnfinished()
    {
        foreach (var session in _store.FindUnfinished())
        {
            if (session.Status == SessionStatus.Transcribing && session.Attempts >= SessionStore.MaxAttempts)
            {
                // Earshot died while transcribing it, every time: stop retrying at each start (a crash loop),
                // keep the audio, and let the user retry it.
                session.Status = SessionStatus.Failed;
                session.Error ??= "Earshot stopped while transcribing this meeting.";
                _store.Save(session);
                Log.Warning($"Session {session.Id} was interrupted during transcription {session.Attempts} times: marked as failed.");
                continue;
            }

            if (session.Status == SessionStatus.Recording)
            {
                // The process died mid-recording: the audio up to that point is on disk.
                session.EndedAt ??= LastWrite(session);
            }

            Log.Info($"Resuming unfinished session {session.Id}.");
            RequeuePending(session);
        }
    }

    private static DateTimeOffset LastWrite(SessionInfo session)
    {
        var times = Directory.EnumerateFiles(session.Directory, "*.wav").Select(File.GetLastWriteTime).ToList();
        return times.Count > 0 ? times.Max() : session.StartedAt;
    }

    /// <summary>Marks <paramref name="session"/> as waiting to be transcribed, saves it and queues it.</summary>
    private void RequeuePending(SessionInfo session)
    {
        session.Status = SessionStatus.Pending;
        _store.Save(session);
        Enqueue(session);
    }

    private void Enqueue(SessionInfo session)
    {
        lock (_gate)
        {
            _waiting.Add(session);
        }

        if (!_queue.Writer.TryWrite(session))
        {
            lock (_gate)
            {
                _waiting.Remove(session);
            }
        }
    }

    /// <summary>Transcribes the queued meetings one at a time, each followed by its details when they are on.</summary>
    private async Task WorkerLoopAsync(CancellationToken cancellationToken)
    {
        await foreach (var session in _queue.Reader.ReadAllAsync(CancellationToken.None))
        {
            lock (_gate)
            {
                _waiting.Remove(session);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                continue; // stays Pending on disk; resumed on next start
            }

            var written = await TranscribeQueuedAsync(session, cancellationToken);
            if (written is not null && Companion is { } companion)
            {
                _ = TellTranscribedAsync(companion, session, written, cancellationToken);
            }

            if (written is not null && _options.Details.Generate && !cancellationToken.IsCancellationRequested)
            {
                await WriteDetailsAsync(written, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Transcribes a meeting taken from the queue and runs the "session complete" hook. Returns the transcript written,
    /// or null (nothing was said, transcription is off, or it failed: see <see cref="RecordFailure"/>).
    /// </summary>
    private async Task<string?> TranscribeQueuedAsync(SessionInfo session, CancellationToken cancellationToken)
    {
        string? written = null;
        BeginTranscribing(session);
        try
        {
            // One model at a time: stop transcribing the meeting being recorded (it resumes afterwards).
            await StopLive();
            if (session.CutTo is not null)
            {
                await WaitForTracksAsync(cancellationToken);
            }

            var path = await _transcriber.TranscribeAsync(
                session, writeWhenEmpty: !session.Continuous, new InlineProgress<TranscriptionProgress>(OnProgress), cancellationToken);
            if (path is not null)
            {
                written = path;
                lock (_gate)
                {
                    _lastTranscript = path;
                }

                TranscriptWritten?.Invoke(path);
            }

            if (path is not null || !_options.Transcription.Enabled)
            {
                _ = SessionHook.RunAsync(_options.Output.OnSessionComplete, session, path, CancellationToken.None);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            RecordFailure(session, ex, cancellationToken);
        }
        finally
        {
            EndTranscribing();
        }

        return written;
    }

    /// <summary>
    /// Waits until the live transcription let go of the tracks, so they can be cut: a window being diarized cannot be
    /// stopped, and takes a minute or so at most.
    /// </summary>
    private async Task WaitForTracksAsync(CancellationToken cancellationToken)
    {
        Task released;
        lock (_gate)
        {
            released = _liveReleased;
        }

        await released.WaitAsync(ReleaseTimeout, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private void BeginTranscribing(SessionInfo session)
    {
        lock (_gate)
        {
            _transcribingSession = session;
            _phase = null;
            _phaseStartedAt = _time.GetUtcNow();
        }
    }

    /// <summary>Keeps the phase of the meeting being transcribed, and since when it is in it, for the status.</summary>
    private void OnProgress(TranscriptionProgress progress)
    {
        lock (_gate)
        {
            if (progress.Phase != _phase?.Phase)
            {
                _phaseStartedAt = _time.GetUtcNow();
            }

            _phase = progress;
        }
    }

    /// <summary>
    /// Tells the user why a meeting could not be transcribed. One out of attempts joins the failed meetings (the user
    /// retries it); one with attempts left is queued again after <see cref="RetryDelay"/>.
    /// </summary>
    private void RecordFailure(SessionInfo session, Exception ex, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (session.Status == SessionStatus.Failed)
            {
                _failed.RemoveAll(s => s.Id == session.Id);
                _failed.Add(session);
                _lastError = $"Could not transcribe the meeting of {session.StartedAt:dd/MM HH:mm} ({session.App}) after {session.Attempts} attempts: {ex.Message.TrimEnd('.')}. " +
                             "Its audio is kept: retry from the tray menu or with 'earshot retry'.";
            }
            else
            {
                _lastError = $"Transcription failed for {session.Id} (attempt {session.Attempts}, trying again shortly): {ex.Message}";
            }
        }

        if (session.Status == SessionStatus.Pending)
        {
            _ = RetryLaterAsync(session, cancellationToken);
        }
    }

    private void EndTranscribing()
    {
        lock (_gate)
        {
            _transcribingSession = null;
            _phase = null;
            _phaseStartedAt = null;
        }
    }

    /// <summary>Tells the companion a meeting's transcript is written, beside the queue; a failure is only logged.</summary>
    private static async Task TellTranscribedAsync(IMeetingCompanion companion, SessionInfo session, string transcript, CancellationToken cancellationToken)
    {
        try
        {
            await companion.OnTranscribedAsync(session, transcript, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Warning($"Could not finish following {session.Id}: {ex.Message}");
        }
    }

    /// <summary>Writes the details of a meeting just transcribed; a failure is logged and the queue goes on.</summary>
    private async Task WriteDetailsAsync(string transcriptPath, CancellationToken cancellationToken)
    {
        try
        {
            await _describe(transcriptPath, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Warning($"Could not write the details of {Path.GetFileName(transcriptPath)}: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes the meeting's subject, tags, people and summary ("Details.Generate") with the local language model or
    /// the chosen AI provider, after its transcript, in the same queue so meetings are handled one at a time.
    /// </summary>
    private async Task DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
    {
        if (DetailsGenerator.Problem(_options) is { } problem)
        {
            Log.Warning($"Meeting details are on, but {problem}.");
            return;
        }

        await DetailsGenerator.DescribeAllAsync(_options, [transcriptPath], null, cancellationToken);
    }

    /// <summary>
    /// Queues every failed meeting for transcription again (fresh attempts). Returns how many were queued.
    /// Reads them from disk, so meetings marked as failed by an earlier run are included.
    /// </summary>
    public int RetryFailed()
    {
        var failed = _store.FindFailed();
        lock (_gate)
        {
            _failed.Clear();
            if (failed.Count > 0)
            {
                _lastError = null;
            }
        }

        foreach (var session in failed)
        {
            session.Attempts = 0;
            session.Error = null;
            Log.Info($"Retrying the transcription of {session.Id}.");
            RequeuePending(session);
        }

        return failed.Count;
    }

    private async Task RetryLaterAsync(SessionInfo session, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(RetryDelay, _time, cancellationToken);
            Enqueue(session);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
