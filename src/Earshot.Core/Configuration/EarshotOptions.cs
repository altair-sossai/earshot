using System.Text.Json.Serialization;
using Earshot.Core.Details;

namespace Earshot.Core.Configuration;

/// <summary>Root configuration persisted as JSON (see <see cref="ConfigStore"/>).</summary>
public sealed class EarshotOptions
{
    public ModelOptions Model { get; set; } = new();
    public TranscriptionOptions Transcription { get; set; } = new();
    public TriggerOptions Trigger { get; set; } = new();
    public AudioOptions Audio { get; set; } = new();
    public OutputOptions Output { get; set; } = new();
    public UpdateOptions Updates { get; set; } = new();
    public RetentionOptions Retention { get; set; } = new();
    public ScreenshotOptions Screenshots { get; set; } = new();
    public DetailsOptions Details { get; set; } = new();
    public TaskDetectionOptions TaskDetection { get; set; } = new();

    /// <summary>
    /// What an install that has no configuration yet starts with: the texts are kept forever and only the audio is deleted
    /// after a while. The defaults of <see cref="RetentionOptions"/> stay as they were: they are what a configuration
    /// saved by an older version, or written by hand without these keys, already means.
    /// </summary>
    public static EarshotOptions ForNewInstall() => new()
    {
        Retention = new RetentionOptions { DeleteTranscripts = false, DeleteTranscriptAudio = true },
    };
}

/// <summary>
/// Each meeting's subject, tags, people and a short summary, shown in the app's list of meetings and searched with it.
/// They come from the top of the summary an AI agent writes (the "analyze-meeting" skill) and, when
/// <see cref="Generate"/> is on, from a language model that runs on this computer after each meeting.
/// </summary>
public sealed class DetailsOptions
{
    /// <summary>Show the details in the app's list of meetings.</summary>
    public bool ShowInList { get; set; } = true;

    /// <summary>Use the details an AI agent writes at the top of a meeting's summary (".summary.md"). They win over the local ones.</summary>
    public bool FromSummary { get; set; } = true;

    /// <summary>
    /// Write the details with a local language model after each meeting is transcribed ("&lt;name&gt;.details.json" next to
    /// the transcript). Nothing leaves the computer. Needs the model (<see cref="Model"/>) and llama.cpp, downloaded on first use.
    /// </summary>
    public bool Generate { get; set; }

    /// <summary>Catalog name of the language model (see "earshot details models").</summary>
    public string Model { get; set; } = "qwen3.5-4b";

    /// <summary>Run the language model on the graphics card (much faster). Off = processor only.</summary>
    public bool UseGpu { get; set; } = true;

    /// <summary>
    /// Who writes the details: "local" (the language model on this computer; nothing leaves it) or an AI provider's API
    /// ("anthropic", "openai", "google"), which receives each meeting's transcript. A provider needs its API key, kept in
    /// the Windows Credential Manager (set on the app's AI summaries page), never in this file.
    /// </summary>
    public string Provider { get; set; } = ApiCatalog.Local;

    /// <summary>Anthropic model (e.g. "claude-opus-5-5"); any model ID the provider offers.</summary>
    public string AnthropicModel { get; set; } = ApiCatalog.Anthropic.DefaultModel;

    /// <summary>OpenAI model (e.g. "gpt-6.2-astra").</summary>
    public string OpenAIModel { get; set; } = ApiCatalog.OpenAI.DefaultModel;

    /// <summary>Google model (e.g. "gemini-3.8-flash").</summary>
    public string GoogleModel { get; set; } = ApiCatalog.Google.DefaultModel;

    /// <summary>The model chosen for <paramref name="provider"/>.</summary>
    public string ApiModel(string provider) => provider switch
    {
        ApiCatalog.AnthropicId => AnthropicModel,
        ApiCatalog.OpenAIId => OpenAIModel,
        ApiCatalog.GoogleId => GoogleModel,
        _ => Model,
    };

    public void SetApiModel(string provider, string model)
    {
        switch (provider)
        {
            case ApiCatalog.AnthropicId: AnthropicModel = model; break;
            case ApiCatalog.OpenAIId: OpenAIModel = model; break;
            case ApiCatalog.GoogleId: GoogleModel = model; break;
            default: Model = model; break;
        }
    }

    /// <summary>Whether an AI provider's API writes the details (rather than the model on this computer).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesApi => !string.Equals(Provider, ApiCatalog.Local, StringComparison.OrdinalIgnoreCase);
}

public sealed class ScreenshotOptions
{
    /// <summary>Capture the foreground window with <see cref="Hotkey"/> while a meeting is being recorded.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Global shortcut, e.g. "Shift+Win+X" or "Ctrl+Alt+S" (modifiers: Ctrl, Alt, Shift, Win).</summary>
    public string Hotkey { get; set; } = "Shift+Win+X";

