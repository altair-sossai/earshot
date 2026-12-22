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
    Func<ISpeakerDiarizer>? diarizerFactory = null,
    Func<VoiceLibrary>? voices = null,
    Func<IVoiceEmbedder>? embedderFactory = null)
{
    private static readonly TimeSpan JoinGap = TimeSpan.FromSeconds(2);

    /// <summary>Speech recognition is the first step of a meeting's progress (and the only one without diarization).</summary>
    private const int TranscribeStep = 1;

    /// <summary>Telling speakers apart, when it is on, is the second and last step.</summary>
    private const int DiarizeStep = 2;

    /// <summary>Transcribes with Whisper, telling speakers apart and naming the voices Earshot was taught.</summary>
    public static SessionTranscriber For(EarshotOptions options, SessionStore store) =>
        new(options, store, () => new WhisperTranscriber(options.Model, options.Transcription), voices: () => VoiceLibrary.Load());

    /// <summary>Name of the audio saved in the session folder when transcription is off ("meeting.me.mp3"...).</summary>
    public const string RecordOnlyBaseName = "meeting";

    private readonly Func<ISpeakerDiarizer> _diarizerFactory = diarizerFactory ?? (() => new SherpaSpeakerDiarizer(options.Model, options.Transcription, useCache: true));

    private readonly Func<ISpeakerDiarizer> _liveDiarizerFactory = diarizerFactory ?? (() => new SherpaSpeakerDiarizer(options.Model, options.Transcription, useCache: true, background: true));

    /// <summary>A diarizer for a meeting being recorded (<see cref="ISpeakerDiarizer.Prediarize"/>).</summary>
    internal ISpeakerDiarizer CreateLiveDiarizer() => _liveDiarizerFactory();

    /// <summary>The tracks of <paramref name="session"/> whose speakers are told apart.</summary>
    internal IReadOnlyList<string> DiarizationPaths(SessionInfo session) =>
        DiarizationTargets(session.Tracks.ToList()).Select(t => session.TrackPath(t)).ToList();
    private readonly Func<IVoiceEmbedder> _embedderFactory = embedderFactory ?? (() => new SherpaVoiceEmbedder(options.Model));

    /// <summary>Returns the transcript path, or null when nothing was written (empty continuous chunk).</summary>
    public async Task<string?> TranscribeAsync(SessionInfo session, bool writeWhenEmpty, IProgress<TranscriptionProgress>? progress, CancellationToken cancellationToken)
    {
        session.Status = SessionStatus.Transcribing;
        session.Attempts++;
        session.Error = null;
        store.Save(session);

        try
        {
            var tracks = session.Tracks.Where(t => File.Exists(session.TrackPath(t))).ToList();
            if (session.CutTo is { } length)
            {
                CutTracks(session, tracks, length);
            }

            if (!options.Transcription.Enabled)
            {
                SaveRecordingOnly(session, tracks, progress);
                return null;
            }

            var steps = DiarizationTargets(tracks).Count > 0 ? DiarizeStep : TranscribeStep;
            progress?.Report(new TranscriptionProgress(TranscriptionPhase.Transcribing, 0, TranscribeStep, steps));
            var (segments, runtime) = await TranscribeTracksAsync(session, tracks, steps, progress, cancellationToken);

            IReadOnlyList<TranscriptSegment> cleaned = options.Transcription.RemoveEcho
                ? EchoFilter.Remove(segments, options.Output.MeLabel, options.Output.OthersLabel)
                : segments;
            cleaned = Diarize(session, tracks, cleaned, progress, cancellationToken);
            progress?.Report(new TranscriptionProgress(TranscriptionPhase.Saving, 0, steps, steps));
            var merged = TranscriptMerger.Merge(cleaned, JoinGap);
            var images = session.Screenshots
                .Select(s => new TranscriptImage(s.Offset, s.FullPath(session), s.Window))
                .Where(i => File.Exists(i.Source))
                .ToList();
            var transcriptPath = merged.Count > 0 || images.Count > 0 || writeWhenEmpty
                ? WriteTranscript(session, merged, images, runtime)
                : null;

            session.Status = SessionStatus.Done;
            session.TranscriptPath = transcriptPath;
            store.Save(session);
            Log.Info(transcriptPath is null
                ? $"Session {session.Id}: no speech, nothing written."
                : EngineEvents.TranscriptWritten(session.Id, merged.Count, images.Count));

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

    /// <summary>Cuts the tracks to the meeting's <paramref name="length"/>; one that cannot be cut is transcribed whole.</summary>
    private static void CutTracks(SessionInfo session, IReadOnlyList<SessionTrack> tracks, TimeSpan length)
    {
        foreach (var track in tracks)
        {
            try
            {
                if (WavFile.Truncate(session.TrackPath(track), length))
                {
                    Log.Info($"Cut {session.Id}/{track.FileName} to {length:hh\\:mm\\:ss} (what was recorded after the meeting ended).");
                }
            }
            catch (IOException ex)
            {
                Log.Warning($"Could not cut {session.Id}/{track.FileName} to {length:hh\\:mm\\:ss}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Transcribes each track (repairing its WAV header first) under its generic label ("Me", "Others"), reporting
    /// the tracks' share of the first step. Returns every segment and the runtime Whisper ran on.
    /// </summary>
    private async Task<(List<TranscriptSegment> Segments, string? Runtime)> TranscribeTracksAsync(
        SessionInfo session,
        IReadOnlyList<SessionTrack> tracks,
        int steps,
        IProgress<TranscriptionProgress>? progress,
        CancellationToken cancellationToken)
    {
        var segments = new List<TranscriptSegment>();
        using var transcriber = transcriberFactory();
        for (var i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            var path = session.TrackPath(track);
            if (WavFile.RepairHeader(path))
            {
                Log.Info($"Repaired WAV header of {session.Id}/{track.FileName}.");
            }

            var index = i;
            var trackProgress = progress is null ? null : new InlineProgress<double>(p =>
                progress.Report(new TranscriptionProgress(TranscriptionPhase.Transcribing, (index + p) / tracks.Count, TranscribeStep, steps)));
            segments.AddRange(await transcriber.TranscribeTrackAsync(path, LabelOf(track.Kind), trackProgress, useCache: true, cancellationToken));
        }

        return (segments, transcriber.LoadedRuntime);
    }

    /// <summary>Writes the transcript (and the meeting's audio beside it, as configured); returns its path.</summary>
    private string WriteTranscript(SessionInfo session, IReadOnlyList<TranscriptSegment> merged, IReadOnlyList<TranscriptImage> images, string? runtime)
    {
        var metadata = new TranscriptMetadata(
            session.App,
            session.StartedAt,
            session.EndedAt ?? session.StartedAt,
            TranscriptLanguage.Resolve(options.Transcription.Language, merged),
            string.IsNullOrWhiteSpace(options.Model.Path) ? options.Model.Name : Path.GetFileName(options.Model.Path),
            runtime,
            options.Audio.KeepAudio ? session.Directory : null,
            Title: session.Title);
        return TranscriptWriter.Write(
            options.Output,
            metadata,
            merged,
            images,
            session.OutputBase,
            basePath => MeetingAudioExporter.Export(session, basePath, options.Output.TranscriptAudio, options.Output.TranscriptAudioFormat));
    }

    /// <summary>The generic label of a track's speech before diarization: "Me" for the microphone, "Others" for the meeting.</summary>
    private string LabelOf(TrackKind kind) => kind == TrackKind.Me ? options.Output.MeLabel : options.Output.OthersLabel;

    /// <summary>
    /// Transcription is off: saves <see cref="OutputOptions.TranscriptAudio"/> in the session folder and, when
    /// <see cref="AudioOptions.KeepAudio"/> is off and that audio was saved, deletes the WAV tracks it replaces.
    /// </summary>
    private void SaveRecordingOnly(SessionInfo session, IReadOnlyList<SessionTrack> tracks, IProgress<TranscriptionProgress>? progress)
    {
        progress?.Report(new TranscriptionProgress(TranscriptionPhase.Saving, 0, 1, 1));
        foreach (var track in tracks)
        {
            WavFile.RepairHeader(session.TrackPath(track));
        }

        var audio = MeetingAudioExporter.Export(
            session,
            Path.Combine(session.Directory, RecordOnlyBaseName),
            options.Output.TranscriptAudio,
            options.Output.TranscriptAudioFormat);
        if (!options.Audio.KeepAudio && audio.Count > 0)
        {
            foreach (var track in tracks)
            {
                File.Delete(session.TrackPath(track));
            }
        }

        session.Status = SessionStatus.Done;
        session.TranscriptPath = null;
        store.Save(session);
        Log.Info($"Session {session.Id}: transcription is off; {audio.Count} audio file(s) saved in the session folder.");
    }

    private List<SessionTrack> DiarizationTargets(IReadOnlyList<SessionTrack> tracks) => tracks
        .Where(t => (t.Kind == TrackKind.Others && options.Transcription.Diarization) ||
                    (t.Kind == TrackKind.Me && options.Transcription.DiarizeMicrophone))
        .ToList();

    /// <summary>
    /// Replaces the generic track label of diarized tracks with "Speaker 1", "Speaker 2"...
    /// A diarization failure never loses the transcript: the generic labels are kept.
    /// </summary>
    private IReadOnlyList<TranscriptSegment> Diarize(
        SessionInfo session,
        IReadOnlyList<SessionTrack> tracks,
        IReadOnlyList<TranscriptSegment> segments,
        IProgress<TranscriptionProgress>? progress,
        CancellationToken cancellationToken)
    {
        var targets = DiarizationTargets(tracks);
        if (targets.Count == 0)
        {
            return segments;
        }

        var result = segments.ToList();
        try
        {
            progress?.Report(new TranscriptionProgress(TranscriptionPhase.Diarizing, 0, DiarizeStep, DiarizeStep));
            using var diarizer = _diarizerFactory();
            for (var t = 0; t < targets.Count; t++)
            {
                var index = t;
                var trackProgress = progress is null ? null : new InlineProgress<double>(p =>
                    progress.Report(new TranscriptionProgress(TranscriptionPhase.Diarizing, (index + p) / targets.Count, DiarizeStep, DiarizeStep)));
                DiarizeTrack(session, targets[t], severalTracks: tracks.Count > 1, diarizer, result, trackProgress, cancellationToken);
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

    /// <summary>
    /// Relabels, in <paramref name="result"/>, the segments of one <paramref name="track"/> with its speakers ("Speaker 1",
    /// or a known voice's name; "Me / Speaker 1" on the microphone of a meeting with other tracks) and keeps their voice
    /// prints beside the audio. A track with no speech is not diarized.
    /// </summary>
    private void DiarizeTrack(
        SessionInfo session,
        SessionTrack track,
        bool severalTracks,
        ISpeakerDiarizer diarizer,
        List<TranscriptSegment> result,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var label = LabelOf(track.Kind);
        var indexes = Enumerable.Range(0, result.Count).Where(i => result[i].Speaker == label).ToList();
        if (indexes.Count == 0)
        {
            return;
        }

        var trackPath = session.TrackPath(track);
        var turns = diarizer.Diarize(trackPath, progress, cancellationToken);
        var template = track.Kind == TrackKind.Me && severalTracks
            ? options.Output.MeLabel + " / " + options.Output.SpeakerLabelTemplate
            : options.Output.SpeakerLabelTemplate;
        var prints = VoicePrints(session, trackPath, turns);
        var names = RecognizeVoices(session, prints);
        var trackSegments = indexes.Select(i => result[i]).ToList();
        var labelled = SpeakerAssigner.Assign(trackSegments, turns, template, names);
        if (prints.Count > 0)
        {
            var labels = SpeakerAssigner.Labels(trackSegments, turns, template, names);
            MeetingVoices.Save(trackPath, prints.Where(p => labels.ContainsKey(p.Key)).ToDictionary(p => labels[p.Key], p => p.Value));
        }

        for (var k = 0; k < indexes.Count; k++)
        {
            result[indexes[k]] = labelled[k];
        }
    }

    /// <summary>
    /// The voice print of each diarized speaker (a second or so each). Kept beside the audio, so that
    /// "earshot voices add --transcript" can teach a voice from this meeting. A failure only costs the prints.
    /// </summary>
    private Dictionary<int, float[]> VoicePrints(SessionInfo session, string trackPath, IReadOnlyList<SpeakerTurn> turns)
    {
        if (turns.Count == 0 || voices is null)
        {
            return [];
        }

        try
        {
            using var embedder = _embedderFactory();
            return SpeakerRecognizer.Prints(trackPath, turns, embedder);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Error($"Session {session.Id}: could not take the speakers' voice prints; keeping numbered speakers.", ex);
            return [];
        }
    }

    /// <summary>
    /// Names the diarized speakers whose voice matches one the user taught Earshot ("earshot voices add").
    /// Null when there are no known voices.
    /// </summary>
    private Dictionary<int, string>? RecognizeVoices(SessionInfo session, IReadOnlyDictionary<int, float[]> prints)
    {
        VoiceLibrary? library;
        try
        {
            library = voices?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Warning($"Could not read the known voices: {ex.Message}");
            return null;
        }

        if (library is null || library.Voices.Count == 0 || prints.Count == 0)
        {
            return null;
        }

        var matches = SpeakerRecognizer.Match(prints, library.Voices, options.Transcription.VoiceThreshold);
        if (matches.Count > 0)
        {
            Log.Info($"Session {session.Id}: recognized {string.Join(", ", matches.Values.Select(m => $"{m.Name} ({m.Score:0.00})"))} by voice.");
        }

        return matches.ToDictionary(m => m.Key, m => m.Value.Name);
    }
}
