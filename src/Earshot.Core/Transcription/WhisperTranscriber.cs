using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Earshot.Core.Transcription;

public interface ITranscriber : IDisposable
{
    string? LoadedRuntime { get; }

    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="TranscribeTrackAsync(string, string, IProgress{double}?, CancellationToken)"/>, reusing (and
    /// adding to) the chunks of the track's <see cref="ChunkCache"/> when <paramref name="useCache"/> is set.
    /// </summary>
    Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken) =>
        TranscribeTrackAsync(wavPath, speaker, progress, cancellationToken);

    /// <summary>
    /// Transcribes into the track's <see cref="ChunkCache"/> what is already recorded of a track that is still
    /// growing, leaving out its last seconds (speech there may continue). Returns how far the cache now covers.
    /// </summary>
    Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) => Task.FromResult(TimeSpan.Zero);

    /// <summary>
    /// Like <see cref="PretranscribeAsync(string, CancellationToken)"/>, leaving out only the last <paramref name="margin"/>
    /// of the track, and returning what is transcribed so far, labelled <paramref name="speaker"/> (task detection reads it).
    /// </summary>
    async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken) =>
        new(await PretranscribeAsync(wavPath, cancellationToken), []);
}

/// <summary>What a pass over a track still being recorded did: how far it is transcribed, and the speech so far.</summary>
public sealed record LiveTrackPass(TimeSpan Covered, IReadOnlyList<TranscriptSegment> Segments);

/// <summary>Transcribes 16 kHz mono WAV tracks with whisper.cpp (via Whisper.net), skipping silence with VAD.</summary>
public sealed class WhisperTranscriber : ITranscriber
{
    private static readonly TimeSpan VadWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxChunk = TimeSpan.FromSeconds(28);
    private static readonly TimeSpan Padding = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan MinChunk = TimeSpan.FromSeconds(1.2);

    // How Silero VAD tells speech from silence.
    private const float VadThreshold = 0.5f;
    private static readonly TimeSpan VadMinSpeech = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan VadMinSilence = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan VadSpeechPadding = TimeSpan.FromMilliseconds(200);

    // Once per process: the native library loads once, the GPU is picked once, the CUDA hint is given once.
    private static readonly Lock RuntimeGate = new();
    private static bool _runtimeConfigured;
    private static int? _autoGpuDevice;
    private static bool _cudaHintShown;

    private readonly ModelOptions _model;
    private readonly TranscriptionOptions _transcription;
    private WhisperFactory? _factory;
    private WhisperVadFactory? _vadFactory;
    private bool _vadUnavailable;

    public WhisperTranscriber(ModelOptions model, TranscriptionOptions transcription)
    {
        _model = model;
        _transcription = transcription;
    }

    public string? LoadedRuntime { get; private set; }

    public string ModelPath => ModelCatalog.ResolvePath(_model);

