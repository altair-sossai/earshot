using System.Text.Json;
using System.Text.Json.Nodes;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Configuration;

/// <summary>
/// Applies a changed configuration to the running recorder. Every component reads its section from the shared
/// <see cref="EarshotOptions"/> when it next needs it (next meeting, next transcription), so swapping sections is
/// enough. Settings the running loops are built on keep their value until Earshot restarts.
/// </summary>
public static class LiveConfig
{
    /// <summary>
    /// Settings that only take effect after a restart ("Section.Key", or "Section.*"), each with how its running value
    /// is put back into the options read from the file. A whole section ("Section.*") has none: it is never swapped.
    /// </summary>
    private static readonly (string Key, Action<EarshotOptions, EarshotOptions>? Keep)[] RestartOnlySettings =
    [
        ("Trigger.Mode", (current, fresh) => fresh.Trigger.Mode = current.Trigger.Mode),
        ("Trigger.PollSeconds", (current, fresh) => fresh.Trigger.PollSeconds = current.Trigger.PollSeconds),
        ("Trigger.ChunkMinutes", (current, fresh) => fresh.Trigger.ChunkMinutes = current.Trigger.ChunkMinutes),
        ("Output.AudioDir", (current, fresh) => fresh.Output.AudioDir = current.Output.AudioDir),
        ("Screenshots.*", null),
        ("Updates.*", null),
    ];

    /// <summary>Settings that only take effect after a restart ("Section.Key", or "Section.*").</summary>
    public static readonly IReadOnlyList<string> RestartOnly = [.. RestartOnlySettings.Select(s => s.Key)];

    public sealed record Result(IReadOnlyList<string> Applied, IReadOnlyList<string> NeedRestart);

    /// <summary>
    /// Swaps the sections of <paramref name="current"/> for those of <paramref name="fresh"/> when a live setting changed.
    /// <paramref name="fresh"/> is changed too: it takes back the running values of what needs a restart, since its
    /// sections become the running ones.
    /// </summary>
    public static Result Apply(EarshotOptions current, EarshotOptions fresh)
    {
        var changed = Changed(current, fresh);
        var needRestart = changed.Where(IsRestartOnly).ToList();
        var applied = changed.Except(needRestart).ToList();
        if (applied.Count == 0)
        {
            return new Result(applied, needRestart);
        }

        // Keep the running values of what needs a restart, take everything else.
        foreach (var (_, keep) in RestartOnlySettings)
        {
            keep?.Invoke(current, fresh);
        }

        current.Model = fresh.Model;
        current.Transcription = fresh.Transcription;
        current.Trigger = fresh.Trigger;
        current.Audio = fresh.Audio;
        current.Output = fresh.Output;
        current.Retention = fresh.Retention;
        current.Details = fresh.Details;
        current.TaskDetection = fresh.TaskDetection;
        return new Result(applied, needRestart);
    }

    /// <summary>"Section.Key" of every setting that differs.</summary>
    public static IReadOnlyList<string> Changed(EarshotOptions a, EarshotOptions b)
    {
        var left = JsonSerializer.SerializeToNode(a, ConfigStore.JsonOptions)!.AsObject();
        var right = JsonSerializer.SerializeToNode(b, ConfigStore.JsonOptions)!.AsObject();
        var changed = new List<string>();
        foreach (var (section, value) in left)
        {
            if (value is not JsonObject leftSection || right[section] is not JsonObject rightSection)
            {
                continue;
            }

            foreach (var (key, leftValue) in leftSection)
            {
                if (!JsonNode.DeepEquals(leftValue, rightSection[key]))
                {
                    changed.Add($"{section}.{key}");
                }
            }
        }

        return changed;
    }

    /// <summary>Whether a "Section.Key" setting only takes effect after a restart.</summary>
    public static bool IsRestartOnly(string key) =>
        RestartOnly.Any(r => r.EndsWith(".*", StringComparison.Ordinal)
            ? key.StartsWith(r[..^1], StringComparison.Ordinal)
            : key == r);
}

/// <summary>Watches the configuration file (by its timestamp) and applies valid changes to the running options.</summary>
public sealed class ConfigReloader(ConfigStore store, EarshotOptions current)
{
    private DateTime _lastWrite = Timestamp(store.Path);
    private readonly HashSet<string> _restartWarned = new(StringComparer.Ordinal);

    /// <summary>Raised after a change was applied, with what was applied and what waits for a restart.</summary>
    public event Action<LiveConfig.Result>? Applied;

    /// <summary>Checks the file; returns the result when a change was applied, null otherwise.</summary>
    public LiveConfig.Result? CheckNow()
    {
        var write = Timestamp(store.Path);
        if (write == _lastWrite)
        {
            return null;
        }

        EarshotOptions fresh;
        try
        {
            fresh = store.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Invalid JSON (or locked): keep the current configuration until the file changes again.
            Log.Warning($"Configuration changed but could not be read: {ex.Message}");
            _lastWrite = write;
            return null;
        }

        _lastWrite = write;
        var errors = ConfigValidator.Validate(fresh);
        if (errors.Count > 0)
        {
            Log.Warning($"Configuration changed but is invalid, keeping the current one: {string.Join(" ", errors)}");
            return null;
        }

        var result = LiveConfig.Apply(current, fresh);
        if (result.Applied.Count > 0)
        {
            Log.Info($"Configuration reloaded: {string.Join(", ", result.Applied)}.");
        }

        // Restart-only settings stay different until a restart: say so once per setting, not on every later edit.
        var newlyPending = result.NeedRestart.Where(_restartWarned.Add).ToList();
        if (newlyPending.Count > 0)
        {
            Log.Warning($"Restart Earshot to apply: {string.Join(", ", newlyPending)}.");
        }

        if (result.Applied.Count + newlyPending.Count == 0)
        {
            return null;
        }

        Applied?.Invoke(result);
        return result;
    }

    public async Task RunAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                CheckNow();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static DateTime Timestamp(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
}
