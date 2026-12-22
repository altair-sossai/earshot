using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Earshot.Core.Detection;

/// <summary>
/// Turns the window titles of the meeting app into the meeting's name: "Sprint Review | Microsoft Teams" gives
/// "Sprint Review"; browser tabs count only when they are a meeting (Google Meet, Teams or Zoom on the web);
/// app sections ("Chat", "Calendar"...) and meeting codes ("abc-defg-hij") are not names.
/// </summary>
public static partial class MeetingTitle
{
    private const int MaxLength = 80;
    private const int MaxSlugLength = 50;

    private static readonly string[] Browsers = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "iexplore"];

    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft Teams", "Teams", "Chat", "Activity", "Atividade", "Calendar", "Calendário", "Calls", "Chamadas", "Files", "Arquivos",
        "Apps", "Aplicativos", "Settings", "Configurações", "Meet", "Google Meet", "Zoom", "Zoom Meeting", "Zoom Workplace",
        "Zoom Cloud Meetings", "Meeting", "Reunião", "Slack",
        "Discord", "WhatsApp", "Skype", "Webex", "Home", "Início", "New tab", "Nova guia", "Untitled", "Sem título",
    };

    [GeneratedRegex(@"\s+[|\-–—]\s+(Microsoft\s?Teams|Teams|Google Chrome|Microsoft\s?Edge|Mozilla Firefox|Brave|Opera|Vivaldi|Arc|Zoom( Workplace)?|Slack|Discord|Webex)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex AppSuffix();

    [GeneratedRegex(@"^Meet\s*[-–—:]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex MeetPrefix();

    [GeneratedRegex(@"^[a-z]{3}-[a-z]{4}-[a-z]{3}$", RegexOptions.IgnoreCase)]
    private static partial Regex MeetCode();

    [GeneratedRegex(@"^\(\d+\)\s*")]
    private static partial Regex UnreadCount();

    [GeneratedRegex(@"\s+and\s+\d+\s+other\s+(tabs?|pages?)\s*$|\s+e\s+mais\s+\d+\s+(guias?|páginas?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BrowserTabCount();

    /// <summary>Labels of a meeting view whose next part is the meeting's name.</summary>
    private static readonly HashSet<string> MeetingViews = new(StringComparer.OrdinalIgnoreCase)
    {
        "Meeting compact view", "Compact meeting view", "Modo de exibição compacto da reunião", "Exibição compacta da reunião",
    };

    /// <summary>The meeting's name in one window title of <paramref name="app"/>, or null.</summary>
    public static string? FromWindowTitle(string app, string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        var title = Normalize(windowTitle);
        var isBrowser = Browsers.Any(b => string.Equals(app, b, StringComparison.OrdinalIgnoreCase));
        if (isBrowser)
        {
            var isMeeting = MeetPrefix().IsMatch(title) ||
                            title.Contains("Microsoft Teams", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("Zoom", StringComparison.OrdinalIgnoreCase);
            if (!isMeeting)
            {
                return null; // any other tab (mail, docs...) says nothing about the meeting
            }
        }

        // Strip "... | Microsoft Teams", "... - Google Chrome" and the like, possibly several.
        for (var previous = ""; previous != title;)
        {
            previous = title;
            title = AppSuffix().Replace(title, "").Trim();
            title = BrowserTabCount().Replace(title, "").Trim();
        }

        title = MeetPrefix().Replace(title, "").Trim();
        title = UnreadCount().Replace(title, "").Trim();

        // Teams joins parts with " | ". A section first ("Chat | Ana Silva", "Calendar | Calendar") is the main
        // window showing a chat or a page, not a meeting; a meeting view first is followed by the meeting's name.
        var parts = title.Split(" | ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (parts.Count > 1 && MeetingViews.Contains(parts[0]))
        {
            parts.RemoveAt(0);
        }

        var part = parts.FirstOrDefault();
        if (part is null || Generic.Contains(part) || MeetingViews.Contains(part) || MeetCode().IsMatch(part) || part.Length < 3)
        {
            return null;
        }

        return part.Length <= MaxLength ? part : part[..MaxLength].TrimEnd();
    }

    /// <summary>The name seen most often across samples (ties: the first seen), or null.</summary>
    public static string? MostSeen(IEnumerable<string> titles) =>
        titles.Select((t, i) => (t, i))
            .GroupBy(x => x.t, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Min(x => x.i))
            .Select(g => g.First().t)
            .FirstOrDefault();

    /// <summary>"Reunião de Alinhamento: Q1" -> "reuniao-de-alinhamento-q1" (safe in file names everywhere).</summary>
    public static string Slug(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "";
        }

        var builder = new StringBuilder();
        foreach (var c in title.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > MaxSlugLength)
        {
            slug = slug[..MaxSlugLength];
            var cut = slug.LastIndexOf('-');
            slug = (cut > 20 ? slug[..cut] : slug).Trim('-');
        }

        return slug;
    }

    /// <summary>
    /// The title without the characters cmd.exe acts on, each run of them a space: whoever creates the meeting chooses
    /// its title, and "Daily & calc" must not run anything where a command line uses it.
    /// </summary>
    public static string? ForCommandLine(string? title) =>
        title is null ? null : CommandCharacters().Replace(title, " ").Trim();

    [GeneratedRegex(@"[\s""&|<>^%!()\p{Cc}]+")]
    private static partial Regex CommandCharacters();

    private static string Normalize(string text)
    {
        // Edge writes "Microsoft​ Edge" with a zero-width space; titles may carry other invisible marks.
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is >= '\u200B' and <= '\u200F' or '\u2060' or '\uFEFF')
            {
                continue;
            }

            builder.Append(char.IsWhiteSpace(c) ? ' ' : c);
        }

        return builder.ToString().Trim();
    }
}
