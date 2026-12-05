using Earshot.Cli.Infrastructure;
using Earshot.Core.Configuration;
using Spectre.Console;

namespace Earshot.Cli.Commands;

/// <summary>
/// "earshot models move" and "earshot recordings move": with Earshot closed, the files go to the new folder under a
/// spinner ("Moving models...", then each one), and the setting then points there, kept as typed.
/// </summary>
internal static class FolderMove
{
    /// <param name="folder">The new folder as typed (environment variables allowed).</param>
    /// <param name="what">"models" or "recordings", for the spinner.</param>
    /// <param name="closeReason">Why Earshot must be closed first.</param>
    /// <param name="move">Moves the files to the full path of the folder, naming each one as it goes.</param>
    /// <param name="failure">What to say when moving fails, from the error and the full path.</param>
    /// <param name="point">Points the setting at the folder as typed.</param>
    /// <param name="done">Says what was moved, given the full path.</param>
    public static int Run<T>(
        string folder,
        string what,
        string closeReason,
        Func<EarshotOptions, string, Action<string>, IReadOnlyList<T>> move,
        Func<Exception, string, string> failure,
        Action<EarshotOptions, string> point,
        Action<IReadOnlyList<T>, string> done)
    {
        if (!Ui.RequireEarshotClosed(closeReason))
        {
            return 1;
        }

        var store = new ConfigStore();
        var options = Ui.LoadValidConfig(store);
        if (options is null)
        {
            return 1;
        }

        var to = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder));
        IReadOnlyList<T> moved = [];
        try
        {
            AnsiConsole.Status().Start($"Moving {what}...", status =>
            {
                moved = move(options, to, item => status.Status($"Moving {Markup.Escape(item)}..."));
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Error(failure(ex, to));
            return 1;
        }

        point(options, folder);
        store.Save(options);
        done(moved, to);
        return 0;
    }
}
