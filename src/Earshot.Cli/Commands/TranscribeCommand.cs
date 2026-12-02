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

    public override ValidationResult Validate()
    {
        if (!System.IO.File.Exists(File))
        {
            return ValidationResult.Error($"File not found: {File}");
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
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var wav = input;
            if (!WavFile.IsWhisperFormat(input))
            {
                AnsiConsole.Status().Start("Converting audio to 16 kHz mono...", _ => WavFile.ConvertToWhisperFormat(input, temp));
                wav = temp;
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
                var turns = await AnsiConsole.Status().StartAsync("Identifying speakers...", _ =>
                    Task.Run(() => diarizer.Diarize(wav, cts.Token), cts.Token));
                segments = SpeakerAssigner.Assign(segments, turns, options.Output.SpeakerLabelTemplate);
            }

            var merged = TranscriptMerger.Merge(segments, TimeSpan.FromSeconds(2));
            var start = new DateTimeOffset(System.IO.File.GetLastWriteTime(input));
            using var reader = new PcmTrackReader(wav);
            var metadata = new TranscriptMetadata(
                FileNameTemplate.SanitizeSegment(Path.GetFileNameWithoutExtension(input)),
                start,
                start + reader.Duration,
                options.Transcription.Language,
                options.Model.Name,
                transcriber.LoadedRuntime);
            var path = TranscriptWriter.Write(options.Output, metadata, merged);

            if (settings.Print)
            {
                AnsiConsole.WriteLine(TranscriptWriter.RenderText(metadata, merged));
            }

            Ui.Success($"{merged.Count} paragraph(s) in {stopwatch.Elapsed.TotalSeconds:0.0}s on {transcriber.LoadedRuntime} ({reader.Duration.TotalSeconds:0}s of audio).");
            Ui.Success($"Transcript: {path}");
            return 0;
        }
        finally
        {
            if (System.IO.File.Exists(temp))
            {
                System.IO.File.Delete(temp);
            }
        }
    }
}
