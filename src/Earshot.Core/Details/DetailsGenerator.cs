using System.Diagnostics;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Platform;

namespace Earshot.Core.Details;

/// <summary>A meeting whose details were written (or could not be).</summary>
public sealed record DescribedMeeting(string TranscriptPath, MeetingDetails? Details, string? Error, TimeSpan Elapsed);

/// <summary>
/// Writes meetings' details with the local language model: starts llama.cpp once for a batch, reads each transcript
/// (in parts when it does not fit the model's context), and saves "&lt;name&gt;.details.json" next to it. With an AI
/// provider chosen ("Details.Provider"), <see cref="DescribeAllAsync"/> sends each transcript to its API instead
/// (<see cref="ApiDetails"/>).
/// </summary>
public sealed class DetailsGenerator : IAsyncDisposable
{
    /// <summary>Tokens the model reads at once. A one-hour meeting is about 12,000; longer ones are read in parts.</summary>
    public const int ContextSize = 24_576;

    /// <summary>Room for the local model's answer (the details are about 300 tokens; it does not reason first).</summary>
    private const int LocalAnswerTokens = 700;

    /// <summary>Tokens kept free besides the prompt and the answer, as counting them is not exact.</summary>
    private const int PromptSafetyTokens = 256;

    /// <summary>Past this many parts, a long meeting is read in them even if the largest still does not fit.</summary>
    private const int MaxParts = 40;

    private readonly EarshotOptions _options;
    private readonly LanguageModel _model;
    private readonly LlamaServer _server;

    private DetailsGenerator(EarshotOptions options, LanguageModel model, LlamaServer server)
    {
        _options = options;
        _model = model;
        _server = server;
    }

    public string ModelName => _model.Name;

    public string? Device => _server.Device;

    /// <summary>Starts the language model. Throws when it or llama.cpp is not downloaded (see <see cref="DetailsSetup"/>).</summary>
    public static async Task<DetailsGenerator> StartAsync(EarshotOptions options, CancellationToken cancellationToken, int contextSize = ContextSize)
    {
        var model = DetailsCatalog.Find(options.Details.Model) ?? throw new InvalidOperationException($"Unknown language model '{options.Details.Model}'.");
        var server = await LlamaServer.StartAsync(
            DetailsCatalog.ServerPath(options.Model),
            DetailsCatalog.ModelPath(options.Model, model),
            options.Details.UseGpu,
            contextSize,
            cancellationToken);
        return new DetailsGenerator(options, model, server);
    }

    /// <summary>
    /// Why the details cannot be written now with the chosen provider (the local model is not downloaded, there is no
    /// API key), or null when they can.
    /// </summary>
    public static string? Problem(EarshotOptions options, ApiKeyVault? vault = null)
    {
        if (options.Details.UsesApi)
        {
            return ApiDetails.Problem(options, vault);
        }

        return DetailsCatalog.Missing(options) is { Count: > 0 } missing
            ? $"{string.Join(" and ", missing.Select(m => m.Name))} is not downloaded (download it on the Models page or with 'earshot details download')"
            : null;
    }

