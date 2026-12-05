namespace Earshot.Core.Pipeline;

/// <summary>Where a recorded meeting is on its way to a transcript.</summary>
public enum TranscriptionPhase
{
    Waiting,
    Transcribing,
    Diarizing,
    Saving,
}

/// <summary>
/// Progress of one meeting: the current <paramref name="Phase"/> (step <paramref name="Step"/> of
/// <paramref name="Steps"/>) and how far that phase is, 0 to 1.
/// </summary>
public sealed record TranscriptionProgress(TranscriptionPhase Phase, double Value, int Step = 1, int Steps = 1)
{
    /// <summary>
    /// The whole job, 0 to 1. With diarization, speech recognition counts for a third: on a GPU it is the
    /// fast part, while telling voices apart runs on the CPU and takes longer.
    /// </summary>
    public double Overall
    {
        get
        {
            var value = Math.Clamp(Value, 0, 1);
            return Phase switch
            {
                TranscriptionPhase.Waiting => 0,
                TranscriptionPhase.Transcribing => HasDiarization ? value * TranscribingShare : value * SavingStarts,
                TranscriptionPhase.Diarizing => TranscribingShare + (value * (SavingStarts - TranscribingShare)),
                _ => SavingStarts + (value * SavingShare),
            };
        }
    }

    private const double TranscribingShare = 1d / 3;

    /// <summary>Writing the transcript is the last 2% of the job (<see cref="SavingStarts"/> + <see cref="SavingShare"/> = 1).</summary>
    private const double SavingStarts = 0.98;

    private const double SavingShare = 0.02;

    /// <summary>Speakers are told apart after the speech is recognized: the job has a second step.</summary>
    private bool HasDiarization => Steps > 1;

    public static string Describe(TranscriptionPhase phase) => phase switch
    {
        TranscriptionPhase.Waiting => "Waiting",
        TranscriptionPhase.Transcribing => "Transcribing",
        TranscriptionPhase.Diarizing => "Identifying speakers",
        _ => "Saving",
    };
}

/// <summary>A meeting in the transcription queue (the one being transcribed first, then those waiting).</summary>
public sealed record QueueEntry(
    string Id,
    string App,
    DateTimeOffset StartedAt,
    double AudioSeconds,
    TranscriptionPhase Phase,
    double Progress,
    int Step,
    int Steps,
    DateTimeOffset? PhaseStartedAt)
{
    public TimeSpan Audio => TimeSpan.FromSeconds(AudioSeconds);

    /// <summary>Time left in the current phase, once enough of it has run to tell (null otherwise).</summary>
    public TimeSpan? Remaining(DateTimeOffset now)
    {
        if (Phase == TranscriptionPhase.Waiting || PhaseStartedAt is not { } started || Progress < 0.05 || Progress >= 1)
        {
            return null;
        }

        var elapsed = now - started;
        return elapsed <= TimeSpan.Zero ? null : TimeSpan.FromSeconds(elapsed.TotalSeconds * (1 - Progress) / Progress);
    }
}

/// <summary>
/// An <see cref="IProgress{T}"/> that reports on the calling thread, in order (unlike <see cref="Progress{T}"/>,
/// which posts each report to the thread pool, so a late "transcribing 100%" could land after "saving").
/// </summary>
public sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}

/// <summary>A meeting whose transcription failed every attempt; its audio is kept until it is retried or discarded.</summary>
public sealed record FailedEntry(string Id, string App, DateTimeOffset StartedAt, double AudioSeconds, string? Error)
{
    public static FailedEntry From(SessionInfo session) =>
        new(session.Id, session.App, session.StartedAt, session.RecordedLength.TotalSeconds, session.Error);
}
