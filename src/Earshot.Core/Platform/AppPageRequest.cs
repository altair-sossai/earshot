using Earshot.Core.Configuration;

namespace Earshot.Core.Platform;

/// <summary>
/// Asks the Earshot app to show one of its pages (e.g. "tasks", from a tray balloon): the page is written to a small
/// file the app reads when it opens or is brought to the front. A request older than a minute is ignored.
/// </summary>
public static class AppPageRequest
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);

    public static string FilePath => Path.Combine(EarshotPaths.LocalDir, "open-page.txt");

    public static void Write(string page)
    {
        try
        {
            Directory.CreateDirectory(EarshotPaths.LocalDir);
            File.WriteAllText(FilePath, page);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The app still opens, on its last page.
        }
    }

    /// <summary>The page asked for, once (the request is removed), or null.</summary>
    public static string? Take()
    {
        try
        {
            var file = new FileInfo(FilePath);
            if (!file.Exists)
            {
                return null;
            }

            var page = DateTime.UtcNow - file.LastWriteTimeUtc <= MaxAge ? File.ReadAllText(file.FullName).Trim() : null;
            file.Delete();
            return string.IsNullOrEmpty(page) ? null : page;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