    /// <summary>Play a short, quiet sound when a screenshot is saved (and a different one when it fails).</summary>
    public bool Sound { get; set; } = true;

    /// <summary>Briefly outline the captured window (blue when saved, red when it failed).</summary>
    public bool Flash { get; set; } = true;
}

public sealed class RetentionOptions
{
    /// <summary>Delete data older than this many days. 0 = keep everything forever.</summary>
    public int Days { get; set; } = 30;

    /// <summary>Delete old transcripts (only files written by Earshot).</summary>
    public bool DeleteTranscripts { get; set; } = true;

    /// <summary>Delete old recordings (sessions already transcribed or failed; pending ones are always kept).</summary>
    public bool DeleteAudio { get; set; } = true;

    /// <summary>
    /// Delete the MP3s next to old transcripts even when the transcripts are kept (with <see cref="DeleteTranscripts"/>
    /// they go together anyway).
    /// </summary>
    public bool DeleteTranscriptAudio { get; set; }
}

public sealed class ModelOptions
{
    /// <summary>Catalog name of the Whisper model (see <c>earshot models list</c>).</summary>
    public string Name { get; set; } = "large-v3-q5_0";

    /// <summary>Optional explicit path to a ggml model file. When empty, the catalog name is resolved inside the models folder.</summary>
    public string? Path { get; set; }

    /// <summary>Folder for downloaded models (Whisper, VAD, diarization; ~1 GB+). Empty = %LOCALAPPDATA%\Earshot\models.</summary>
    public string? Directory { get; set; }

    /// <summary>Native runtimes to try, in order. Valid values: Cuda, Cuda12, Vulkan, Cpu, CpuNoAvx.</summary>
    public List<string> Runtimes { get; set; } = ["Cuda", "Vulkan", "Cpu"];

    public bool UseGpu { get; set; } = true;

    /// <summary>
    /// GPU to use when there are several (e.g. an Intel integrated GPU and an NVIDIA one): its index as listed in the
    /// log. -1 = automatic, which prefers a dedicated GPU over an integrated one.
    /// </summary>
    public int GpuDevice { get; set; } = -1;

    /// <summary>Flash attention on the GPU: faster, same text.</summary>
    public bool FlashAttention { get; set; } = true;

    /// <summary>CPU threads used by Whisper. 0 = automatic.</summary>
    public int Threads { get; set; }

    /// <summary>Use the Silero voice-activity-detection model to skip silence before transcribing.</summary>
    public bool UseVad { get; set; } = true;
}

public sealed class TranscriptionOptions
{
    /// <summary>
    /// Transcribe meetings. When false Earshot only records: the audio in <see cref="OutputOptions.TranscriptAudio"/> is
    /// saved in the session's folder (for another machine or tool to transcribe) and no model is needed.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>ISO 639-1 language code (e.g. "pt", "en") or "auto" for detection.</summary>
    public string Language { get; set; } = "auto";

    /// <summary>Optional text that primes Whisper with vocabulary (names, products, jargon).</summary>
    public string? InitialPrompt { get; set; }

    /// <summary>
    /// Words Whisper should spell exactly like this: names, clients, systems, acronyms (e.g. "Braskem", "NFS-e").
    /// They are added to the prompt; Whisper reads about 220 tokens of it, so keep the list to the words it gets wrong.
    /// Manage it with "earshot vocabulary".
    /// </summary>
    public List<string> Vocabulary { get; set; } = [];

    /// <summary>
    /// Beam-search width: Whisper weighs this many alternatives before picking each word. 1 = greedy (fastest, the
    /// default): on real meetings 5 was ~40% slower without being more accurate, and now and then dropped a phrase.
    /// </summary>
    public int BeamSize { get; set; } = 1;

    /// <summary>Drops well-known Whisper hallucinations such as "Thanks for watching".</summary>
    public bool FilterHallucinations { get; set; } = true;

    /// <summary>
    /// Transcribes the meeting while it is recorded, a minute or two behind, so the transcript is ready soon
    /// after it ends. Turn it off if the PC (without a GPU) struggles during calls.
    /// </summary>
    public bool WhileRecording { get; set; } = true;

    /// <summary>
    /// With <see cref="WhileRecording"/>, also transcribe while the laptop runs on its battery. Off: nothing is
    /// transcribed during the meeting on battery; once plugged in, the next pass catches up on everything since.
    /// </summary>
    public bool WhileRecordingOnBattery { get; set; } = true;

    /// <summary>Drops "me" lines that are just the speakers' sound picked up by the microphone (no headphones).</summary>
    public bool RemoveEcho { get; set; } = true;

