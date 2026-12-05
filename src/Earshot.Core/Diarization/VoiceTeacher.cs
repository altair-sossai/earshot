using System.Globalization;
using System.Text.RegularExpressions;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;

namespace Earshot.Core.Diarization;

/// <summary>What teaching a voice did ("earshot voices add" and the app's Voices page).</summary>
public sealed record VoiceLesson(
    KnownVoice? Voice,
    string? Error,
    bool FromMeetingPrints = false,
    double Seconds = 0,
    IReadOnlyList<(string Name, float Score)>? SimilarVoices = null)
{
    public bool Succeeded => Voice is not null;

    /// <summary>Little speech went into the print: another sample later makes the match more reliable.</summary>
    public bool LittleSpeech => Voice is not null && !FromMeetingPrints && Seconds < 20;
}

/// <summary>Learns a person's voice from a speaker of a past meeting or from a recording of only that person.</summary>
public static partial class VoiceTeacher
{
    /// <summary>A line of one speaker is used for at most this long (the next line may be someone else's).</summary>
    private static readonly TimeSpan MaxLine = TimeSpan.FromSeconds(20);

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
        if (FindSpeech(options, transcriptPath, speaker, out var wav, out var turns) is { } error)
        {
            return new VoiceLesson(null, error);
        }

        // Saved when the meeting was diarized: exactly the print recognition compares.
        return Learn(options, library, name, wav, turns, MeetingVoices.Find(wav, speaker));
    }

    /// <summary>Learns <paramref name="name"/>'s voice from a recording of only that person (wav, mp3, m4a...).</summary>
    public static VoiceLesson FromAudio(EarshotOptions options, VoiceLibrary library, string name, string audioPath)
    {
        if (!File.Exists(audioPath))
        {
            return new VoiceLesson(null, $"File not found: {audioPath}");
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
            return new VoiceLesson(null, "Give the person's name.");
        }

        if (!ModelCatalog.DiarizationModelsPresent(options.Model))
        {
            return new VoiceLesson(null, "The speaker models are not downloaded: run 'earshot models download' with Transcription.Diarization on.");
        }

        var sample = SpeakerRecognizer.Sample(turns, SpeakerRecognizer.SampleLength, TimeSpan.FromSeconds(1));
        var seconds = sample.Sum(t => (t.End - t.Start).TotalSeconds);
        var print = saved;
        if (print is null)
        {
            using var embedder = new SherpaVoiceEmbedder(options.Model);
            print = embedder.Embed(wav, sample);
        }

        if (print is null)
        {
            return new VoiceLesson(null, $"Too little speech to learn the voice ({seconds:0} s; at least {SherpaVoiceEmbedder.MinSpeech.TotalSeconds:0} s).", Seconds: seconds);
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

    /// <summary>The track and stretches where <paramref name="speaker"/> talks in an Earshot transcript; an error message otherwise.</summary>
    private static string? FindSpeech(EarshotOptions options, string transcript, string speaker, out string wav, out IReadOnlyList<SpeakerTurn> turns)
    {
        wav = "";
        turns = [];
        if (!File.Exists(transcript))
        {
            return $"File not found: {transcript}";
        }

        if (AudioDirectory(transcript) is not { } audioDir)
        {
            return "This transcript does not link its audio (Audio.KeepAudio was off, or it is not an Earshot transcript).";
        }

        var label = speaker.Trim();
        var meTrack = label.StartsWith(options.Output.MeLabel + " / ", StringComparison.OrdinalIgnoreCase);
        wav = Path.Combine(audioDir, meTrack ? "me.wav" : "others.wav");
        if (!File.Exists(wav))
        {
            return $"The meeting's audio is no longer there ({wav}): retention may have deleted it.";
        }

        var timed = File.ReadLines(transcript)
            .Select(l => LineRegex().Match(l))
            .Where(m => m.Success)
            .Select(m => (Start: TimeSpan.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Speaker: m.Groups[2].Value.Trim()))
            .ToList();
        var found = new List<SpeakerTurn>();
        for (var i = 0; i < timed.Count; i++)
        {
            if (!timed[i].Speaker.Equals(label, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var end = i + 1 < timed.Count ? timed[i + 1].Start : timed[i].Start + MaxLine;
            if (end - timed[i].Start > MaxLine)
            {
                end = timed[i].Start + MaxLine;
            }

            found.AddRange(Speech(wav, timed[i].Start, end));
        }

        if (found.Count == 0)
        {
            var speakers = timed.Select(t => t.Speaker).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return $"No lines of \"{label}\" in this transcript. Speakers: {string.Join(", ", speakers)}.";
        }

        turns = found;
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
        return EnergySpeechDetector.Detect(samples, reader.SampleRate, start)
            .Where(r => r.Duration >= TimeSpan.FromSeconds(0.5))
            .Select(r => new SpeakerTurn(r.Start, r.End, 0))
            .ToList();
    }

    [GeneratedRegex(@"^(?:\*\*)?\[(\d{2,}:\d{2}:\d{2})\] (.+?):(?:\*\*)? ")]
    private static partial Regex LineRegex();
}
