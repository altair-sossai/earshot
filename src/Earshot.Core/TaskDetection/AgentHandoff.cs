using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Earshot.Core.Configuration;
using Microsoft.Win32;

namespace Earshot.Core.TaskDetection;

/// <summary>
/// Hands a detected task to the Codex or Claude app: a ready-written prompt, opened by the app's own link
/// ("codex://new?prompt=…", "claude://code/new?…") with the prompt filled in and nothing sent: the user reads it, changes
/// it if they want, and sends it themselves. No terminal, no command line.
/// </summary>
public static partial class AgentHandoff
{
    /// <summary>Past this length the link is shortened (the whole prompt is still copied by the app).</summary>
    public const int MaxLinkLength = 8_000;

    /// <summary>The prompt in the language of the app ("en", "pt", "es"), when the settings have none of their own.</summary>
    public static string DefaultTemplate(string language) => language switch
    {
        "pt" => """
            Tarefa que surgiu na reunião "{meeting}", às {time}, pedida por {requestedBy}:

            {title}

            {description}

            O que foi dito: "{quote}"
            {questions}
            Antes de alterar qualquer coisa, confirme comigo o que não estiver claro. Se você tiver as ferramentas do Earshot (MCP), use get_task com o id {id} para ler o trecho da reunião.
            """,
        "es" => """
            Tarea que surgió en la reunión "{meeting}", a las {time}, pedida por {requestedBy}:

            {title}

            {description}

            Lo que se dijo: "{quote}"
            {questions}
            Antes de cambiar nada, confirma conmigo lo que no esté claro. Si tienes las herramientas de Earshot (MCP), usa get_task con el id {id} para leer el fragmento de la reunión.
            """,
        _ => """
            A task that came up in the meeting "{meeting}", at {time}, asked by {requestedBy}:

            {title}

            {description}

            What was said: "{quote}"
            {questions}
            Before changing anything, check with me whatever is unclear. If you have Earshot's tools (MCP), use get_task with the id {id} to read that part of the meeting.
            """,
    };

    /// <summary>
    /// The language of the prompt sent to the agent: the meetings' own (<see cref="TranscriptionOptions.Language"/>), as
    /// the task itself is written in it, when there is a default prompt in it; otherwise the app's.
    /// </summary>
    public static string PromptLanguage(string? meetingLanguage, string appLanguage)
    {
        var code = (meetingLanguage ?? "").Split('-')[0].Trim().ToLowerInvariant();
        return code is "en" or "pt" or "es" ? code : appLanguage;
    }

    /// <summary>The prompt for <paramref name="task"/>, from the settings' template or the default one in <paramref name="language"/>.</summary>
    public static string Prompt(DetectedTask task, TaskFile meeting, TaskDetectionOptions options, string language)
    {
        var template = string.IsNullOrWhiteSpace(options.PromptTemplate) ? DefaultTemplate(language) : options.PromptTemplate;
        var questions = task.Questions.Count == 0 ? "" : "\n" + QuestionsTitle(language) + "\n" + string.Join("\n", task.Questions.Select(q => "- " + q)) + "\n";
        var requested = string.IsNullOrWhiteSpace(task.RequestedBy) ? Unknown(language) : task.RequestedBy;
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["title"] = task.Title,
            ["description"] = task.Description,
            ["quote"] = task.Quote,
            ["requestedBy"] = requested,
            ["meeting"] = string.IsNullOrWhiteSpace(meeting.Title) ? meeting.App : meeting.Title,
            ["time"] = task.At,
            ["id"] = task.Id,
            ["folder"] = task.Folder ?? "",
            ["questions"] = questions,
        };

