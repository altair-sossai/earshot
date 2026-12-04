using System.Diagnostics;
using System.Globalization;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Pipeline;

/// <summary>
/// Runs <see cref="OutputOptions.OnSessionComplete"/> after a meeting is finished, so another tool can pick it up
/// (copy it to another machine, add it to a notes app...). The details travel as environment variables, so paths
/// never need quoting in the command. A failing or slow command is logged and never affects the meeting.
/// </summary>
public static class SessionHook
{
    /// <summary>How long Earshot waits for the command before it stops watching it (the command keeps running).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(30);

    public const string SessionIdVariable = "EARSHOT_SESSION_ID";
    public const string SessionDirVariable = "EARSHOT_SESSION_DIR";
    public const string TranscriptVariable = "EARSHOT_TRANSCRIPT";
    public const string AppVariable = "EARSHOT_APP";
    public const string StartedAtVariable = "EARSHOT_STARTED_AT";
    public const string EndedAtVariable = "EARSHOT_ENDED_AT";

    /// <summary>The process to start: <c>cmd.exe /d /s /c "command"</c>, hidden, with the meeting's variables.</summary>
    public static ProcessStartInfo CreateStartInfo(string command, SessionInfo session, string? transcriptPath)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            // With /s, cmd removes only the outer quotes and runs the rest exactly as written.
            Arguments = $"/d /s /c \"{command}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Directory.Exists(session.Directory) ? session.Directory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };

        info.Environment[SessionIdVariable] = session.Id;
        info.Environment[SessionDirVariable] = session.Directory;
        info.Environment[AppVariable] = session.App;
        info.Environment[StartedAtVariable] = session.StartedAt.ToString("O", CultureInfo.InvariantCulture);
        info.Environment[EndedAtVariable] = (session.EndedAt ?? session.StartedAt).ToString("O", CultureInfo.InvariantCulture);
        if (string.IsNullOrEmpty(transcriptPath))
        {
            info.Environment.Remove(TranscriptVariable);
        }
        else
        {
            info.Environment[TranscriptVariable] = transcriptPath;
        }

        return info;
    }

    /// <summary>
    /// Runs the command and returns its exit code; null when there is no command, it could not start, or it is still
    /// running after <see cref="Timeout"/>. Never throws.
    /// </summary>
    public static async Task<int?> RunAsync(string? command, SessionInfo session, string? transcriptPath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        try
        {
            using var process = Process.Start(CreateStartInfo(command.Trim(), session, transcriptPath));
            if (process is null)
            {
                Log.Warning($"Session {session.Id}: OnSessionComplete could not be started.");
                return null;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                Log.Warning($"Session {session.Id}: OnSessionComplete is still running; no longer waiting for it.");
                return null;
            }

            if (process.ExitCode == 0)
            {
                Log.Info($"Session {session.Id}: OnSessionComplete finished.");
            }
            else
            {
                Log.Warning($"Session {session.Id}: OnSessionComplete exited with code {process.ExitCode}.");
            }

            return process.ExitCode;
        }
        catch (Exception ex)
        {
            Log.Error($"Session {session.Id}: OnSessionComplete failed.", ex);
            return null;
        }
    }
}
