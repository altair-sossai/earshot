using Earshot.Core.Configuration;

namespace Earshot.Core.Transcription;

/// <summary>Edits <see cref="TranscriptionOptions.Vocabulary"/>: words Whisper should spell exactly as written.</summary>
public static class VocabularyList
{
    /// <summary>
    /// Whisper reads at most 224 prompt tokens and keeps the end of a longer prompt. Portuguese and English text
    /// averages roughly 3 characters per token, so past this many characters the first words start to be ignored.
    /// </summary>
    public const int PromptBudgetCharacters = 600;

    /// <summary>Terms from the command line: each argument is one term, and commas separate several in one argument.</summary>
    public static IReadOnlyList<string> Parse(IEnumerable<string> arguments) =>
        arguments
            .SelectMany(a => a.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Select(t => string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(t => t.Length > 0)
            .ToList();

    /// <summary>Adds the terms not there yet (case-insensitive); an existing term with another spelling is corrected.</summary>
    public static IReadOnlyList<string> Add(TranscriptionOptions transcription, IEnumerable<string> terms)
    {
        var changed = new List<string>();
        foreach (var term in terms)
        {
            var index = transcription.Vocabulary.FindIndex(v => string.Equals(v, term, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                transcription.Vocabulary.Add(term);
                changed.Add(term);
            }
            else if (transcription.Vocabulary[index] != term)
            {
                transcription.Vocabulary[index] = term;
                changed.Add(term);
            }
        }

        return changed;
    }

    public static IReadOnlyList<string> Remove(TranscriptionOptions transcription, IEnumerable<string> terms)
    {
        var removed = new List<string>();
        foreach (var term in terms)
        {
            var index = transcription.Vocabulary.FindIndex(v => string.Equals(v, term, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                removed.Add(transcription.Vocabulary[index]);
                transcription.Vocabulary.RemoveAt(index);
            }
        }

        return removed;
    }

    /// <summary>True when the prompt is long enough that Whisper may ignore its beginning.</summary>
    public static bool IsTooLong(TranscriptionOptions transcription) =>
        (WhisperTranscriber.BuildPrompt(transcription)?.Length ?? 0) > PromptBudgetCharacters;
}
