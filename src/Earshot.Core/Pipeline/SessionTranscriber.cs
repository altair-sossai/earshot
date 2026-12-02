using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Transcription;

namespace Earshot.Core.Pipeline;

/// <summary>Transcribes a finished session: every track, merged, written to the transcripts folder.</summary>
public sealed class SessionTranscriber(EarshotOptions options, SessionStore store, Func<ITranscriber> transcriberFactory)
{
    private static readonly TimeSpan JoinGap = TimeSpan.FromSeconds(2);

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

            var cleaned = options.Transcription.RemoveEcho
                ? EchoFilter.Remove(segments, options.Output.MeLabel, options.Output.OthersLabel)
                : segments;
            var merged = TranscriptMerger.Merge(cleaned, JoinGap);
            string? transcriptPath = null;
            if (merged.Count > 0 || writeWhenEmpty)
            {
                var metadata = new TranscriptMetadata(
                    session.App,
                    session.StartedAt,
                    session.EndedAt ?? session.StartedAt,
                    options.Transcription.Language,
                    string.IsNullOrWhiteSpace(options.Model.Path) ? options.Model.Name : Path.GetFileName(options.Model.Path),
                    runtime);
                transcriptPath = TranscriptWriter.Write(options.Output, metadata, merged);
            }

            session.Status = SessionStatus.Done;
            session.TranscriptPath = transcriptPath;
            store.Save(session);
            Log.Info(transcriptPath is null
                ? $"Session {session.Id}: no speech, nothing written."
                : $"Session {session.Id}: transcript written ({merged.Count} paragraphs).");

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
}
