using Earshot.Core.Details;

namespace Earshot.Core.Configuration;

/// <summary>
/// Task detection: while a meeting is recorded, a language model reads what was just said and points out the tasks
/// someone asked for or took on ("add a 'last due date' column to the billing sheet"). Each one becomes a card in the
/// app, which the user may send, by a click, to the Codex or Claude app as a ready-written prompt. Nothing runs by
/// itself. Off by default; when it is off, Earshot behaves exactly as without it.
/// </summary>
public sealed class TaskDetectionOptions
{
    /// <summary><see cref="Provider"/> value: the same provider (and key) as the meeting details ("AI summaries").</summary>
    public const string SummariesProvider = "summaries";

    /// <summary><see cref="Target"/> values: the app a task is sent to first (or the <see cref="TaskTool.Name"/> of one of <see cref="Tools"/>).</summary>
    public const string CodexTarget = "codex";

    public const string ClaudeTarget = "claude";

    /// <summary><see cref="ClaudeApp"/> values: the Claude app's Code tab (works in a folder) or a chat.</summary>
    public const string ClaudeCode = "code";

    public const string ClaudeChat = "chat";

    public static readonly string[] Sensitivities = ["strict", "normal", "broad"];

    public static readonly string[] NotifyModes = ["each", "quiet", "off"];

    public static readonly string[] Targets = [CodexTarget, ClaudeTarget];

    /// <summary>At most this many tools of the user's own (<see cref="Tools"/>).</summary>
    public const int MaxTools = 5;

    public static readonly string[] ClaudeApps = [ClaudeCode, ClaudeChat];

    /// <summary>Detect tasks during meetings (needs transcription). Off: nothing of this runs.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Who reads the meeting: "summaries" (the provider chosen for the meeting details, with its key), "local" (the
    /// language model on this computer: nothing leaves it) or an AI provider ("anthropic", "openai", "google"). With a
    /// provider, the lines just said are sent to it while the meeting goes on.
    /// </summary>
    public string Provider { get; set; } = SummariesProvider;

    /// <summary>Anthropic model; a fast and cheap one, as it is asked every few seconds.</summary>
    public string AnthropicModel { get; set; } = "claude-haiku-5-5";

    /// <summary>OpenAI model.</summary>
    public string OpenAIModel { get; set; } = "gpt-6-luna";

    /// <summary>Google model.</summary>
    public string GoogleModel { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>"strict" (only explicit requests), "normal" or "broad" (vaguer commitments too).</summary>
    public string Sensitivity { get; set; } = "normal";

    /// <summary>Tray balloons: "each" (one per task), "quiet" (how many, when the meeting ends) or "off".</summary>
    public string Notify { get; set; } = "each";

    /// <summary>
    /// The main (first, highlighted) button of each task: "codex", "claude" or the name of one of <see cref="Tools"/>.
    /// When it is hidden, the first button shown takes its place.
    /// </summary>
    public string Target { get; set; } = CodexTarget;

    /// <summary>Show the "Send to Codex" button on each task.</summary>
    public bool ShowCodex { get; set; } = true;

    /// <summary>Show the "Send to Claude" button on each task.</summary>
    public bool ShowClaude { get; set; } = true;

    /// <summary>
    /// The user's own tools, each one a button on every task: a name and a link that opens it with the prompt, such as
    /// "https://chatgpt.com/?q={prompt}" (placeholders {prompt}, {folder} and {title}, written into the link encoded).
    /// </summary>
    public List<TaskTool> Tools { get; set; } = [];

    /// <summary>Where "Send to Claude" opens: the Claude app's "code" tab (in the task's folder) or a "chat".</summary>
    public string ClaudeApp { get; set; } = ClaudeCode;

    /// <summary>Folder the agent works in when no project matches the task (null: the agent asks).</summary>
    public string? DefaultFolder { get; set; }

    /// <summary>The user's projects: the model suggests the one a task belongs to, and its folder is used.</summary>
    public List<TaskProject> Projects { get; set; } = [];

    /// <summary>
    /// The prompt sent to the agent; null uses the app's, in its language. Placeholders: {title}, {description},
    /// {quote}, {requestedBy}, {meeting}, {time}, {id}, {folder}.
    /// </summary>
    public string? PromptTemplate { get; set; }

    /// <summary>Global shortcut that marks "there is a task here" (empty: none). Registered only while detection is on.</summary>
    public string Hotkey { get; set; } = "Shift+Win+K";

    /// <summary>How many minutes said before the new lines go along with them, so the model understands them.</summary>
    public int ContextMinutes { get; set; } = 2;

    /// <summary>
    /// Delete the tasks of meetings older than this many days ("&lt;name&gt;.tasks.json" next to each transcript), even when
    /// the transcripts are kept. 0 = keep them as long as the transcript (deleted with it by Retention).
    /// </summary>
    public int KeepDays { get; set; } = 30;

    /// <summary>How often, in seconds, the meeting is transcribed further while detection is on (otherwise every 2 minutes).</summary>
    public int IntervalSeconds { get; set; } = 15;

    /// <summary>
    /// Transcribe speech as soon as it ended with a short pause, instead of leaving the last 30 seconds for later. The
    /// final transcript is the same either way.
    /// </summary>
    public bool FastMargin { get; set; } = true;

    /// <summary>
    /// The send buttons of each task, in order: the main one (<see cref="Target"/>) first, then Codex, Claude and the
    /// user's tools, only those shown. Empty when every one is hidden (the prompt can still be copied).
    /// </summary>
    public IReadOnlyList<string> SendTargets()
    {
        var shown = new List<string>();
        if (ShowCodex)
        {
            shown.Add(CodexTarget);
        }

        if (ShowClaude)
        {
            shown.Add(ClaudeTarget);
        }

        shown.AddRange(Tools.Where(t => t.Name.Length > 0).Select(t => t.Name));
        if (shown.FirstOrDefault(t => t.Equals(Target, StringComparison.OrdinalIgnoreCase)) is { } main)
        {
            shown.Remove(main);
            shown.Insert(0, main);
        }

        return shown;
    }

    /// <summary>The user's tool named <paramref name="name"/>, or null (also for "codex" and "claude").</summary>
    public TaskTool? FindTool(string name) => Tools.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The provider that reads the meeting: <see cref="Provider"/>, or the meeting details' with "summaries".</summary>
    public string ResolveProvider(DetailsOptions details) =>
        Provider.Equals(SummariesProvider, StringComparison.OrdinalIgnoreCase) ? details.Provider : Provider;

    /// <summary>The model chosen for <paramref name="provider"/>.</summary>
    public string ApiModel(string provider) => provider switch
    {
        ApiCatalog.AnthropicId => AnthropicModel,
        ApiCatalog.OpenAIId => OpenAIModel,
        _ => GoogleModel,
    };
}

/// <summary>A project of the user: its name, its folder and words that tell a task belongs to it.</summary>
public sealed class TaskProject
{
    public string Name { get; set; } = "";

    public string Path { get; set; } = "";

    public List<string> Keywords { get; set; } = [];
}

/// <summary>A tool of the user's own that a task can be sent to: the button's name and the link that opens it.</summary>
public sealed class TaskTool
{
    public string Name { get; set; } = "";

    /// <summary>A link with "{prompt}" (and optionally "{folder}", "{title}"), such as "https://chatgpt.com/?q={prompt}".</summary>
    public string Link { get; set; } = "";
}
