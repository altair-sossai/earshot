using System.ComponentModel;
using System.Diagnostics;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diarization;
using Earshot.Core.Output;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class TranscribeSettings : CommandSettings
{
    [CommandArgument(0, "<FILE>")]
    [Description("Audio file to transcribe (wav, mp3, m4a, ...).")]
    public string File { get; init; } = "";

    [CommandOption("--language <CODE>")]
    [Description("Override the configured language (e.g. pt, en, auto).")]
    public string? Language { get; init; }

    [CommandOption("--speaker <LABEL>")]
    [Description("Speaker label used in the transcript (default: the 'Others' label).")]
    public string? Speaker { get; init; }

    [CommandOption("--model <NAME>")]
    [Description("Override the configured model (catalog name).")]
    public string? Model { get; init; }

    [CommandOption("--print")]
    [Description("Also print the transcript to the console.")]
    public bool Print { get; init; }

    [CommandOption("--diarize")]
    [Description("Tell speakers apart (Speaker 1, Speaker 2...).")]
    public bool Diarize { get; init; }

    [CommandOption("--speakers <COUNT>")]
    [Description("Expected number of speakers (implies --diarize; default: automatic).")]
    public int? Speakers { get; init; }

    [CommandOption("--from <TIME>")]
    [Description("Transcribe only from this point: 754 (seconds), 12:34 or 1:02:34. Timestamps stay those of the full recording.")]
    public string? From { get; init; }

    [CommandOption("--to <TIME>")]
    [Description("Transcribe only up to this point (same formats as --from).")]
    public string? To { get; init; }

    [CommandOption("--no-save")]
    [Description("Only print the transcript; do not write a file to the transcripts folder.")]
    public bool NoSave { get; init; }

    public override ValidationResult Validate()
    {
        if (!System.IO.File.Exists(File))
        {
            return ValidationResult.Error($"File not found: {File}");
        }

        if (From is not null && !TranscriptWriter.TryParseTime(From, out _))
        {
            return ValidationResult.Error($"--from: invalid time '{From}' (use 754, 12:34 or 1:02:34).");
        }

        if (To is not null && !TranscriptWriter.TryParseTime(To, out _))
        {
            return ValidationResult.Error($"--to: invalid time '{To}' (use 754, 12:34 or 1:02:34).");
        }

        if (From is not null && To is not null && TranscriptWriter.TryParseTime(From, out var from) && TranscriptWriter.TryParseTime(To, out var to) && to <= from)
        {
            return ValidationResult.Error("--to must be after --from.");
        }

        return Speakers is < 1 or > 20 ? ValidationResult.Error("--speakers must be between 1 and 20.") : ValidationResult.Success();
    }
}