        // In one pass: what the model wrote ("the {quote} field") is never taken for a placeholder.
        return Placeholder().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var value) ? value : m.Value).Trim();
    }

    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    private static partial Regex Placeholder();

    private static string QuestionsTitle(string language) => language switch
    {
        "pt" => "Pergunte-me antes de começar:",
        "es" => "Pregúntame antes de empezar:",
        _ => "Ask me before starting:",
    };

    private static string Unknown(string language) => language switch
    {
        "pt" => "alguém na reunião",
        "es" => "alguien en la reunión",
        _ => "someone in the meeting",
    };

    /// <summary>
    /// The link that opens <paramref name="target"/> ("codex" or "claude") with <paramref name="prompt"/> written and not
    /// sent, in <paramref name="folder"/> when there is one. Claude opens its Code tab, or a chat with <paramref name="claudeApp"/> "chat".
    /// </summary>
    public static string Link(string target, string prompt, string? folder, string claudeApp = TaskDetectionOptions.ClaudeCode)
    {
        for (var text = prompt; ; text = Shorten(text))
        {
            var link = BuildLink(target, text, folder, claudeApp);
            if (link.Length <= MaxLinkLength || text.Length < 200)
            {
                return link;
            }
        }
    }

    /// <summary>
    /// The link that opens the send button <paramref name="target"/> ("codex", "claude" or one of the user's tools) with
    /// <paramref name="prompt"/>. Null when <paramref name="target"/> is none of them or its link is not allowed.
    /// </summary>
    public static string? LinkFor(string target, string prompt, string? folder, string title, TaskDetectionOptions options)
    {
        if (TaskDetectionOptions.Targets.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            return Link(target.ToLowerInvariant(), prompt, folder, options.ClaudeApp);
        }

        if (options.FindTool(target) is not { } tool || LinkProblem(tool.Link) is not null)
        {
            return null;
        }

        for (var text = prompt; ; text = Shorten(text))
        {
            var link = tool.Link
                .Replace("{prompt}", Uri.EscapeDataString(text), StringComparison.Ordinal)
                .Replace("{folder}", Uri.EscapeDataString(folder ?? ""), StringComparison.Ordinal)
                .Replace("{title}", Uri.EscapeDataString(title), StringComparison.Ordinal);
            if (link.Length <= MaxLinkLength || text.Length < 200)
            {
                return link;
            }
        }
    }

    /// <summary>
    /// Why a tool's link cannot be used ("must contain {prompt}"...), or null when it can. A link is opened by Windows
    /// with the app that owns its scheme, so it must be a link ("https:", "myapp:"), never a file or a program.
    /// </summary>
    public static string? LinkProblem(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return "is empty";
        }

        if (link.Length > 2000)
        {
            return "is longer than 2000 characters";
        }

        if (!link.Contains("{prompt}", StringComparison.Ordinal))
        {
            return "must contain {prompt}";
        }

        if (Scheme(link) is not { } scheme)
        {
            return "must start with a scheme such as https: or myapp:";
        }

        return scheme is "file" ? "cannot open a file" : null;
    }

    /// <summary>The scheme of a link ("https", "codex"), lower case; null for anything else (a path such as "C:\…").</summary>
    private static string? Scheme(string link) => LinkScheme().Match(link.Trim()) is { Success: true } match ? match.Groups[1].Value.ToLowerInvariant() : null;

    [GeneratedRegex("^([A-Za-z][A-Za-z0-9+.-]+):")]
    private static partial Regex LinkScheme();

    /// <summary>Whether the send button <paramref name="target"/> can open: its app is installed (web links always can).</summary>
    public static bool CanOpen(string target, TaskDetectionOptions options)
    {
        if (TaskDetectionOptions.Targets.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            return IsInstalled(target);
        }

        return options.FindTool(target) is { } tool && LinkProblem(tool.Link) is null &&
            Scheme(tool.Link) is { } scheme && (scheme is "http" or "https" || IsInstalled(scheme));
    }

    /// <summary>"Codex", "Claude" or the tool's own name, as a button and messages show it.</summary>
    public static string DisplayName(string target, TaskDetectionOptions options) =>
        target.Equals(TaskDetectionOptions.CodexTarget, StringComparison.OrdinalIgnoreCase) ? "Codex"
        : target.Equals(TaskDetectionOptions.ClaudeTarget, StringComparison.OrdinalIgnoreCase) ? "Claude"
        : options.FindTool(target)?.Name ?? target;

    private static string BuildLink(string target, string prompt, string? folder, string claudeApp)
    {
        var p = Uri.EscapeDataString(prompt);
        var hasFolder = !string.IsNullOrWhiteSpace(folder);
        var f = hasFolder ? Uri.EscapeDataString(folder!) : "";
        if (target.Equals(TaskDetectionOptions.ClaudeTarget, StringComparison.OrdinalIgnoreCase))
        {
            return claudeApp.Equals(TaskDetectionOptions.ClaudeChat, StringComparison.OrdinalIgnoreCase)
                ? $"claude://claude.ai/new?q={p}"
                : $"claude://code/new?q={p}&prompt={p}" + (hasFolder ? $"&folder={f}" : "");
        }

        return $"codex://new?prompt={p}" + (hasFolder ? $"&path={f}" : "");
    }

    private static string Shorten(string text)
    {
        // Never between the two halves of an emoji: a lone half cannot be put in a link.
        var cut = text.Length * 3 / 4;
        if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
        {
            cut--;
        }

        return text[..cut].TrimEnd() + "…";
    }

    /// <summary>Opens <paramref name="link"/> with the app it belongs to. Throws when Windows cannot open it.</summary>
    public static void Open(string link) => Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();

    /// <summary>Whether the app for <paramref name="target"/> is installed (its link scheme is registered).</summary>
    public static bool IsInstalled(string target)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(target.ToLowerInvariant());
            return key?.GetValue("URL Protocol") is not null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether Codex already trusts <paramref name="folder"/> (listed as trusted in "~/.codex/config.toml"). If not, Codex
    /// asks first, and the prompt is only kept when the user answers yes.
    /// </summary>
    public static bool CodexTrusts(string folder, string? configPath = null)
    {
        configPath ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "config.toml");
        try
        {
            if (!File.Exists(configPath))
            {
                return false;
            }

            var wanted = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            string? section = null;
            foreach (var raw in File.ReadLines(configPath))
            {
                var line = raw.Trim();
                if (ProjectSection().Match(line) is { Success: true } match)
                {
                    section = match.Groups["path"].Value.Replace(@"\\", @"\", StringComparison.Ordinal);
                }
                else if (line.StartsWith('['))
                {
                    section = null;
                }
                else if (section is not null && TrustedLine().IsMatch(line) &&
                    string.Equals(Path.TrimEndingDirectorySeparator(section), wanted, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }

        return false;
    }

    /// <summary>[projects.'D:\LockBem'] or [projects."D:\\LockBem"].</summary>
    [GeneratedRegex("""^\[projects\.(?:'(?<path>[^']+)'|"(?<path>[^"]+)")\]$""")]
    private static partial Regex ProjectSection();

    [GeneratedRegex("""^trust_level\s*=\s*"trusted"$""")]
    private static partial Regex TrustedLine();

    /// <summary>Marks the task <paramref name="id"/> of <paramref name="meeting"/> sent to <paramref name="target"/> (inside a <see cref="TaskStore"/> change).</summary>
    public static void MarkSent(TaskFile meeting, string id, string target)
    {
        if (meeting.Find(id) is { } task)
        {
            task.State = TaskState.Sent;
            task.SentTo = target;
            task.SentAt = DateTimeOffset.Now;
        }
    }

    /// <summary>"[00:12:34] Ana: …" lines of a task's surroundings in the meeting, for the MCP tool "get_task".</summary>
    public static string Describe(DetectedTask task, TaskFile meeting)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Task {task.Id}: {task.Title}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Meeting: {meeting.Title ?? meeting.App} ({meeting.StartedAt.LocalDateTime:yyyy-MM-dd HH:mm}), at {task.At}, asked by {(task.RequestedBy.Length > 0 ? task.RequestedBy : "unknown")}");
        if (task.Project is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Project: {task.Project}");
        }

        if (task.Folder is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Folder: {task.Folder}");
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"State: {task.State.ToString().ToLowerInvariant()}");
        text.AppendLine();
        text.AppendLine(task.Description);
        if (task.Quote.Length > 0)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"What was said: \"{task.Quote}\"");
        }

        if (task.Questions.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Still unclear (ask the user):");
            foreach (var question in task.Questions)
            {
                text.AppendLine("- " + question);
            }
        }

        return text.ToString();
    }
}
