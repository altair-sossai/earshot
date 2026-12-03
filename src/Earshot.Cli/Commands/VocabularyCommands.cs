using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class VocabularyTermsSettings : CommandSettings
{
    [CommandArgument(0, "<TERMS>")]
    [Description("Terms, spelled exactly as they should appear. Quote terms with spaces; commas separate several.")]
    public string[] Terms { get; init; } = [];
}

/// <summary>Lists the vocabulary and how much of Whisper's prompt it takes.</summary>
public sealed class VocabularyListCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var words = options.Transcription.Vocabulary;
        if (words.Count == 0)
        {
            Ui.Info("The vocabulary is empty. Add the names and terms Whisper gets wrong: earshot vocabulary add \"Braskem\" \"NFS-e\"");
            return 0;
        }

        AnsiConsole.MarkupLine(Markup.Escape(string.Join(", ", words)));
        VocabularyReport.Print(options.Transcription);
        return 0;
    }
}

public sealed class VocabularyAddCommand : Command<VocabularyTermsSettings>
{
    public override int Execute(CommandContext context, VocabularyTermsSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        var changed = VocabularyList.Add(options.Transcription, VocabularyList.Parse(settings.Terms));
        store.Save(options);
        Ui.Success(changed.Count == 0 ? "Already in the vocabulary." : $"Added: {string.Join(", ", changed)}.");
        VocabularyReport.Print(options.Transcription);
        return 0;
    }
}

public sealed class VocabularyRemoveCommand : Command<VocabularyTermsSettings>
{
    public override int Execute(CommandContext context, VocabularyTermsSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        var removed = VocabularyList.Remove(options.Transcription, VocabularyList.Parse(settings.Terms));
        store.Save(options);
        Ui.Success(removed.Count == 0 ? "None of those terms were in the vocabulary." : $"Removed: {string.Join(", ", removed)}.");
        VocabularyReport.Print(options.Transcription);
        return 0;
    }
}

internal static class VocabularyReport
{
    public static void Print(TranscriptionOptions transcription)
    {
        var length = WhisperTranscriber.BuildPrompt(transcription)?.Length ?? 0;
        Ui.Info($"{transcription.Vocabulary.Count} term(s), {length} of about {VocabularyList.PromptBudgetCharacters} characters Whisper reads. Applies from the next meeting.");
        if (VocabularyList.IsTooLong(transcription))
        {
            Ui.Warning("Too long: Whisper only reads the end of the prompt, so the first terms are ignored. Remove the ones it already gets right.");
        }
    }
}
