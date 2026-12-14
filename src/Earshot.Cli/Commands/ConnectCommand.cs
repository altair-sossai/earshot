using System.ComponentModel;
using Earshot.Cli.Infrastructure;
using Earshot.Core.Agents;
using Earshot.Core.Platform;
using Spectre.Console;
using Spectre.Console.Cli;

namespace Earshot.Cli.Commands;

public sealed class ConnectSettings : CommandSettings
{
    [CommandArgument(0, "<AGENT>")]
    [Description("claude, codex or all.")]
    public string Agent { get; init; } = "";

    [CommandOption("--remove")]
    [Description("Undo it: the agent can no longer search your meetings.")]
    public bool Remove { get; init; }

    internal IReadOnlyList<string> Agents =>
        Agent.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? AgentConnector.Agents
            : AgentConnector.Agents.Where(a => a.Equals(Agent, StringComparison.OrdinalIgnoreCase)).ToList();

    public override ValidationResult Validate() =>
        Agents.Count > 0 ? ValidationResult.Success() : ValidationResult.Error($"Unknown agent '{Agent}'. Use: {string.Join(", ", AgentConnector.Agents)} or all.");
}

/// <summary>
/// "earshot connect": lets Claude and Codex search and read the meetings when the user asks (the app's setup and its
/// "Connect" buttons run this, so nobody has to paste a command in a terminal).
/// </summary>
public sealed class ConnectCommand : Command<ConnectSettings>
{
    public override int Execute(CommandContext context, ConnectSettings settings, CancellationToken cancellationToken)
    {
        var exe = Executables.InstalledPath(Environment.ProcessPath ?? Executables.CliFileName);
        var connector = AgentConnector.ForThisUser();
        var failed = false;
        foreach (var agent in settings.Agents)
        {
            var name = agent == AgentConnector.Claude ? "Claude" : "Codex";
            var steps = settings.Remove ? connector.Disconnect(agent, exe) : connector.Connect(agent, exe);
            foreach (var step in steps)
            {
                if (step.Ok)
                {
                    Ui.Success($"{step.Name} {(settings.Remove ? "disconnected" : "can search your meetings")}: {step.Detail}");
                }
                else
                {
                    Ui.Error($"{step.Name}: {step.Detail}");
                    failed = true;
                }
            }

            if (settings.Remove)
            {
                if (steps.Count == 0)
                {
                    Ui.Info($"{name} was not connected to this Earshot.");
                }

                continue;
            }

            if (steps.Count == 0)
            {
                // With "all", whoever is not on this computer is simply skipped.
                (settings.Agents.Count > 1 ? (Action<string>)Ui.Info : Ui.Error)($"{name} was not found on this computer.");
                failed |= settings.Agents.Count == 1;
                continue;
            }

            SkillTargets.TryParse(agent, out var targets, out _);
            foreach (var (folder, agents) in SkillTargets.Folders(targets, project: null, AgentConnector.UserHome))
            {
                var target = SkillInstallCommand.Install(SkillInstallCommand.ReadSkill(), folder);
                Ui.Success($"Skill '{SkillInstallCommand.SkillName}' installed for {agents}: {target}");
            }
        }

        if (!settings.Remove && !failed)
        {
            AnsiConsole.MarkupLine("[grey]If the agent is open, close and open it again. Nothing is sent until you ask it about a meeting.[/]");
        }

        return failed ? 1 : 0;
    }
}
