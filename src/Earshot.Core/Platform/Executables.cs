namespace Earshot.Core.Platform;

/// <summary>
/// Earshot ships two programs side by side: the command line (earshot.exe), which also runs the recorder in
/// the background, and the app (earshot-app.exe), a window over that same recorder for people who prefer not
/// to use a terminal.
/// </summary>
public static class Executables
{
    public const string CliFileName = "earshot.exe";
    public const string AppFileName = "earshot-app.exe";

    /// <summary>Overrides where the app looks for earshot.exe (development builds, tests).</summary>
    public const string CliVariable = "EARSHOT_CLI";

    /// <summary>
    /// Where a program is installed, given its running path: after an update renamed the running file to
    /// "earshot-app.exe.old" (or ".old2"...), Windows reports that name; the installed file is the one without it.
    /// </summary>
    public static string InstalledPath(string processPath)
    {
        var name = Path.GetFileName(processPath);
        var old = name.LastIndexOf(".exe.old", StringComparison.OrdinalIgnoreCase);
        return old > 0 && name[(old + ".exe.old".Length)..].All(char.IsAsciiDigit)
            ? Path.Combine(Path.GetDirectoryName(processPath) ?? "", name[..(old + ".exe".Length)])
            : processPath;
    }

    /// <summary>The Earshot app next to <paramref name="cliPath"/>, when it is installed.</summary>
    public static string? FindApp(string? cliPath = null) => Sibling(cliPath ?? Environment.ProcessPath, AppFileName);

    /// <summary>The command line next to the app (or <see cref="CliVariable"/>), when it is there.</summary>
    public static string? FindCli(string? appPath = null)
    {
        if (Environment.GetEnvironmentVariable(CliVariable) is { Length: > 0 } custom && File.Exists(custom))
        {
            return Path.GetFullPath(custom);
        }

        return Sibling(appPath ?? Environment.ProcessPath, CliFileName);
    }

    private static string? Sibling(string? path, string fileName)
    {
        if (path is null || Path.GetDirectoryName(path) is not { } directory)
        {
            return null;
        }

        var sibling = Path.Combine(directory, fileName);
        return File.Exists(sibling) ? sibling : null;
    }
}