public sealed class TranscribeCommand : AsyncCommand<TranscribeSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, TranscribeSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        if (settings.Language is not null)
        {
            options.Transcription.Language = settings.Language;
        }

        if (settings.Model is not null)
        {
            options.Model.Name = settings.Model;
            options.Model.Path = null;
        }

        var diarize = settings.Diarize || settings.Speakers is not null;
        if (settings.Speakers is { } speakers)
        {
            options.Transcription.Speakers = speakers;
        }

        if (diarize)
        {
            options.Transcription.Diarization = true;
        }

        using var cts = Ui.CancelOnCtrlC(cancellationToken);
        if (!await Ui.EnsureModelsAsync(options, askFirst: true, cts.Token))
        {
            return 1;
        }

        var input = Path.GetFullPath(settings.File);
        var temp = Path.Combine(Path.GetTempPath(), $"earshot-{Guid.NewGuid():N}.wav");
        var clip = Path.Combine(Path.GetTempPath(), $"earshot-{Guid.NewGuid():N}-clip.wav");
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var wav = input;
            if (!WavFile.IsWhisperFormat(input))
            {
                AnsiConsole.Status().Start("Converting audio to 16 kHz mono...", _ => WavFile.ConvertToWhisperFormat(input, temp));
                wav = temp;
            }

            // A stretch of the recording (e.g. a doubtful passage): transcribe only that part, with the
            // timestamps of the full recording.
            var offset = TimeSpan.Zero;
            if (settings.From is not null || settings.To is not null)
            {
                TranscriptWriter.TryParseTime(settings.From, out var from);
                TimeSpan? to = TranscriptWriter.TryParseTime(settings.To, out var end) ? end : null;
                offset = WavFile.WriteClip(wav, clip, from, to);
                wav = clip;
            }

            using var transcriber = new WhisperTranscriber(options.Model, options.Transcription);
            IReadOnlyList<TranscriptSegment> segments = [];
            await AnsiConsole.Progress()
                .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new ElapsedTimeColumn())
                .StartAsync(async progressContext =>
                {
                    var task = progressContext.AddTask($"Transcribing {Markup.Escape(Path.GetFileName(input))}", maxValue: 1);
                    segments = await transcriber.TranscribeTrackAsync(wav, settings.Speaker ?? options.Output.OthersLabel, new Progress<double>(p => task.Value = p), cts.Token);
                    task.Value = 1;
                });

            if (diarize && segments.Count > 0)
            {
                using var diarizer = new SherpaSpeakerDiarizer(options.Model, options.Transcription);
                IReadOnlyList<SpeakerTurn> turns = [];
                await AnsiConsole.Progress()
                    .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new ElapsedTimeColumn())
                    .StartAsync(async progressContext =>
                    {
                        var task = progressContext.AddTask("Identifying speakers", maxValue: 1);
                        turns = await Task.Run(() => diarizer.Diarize(wav, new Core.Pipeline.InlineProgress<double>(p => task.Value = p), cts.Token), cts.Token);
                        task.Value = 1;
                    });
                var voices = VoiceLibrary.Load().Voices;
                IReadOnlyDictionary<int, string>? names = null;
                if (voices.Count > 0)
                {
                    using var embedder = new SherpaVoiceEmbedder(options.Model);
                    var matches = SpeakerRecognizer.Recognize(wav, turns, voices, embedder, options.Transcription.VoiceThreshold);
                    names = matches.ToDictionary(m => m.Key, m => m.Value.Name);
                    foreach (var match in matches.Values)
                    {
                        Ui.Info($"Recognized {match.Name} by voice ({match.Score:0.00}).");
                    }
                }

                segments = SpeakerAssigner.Assign(segments, turns, options.Output.SpeakerLabelTemplate, names);
            }

            segments = segments.Select(s => s with { Start = s.Start + offset, End = s.End + offset }).ToList();
            var merged = TranscriptMerger.Merge(segments, TimeSpan.FromSeconds(2));
            var start = new DateTimeOffset(System.IO.File.GetLastWriteTime(input));
            using var reader = new PcmTrackReader(wav);
            var metadata = new TranscriptMetadata(
                FileNameTemplate.SanitizeSegment(Path.GetFileNameWithoutExtension(input)),
                start,
                start + reader.Duration,
                TranscriptLanguage.Resolve(options.Transcription.Language, merged),
                options.Model.Name,
                transcriber.LoadedRuntime);

            if (settings.Print || settings.NoSave)
            {
                AnsiConsole.WriteLine(TranscriptWriter.RenderText(metadata, merged));
            }

            Ui.Success($"{merged.Count} paragraph(s) in {stopwatch.Elapsed.TotalSeconds:0.0}s on {transcriber.LoadedRuntime} ({reader.Duration.TotalSeconds:0}s of audio).");
            if (!settings.NoSave)
            {
                Ui.Success($"Transcript: {TranscriptWriter.Write(options.Output, metadata, merged)}");
            }

            return 0;
        }
        finally
        {
            foreach (var file in new[] { temp, clip })
            {
                if (System.IO.File.Exists(file))
                {
                    System.IO.File.Delete(file);
                }
            }
        }
    }
}
