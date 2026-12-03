using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Diarization;
using Earshot.Core.Output;
using Earshot.Core.Transcription;

namespace Earshot.Core.Pipeline;

/// <summary>Transcribes a finished session: every track, merged, written to the transcripts folder.</summary>
public sealed class SessionTranscriber(
    EarshotOptions options,
    SessionStore store,
    Func<ITranscriber> transcriberFactory,
    Func<ISpeakerDiarizer>? diarizerFactory = null)
{
    private static readonly TimeSpan JoinGap = TimeSpan.FromSeconds(2);

    private readonly Func<ISpeakerDiarizer> _diarizerFactory = diarizerFactory ?? (() => new SherpaSpeakerDiarizer(options.Model, options.Transcription));

    /// <summary>Returns the transcript path, or null when nothing was written (empty continuous chunk).</summary>
    public async Task<string?> TranscribeAsync(SessionInfo session, bool writeWhenEmpty, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        session.Status = SessionStatus.Transcribing;
        session.Attempts++;
        session.Error = null;
        store.Save(session);

        try
        {
            var segments = new List<TranscriptSegment>();
            string? runtime;
            var tracks = session.Tracks.Where(t => File.Exists(Path.Combine(session.Directory, t.FileName))).ToList();

            using (var transcriber = transcriberFactory())
            {
                for (var i = 0; i < tracks.Count; i++)
                {
                    var track = tracks[i];
                    var path = Path.Combine(session.Directory, track.FileName);
                    if (WavFile.RepairHeader(path))
                    {
                        Log.Info($"Repaired WAV header of {session.Id}/{track.FileName}.");
                    }

                    var speaker = track.Kind == TrackKind.Me ? options.Output.MeLabel : options.Output.OthersLabel;
                    var index = i;
                    var trackProgress = progress is null ? null : new Progress<double>(p => progress.Report((index + p) / tracks.Count));
                    segments.AddRange(await transcriber.TranscribeTrackAsync(path, speaker, trackProgress, cancellationToken));
                }

                runtime = transcriber.LoadedRuntime;
            }

            IReadOnlyList<TranscriptSegment> cleaned = options.Transcription.RemoveEcho
                ? EchoFilter.Remove(segments, options.Output.MeLabel, options.Output.OthersLabel)
                : segments;
            cleaned = Diarize(session, tracks, cleaned, cancellationToken);
            var merged = TranscriptMerger.Merge(cleaned, JoinGap);
            var images = session.Screenshots
                .Select(s => new TranscriptImage(s.Offset, s.FullPath(session), s.Window))
                .Where(i => File.Exists(i.Source))
                .ToList();
            string? transcriptPath = null;
            if (merged.Count > 0 || images.Count > 0 || writeWhenEmpty)
            {
                var metadata = new TranscriptMetadata(
                    session.App,
                    session.StartedAt,
                    session.EndedAt ?? session.StartedAt,
                    options.Transcription.Language,
                    string.IsNullOrWhiteSpace(options.Model.Path) ? options.Model.Name : Path.GetFileName(options.Model.Path),
                    runtime,
                    options.Audio.KeepAudio ? session.Directory : null);
                transcriptPath = TranscriptWriter.Write(
                    options.Output,
                    metadata,
                    merged,
                    images,
                    session.OutputBase,
                    basePath => MeetingAudioExporter.Export(session, basePath, options.Output.TranscriptAudio, options.Output.TranscriptAudioFormat));
            }

            session.Status = SessionStatus.Done;
            session.TranscriptPath = transcriptPath;
            store.Save(session);
            Log.Info(transcriptPath is null
                ? $"Session {session.Id}: no speech, nothing written."
                : $"Session {session.Id}: transcript written ({merged.Count} paragraphs, {images.Count} screenshot(s)).");

            if (!options.Audio.KeepAudio)
            {
                SessionStore.Delete(session);
            }

            return transcriptPath;
        }
        catch (OperationCanceledException)
        {
            // Interrupted (shutdown): leave it pending so it resumes next time.
            session.Status = SessionStatus.Pending;
            session.Attempts--;
            store.Save(session);
            throw;
        }
        catch (Exception ex)
        {
            session.Error = ex.Message;
            session.Status = session.Attempts >= SessionStore.MaxAttempts ? SessionStatus.Failed : SessionStatus.Pending;
            store.Save(session);
            Log.Error($"Session {session.Id}: transcription failed (attempt {session.Attempts}).", ex);
            throw;
        }
    }

    /// <summary>
    /// Replaces the generic track label of diarized tracks with "Speaker 1", "Speaker 2"...
    /// A diarization failure never loses the transcript: the generic labels are kept.
    /// </summary>
    private IReadOnlyList<TranscriptSegment> Diarize(
        SessionInfo session,
        IReadOnlyList<SessionTrack> tracks,
        IReadOnlyList<TranscriptSegment> segments,
        CancellationToken cancellationToken)
    {
        var transcription = options.Transcription;
        var targets = tracks
            .Where(t => (t.Kind == TrackKind.Others && transcription.Diarization) ||
                        (t.Kind == TrackKind.Me && transcription.DiarizeMicrophone))
            .ToList();
        if (targets.Count == 0)
        {
            return segments;
        }

        var result = segments.ToList();
        try
        {
            using var diarizer = _diarizerFactory();
            foreach (var track in targets)
            {
                var label = track.Kind == TrackKind.Me ? options.Output.MeLabel : options.Output.OthersLabel;
                var indexes = Enumerable.Range(0, result.Count).Where(i => result[i].Speaker == label).ToList();
                if (indexes.Count == 0)
                {
                    continue;
                }

                var turns = diarizer.Diarize(Path.Combine(session.Directory, track.FileName), cancellationToken);
                var template = track.Kind == TrackKind.Me && tracks.Count > 1
                    ? options.Output.MeLabel + " / " + options.Output.SpeakerLabelTemplate
                    : options.Output.SpeakerLabelTemplate;
                var labelled = SpeakerAssigner.Assign(indexes.Select(i => result[i]).ToList(), turns, template);
                for (var k = 0; k < indexes.Count; k++)
                {
                    result[indexes[k]] = labelled[k];
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Error($"Session {session.Id}: speaker diarization failed; keeping generic labels.", ex);
            return segments;
        }

        return result;
    }
}
