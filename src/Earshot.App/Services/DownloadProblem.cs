using Earshot.App.Localization;
using Earshot.Core;
using Earshot.Core.Diagnostics;

namespace Earshot.App.Services;

/// <summary>
/// Why a download failed, in the app's language and in words that say what to do. The technical message (always in
/// English or in Windows' language) goes to the logs.
/// </summary>
internal static class DownloadProblem
{
    /// <summary>Whether <paramref name="ex"/> is a failed download, not a bug.</summary>
    public static bool Is(Exception ex) => ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException;

    public static string Describe(Exception ex)
    {
        Log.Warning($"Download failed: {ex.Message}");
        return ex switch
        {
            HttpRequestException { StatusCode: { } status } => Loc.F("download.problem.server", (int)status),
            HttpRequestException or DownloadInterruptedException or HttpIOException => Loc.T("download.problem.offline"),
            InvalidDataException => Loc.T("download.problem.damaged"),
            IOException when Code(ex) is 39 or 112 => Loc.T("download.problem.disk"), // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
            IOException when Code(ex) is 32 or 33 => Loc.T("download.problem.busy"), // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
            _ => Loc.T("download.problem.save"),
        };
    }

    private static int Code(Exception ex) => ex.HResult & 0xFFFF;
}