    public Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken) =>
        TranscribeTrackAsync(wavPath, speaker, progress, useCache: false, cancellationToken);

    public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, bool useCache, CancellationToken cancellationToken)
    {
        EnsureLoaded();
        using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
        var cache = useCache ? ChunkCache.Load(wavPath, CacheKey()) : null;
        try
        {
            var regions = DetectSpeech(reader, cache);
            var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress, cancellationToken);
            Log.Info($"Track '{Path.GetFileName(wavPath)}': {reader.Duration:hh\\:mm\\:ss} audio, {regions.Count} speech chunk(s)" +
                     (reused > 0 ? $", {reused} already transcribed while recording." : "."));
            return segments;
        }
        finally
        {
            cache?.Save();
        }
    }

    public async Task<TimeSpan> PretranscribeAsync(string wavPath, CancellationToken cancellationToken) =>
        (await PretranscribeAsync(wavPath, "", PcmTrackReader.LiveMargin, cancellationToken)).Covered;

    public async Task<LiveTrackPass> PretranscribeAsync(string wavPath, string speaker, TimeSpan margin, CancellationToken cancellationToken)
    {
        EnsureLoaded();
        using var reader = PcmTrackReader.OpenWhisperTrack(wavPath);
        var cache = ChunkCache.Load(wavPath, CacheKey());
        try
        {
            var stable = reader.Duration - margin;
            var regions = DetectSpeech(reader, cache).Where(r => r.End <= stable).ToList();
            var (segments, reused) = await TranscribeRegionsAsync(reader, regions, speaker, cache, progress: null, cancellationToken);
            if (regions.Count > reused)
            {
                Log.Debug($"Transcribed {Path.GetFileName(wavPath)} while recording: {regions.Count - reused} new chunk(s), up to {stable:hh\\:mm\\:ss}.");
            }

            return new LiveTrackPass(stable > TimeSpan.Zero ? stable : TimeSpan.Zero, segments);
        }
        finally
        {
            cache.Save();
        }
    }

    /// <summary>Everything that changes what a chunk becomes; the cache of other settings is not reused.</summary>
    private string CacheKey() => Earshot.Core.CacheKey.For(
        Path.GetFileName(ModelPath),
        new FileInfo(ModelPath).Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _transcription.Language.ToLowerInvariant(),
        BuildPrompt(_transcription),
        _transcription.BeamSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _transcription.FilterHallucinations ? "filter" : "raw",
        _model.UseVad && File.Exists(ModelCatalog.VadPath(_model)) ? "silero" : "energy");

    private async Task<(List<TranscriptSegment> Segments, int Reused)> TranscribeRegionsAsync(
        PcmTrackReader reader,
        IReadOnlyList<TimeRange> regions,
        string speaker,
        ChunkCache? cache,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var segments = new List<TranscriptSegment>();
        var reused = 0;
        WhisperProcessor? processor = null;
        try
        {
            for (var i = 0; i < regions.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var region = regions[i];
                if (cache?.Chunk(region, speaker) is { } cached)
                {
                    segments.AddRange(cached);
                    reused++;
                    progress?.Report((i + 1d) / regions.Count);
                    continue;
                }

                processor ??= BuildProcessor();
                var samples = reader.Read(region.Start, region.Duration);

                var minSamples = (int)(MinChunk.TotalSeconds * reader.SampleRate);
                if (samples.Length < minSamples)
                {
                    Array.Resize(ref samples, minSamples); // whisper.cpp ignores inputs shorter than ~1 s
                }

                var chunk = new List<TranscriptSegment>();
                await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
                {
                    var text = segment.Text.Trim();
                    if (_transcription.FilterHallucinations && HallucinationFilter.IsHallucination(text))
                    {
                        continue;
                    }

                    var segmentEnd = region.Start + segment.End;
                    chunk.Add(new TranscriptSegment(region.Start + segment.Start, segmentEnd > region.End ? region.End : segmentEnd, speaker, text, segment.Language));
                }

                segments.AddRange(chunk);
                cache?.SetChunk(region, chunk);
                progress?.Report((i + 1d) / regions.Count);
            }
        }
        finally
        {
            if (processor is not null)
            {
                await processor.DisposeAsync();
            }
        }

        if (regions.Count == 0)
        {
            progress?.Report(1);
        }

        return (segments, reused);
    }

    private WhisperProcessor BuildProcessor()
    {
        var builder = _factory!.CreateBuilder();
        builder = string.Equals(_transcription.Language, "auto", StringComparison.OrdinalIgnoreCase)
            ? builder.WithLanguageDetection()
            : builder.WithLanguage(_transcription.Language.ToLowerInvariant());
        var prompt = BuildPrompt(_transcription);
        if (prompt is not null)
        {
            builder = builder.WithPrompt(prompt);
        }

        if (_transcription.BeamSize > 1)
        {
            builder = builder.WithBeamSearchSamplingStrategy(beam => beam.WithBeamSize(_transcription.BeamSize));
        }

        if (_model.Threads > 0)
        {
            builder = builder.WithThreads(_model.Threads);
        }

        return builder.Build();
    }

    private IReadOnlyList<TimeRange> DetectSpeech(PcmTrackReader reader, ChunkCache? cache)
    {
        var raw = new List<TimeRange>();
        var windowSamples = (int)(VadWindow.TotalSeconds * reader.SampleRate);
        WhisperVadProcessor? processor = null;
        var vadTried = false;

        try
        {
            var index = 0;
            for (long start = 0; start < reader.SampleCount; start += windowSamples, index++)
            {
                // A complete window always gives the same speech: keep it, so a growing track is analysed once.
                var complete = start + windowSamples <= reader.SampleCount;
                if (complete && cache?.Window(index) is { } known)
                {
                    raw.AddRange(known);
                    continue;
                }

                if (!vadTried)
                {
                    processor = CreateVadProcessor();
                    vadTried = true;
                }

                var samples = reader.Read(start, windowSamples);
                var offset = TimeSpan.FromSeconds((double)start / reader.SampleRate);
                var found = new List<TimeRange>();
                if (processor is not null)
                {
                    foreach (var vad in processor.DetectSpeech(samples))
                    {
                        found.Add(new TimeRange(offset + vad.Start, offset + vad.End));
                    }
                }
                else
                {
                    found.AddRange(EnergySpeechDetector.Detect(samples, reader.SampleRate, offset));
                }

                if (complete)
                {
                    cache?.SetWindow(index, found);
                }

                raw.AddRange(found);
            }
        }
        finally
        {
            processor?.Dispose();
        }

        // Pad before grouping so words cut at a window/VAD boundary are kept.
        return SpeechRegions.Group(SpeechRegions.Pad(raw, Padding, reader.Duration), MaxGap, MaxChunk);
    }

    private WhisperVadProcessor? CreateVadProcessor()
    {
        if (!_model.UseVad || _vadUnavailable)
        {
            return null;
        }

        try
        {
            if (_vadFactory is null)
            {
                var vadPath = ModelCatalog.VadPath(_model);
                if (!File.Exists(vadPath))
                {
                    Log.Warning("Silero VAD model not found; using the energy-based detector. Run 'earshot models download' to fetch it.");
                    _vadUnavailable = true;
                    return null;
                }

                _vadFactory = WhisperVadFactory.FromPath(vadPath);
            }

            return _vadFactory.CreateBuilder()
                .WithThreshold(VadThreshold)
                .WithMinSpeechDuration(VadMinSpeech)
                .WithMinSilenceDuration(VadMinSilence)
                .WithSpeechPadding(VadSpeechPadding)
                .Build();
        }
        catch (Exception ex)
        {
            Log.Error("Could not load the VAD model; using the energy-based detector.", ex);
            _vadUnavailable = true;
            return null;
        }
    }

    /// <summary>
    /// The prompt Whisper is primed with: <see cref="TranscriptionOptions.InitialPrompt"/>, then the vocabulary.
    /// Whisper keeps only the end of a long prompt, so the vocabulary goes last.
    /// </summary>
    public static string? BuildPrompt(TranscriptionOptions transcription)
    {
        var words = transcription.Vocabulary.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(transcription.InitialPrompt))
        {
            parts.Add(transcription.InitialPrompt.Trim());
        }

        if (words.Count > 0)
        {
            parts.Add(string.Join(", ", words) + ".");
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private void EnsureLoaded()
    {
        if (_factory is not null)
        {
            return;
        }

        var path = ModelPath;
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Whisper model not found at '{path}'. Run 'earshot models download {_model.Name}'.", path);
        }

        ConfigureRuntime(_model);
        int? chosen;
        lock (RuntimeGate)
        {
            chosen = _autoGpuDevice;
        }

        var device = _model.GpuDevice >= 0 ? _model.GpuDevice : chosen ?? 0;
        _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
        LoadedRuntime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
        device = ResolveGpuDevice(path, device);

        var gpu = _model.UseGpu ? GpuDevices.Name(device) : null;
        Log.Info(ModelLoadLog.Message(Path.GetFileName(path), LoadedRuntime, gpu));
        SuggestCudaOnce();
    }

    /// <summary>
    /// Laptops often list the integrated GPU first; whisper.cpp would then run on it, several times slower. The first
    /// model loaded on the GPU without a device chosen picks the preferred one for the process, and a model loaded
    /// elsewhere (that one, or one loaded at the same time) is loaded again there. Returns the device the model runs on.
    /// </summary>
    private int ResolveGpuDevice(string path, int device)
    {
        if (!_model.UseGpu || _model.GpuDevice >= 0)
        {
            return device;
        }

        int preferred;
        lock (RuntimeGate)
        {
            _autoGpuDevice ??= GpuDevices.PreferredIndex(GpuDevices.Snapshot()) ?? 0;
            preferred = _autoGpuDevice.Value;
        }

        if (preferred != device)
        {
            _factory!.Dispose();
            device = preferred;
            _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
        }

        return device;
    }

    /// <summary>Once per process: an NVIDIA GPU running on Vulkan is told about the CUDA runtime, about twice as fast.</summary>
    private void SuggestCudaOnce()
    {
        if (!_model.UseGpu || LoadedRuntime == "Cuda" || !_model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        lock (RuntimeGate)
        {
            if (_cudaHintShown || CudaRuntime.IsInstalled(_model) || !CudaRuntime.HasNvidiaDriver())
            {
                return;
            }

            _cudaHintShown = true;
        }

        Log.Info("NVIDIA GPU found: 'earshot gpu install' adds the CUDA runtime, about twice as fast as Vulkan.");
    }

    private WhisperFactoryOptions FactoryOptions(int device) => new()
    {
        UseGpu = _model.UseGpu,
        GpuDevice = device,
        UseFlashAttention = _model.UseGpu && _model.FlashAttention,
    };

    private static void ConfigureRuntime(ModelOptions model)
    {
        lock (RuntimeGate)
        {
            // The native library can only be loaded once per process.
            if (_runtimeConfigured)
            {
                return;
            }

            if (model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase) && CudaRuntime.Prepare(model))
            {
                RuntimeOptions.LibraryPath = CudaRuntime.LoaderPath(model);
            }

            var order = model.Runtimes
                .Select(r => Enum.TryParse<RuntimeLibrary>(r, ignoreCase: true, out var lib) ? lib : (RuntimeLibrary?)null)
                .OfType<RuntimeLibrary>()
                .Distinct()
                .ToList();
            if (!order.Contains(RuntimeLibrary.Cpu))
            {
                order.Add(RuntimeLibrary.Cpu);
            }

            RuntimeOptions.RuntimeLibraryOrder = order;

            // whisper.cpp and the library loader explain here why a runtime (e.g. CUDA) was skipped.
            Whisper.net.Logger.LogProvider.AddLogger((level, message) =>
            {
                if (!string.IsNullOrWhiteSpace(message))
                {
                    GpuDevices.Observe(message);
                    var name = level.ToString();
                    var important = name.Contains("Error", StringComparison.OrdinalIgnoreCase) || name.Contains("Warn", StringComparison.OrdinalIgnoreCase);
                    Log.Write(important ? LogLevel.Warning : LogLevel.Debug, "whisper: " + message.Trim());
                }
            });
            _runtimeConfigured = true;
        }
    }

    public void Dispose()
    {
        _factory?.Dispose();
        _factory = null;
        _vadFactory?.Dispose();
        _vadFactory = null;
    }
}
