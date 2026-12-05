using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Diarization;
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
public sealed class VoicesAddCommand : Command<VoicesAddSettings>
{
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

        var library = VoiceLibrary.Load();
        var lesson = settings.Audio is { } audio
            ? VoiceTeacher.FromAudio(options, library, settings.Name, audio)
            : VoiceTeacher.FromTranscript(options, library, settings.Name, settings.Transcript!, settings.Speaker!);
        if (lesson.Voice is not { } voice)
        {
            Ui.Error(lesson.Error ?? "Could not learn the voice.");
            return 1;
        }

        Ui.Success($"Learned {voice.Name}'s voice from {(lesson.FromMeetingPrints ? "the meeting's voice prints" : $"{lesson.Seconds:0} s of speech")} " +
                   $"({voice.Samples.Count} sample(s)). From now on, meetings with diarization name them instead of \"Speaker N\".");
        if (lesson.LittleSpeech)
        {
            Ui.Warning("Little speech: add another sample later (from another meeting) for a more reliable match.");
        }

        foreach (var (name, score) in lesson.SimilarVoices ?? [])
        {
            Ui.Warning($"This voice is also close to {name} ({score:0.00}): check it is the right person.");
        }

        return 0;
    }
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
