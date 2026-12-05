using System.Globalization;
using System.Text.RegularExpressions;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;

namespace Earshot.Core.Diarization;

/// <summary>Why a voice could not be learned, for a message in the reader's language.</summary>
public enum VoiceProblem
{
    None,
    NoName,
    NoSpeakerModels,
    TooLittleSpeech,
    FileNotFound,
    AudioNotLinked,
    AudioGone,
    NoLines,
    NoSpeech,
}

/// <summary>What teaching a voice did ("earshot voices add" and the app's People page).</summary>
public sealed record VoiceLesson(
    KnownVoice? Voice,
    string? Error,
    bool FromMeetingPrints = false,
    double Seconds = 0,
    IReadOnlyList<(string Name, float Score)>? SimilarVoices = null,
    VoiceProblem Problem = VoiceProblem.None)
{
    public static VoiceLesson Failed(VoiceProblem problem, string error, double seconds = 0) => new(null, error, Seconds: seconds, Problem: problem);

    public bool Succeeded => Voice is not null;

    /// <summary>Little speech went into the print: another sample later makes the match more reliable.</summary>
    public bool LittleSpeech => Voice is not null && !FromMeetingPrints && Seconds < 20;
}

/// <summary>Learns a person's voice from a speaker of a past meeting or from a recording of only that person.</summary>
public static partial class VoiceTeacher
{
    /// <summary>A line of one speaker is used for at most this long (the next line may be someone else's).</summary>
    private static readonly TimeSpan MaxLine = TimeSpan.FromSeconds(20);

    /// <summary>Pauses between words shorter than this keep a stretch of speech in one piece.</summary>
    private static readonly TimeSpan WordGap = TimeSpan.FromSeconds(0.3);

    /// <summary>The speaker labels of an Earshot transcript, in order of appearance ("Me", "Speaker 1"...).</summary>
    public static IReadOnlyList<string> Speakers(string transcriptPath) =>
        File.Exists(transcriptPath)
            ? File.ReadLines(transcriptPath)
                .Select(l => LineRegex().Match(l))
                .Where(m => m.Success)
                .Select(m => m.Groups[2].Value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];

    /// <summary>
    /// "Me" labels of earlier configurations: transcripts written before Output.MeLabel changed keep them
    /// (the default and the first-run setup's per language).
    /// </summary>
    private static readonly string[] EarlierMeLabels = ["Me", "Eu", "Yo"];

