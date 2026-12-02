using System.Globalization;
using Earshot.Core.Updates;

namespace Earshot.Cli.Infrastructure;

internal static class AfterUpdate
{
    /// <summary>Removes "--after-update &lt;pid&gt;" from the arguments and returns the pid (0 when missing).</summary>
    public static string[] Strip(string[] args, out int? previousProcessId)
    {
        previousProcessId = null;
        var result = new List<string>(args.Length);
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] != UpdateService.AfterUpdateArgument)
            {
                result.Add(args[i]);
                continue;
            }

            previousProcessId = 0;
            if (i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
            {
                previousProcessId = pid;
                i++;
            }
        }

        return [.. result];
    }
}
