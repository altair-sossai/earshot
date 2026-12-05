using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class RecordingsMoveSettings : CommandSettings
{
    [CommandArgument(0, "<FOLDER>")]
    [Description(@"New recordings folder, e.g. E:\Earshot\recordings. Environment variables are allowed.")]
    public string Folder { get; init; } = "";
}

/// <summary>Moves the recordings (including ones still to be transcribed) and sets Output.AudioDir.</summary>
public sealed class RecordingsMoveCommand : Command<RecordingsMoveSettings>
{
    public override int Execute(CommandContext context, RecordingsMoveSettings settings, CancellationToken cancellationToken)
    {
        if (SingleInstance.IsRunningElsewhere())
        {
            Ui.Error("Close Earshot first (it may be recording), then run this command again.");
            return 1;
        }

        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        var sessions = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir));
        var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.Folder));
        IReadOnlyList<SessionInfo> moved = [];
        try
        {
            AnsiConsole.Status().Start("Moving recordings...", status =>
            {
                moved = sessions.MoveAll(to, id => status.Status($"Moving {Markup.Escape(id)}..."));
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error($"Could not move the recordings: {ex.Message}. Those already moved are in {to}; run the command again to move the rest.");
            return 1;
        }

        options.Output.AudioDir = settings.Folder;
        store.Save(options);
        Ui.Success($"Recordings folder is now {to} ({moved.Count} recording(s) moved).");
        return 0;
    }
}

public sealed class RecordingsExportSettings : CommandSettings
{
    [CommandOption("--audio <KINDS>")]
    [Description("What to save, comma-separated: Meeting (both sides mixed), Me, Others. Default: Output.TranscriptAudio.")]
    public string? Audio { get; init; }

    [CommandOption("--format <FORMAT>")]
    [Description("Mp3 or Wav. Default: Output.TranscriptAudioFormat.")]
    public AudioFileFormat? Format { get; init; }
}

/// <summary>Saves the audio of meetings transcribed earlier next to their transcripts and links it from them.</summary>
public sealed class RecordingsExportCommand : Command<RecordingsExportSettings>
{
    public override int Execute(CommandContext context, RecordingsExportSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var kinds = settings.Audio is null
            ? options.Output.TranscriptAudio
            : settings.Audio.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        var unknown = kinds.FirstOrDefault(k => !TranscriptAudioKinds.All.Contains(k, StringComparer.OrdinalIgnoreCase));
        if (unknown is not null || kinds.Count == 0)
        {
            Ui.Error($"Choose the audio to save: {string.Join(", ", TranscriptAudioKinds.All)}.");
            return 1;
        }

        var format = settings.Format ?? options.Output.TranscriptAudioFormat;
        var sessions = new SessionStore(Environment.ExpandEnvironmentVariables(options.Output.AudioDir)).All()
            .Where(s => s.Status == SessionStatus.Done && s.TranscriptPath is not null && File.Exists(s.TranscriptPath))
            .Where(s => !MeetingAudioExporter.FilesOf(s.TranscriptPath!).Any())
            .ToList();
        if (sessions.Count == 0)
        {
            Ui.Success("Every transcript with a recording already has its audio next to it.");
            return 0;
        }

        var exported = 0;
        AnsiConsole.Status().Start("Saving audio...", status =>
        {
            foreach (var session in sessions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var transcript = session.TranscriptPath!;
                status.Status($"Saving the audio of {Markup.Escape(Path.GetFileName(transcript))}...");
                foreach (var track in session.Tracks)
                {
                    WavFile.RepairHeader(Path.Combine(session.Directory, track.FileName));
                }

                var basePath = Path.Combine(Path.GetDirectoryName(transcript)!, Path.GetFileNameWithoutExtension(transcript));
                var files = MeetingAudioExporter.Export(session, basePath, kinds, format);
                if (files.Count > 0)
                {
                    TranscriptWriter.LinkAudioFiles(transcript, files);
                    exported++;
                    AnsiConsole.MarkupLine($"  {Markup.Escape(transcript)} [grey]->[/] {Markup.Escape(string.Join(", ", files.Select(Path.GetFileName)))}");
                }
            }
        });

        Ui.Success($"Saved the audio of {exported} meeting(s) next to their transcripts.");
        return 0;
    }
}
