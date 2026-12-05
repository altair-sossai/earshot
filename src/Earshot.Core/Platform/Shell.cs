using System.Diagnostics;
using Earshot.Core.Diagnostics;

namespace Earshot.Core.Platform;

/// <summary>Opens files, folders and links with what Windows uses for them (for the app and the tray icon).</summary>
public static class Shell
{
    public static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Log.Warning($"Could not open '{target}': {ex.Message}");
        }
    }

    /// <summary>Opens the folder with <paramref name="file"/> selected.</summary>
    public static void Reveal(string file)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", file }, UseShellExecute = false });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Warning($"Could not show '{file}': {ex.Message}");
        }
    }

    public static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Open(folder);
    }
}