    /// <summary>Tell apart the other participants ("Speaker 1", "Speaker 2"...) with local speaker diarization.</summary>
    public bool Diarization { get; set; }

    /// <summary>Also diarize the microphone track (in-person meetings where everyone shares one microphone).</summary>
    public bool DiarizeMicrophone { get; set; }

    /// <summary>Expected number of other speakers; 0 = detect automatically.</summary>
    public int Speakers { get; set; }

    /// <summary>
    /// A track is diarized in windows this long, each as soon as it is recorded, and their speakers are joined by
    /// voice: when a meeting ends only its last window is left. 0 = the whole track at once, after the meeting.
    /// </summary>
    public int DiarizationWindowMinutes { get; set; } = 10;

    /// <summary>
    /// Clustering threshold for automatic detection: higher = fewer speakers. Applies within each window a track is
    /// diarized in and when the windows' speakers are joined.
    /// </summary>
    public float DiarizationThreshold { get; set; } = 0.5f;

    /// <summary>
    /// How alike (cosine, 0-1) a speaker's voice must be to one taught with "earshot voices add" to get that
    /// person's name instead of "Speaker N". Higher = fewer, safer names. Calibrated on real calls: from
    /// 0.95 no one got a wrong name; below it, different people started to.
    /// </summary>
    public float VoiceThreshold { get; set; } = 0.95f;
}

[JsonConverter(typeof(JsonStringEnumConverter<TriggerMode>))]
public enum TriggerMode
{
    /// <summary>Record while any (non-ignored) application is using the microphone.</summary>
    MicActivity,

    /// <summary>Record all the time, in fixed-size chunks.</summary>
    Continuous,
}

public sealed class TriggerOptions
{
    public TriggerMode Mode { get; set; } = TriggerMode.MicActivity;

    public int PollSeconds { get; set; } = 2;

    /// <summary>
    /// A session only starts after an app has held the microphone for this long, so mic tests and short voice
    /// messages do not start one. The first seconds of a meeting are not recorded. 0 = start right away.
    /// </summary>
    public int StartSeconds { get; set; }

    /// <summary>A session only ends after the microphone has been released for this long.</summary>
    public int GraceSeconds { get; set; } = 20;

    /// <summary>
    /// The meeting ends when the app lets go of the microphone: what was recorded during <see cref="GraceSeconds"/> is cut
    /// off. Off: it stays at the end of the recording and is transcribed.
    /// </summary>
    public bool CutAfterRelease { get; set; }

    /// <summary>Sessions shorter than this are discarded.</summary>
    public int MinSessionSeconds { get; set; } = 60;

    /// <summary>Applications whose microphone usage never starts a session (substring match, case-insensitive).</summary>
    public List<string> IgnoredApps { get; set; } = ["earshot", "handy", "typeless", "SpeechUXWiz", "WindowsSoundRecorder", "VoiceRecorder"];

    /// <summary>When not empty, only these applications start a session (substring match, case-insensitive).</summary>
    public List<string> OnlyApps { get; set; } = [];

    /// <summary>Chunk length used by <see cref="TriggerMode.Continuous"/>.</summary>
    public int ChunkMinutes { get; set; } = 15;
}

public sealed class AudioOptions
{
    /// <summary>
    /// Microphone device id or part of its name. Empty = the one the meeting app captures from (followed when it
    /// changes), else the Windows default communications microphone.
    /// </summary>
    public string? MicDevice { get; set; }

    /// <summary>Record what the computer plays (the other participants).</summary>
    public bool CaptureSystemAudio { get; set; } = true;

    /// <summary>
    /// Output device id or part of its name to loop back. Empty = the Windows default output (followed when it
    /// changes), or the one the meeting app plays on when <see cref="FollowAppOutput"/> is on.
    /// </summary>
    public string? SystemDevice { get; set; }

    /// <summary>
    /// Record the other participants from the output the meeting app plays on (a headset picked only in Teams), and
    /// follow it when it changes mid-call, instead of the Windows default output. Off by default: the default output
    /// is what has always been recorded. Ignored when <see cref="SystemDevice"/> pins an output.
    /// </summary>
    public bool FollowAppOutput { get; set; }

    /// <summary>
    /// Keep the WAV files after a successful transcription (in <see cref="OutputOptions.AudioDir"/>, linked from the
    /// transcript, until retention deletes them) so a doubtful passage can be listened to or transcribed again.
    /// </summary>
    public bool KeepAudio { get; set; } = true;
}

[JsonConverter(typeof(JsonStringEnumConverter<OutputFormat>))]
public enum OutputFormat
{
    Markdown,
    Text,
}

