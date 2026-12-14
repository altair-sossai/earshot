using System.Text.Json;
using System.Text.Json.Serialization;

namespace Earshot.Core.Configuration;

public sealed class ConfigStore(string path)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public ConfigStore() : this(EarshotPaths.ConfigFile)
    {
    }

    public string Path { get; } = path;

    public bool Exists => File.Exists(Path);

    /// <summary>Loads the configuration, or returns a new install's when the file does not exist yet.</summary>
    public EarshotOptions Load()
    {
        if (!Exists)
        {
            return EarshotOptions.ForNewInstall();
        }

        try
        {
            var json = File.ReadAllText(Path);
            var options = JsonSerializer.Deserialize<EarshotOptions>(json, JsonOptions) ?? new EarshotOptions();
            if (options.Output.FileNameTemplate == FileNameTemplate.LegacyDefault)
            {
                // Saved by the setup with the old default, not chosen: follow the new default (meeting titles).
                options.Output.FileNameTemplate = FileNameTemplate.Default;
            }

            return options;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Invalid configuration file '{Path}': {ex.Message}", ex);
        }
    }

    public void Save(EarshotOptions options)
    {
        var directory = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        SafeFile.WriteAllTextAtomic(Path, Serialize(options));
    }

    public static string Serialize(EarshotOptions options) => JsonSerializer.Serialize(options, JsonOptions);
}