    /// <summary>
    /// Whether a transcript's speaker is the user (the microphone, not someone to teach): the configured
    /// Output.MeLabel, or the label an older transcript used before it changed.
    /// </summary>
    public static bool IsMe(EarshotOptions options, string label) =>
        MeLabels(options).Any(me => label.Trim().Equals(me, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the speaker talks on the microphone track: the user, or a person split from it ("Eu / Pessoa 1").</summary>
    internal static bool OnMicrophone(EarshotOptions options, string label) =>
        IsMe(options, label) || MeLabels(options).Any(me => label.Trim().StartsWith(me + " / ", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> MeLabels(EarshotOptions options) => EarlierMeLabels.Prepend(options.Output.MeLabel);

    /// <summary>The folder with the meeting's audio, when the transcript links it (Audio.KeepAudio was on).</summary>
    public static string? AudioDirectory(string transcriptPath)
    {
        if (!File.Exists(transcriptPath))
        {
            return null;
        }

        var lines = File.ReadLines(transcriptPath).Take(30).ToList();
        // Markdown front matter: audio: "E:\\...\\recordings\\<id>"; text header: Audio: E:\...\recordings\<id>
        var markdown = lines.FirstOrDefault(l => l.StartsWith("audio:", StringComparison.Ordinal));
        var text = lines.Take(3).FirstOrDefault(l => l.StartsWith("Audio: ", StringComparison.Ordinal));
        return markdown is not null
            ? markdown["audio:".Length..].Trim().Trim('"').Replace(@"\\", @"\", StringComparison.Ordinal)
            : text?["Audio: ".Length..].Trim();
    }

    /// <summary>Learns <paramref name="name"/>'s voice from <paramref name="speaker"/>'s lines in an Earshot transcript.</summary>
    public static VoiceLesson FromTranscript(EarshotOptions options, VoiceLibrary library, string name, string transcriptPath, string speaker)
    {
        if (FindSpeech(options, transcriptPath, speaker, out var wav, out var turns, out var saved) is { } failure)
        {
            return failure;
        }

        // The print saved when the meeting was diarized is exactly what recognition compares.
        return Learn(options, library, name, wav, turns, saved);
    }

    /// <summary>Learns <paramref name="name"/>'s voice from a recording of only that person (wav, mp3, m4a...).</summary>
    public static VoiceLesson FromAudio(EarshotOptions options, VoiceLibrary library, string name, string audioPath)
    {
        if (!File.Exists(audioPath))
        {
            return VoiceLesson.Failed(VoiceProblem.FileNotFound, $"File not found: {audioPath}");
        }

        var temp = Path.Combine(Path.GetTempPath(), $"earshot-voice-{Guid.NewGuid():N}.wav");
        try
        {
            WavFile.ConvertToWhisperFormat(audioPath, temp);
            TimeSpan duration;
            using (var reader = new PcmTrackReader(temp))
            {
                duration = reader.Duration;
            }

            return Learn(options, library, name, temp, [new SpeakerTurn(TimeSpan.Zero, duration, 0)], saved: null);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static VoiceLesson Learn(EarshotOptions options, VoiceLibrary library, string name, string wav, IReadOnlyList<SpeakerTurn> turns, float[]? saved)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return VoiceLesson.Failed(VoiceProblem.NoName, "Give the person's name.");
        }

        var sample = SpeakerRecognizer.Sample(turns, SpeakerRecognizer.SampleLength, TimeSpan.FromSeconds(1));
        var seconds = sample.Sum(t => (t.End - t.Start).TotalSeconds);
        var print = saved;
        if (print is null)
        {
            // Only working the print out of the audio needs the speaker models.
            if (!ModelCatalog.DiarizationModelsPresent(options.Model))
            {
                return VoiceLesson.Failed(VoiceProblem.NoSpeakerModels, "The speaker models are not downloaded: run 'earshot models download' with Transcription.Diarization on.");
            }

            using var embedder = new SherpaVoiceEmbedder(options.Model);
            print = embedder.Embed(wav, sample);
        }

        if (print is null)
        {
            return VoiceLesson.Failed(VoiceProblem.TooLittleSpeech, $"Too little speech to learn the voice ({seconds:0} s; at least {SherpaVoiceEmbedder.MinSpeech.TotalSeconds:0} s).", seconds);
        }

        var similar = library.Voices
            .Where(v => !v.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(v => (v.Name, Score: VoiceLibrary.Similarity(v, print)))
            .Where(v => v.Score >= options.Transcription.VoiceThreshold)
            .OrderByDescending(v => v.Score)
            .ToList();
        var voice = library.Add(name, print);
        library.Save();
        return new VoiceLesson(voice, null, saved is not null, seconds, similar);
    }

    /// <summary>
    /// The track and stretches where <paramref name="speaker"/> talks in an Earshot transcript, and the print the
    /// meeting saved for them; why it cannot be used otherwise.
    /// </summary>
    private static VoiceLesson? FindSpeech(EarshotOptions options, string transcript, string speaker, out string wav, out IReadOnlyList<SpeakerTurn> turns, out float[]? saved)
    {
        wav = "";
        turns = [];
        saved = null;
        if (!File.Exists(transcript))
        {
            return VoiceLesson.Failed(VoiceProblem.FileNotFound, $"File not found: {transcript}");
        }

        if (AudioDirectory(transcript) is not { } audioDir)
        {
            return VoiceLesson.Failed(VoiceProblem.AudioNotLinked, "This transcript does not link its audio (Audio.KeepAudio was off, or it is not an Earshot transcript).");
        }

        var label = speaker.Trim();
        wav = Path.Combine(audioDir, OnMicrophone(options, label) ? "me.wav" : "others.wav");
        if (!File.Exists(wav))
        {
            return VoiceLesson.Failed(VoiceProblem.AudioGone, $"The meeting's audio is no longer there ({wav}): retention may have deleted it.");
        }

        var timed = File.ReadLines(transcript)
            .Select(l => LineRegex().Match(l))
            .Where(m => m.Success)
            .Select(m => (Start: TimeSpan.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Speaker: m.Groups[2].Value.Trim()))
            .ToList();
        var lines = new List<(TimeSpan Start, TimeSpan End)>();
        for (var i = 0; i < timed.Count; i++)
        {
            if (timed[i].Speaker.Equals(label, StringComparison.OrdinalIgnoreCase))
            {
                var end = i + 1 < timed.Count ? timed[i + 1].Start : timed[i].Start + MaxLine;
                lines.Add((timed[i].Start, end - timed[i].Start > MaxLine ? timed[i].Start + MaxLine : end));
            }
        }

        if (lines.Count == 0)
        {
            var speakers = timed.Select(t => t.Speaker).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return VoiceLesson.Failed(VoiceProblem.NoLines, $"No lines of \"{label}\" in this transcript. Speakers: {string.Join(", ", speakers)}.");
        }

        var track = wav;
        var found = lines.SelectMany(l => Speech(track, l.Start, l.End)).ToList();
        saved = MeetingVoices.Find(wav, label);
        if (found.Count == 0 && saved is null)
        {
            return VoiceLesson.Failed(VoiceProblem.NoSpeech, $"The lines of \"{label}\" are almost silent in the recording: no speech to learn from.");
        }

        // With the meeting's print, the lines only tell how much the person spoke.
        turns = found.Count > 0 ? found : lines.Select(l => new SpeakerTurn(l.Start, l.End, 0)).ToList();
        return null;
    }

    /// <summary>
    /// The speech between <paramref name="start"/> and <paramref name="end"/>: a line's time covers its pauses
    /// too, and silence makes everyone's prints alike.
    /// </summary>
    private static List<SpeakerTurn> Speech(string wav, TimeSpan start, TimeSpan end)
    {
        using var reader = new PcmTrackReader(wav);
        var samples = reader.Read((long)(start.TotalSeconds * reader.SampleRate), (int)((end - start).TotalSeconds * reader.SampleRate));
        return Bridge(EnergySpeechDetector.Detect(samples, reader.SampleRate, start), WordGap)
            .Where(r => r.Duration >= TimeSpan.FromSeconds(0.5))
            .Select(r => new SpeakerTurn(r.Start, r.End, 0))
            .ToList();
    }

    /// <summary>Joins stretches separated by less than <paramref name="gap"/> (the pauses between words of one sentence).</summary>
    internal static List<TimeRange> Bridge(IReadOnlyList<TimeRange> ranges, TimeSpan gap)
    {
        var joined = new List<TimeRange>();
        foreach (var range in ranges)
        {
            if (joined.Count > 0 && range.Start - joined[^1].End < gap)
            {
                joined[^1] = new TimeRange(joined[^1].Start, range.End);
            }
            else
            {
                joined.Add(range);
            }
        }

        return joined;
    }

    [GeneratedRegex(@"^(?:\*\*)?\[(\d{2,}:\d{2}:\d{2})\] (.+?):(?:\*\*)? ")]
    private static partial Regex LineRegex();
}
