using System.Text;
using Earshot.Cli.Background;
using Earshot.Cli.Commands;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;
using Earshot.Core.Updates;
using Spectre.Console;
using Spectre.Console.Cli;

Console.OutputEncoding = new UTF8Encoding(false);
ConsoleWindow.DisableQuickEdit();
Console.Title = $"Earshot {AppInfo.Version}";
Log.Prune();

// "--after-update <pid>" is appended by the previous version after a self-update.
var arguments = AfterUpdate.Strip(args, out var previousProcessId);
if (previousProcessId is not null)
{
    new UpdateService().CleanUpAfterUpdate(previousProcessId);
    Log.Info($"Updated to {AppInfo.Version}.");
}
else
{
    new UpdateService().CleanUpOldVersion();
}

var app = new CommandApp();
app.SetDefaultCommand<RunCommand>();
app.Configure(config =>
{
    config.SetApplicationName("earshot");
    config.SetApplicationVersion(AppInfo.Version);
    config.UseStrictParsing(); // a mistyped option (cleanup --dryrun) stops the command instead of being ignored
    config.SetExceptionHandler((ex, _) =>
    {
        // Wrong input (an unknown option, a value a command refuses) is the user's to fix, not an error of Earshot's.
        if (ex is not CommandParseException and not CommandRuntimeException)
        {
            Log.Error("Unhandled error.", ex);
            Log.Exception("Unhandled error details:", ex);
        }

        Ui.Error(ex.Message);
        return 1;
    });

    config.AddCommand<RunCommand>("run")
        .WithDescription("Record + transcribe meetings automatically in the background (tray icon) and show the dashboard (default).")
        .WithExample("run")
        .WithExample("run", "--background")
        .WithExample("run", "--foreground");
    config.AddCommand<StopCommand>("stop").WithDescription("Stop the background recorder.");
    config.AddCommand<RecordCommand>("record")
        .WithDescription("Record now (until Enter or --seconds) and transcribe.")
        .WithExample("record", "--label", "planning");
    config.AddCommand<TranscribeCommand>("transcribe")
        .WithDescription("Transcribe an existing audio file (wav, mp3, m4a...).")
        .WithExample("transcribe", "meeting.m4a");
    config.AddBranch("config", branch =>
    {
        branch.SetDescription("Show or change the configuration.");
        branch.SetDefaultCommand<ConfigWizardCommand>();
        branch.AddCommand<ConfigWizardCommand>("wizard").WithDescription("Interactive setup (default).");
        branch.AddCommand<ConfigShowCommand>("show").WithDescription("Print every setting.");
        branch.AddCommand<ConfigSetCommand>("set").WithDescription("Change one setting.").WithExample("config", "set", "Transcription.Language", "pt");
        branch.AddCommand<ConfigPathCommand>("path").WithDescription("Print the configuration file path.");
    });
    config.AddCommand<SearchCommand>("search")
        .WithDescription("Find what was said in past meetings (transcripts and summaries).")
        .WithExample("search", "deploy", "\"nota fiscal\"", "--since", "7d");
    config.AddCommand<McpCommand>("mcp")
        .WithDescription("The MCP server AI agents start to search and read your meetings ('earshot connect' sets it up).");
    config.AddBranch("voices", branch =>
    {
        branch.SetDescription("People Earshot names by voice instead of \"Speaker N\" (needs diarization).");
        branch.SetDefaultCommand<VoicesListCommand>();
        branch.AddCommand<VoicesListCommand>("list").WithDescription("List the known voices (default).");
        branch.AddCommand<VoicesAddCommand>("add")
            .WithDescription("Learn a person's voice from a past meeting or a recording of them.")
            .WithExample("voices", "add", "Ana", "--transcript", "1400-ms-teams.md", "--speaker", "\"Speaker 2\"")
            .WithExample("voices", "add", "Ana", "--audio", "ana.m4a");
        branch.AddCommand<VoicesRemoveCommand>("remove").WithDescription("Forget a person's voice.");
    });
    config.AddCommand<DevicesCommand>("devices").WithDescription("List microphones and speakers.");
    config.AddBranch("models", branch =>
    {
        branch.SetDescription("List or download Whisper models.");
        branch.SetDefaultCommand<ModelsListCommand>();
        branch.AddCommand<ModelsListCommand>("list").WithDescription("List available models.");
        branch.AddCommand<ModelsDownloadCommand>("download").WithDescription("Download a model (default: the configured one).");
        branch.AddCommand<ModelsMoveCommand>("move")
            .WithDescription("Move downloaded models to another folder and use it from now on.")
            .WithExample("models", "move", @"E:\Earshot\models");
    });
    config.AddBranch("recordings", branch =>
    {
        branch.SetDescription("Where the audio is recorded and kept.");
        branch.AddCommand<RecordingsMoveCommand>("move")
            .WithDescription("Move the recordings to another folder and record there from now on.")
            .WithExample("recordings", "move", @"E:\Earshot\recordings");
        branch.AddCommand<RecordingsExportCommand>("export")
            .WithDescription("Save the audio of meetings transcribed earlier next to their transcripts (as new meetings get it).")
            .WithExample("recordings", "export")
            .WithExample("recordings", "export", "--audio", "Meeting,Me,Others", "--format", "Wav");
    });
    config.AddBranch("startup", branch =>
    {
        branch.SetDescription("Start Earshot automatically with Windows.");
        branch.SetDefaultCommand<StartupStatusCommand>();
        branch.AddCommand<StartupEnableCommand>("enable").WithDescription("Start in the background (tray icon) at logon.");
        branch.AddCommand<StartupDisableCommand>("disable").WithDescription("Do not start at logon.");
        branch.AddCommand<StartupStatusCommand>("status").WithDescription("Show whether start-up is enabled.");
    });
    config.AddCommand<UpdateCommand>("update").WithDescription("Check for and install a new version.");
    config.AddCommand<ConnectCommand>("connect")
        .WithDescription("Connect Claude or Codex to your meetings: they can search and read them when you ask (MCP server and skill).")
        .WithExample("connect", "claude")
        .WithExample("connect", "all")
        .WithExample("connect", "codex", "--remove");
    config.AddBranch("skill", branch =>
    {
        branch.SetDescription("Agent skill (Claude Code, Codex, Copilot, Gemini CLI, Cursor, Antigravity) that turns a transcript into the work to do in your project.");
        branch.SetDefaultCommand<SkillInstallCommand>();
        branch.AddCommand<SkillInstallCommand>("install")
            .WithDescription("Install the 'analyze-meeting' skill for the coding agents on this computer (user profile, or --project).")
            .WithExample("skill", "install")
            .WithExample("skill", "install", "--agent", "all")
            .WithExample("skill", "install", "--project", @"D:\Projects\client-api");
        branch.AddCommand<SkillRemoveCommand>("remove")
            .WithDescription("Remove the skill from your user profile, for every agent (a file you changed stays).");
    });
    config.AddBranch("vocabulary", branch =>
    {
        branch.SetDescription("Names and terms Whisper should spell exactly (clients, systems, acronyms).");
        branch.SetDefaultCommand<VocabularyListCommand>();
        branch.AddCommand<VocabularyListCommand>("list").WithDescription("Show the vocabulary.");
        branch.AddCommand<VocabularyAddCommand>("add")
            .WithDescription("Add terms (applies from the next meeting).")
            .WithExample("vocabulary", "add", "Braskem", "\"Nota do Milhão\"", "NFS-e");
        branch.AddCommand<VocabularyRemoveCommand>("remove")
            .WithDescription("Remove terms.")
            .WithExample("vocabulary", "remove", "Braskem");
    });
    config.AddBranch("gpu", branch =>
    {
        branch.SetDescription("Which GPU transcribes, and the optional CUDA runtime for NVIDIA GPUs.");
        branch.SetDefaultCommand<GpuStatusCommand>();
        branch.AddCommand<GpuStatusCommand>("status").WithDescription("Show the GPU, the runtime used and whether CUDA is installed.");
        branch.AddCommand<GpuInstallCommand>("install").WithDescription("Download the CUDA runtime (~600 MB, NVIDIA GPUs): about twice as fast as Vulkan.");
        branch.AddCommand<GpuRemoveCommand>("remove").WithDescription("Delete the CUDA runtime.");
    });
    config.AddBranch("details", branch =>
    {
        branch.SetDescription("Subject, tags, people and a short summary of each meeting, written by a local language model or an AI provider's API.");
        branch.SetDefaultCommand<DetailsModelsCommand>();
        branch.AddCommand<DetailsModelsCommand>("models").WithDescription("List the local language models and the AI providers' models (default).");
        branch.AddCommand<DetailsDownloadCommand>("download")
            .WithDescription("Download llama.cpp and a language model (3 to 6 GB).")
            .WithExample("details", "download", "qwen3.5-9b");
        branch.AddCommand<DetailsRunCommand>("run")
            .WithDescription("Write the details of the meetings that have none (or of the given transcripts).")
            .WithExample("details", "run", "--since", "7d")
            .WithExample("details", "run", "--provider", "anthropic", "--model", "claude-haiku-5-5");
        branch.AddCommand<DetailsKeyCommand>("key")
            .WithDescription("Show which AI providers have an API key saved, test them, or remove one. Keys are added only in the app (AI summaries page).")
            .WithExample("details", "key", "--test")
            .WithExample("details", "key", "openai", "--remove");
    });
    config.AddBranch("tasks", branch =>
    {
        branch.SetDescription("Task detection: tasks found in meetings while they happen, handed to the Codex or Claude app.");
        branch.AddCommand<TasksReplayCommand>("replay")
            .WithDescription("Try task detection on a recorded meeting, as if it were happening now (nothing of the meeting is changed).")
            .WithExample("tasks", "replay", "20261209-090057-ms-teams")
            .WithExample("tasks", "replay", "20261209-090057-ms-teams", "--speed", "4");
    });
    config.AddCommand<CleanupCommand>("cleanup")
        .WithDescription("Delete old audio, and old transcripts when they are not kept (Retention settings; runs automatically while 'run' is active).")
        .WithExample("cleanup", "--dry-run");
    config.AddCommand<StatusCommand>("status").WithDescription("Show configuration, pending sessions and recent transcripts.");
    config.AddCommand<PauseCommand>("pause")
        .WithDescription("Stop recording meetings for a while (default 60 minutes); also in the tray menu.")
        .WithExample("pause", "--minutes", "30");
    config.AddCommand<ResumeCommand>("resume").WithDescription("End a pause: record meetings again.");
    config.AddCommand<SkipCommand>("skip")
        .WithDescription("Stop recording the current meeting and delete it (it is not transcribed).")
        .WithExample("skip", "--yes");
    config.AddCommand<RetryCommand>("retry")
        .WithDescription("Transcribe again the meetings whose transcription failed (their audio is kept).")
        .WithExample("retry")
        .WithExample("retry", "--discard");
});

int exitCode;
try
{
    exitCode = await app.RunAsync(arguments);
}
finally
{
    EngineControl.Release();
}

if (RestartRequest.Pending is { } restart)
{
    var updater = new UpdateService();
    if (restart.NewExecutable is not null)
    {
        Log.Info($"Update install result: {updater.Install(restart.NewExecutable)}.");
    }

    updater.Restart(arguments, BackgroundMode.IsBackgroundProcess
        ? new Dictionary<string, string> { [BackgroundMode.Variable] = "1" }
        : null);
}

return exitCode;
