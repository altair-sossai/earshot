using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diarization;
using Earshot.Core.Output;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

/// <summary>"earshot voices": the people Earshot recognizes by voice.</summary>
public sealed class VoicesListCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var library = VoiceLibrary.Load();
        if (library.Voices.Count == 0)
        {
            Ui.Info("No known voices. Teach one with 'earshot voices add <name> --transcript <file> --speaker \"Speaker 2\"' or '--audio <clip>'.");
            return 0;
        }

        foreach (var voice in library.Voices.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            AnsiConsole.MarkupLine($"  [bold]{Markup.Escape(voice.Name)}[/] [grey]({voice.Samples.Count} sample(s), since {voice.Added:yyyy-MM-dd})[/]");
        }

        Ui.Info($"Stored on this computer only: {library.Path}");
        return 0;
    }
}

public sealed class VoicesAddSettings : CommandSettings
{
    [CommandArgument(0, "<name>")]
    [Description("The person's name, as it should appear in transcripts.")]
    public string Name { get; init; } = "";

    [CommandOption("--transcript <FILE>")]
    [Description("An Earshot transcript where the person speaks (its audio must still be kept).")]
    public string? Transcript { get; init; }

    [CommandOption("--speaker <LABEL>")]
    [Description("Their label in that transcript, e.g. \"Speaker 2\".")]
    public string? Speaker { get; init; }

    [CommandOption("--audio <FILE>")]
    [Description("Instead: a recording of only that person (wav, mp3, m4a...), ideally 20 s or more.")]
    public string? Audio { get; init; }

    public override ValidationResult Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            return ValidationResult.Error("Give the person's name.");
        }

        return (Transcript, Speaker, Audio) switch
        {
            ({ }, { }, null) or (null, null, { }) => ValidationResult.Success(),
            _ => ValidationResult.Error("Use --transcript with --speaker, or --audio."),
        };
    }
}

/// <summary>"earshot voices add": learns a person's voice from a past meeting or a clip.</summary>
public sealed partial class VoicesAddCommand : Command<VoicesAddSettings>
{
    /// <summary>A line of one speaker is used for at most this long (the next line may be someone else's).</summary>
    private static readonly TimeSpan MaxLine = TimeSpan.FromSeconds(20);

    public override int Execute(CommandContext context, VoicesAddSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        if (!ModelCatalog.DiarizationModelsPresent(options.Model))
        {
            Ui.Error("The speaker models are not downloaded: run 'earshot models download' with Transcription.Diarization on.");
            return 1;
        }

        string wav;
        IReadOnlyList<SpeakerTurn> turns;
        string? temp = null;
        float[]? saved = null;
        try
        {
            if (settings.Audio is { } audio)
            {
                if (!File.Exists(audio))
                {
                    Ui.Error($"File not found: {audio}");
                    return 1;
                }

                temp = Path.Combine(Path.GetTempPath(), $"earshot-voice-{Guid.NewGuid():N}.wav");
                WavFile.ConvertToWhisperFormat(audio, temp);
                wav = temp;
                using var reader = new PcmTrackReader(wav);
                turns = [new SpeakerTurn(TimeSpan.Zero, reader.Duration, 0)];
            }
            else if (FromTranscript(options, settings.Transcript!, settings.Speaker!, out wav, out turns) is { } error)
            {
                Ui.Error(error);
                return 1;
            }
            else
            {
                // Saved when the meeting was diarized: exactly the print recognition compares.
                saved = MeetingVoices.Find(wav, settings.Speaker!);
            }

            var sample = SpeakerRecognizer.Sample(turns, SpeakerRecognizer.SampleLength, TimeSpan.FromSeconds(1));
            var seconds = sample.Sum(t => (t.End - t.Start).TotalSeconds);
            float[]? print = saved;
            if (print is null)
            {
                using var embedder = new SherpaVoiceEmbedder(options.Model);
                print = embedder.Embed(wav, sample);
            }

            if (print is null)
            {
                Ui.Error($"Too little speech to learn the voice ({seconds:0} s; at least {SherpaVoiceEmbedder.MinSpeech.TotalSeconds:0} s).");
                return 1;
            }

            var library = VoiceLibrary.Load();
            var others = library.Voices
                .Where(v => !v.Name.Equals(settings.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(v => (v.Name, Score: VoiceLibrary.Similarity(v, print)))
                .Where(v => v.Score >= options.Transcription.VoiceThreshold)
                .OrderByDescending(v => v.Score)
                .ToList();
            var voice = library.Add(settings.Name, print);
            library.Save();
            Ui.Success($"Learned {voice.Name}'s voice from {(saved is not null ? "the meeting's voice prints" : $"{seconds:0} s of speech")} " +
                       $"({voice.Samples.Count} sample(s)). From now on, meetings with diarization name them instead of \"Speaker N\".");
            if (saved is null && seconds < 20)
            {
                Ui.Warning("Little speech: add another sample later (from another meeting) for a more reliable match.");
            }

            foreach (var (name, score) in others)
            {
                Ui.Warning($"This voice is also close to {name} ({score:0.00}): check it is the right person.");
            }

            return 0;
        }
        finally
        {
            if (temp is not null)
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>The track and stretches where <paramref name="speaker"/> talks in an Earshot transcript; an error message otherwise.</summary>
    private static string? FromTranscript(EarshotOptions options, string transcript, string speaker, out string wav, out IReadOnlyList<SpeakerTurn> turns)
    {
        wav = "";
        turns = [];
        if (!File.Exists(transcript))
        {
            return $"File not found: {transcript}";
        }

        var lines = File.ReadAllLines(transcript);
        // Markdown front matter: audio: "E:\\...\\recordings\\<id>"; text header: Audio: E:\...\recordings\<id>
        var markdown = lines.Take(30).FirstOrDefault(l => l.StartsWith("audio:", StringComparison.Ordinal));
        var text = lines.Take(3).FirstOrDefault(l => l.StartsWith("Audio: ", StringComparison.Ordinal));
        if (markdown is null && text is null)
        {
            return "This transcript does not link its audio (Audio.KeepAudio was off, or it is not an Earshot transcript).";
        }

        var audioDir = markdown is not null
            ? markdown["audio:".Length..].Trim().Trim('"').Replace(@"\\", @"\", StringComparison.Ordinal)
            : text!["Audio: ".Length..].Trim();
        var label = speaker.Trim();
        var meTrack = label.StartsWith(options.Output.MeLabel + " / ", StringComparison.OrdinalIgnoreCase);
        wav = Path.Combine(audioDir, meTrack ? "me.wav" : "others.wav");
        if (!File.Exists(wav))
        {
            return $"The meeting's audio is no longer there ({wav}): retention may have deleted it.";
        }

        var timed = lines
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
    private static IEnumerable<SpeakerTurn> Speech(string wav, TimeSpan start, TimeSpan end)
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

public sealed class VoicesRemoveSettings : CommandSettings
{
    [CommandArgument(0, "<name>")]
    public string Name { get; init; } = "";
}

/// <summary>"earshot voices remove": forgets a person's voice.</summary>
public sealed class VoicesRemoveCommand : Command<VoicesRemoveSettings>
{
    public override int Execute(CommandContext context, VoicesRemoveSettings settings, CancellationToken cancellationToken)
    {
        var library = VoiceLibrary.Load();
        if (!library.Remove(settings.Name))
        {
            Ui.Info($"No known voice named {settings.Name}.");
            return 1;
        }

        library.Save();
        Ui.Success($"Forgot {settings.Name}'s voice.");
        return 0;
    }
}
