using System.Globalization;
using System.Text;

namespace Earshot.Core.Transcription;

/// <summary>
/// Whisper tends to "hear" stock phrases (YouTube outros, subtitle credits) in silence or noise.
/// These are dropped when they make up a whole segment.
/// </summary>
public static class HallucinationFilter
{
    // Only unambiguous signatures: short real utterances ("obrigado", "thank you", "tchau") are
    // common at the end of meetings and must be kept.
    private static readonly HashSet<string> KnownPhrases = new(StringComparer.Ordinal)
    {
        // English
        "thank you for watching", "thanks for watching", "please subscribe", "subscribe to the channel",
        "like and subscribe", "music", "silence", "applause",
        // Portuguese
        "obrigado por assistir", "obrigada por assistir", "legendas pela comunidade amara org",
        "inscreva se no canal", "se inscreva no canal", "musica", "silencio", "aplausos",
        // Spanish
        "gracias por ver", "subtitulos realizados por la comunidad de amara org", "suscribete al canal",
    };

    private static readonly string[] KnownFragments = ["amara org", "legendas pela comunidade", "subtitulos realizados por"];

    public static bool IsHallucination(string text)
    {
        var normalized = Normalize(text);
        return normalized.Length == 0 ||
               KnownPhrases.Contains(normalized) ||
               KnownFragments.Any(fragment => normalized.Contains(fragment, StringComparison.Ordinal));
    }

    internal static string Normalize(string text)
    {
        // Lowercase, strip accents and punctuation, collapse whitespace.
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var lastWasSpace = true;
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                builder.Append(' ');
                lastWasSpace = true;
            }
        }

        return builder.ToString().Trim();
    }
}
