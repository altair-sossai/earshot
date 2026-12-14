using Earshot.Core.Configuration;

namespace Earshot.App.Services;

/// <summary>The result of saving a change.</summary>
public sealed record SaveResult(bool Saved, IReadOnlyList<string> Errors, bool NeedsRestart);

/// <summary>
/// Reads and writes the same configuration file as "earshot config set". The recorder applies a saved change
/// within a few seconds; a few settings (folders of recordings, how meetings are detected...) need a restart.
/// </summary>
public class SettingsService(ConfigStore? store = null)
{
    private readonly ConfigStore _store = store ?? new ConfigStore();
    private EarshotOptions _saved = new();

    public string Path => _store.Path;

    public bool Exists => _store.Exists;

    /// <summary>The settings being edited. Change them, then call <see cref="Save"/>.</summary>
    public EarshotOptions Options { get; private set; } = new();

    /// <summary>Raised after the settings were (re)loaded from the file, e.g. changed by the command line.</summary>
    public event Action? Reloaded;

    public void Load()
    {
        Options = _store.Exists ? _store.Load() : new EarshotOptions();
        _saved = Clone(Options);
        Reloaded?.Invoke();
    }

    /// <summary>Reloads when the file changed since it was last read or written (e.g. by "earshot config set").</summary>
    public bool ReloadIfChanged()
    {
        if (!_store.Exists)
        {
            return false;
        }

        try
        {
            var onDisk = _store.Load();
            if (LiveConfig.Changed(onDisk, _saved).Count == 0)
            {
                return false;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            return false; // being written, or broken by hand: keep what we have
        }

        Load();
        return true;
    }

    /// <summary>Validates and writes <see cref="Options"/>; on errors the file is left as it was.</summary>
    public SaveResult Save()
    {
        var errors = ConfigValidator.Validate(Options);
        if (errors.Count > 0)
        {
            return new SaveResult(false, errors, false);
        }

        var changed = LiveConfig.Changed(_saved, Options);
        _store.Save(Options);
        _saved = Clone(Options);
        return new SaveResult(true, [], changed.Any(LiveConfig.IsRestartOnly));
    }

    /// <summary>Applies <paramref name="edit"/> and saves; when the result is invalid, undoes it.</summary>
    public SaveResult Edit(Action<EarshotOptions> edit)
    {
        edit(Options);
        var result = Save();
        if (!result.Saved)
        {
            Options = Clone(_saved);
            Reloaded?.Invoke();
        }

        return result;
    }

    /// <summary>A copy of the settings with <paramref name="edit"/> applied, neither kept nor saved, and what is wrong with it.</summary>
    public (EarshotOptions Options, IReadOnlyList<string> Errors) Preview(Action<EarshotOptions> edit)
    {
        var options = Clone(Options);
        edit(options);
        return (options, ConfigValidator.Validate(options));
    }

    private static EarshotOptions Clone(EarshotOptions options) =>
        System.Text.Json.JsonSerializer.Deserialize<EarshotOptions>(ConfigStore.Serialize(options), ConfigStore.JsonOptions)!;
}
