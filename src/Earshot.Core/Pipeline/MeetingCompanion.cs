using Earshot.Core.Transcription;

namespace Earshot.Core.Pipeline;

/// <summary>What is transcribed of a meeting still being recorded: up to <paramref name="Covered"/>, the lines so far.</summary>
public sealed record LiveTranscript(TimeSpan Covered, IReadOnlyList<TranscriptSegment> Segments)
{
    public static readonly LiveTranscript Empty = new(TimeSpan.Zero, []);
}

/// <summary>
/// How a companion wants the meeting being recorded transcribed while it goes on: every <paramref name="Interval"/>
/// (the first pass as soon as <paramref name="FirstPass"/> is recorded), leaving out only the last
/// <paramref name="Margin"/> of the tracks. The speakers are still told apart every
/// <see cref="RecordingEngine.LivePassInterval"/>, as without a companion.
/// </summary>
public sealed record LivePace(TimeSpan Interval, TimeSpan FirstPass, TimeSpan Margin);

/// <summary>
/// Something that follows the meetings the engine records, beside it (task detection). The engine asks it how to
/// transcribe while recording and tells it what happens; it never waits for it, and a failure in it never reaches the
/// recording or the transcription. Without one (or when it answers null), the engine works exactly as on its own.
/// </summary>
public interface IMeetingCompanion
{
    /// <summary>How to transcribe <paramref name="session"/> while it is recorded; null for the engine's own pace.</summary>
    LivePace? Pace(SessionInfo session);

    /// <summary>A live pass of <paramref name="session"/> finished (on a worker thread).</summary>
    void OnLivePass(SessionInfo session, LiveTranscript transcript);

    /// <summary>The meeting stopped being recorded: it will be transcribed, or (<paramref name="discarded"/>) it was deleted.</summary>
    void OnRecordingEnded(SessionInfo session, bool discarded);

    /// <summary>The meeting's transcript was written (the session knows where: <see cref="SessionInfo.TranscriptPath"/>).</summary>
    Task OnTranscribedAsync(SessionInfo session, string transcriptPath, CancellationToken cancellationToken);
}
