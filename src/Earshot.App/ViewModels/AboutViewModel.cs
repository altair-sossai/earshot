using CommunityToolkit.Mvvm.Input;
using Earshot.Core;
using Earshot.Core.Platform;

namespace Earshot.App.ViewModels;

/// <summary>"About": version, links, privacy and credits.</summary>
public sealed partial class AboutViewModel
{
    public const string Repository = "https://github.com/altair-sossai/earshot";

    public string Version => AppInfo.Version;

    [RelayCommand]
    private static void OpenLink(string? url)
    {
        if (url is { Length: > 0 })
        {
            Shell.Open(url.StartsWith("http", StringComparison.Ordinal) ? url : Repository + url);
        }
    }
}