    /// <summary>
    /// Writes the details of every meeting in <paramref name="transcripts"/>, one at a time, with the chosen provider.
    /// A meeting that fails is reported and skipped; the others go on. There is no fallback from a provider to the
    /// local model: a meeting the API could not describe gets no details.
    /// </summary>
    public static Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
        EarshotOptions options,
        IReadOnlyList<string> transcripts,
        Action<DescribedMeeting>? onEach,
        CancellationToken cancellationToken) =>
        DescribeAllAsync(options, transcripts, onEach, null, null, cancellationToken);

    /// <param name="vault">Tests only: a vault of their own.</param>
    /// <param name="testServer">Tests only: a fake provider on this computer.</param>
    internal static async Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
        EarshotOptions options,
        IReadOnlyList<string> transcripts,
        Action<DescribedMeeting>? onEach,
        ApiKeyVault? vault,
        Uri? testServer,
        CancellationToken cancellationToken)
    {
        var results = new List<DescribedMeeting>();
        if (transcripts.Count == 0)
        {
            return results;
        }

        if (options.Details.UsesApi)
        {
            using var api = ApiDetails.Create(options, vault, testServer);
            Log.Info($"Writing the details of {transcripts.Count} meeting(s) with {api.ProviderId} ({api.Model}).");
            return await DescribeEachAsync(transcripts, api.DescribeAsync, results, onEach, cancellationToken);
        }

        // One language model at a time on this computer (the recorder and the app may both want one).
        await using var turn = await TakeTurnAsync(cancellationToken);
        await using var generator = await StartAsync(options, cancellationToken);
        return await DescribeEachAsync(transcripts, generator.DescribeAsync, results, onEach, cancellationToken);
    }

    private static async Task<IReadOnlyList<DescribedMeeting>> DescribeEachAsync(
        IReadOnlyList<string> transcripts,
        Func<string, CancellationToken, Task<MeetingDetails>> describe,
        List<DescribedMeeting> results,
        Action<DescribedMeeting>? onEach,
        CancellationToken cancellationToken)
    {
        foreach (var path in transcripts)
        {
            var watch = Stopwatch.StartNew();
            DescribedMeeting result;
            try
            {
                var details = await describe(path, cancellationToken);
                MeetingDetailsFile.Write(path, details);
                result = new DescribedMeeting(path, details, null, watch.Elapsed);
                Log.Info($"Details of {Path.GetFileName(path)} written in {watch.Elapsed.TotalSeconds:0.0}s: {MeetingDetailsFile.Describe(details)}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or HttpRequestException or TimeoutException)
            {
                result = new DescribedMeeting(path, null, ex.Message, watch.Elapsed);
                Log.Warning($"Could not write the details of {Path.GetFileName(path)}: {ex.Message}");
            }

            results.Add(result);
            onEach?.Invoke(result);
        }

        return results;
    }

    /// <summary>The details of one meeting (not saved).</summary>
    public async Task<MeetingDetails> DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
    {
        var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);
        var overhead = await _server.CountTokensAsync(system + DetailsPrompt.User(meeting, _options, ""), cancellationToken);
        var budget = _server.ContextSize - LocalAnswerTokens - overhead - PromptSafetyTokens;
        var tokens = await _server.CountTokensAsync(compact, cancellationToken);
        if (tokens <= budget)
        {
            return await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), compact, cancellationToken);
        }

        // Too long for one read: describe each part, then join the parts' details.
        var parts = await SplitToFitAsync(compact, tokens, budget, cancellationToken);
        Log.Info($"{Path.GetFileName(transcriptPath)} has {tokens} tokens: reading it in {parts.Count} parts.");
        var described = new List<MeetingDetails>();
        for (var i = 0; i < parts.Count; i++)
        {
            described.Add(await AskAsync(system, DetailsPrompt.User(meeting, _options, parts[i], i, parts.Count), parts[i], cancellationToken));
        }

        return await AskAsync(system, DetailsPrompt.Combine(meeting, _options, described), compact, cancellationToken);
    }

    /// <summary>
    /// Splits a transcript of <paramref name="tokens"/> tokens into as few parts as fit <paramref name="budget"/> each,
    /// counting each part's tokens (lines are not split, so parts are uneven); at most about <see cref="MaxParts"/>.
    /// </summary>
    private async Task<IReadOnlyList<string>> SplitToFitAsync(string compact, int tokens, int budget, CancellationToken cancellationToken)
    {
        var count = (int)Math.Ceiling(tokens / (double)budget);
        while (true)
        {
            var parts = DetailsPrompt.Split(compact, count);
            var largest = 0;
            foreach (var part in parts)
            {
                largest = Math.Max(largest, await _server.CountTokensAsync(part, cancellationToken));
            }

            if (largest <= budget || count > MaxParts)
            {
                return parts;
            }

            count++;
        }
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    /// <summary>
    /// Waits until no other Earshot process is running a language model: holds a lock file that Windows releases if the
    /// process dies.
    /// </summary>
    private static async Task<FileStream> TakeTurnAsync(CancellationToken cancellationToken)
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

    private async Task<MeetingDetails> AskAsync(string system, string user, string transcript, CancellationToken cancellationToken)
    {
        var answer = await _server.CompleteJsonAsync(system, user, DetailsPrompt.Schema(), LocalAnswerTokens, cancellationToken);
        return DetailsPrompt.Parse(answer, _options, _model.Name, transcript);
    }
}
