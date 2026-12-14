using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Earshot.App.Localization;
using Earshot.App.Services;
using Earshot.Core.Agents;

namespace Earshot.App.ViewModels;

/// <summary>
/// Claude or Codex, and whether it can search the meetings: a status and one button that connects or disconnects it
/// ("earshot connect", run without a window).
/// </summary>
public sealed partial class AgentLink(string agent, string name, EngineClient engine, Notifier notifier, AgentConnector connector) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(ButtonText))]
    private bool _isConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool _isFound;

    /// <summary>The places where it is connected, when there are others where it is not (Claude: the app and Claude Code); else empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsPartial))]
    private string _onlyIn = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    private bool _isBusy;

    public string Name { get; } = name;

    public bool CanChange => !IsBusy && (IsFound || IsConnected);

    public string StatusText =>
        IsConnected ? Loc.T("ai.agent.connected")
        : IsPartial ? Loc.F("ai.agent.partial", OnlyIn)
        : IsFound ? Loc.T("ai.agent.notconnected")
        : Loc.F("ai.agent.notfound", Name);

    /// <summary>Connected in one place and not in another: "Connect" does the missing one, and a second button disconnects.</summary>
    public bool IsPartial => OnlyIn.Length > 0;

    public string ButtonText => IsConnected ? Loc.T("ai.agent.disconnect") : Loc.T("ai.agent.connect");

    /// <summary>Looks again at the agent's settings (they can change outside the app).</summary>
    public void Refresh()
    {
        IsFound = connector.IsFound(agent);
        var places = engine.CliPath is { } cli ? connector.Places(agent, cli) : [];
        var connected = places.Where(p => p.Connected).ToList();
        IsConnected = connected.Count > 0 && connected.Count == places.Count;
        OnlyIn = IsConnected ? "" : string.Join(", ", connected.Select(p => p.Name == AgentConnector.ClaudeApp ? Loc.T("ai.agent.claudeapp") : p.Name));
        OnPropertyChanged(nameof(CanChange));
    }

    [RelayCommand]
    private Task Toggle() => ChangeAsync(connecting: !IsConnected);

    [RelayCommand]
    private Task Disconnect() => ChangeAsync(connecting: false);

    private async Task ChangeAsync(bool connecting)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var done = await ConnectAsync(engine, agent, connecting);
            Refresh();
            if (done)
            {
                notifier.Info(Loc.F(connecting ? "ai.agent.connected.notice" : "ai.agent.disconnected.notice", Name));
            }
            else
            {
                notifier.Error(IsPartial ? Loc.F("ai.agent.failed.partial", Name, OnlyIn) : Loc.F("ai.agent.failed", Name));
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Connects (or disconnects) <paramref name="agent"/> with the command line; false when it could not.</summary>
    internal static Task<bool> ConnectAsync(EngineClient engine, string agent, bool connect = true) =>
        Task.Run(() => connect ? engine.RunCli("connect", agent) : engine.RunCli("connect", agent, "--remove"));
}
