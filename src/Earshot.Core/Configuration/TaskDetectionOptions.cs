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

    /// <summary><see cref="Target"/> values: the app a task is sent to first.</summary>
    public const string CodexTarget = "codex";

    public const string ClaudeTarget = "claude";

    /// <summary><see cref="ClaudeApp"/> values: the Claude app's Code tab (works in a folder) or a chat.</summary>
    public const string ClaudeCode = "code";

    public const string ClaudeChat = "chat";

    public static readonly string[] Sensitivities = ["strict", "normal", "broad"];

    public static readonly string[] NotifyModes = ["each", "quiet", "off"];

    public static readonly string[] Targets = [CodexTarget, ClaudeTarget];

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

    /// <summary>The app a task goes to with the main button: "codex" or "claude" (the other one is a button too).</summary>
    public string Target { get; set; } = CodexTarget;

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

    /// <summary>How often, in seconds, the meeting is transcribed further while detection is on (otherwise every 2 minutes).</summary>
    public int IntervalSeconds { get; set; } = 15;

    /// <summary>
    /// Transcribe speech as soon as it ended with a short pause, instead of leaving the last 30 seconds for later. The
    /// final transcript is the same either way.
    /// </summary>
    public bool FastMargin { get; set; } = true;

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
