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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    private bool _isBusy;

    public string Name { get; } = name;

    public bool CanChange => !IsBusy && (IsFound || IsConnected);

    public string StatusText => IsConnected ? Loc.T("ai.agent.connected") : IsFound ? Loc.T("ai.agent.notconnected") : Loc.F("ai.agent.notfound", Name);

    public string ButtonText => IsConnected ? Loc.T("ai.agent.disconnect") : Loc.T("ai.agent.connect");

    /// <summary>Looks again at the agent's settings (they can change outside the app).</summary>
    public void Refresh()
    {
        IsFound = connector.IsFound(agent);
        IsConnected = engine.CliPath is { } cli && connector.IsConnected(agent, cli);
        OnPropertyChanged(nameof(CanChange));
    }

    [RelayCommand]
    private async Task Toggle()
    {
        if (IsBusy)
        {
            return;
        }

        var connecting = !IsConnected;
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
                notifier.Error(Loc.F("ai.agent.failed", Name));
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
