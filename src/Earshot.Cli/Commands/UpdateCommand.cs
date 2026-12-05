using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core;
using Earshot.Core.Configuration;
using Earshot.Core.Updates;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class UpdateSettings : CommandSettings
{
    [CommandOption("--check")]
    [Description("Only check, do not install.")]
    public bool CheckOnly { get; init; }
}

public sealed class UpdateCommand : AsyncCommand<UpdateSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, UpdateSettings settings, CancellationToken cancellationToken)
    {
        var options = new ConfigStore().Load();
        var updater = new UpdateService();
        var current = AppInfo.ParsedVersion ?? new Version(0, 0);
        AnsiConsole.MarkupLine($"Current version: [bold]{AppInfo.Version}[/]");

        UpdateInfo? update;
        try
        {
            update = await AnsiConsole.Status().StartAsync("Checking GitHub Releases...", _ =>
                updater.CheckAsync(options.Updates.Repository, options.Updates.IncludePrereleases, current, cancellationToken));
        }
        catch (HttpRequestException ex)
        {
            Ui.Error($"Could not check for updates: {ex.Message}");
            return 1;
        }

        if (update is null)
        {
            Ui.Success("You have the latest version.");
            return 0;
        }

        AnsiConsole.MarkupLine($"New version available: [green bold]{update.Version}[/] [grey]{update.ReleasePage}[/]");
        if (settings.CheckOnly)
        {
            return 0;
        }

        if (!updater.CanSelfUpdate)
        {
            Ui.Warning("This build cannot update itself (running from source). Download it from the release page.");
            return 0;
        }

        string file = "";
        await AnsiConsole.Progress()
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new DownloadedColumn())
            .StartAsync(async progressContext =>
            {
                var task = progressContext.AddTask($"Downloading {update.Tag}", maxValue: 1);
                file = await updater.DownloadAsync(update, (received, total) =>
                {
                    if (total is { } t)
                    {
                        task.MaxValue = t;
                    }

                    task.Value = received;
                }, cancellationToken);
            });

        var result = updater.Install(file);
        if (result != InstallResult.Installed)
        {
            Ui.Error($"Update failed: {result}. Download it manually from {update.ReleasePage}");
            return 1;
        }

        Ui.Success($"Updated to {update.Version}. A running 'earshot run' switches to it on its next restart.");
        return 0;
    }
}
