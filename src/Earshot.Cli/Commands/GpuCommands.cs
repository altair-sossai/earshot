using System.ComponentModel;
using System.Text.RegularExpressions;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Transcription;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

/// <summary>Shows which GPU and runtime Whisper uses and whether the optional CUDA runtime is installed.</summary>
public sealed partial class GpuStatusCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        var nvidia = CudaRuntime.HasNvidiaDriver();
        var installed = CudaRuntime.IsInstalled(options.Model);
        var table = new Table().Border(TableBorder.Rounded).AddColumns("", "");
        table.AddRow("NVIDIA driver", nvidia ? "[green]found[/]" : "[grey]not found[/]");
        table.AddRow("CUDA runtime", installed
            ? $"[green]installed[/] in {Markup.Escape(CudaRuntime.Directory(options.Model))}"
            : $"[grey]not installed[/] ({CudaRuntime.DownloadSize / 1_000_000} MB download, 'earshot gpu install')");
        table.AddRow("Runtimes tried", Markup.Escape(string.Join(" > ", options.Model.Runtimes)));
        table.AddRow("GPU", options.Model.UseGpu
            ? options.Model.GpuDevice < 0 ? "automatic (prefers a dedicated GPU)" : $"device {options.Model.GpuDevice}"
            : "[yellow]off (Model.UseGpu = false)[/]");
        table.AddRow("Last used", Markup.Escape(LastLoaded() ?? "(no transcription yet)"));
        AnsiConsole.Write(table);

        if (nvidia && !installed && options.Model.UseGpu)
        {
            Ui.Info("An NVIDIA GPU is present: 'earshot gpu install' adds CUDA, about twice as fast as Vulkan on it.");
        }

        return 0;
    }

    /// <summary>The runtime and GPU of the last model load, from the newest log line "Loaded model ... on runtime ...".</summary>
    private static string? LastLoaded()
    {
        try
        {
            foreach (var file in new DirectoryInfo(Log.Directory).EnumerateFiles("earshot-*.log").OrderByDescending(f => f.Name))
            {
                var line = File.ReadLines(file.FullName).LastOrDefault(l => l.Contains("Loaded model", StringComparison.Ordinal));
                if (line is not null)
                {
                    var match = LoadedLine().Match(line);
                    return match.Success ? $"{match.Groups[2].Value} ({match.Groups[1].Value}), {line[..16]}" : line;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    [GeneratedRegex(@"Loaded model '([^']+)' on runtime (.+)\.$")]
    private static partial Regex LoadedLine();
}

public sealed class GpuInstallSettings : CommandSettings
{
    [CommandOption("--force")]
    [Description("Download again even if it is already installed.")]
    public bool Force { get; init; }
}

/// <summary>Downloads the CUDA runtime into the models folder and puts Cuda first in Model.Runtimes.</summary>
public sealed class GpuInstallCommand : AsyncCommand<GpuInstallSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, GpuInstallSettings settings, CancellationToken cancellationToken)
    {
        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        if (!CudaRuntime.HasNvidiaDriver())
        {
            Ui.Error("No NVIDIA driver found. CUDA needs an NVIDIA GPU; Earshot keeps using Vulkan (any GPU) or the CPU.");
            return 1;
        }

        if (CudaRuntime.IsInstalled(options.Model) && !settings.Force)
        {
            Ui.Info($"The CUDA runtime is already installed in {CudaRuntime.Directory(options.Model)}.");
        }
        else
        {
            Ui.Info($"Downloading about {CudaRuntime.DownloadSize / 1_000_000} MB: whisper.cpp's CUDA build (NuGet) and NVIDIA's CUDA runtime and cuBLAS (developer.download.nvidia.com, NVIDIA license).");
            using var cts = Ui.CancelOnCtrlC(cancellationToken);
            try
            {
                await AnsiConsole.Progress()
                    .AutoClear(false)
                    .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new DownloadedColumn(), new TransferSpeedColumn(), new RemainingTimeColumn())
                    .StartAsync(async progress =>
                    {
                        var tasks = CudaRuntime.Packages.ToDictionary(p => p, p => progress.AddTask(Markup.Escape(p.Name), maxValue: p.Size));
                        await CudaRuntime.InstallAsync(options.Model, (package, received, _) => tasks[package].Value = received, cts.Token);
                    });
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Ui.Error($"Could not install the CUDA runtime: {ex.Message}");
                return 1;
            }

            Ui.Success($"CUDA runtime installed in {CudaRuntime.Directory(options.Model)}.");
        }

        if (!string.Equals(options.Model.Runtimes.FirstOrDefault(), "Cuda", StringComparison.OrdinalIgnoreCase))
        {
            options.Model.Runtimes = ["Cuda", .. options.Model.Runtimes.Where(r => !string.Equals(r, "Cuda", StringComparison.OrdinalIgnoreCase))];
            store.Save(options);
            Ui.Info($"Model.Runtimes is now {string.Join(", ", options.Model.Runtimes)}.");
        }

        Ui.Info(SingleInstance.IsRunningElsewhere()
            ? "Restart Earshot (Exit in the tray menu, then start it again) to transcribe with CUDA."
            : "The next transcription uses CUDA ('earshot gpu' shows what was used).");
        return 0;
    }
}

/// <summary>Deletes the CUDA runtime; Whisper goes back to Vulkan.</summary>
public sealed class GpuRemoveCommand : Command<EmptyCommandSettings>
{
    public override int Execute(CommandContext context, EmptyCommandSettings settings, CancellationToken cancellationToken)
    {
        var options = Ui.LoadValidConfig(new ConfigStore());
        if (options is null)
        {
            return 1;
        }

        if (SingleInstance.IsRunningElsewhere())
        {
            Ui.Error("Close Earshot first (it may have the CUDA runtime loaded), then run this command again.");
            return 1;
        }

        try
        {
            CudaRuntime.Remove(options.Model);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error($"Could not delete {CudaRuntime.Directory(options.Model)}: {ex.Message}");
            return 1;
        }

        Ui.Success("CUDA runtime removed; Whisper uses Vulkan or the CPU.");
        return 0;
    }
}
