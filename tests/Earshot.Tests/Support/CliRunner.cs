using System.Diagnostics;
using Earshot.Core.Configuration;

namespace Earshot.Tests.Support;

/// <summary>What one run of the command line printed and returned.</summary>
public sealed record CliResult(int ExitCode, string Output)
{
    public override string ToString() => $"exit {ExitCode}:\n{Output}";
}

/// <summary>
/// Runs the real command line (earshot.exe, built next to the tests) in a folder of its own: EARSHOT_HOME keeps its
/// settings, recordings, transcripts, locks and stored keys apart from the user's, and EARSHOT_STARTUP_NAME keeps it
/// away from the real start-with-Windows entry.
/// </summary>
public sealed class CliRunner : IDisposable
{
    private readonly TempDirectory _home = new();

    public CliRunner()
    {
        StartupName = "EarshotTests." + Guid.NewGuid().ToString("N");
    }

    /// <summary>The Earshot folder of this runner (EARSHOT_HOME).</summary>
    public string Home => _home.Path;

    public string ConfigPath => _home.Combine("config.json");

    public string StartupName { get; }

    public string Combine(params string[] parts) => _home.Combine(parts);

    /// <summary>Writes the settings the command line reads, starting from the defaults.</summary>
    public EarshotOptions Configure(Action<EarshotOptions> edit)
    {
        var options = new EarshotOptions();
        options.Output.TranscriptsDir = Combine("transcripts");
        options.Output.AudioDir = Combine("recordings");
        options.Model.Directory = Combine("models");
        options.Updates.AutoCheck = false;
        edit(options);
        new ConfigStore(ConfigPath).Save(options);
        return options;
    }

    public EarshotOptions Options => new ConfigStore(ConfigPath).Load();

    public CliResult Run(params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "earshot.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, // what the command line writes, not the console code page
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment[EarshotPaths.HomeVariable] = Home;
        start.Environment.Remove(EarshotPaths.ConfigVariable);
        start.Environment["EARSHOT_STARTUP_NAME"] = StartupName;
        start.Environment["EARSHOT_LANG"] = "en";
        start.Environment["NO_COLOR"] = "1";
        start.Environment["COLUMNS"] = "240";

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"earshot {string.Join(' ', args)} did not finish.");
        }

        // Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
        return new CliResult(process.ExitCode, System.Text.RegularExpressions.Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
    }

    public void Dispose() => _home.Dispose();
}