public sealed class OutputOptions
{
    public string TranscriptsDir { get; set; } = EarshotPaths.DefaultTranscriptsDir;

    public string AudioDir { get; set; } = EarshotPaths.DefaultAudioDir;

    /// <summary><see cref="TranscriptsDir"/> with its environment variables (%USERPROFILE%...) expanded: the folder itself.</summary>
    [JsonIgnore]
    public string ExpandedTranscriptsDir => Environment.ExpandEnvironmentVariables(TranscriptsDir);

    /// <summary><see cref="AudioDir"/> with its environment variables expanded: the folder itself.</summary>
    [JsonIgnore]
    public string ExpandedAudioDir => Environment.ExpandEnvironmentVariables(AudioDir);

    /// <summary>
    /// Relative file name (without extension). Tokens: {date:format}, {time:format}, {app}, {title} (the meeting's
    /// name when the app shows it, e.g. "sprint-review"; dropped with the separator before it when unknown).
    /// </summary>
    public string FileNameTemplate { get; set; } = Configuration.FileNameTemplate.Default;

    public OutputFormat Format { get; set; } = OutputFormat.Markdown;

    public string MeLabel { get; set; } = "Me";

    public string OthersLabel { get; set; } = "Others";

    /// <summary>Label of diarized speakers; "{n}" is the speaker number (e.g. "Pessoa {n}").</summary>
    public string SpeakerLabelTemplate { get; set; } = "Speaker {n}";

    /// <summary>
    /// Names the user gave apps, by the short name detection gives them ("ms-teams"): what Earshot shows instead of the
    /// ones it knows (<see cref="Detection.AppNames"/>). Files, search and the MCP server keep the short name.
    /// </summary>
    public Dictionary<string, string> AppNames { get; set; } = [];

    /// <summary>Show Windows notifications from the tray icon (recording started, transcript ready).</summary>
    public bool Notifications { get; set; } = true;

    /// <summary>
    /// Audio saved next to each transcript, named after it: "Meeting" (both sides mixed, "0902-teams.mp3"),
    /// "Me" ("0902-teams.me.mp3") and "Others" ("0902-teams.others.mp3"). Empty = none.
    /// </summary>
    public List<string> TranscriptAudio { get; set; } = [TranscriptAudioKinds.Meeting];

    /// <summary>Format of the audio saved next to the transcript: Mp3 (about 20 MB per hour) or Wav (about 115 MB per hour).</summary>
    public AudioFileFormat TranscriptAudioFormat { get; set; } = AudioFileFormat.Mp3;

    /// <summary>
    /// Command run (through cmd.exe, hidden) after a meeting is finished: its transcript is written, or its audio is
    /// saved when transcription is off. It gets the details as environment variables (EARSHOT_SESSION_ID,
    /// EARSHOT_SESSION_DIR, EARSHOT_TRANSCRIPT, EARSHOT_APP, EARSHOT_STARTED_AT, EARSHOT_ENDED_AT). Empty = none.
    /// </summary>
    public string? OnSessionComplete { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<AudioFileFormat>))]
public enum AudioFileFormat
{
    Mp3,
    Wav,
}

/// <summary>Values of <see cref="OutputOptions.TranscriptAudio"/>.</summary>
public static class TranscriptAudioKinds
{
    public const string Meeting = "Meeting";
    public const string Me = "Me";
    public const string Others = "Others";

    public static readonly IReadOnlyList<string> All = [Meeting, Me, Others];

    /// <summary>Whether <paramref name="kind"/> is one of <see cref="All"/> (in any case).</summary>
    public static bool IsKnown(string kind) => All.Contains(kind, StringComparer.OrdinalIgnoreCase);

    /// <summary>The kinds of a comma-separated list ("Meeting, Me"), as written; empty entries are left out.</summary>
    public static List<string> Split(string text) => [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>The kinds of a comma-separated list; false when one of them is unknown (an empty list is fine).</summary>
    public static bool TryParse(string text, out List<string> kinds)
    {
        kinds = Split(text);
        return kinds.All(IsKnown);
    }
}

public sealed class UpdateOptions
{
    /// <summary>Check GitHub Releases for new versions while running.</summary>
    public bool AutoCheck { get; set; } = true;

    /// <summary>
    /// Install new versions automatically (only when no meeting is being recorded or transcribed). Off by default: the
    /// user asks for the update ("Check for updates" in the app, or "earshot update").
    /// </summary>
    public bool AutoInstall { get; set; }

    public int CheckIntervalHours { get; set; } = 6;

    public bool IncludePrereleases { get; set; }

    /// <summary>GitHub repository ("owner/name") that publishes releases.</summary>
    public string Repository { get; set; } = "altair-sossai/earshot";
}
