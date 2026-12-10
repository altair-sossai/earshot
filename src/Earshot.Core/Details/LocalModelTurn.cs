using Earshot.Core.Configuration;

namespace Earshot.Core.Details;

/// <summary>
/// One language model on this computer's graphics card at a time, across Earshot's processes (the recorder and the
/// app): meeting details and the final reading of task detection wait for each other. A lock file that Windows releases
/// if the process dies.
/// </summary>
public static class LocalModelTurn
{
    /// <summary>Waits until no other Earshot process runs a language model; disposing the result gives the turn back.</summary>
    public static async Task<IAsyncDisposable> TakeAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(EarshotPaths.LocalDir, "details.lock");
        Directory.CreateDirectory(EarshotPaths.LocalDir);
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // in use (or being deleted) by another process
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }
}
