using CommunityToolkit.Mvvm.ComponentModel;
using Earshot.App.Localization;
using Earshot.Core.Configuration;
using Earshot.Core.Details;
using Earshot.Core.Diagnostics;
using Earshot.Core.Platform;

namespace Earshot.App.Services;

/// <summary>
/// Writes meetings' details (local language model or AI provider) from the app (older meetings, or one again), one
/// batch at a time; the recorder does it by itself after each new meeting. Shared by the Meetings and AI summaries pages.
/// </summary>
public sealed partial class DetailsService : ObservableObject
{
    private CancellationTokenSource? _cancel;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private string? _progressText;

    /// <summary>Raised on the UI thread after a meeting's details were written.</summary>
    public event Action<string>? Described;

    /// <summary>Whether the details can be written now: the local model is downloaded, or the provider has a key.</summary>
    public static bool Ready(EarshotOptions options, ApiKeyVault? vault = null) => DetailsGenerator.Problem(options, vault) is null;

    /// <summary>Writes the details of <paramref name="transcripts"/>. Returns how many failed; null when it could not start.</summary>
    public async Task<(int Written, int Failed, string? Error)> RunAsync(EarshotOptions options, IReadOnlyList<string> transcripts)
    {
        if (IsRunning || transcripts.Count == 0)
        {
            return (0, 0, null);
        }

        IsRunning = true;
        _cancel = new CancellationTokenSource();
        var written = 0;
        var failed = 0;
        ProgressText = Loc.F("details.progress", 0, transcripts.Count);
        try
        {
            await DetailsGenerator.DescribeAllAsync(options, transcripts, result =>
            {
                if (result.Details is null)
                {
                    failed++;
                }
                else
                {
                    written++;
                    Described?.Invoke(result.TranscriptPath);
                }

                ProgressText = Loc.F("details.progress", written + failed, transcripts.Count);
            }, _cancel.Token);
            return (written, failed, null);
        }
        catch (OperationCanceledException)
        {
            return (written, failed, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or HttpRequestException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not write meeting details from the app: {ex.Message}");
            return (written, failed, ex.Message);
        }
        finally
        {
            _cancel.Dispose();
            _cancel = null;
            IsRunning = false;
            ProgressText = null;
        }
    }

    public void Cancel() => _cancel?.Cancel();
}
