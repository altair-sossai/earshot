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
}

/// <summary>Transcribes 16 kHz mono WAV tracks with whisper.cpp (via Whisper.net), skipping silence with VAD.</summary>
public sealed class WhisperTranscriber : ITranscriber
{
    private static readonly TimeSpan VadWindow = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxChunk = TimeSpan.FromSeconds(28);
    private static readonly TimeSpan Padding = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan MinChunk = TimeSpan.FromSeconds(1.2);
    private static readonly Lock RuntimeGate = new();
    private static bool _runtimeConfigured;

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

    public async Task<IReadOnlyList<TranscriptSegment>> TranscribeTrackAsync(string wavPath, string speaker, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        EnsureLoaded();

        using var reader = new PcmTrackReader(wavPath);
        if (reader.SampleRate != TrackWriter.SampleRate)
        {
            throw new InvalidDataException($"Expected {TrackWriter.SampleRate} Hz audio.");
        }

        var regions = DetectSpeech(reader);
        Log.Info($"Track '{Path.GetFileName(wavPath)}': {reader.Duration:hh\\:mm\\:ss} audio, {regions.Count} speech chunk(s).");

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

        await using var processor = builder.Build();
        var segments = new List<TranscriptSegment>();

        for (var i = 0; i < regions.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var region = regions[i];
            var start = (long)(region.Start.TotalSeconds * reader.SampleRate);
            var count = (int)(region.Duration.TotalSeconds * reader.SampleRate);
            var samples = reader.Read(start, count);

            var minSamples = (int)(MinChunk.TotalSeconds * reader.SampleRate);
            if (samples.Length < minSamples)
            {
                Array.Resize(ref samples, minSamples); // whisper.cpp ignores inputs shorter than ~1 s
            }

            await foreach (var segment in processor.ProcessAsync(samples, cancellationToken))
            {
                var text = segment.Text.Trim();
                if (_transcription.FilterHallucinations && HallucinationFilter.IsHallucination(text))
                {
                    continue;
                }

                var segmentEnd = region.Start + segment.End;
                segments.Add(new TranscriptSegment(region.Start + segment.Start, segmentEnd > region.End ? region.End : segmentEnd, speaker, text, segment.Language));
            }

            progress?.Report((i + 1d) / regions.Count);
        }

        if (regions.Count == 0)
        {
            progress?.Report(1);
        }

        return segments;
    }

    private IReadOnlyList<TimeRange> DetectSpeech(PcmTrackReader reader)
    {
        var raw = new List<TimeRange>();
        var windowSamples = (int)(VadWindow.TotalSeconds * reader.SampleRate);
        var processor = CreateVadProcessor();

        try
        {
            for (long start = 0; start < reader.SampleCount; start += windowSamples)
            {
                var samples = reader.Read(start, windowSamples);
                var offset = TimeSpan.FromSeconds((double)start / reader.SampleRate);
                if (processor is not null)
                {
                    foreach (var vad in processor.DetectSpeech(samples))
                    {
                        raw.Add(new TimeRange(offset + vad.Start, offset + vad.End));
                    }
                }
                else
                {
                    raw.AddRange(EnergySpeechDetector.Detect(samples, reader.SampleRate, offset));
                }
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
                .WithThreshold(0.5f)
                .WithMinSpeechDuration(TimeSpan.FromMilliseconds(250))
                .WithMinSilenceDuration(TimeSpan.FromMilliseconds(500))
                .WithSpeechPadding(TimeSpan.FromMilliseconds(200))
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
        var device = _model.GpuDevice >= 0 ? _model.GpuDevice : _autoGpuDevice ?? 0;
        _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
        LoadedRuntime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";

        // Laptops often list the integrated GPU first; whisper.cpp would then run on it, several times slower.
        if (_model.UseGpu && _model.GpuDevice < 0 && _autoGpuDevice is null)
        {
            _autoGpuDevice = GpuDevices.PreferredIndex(GpuDevices.Snapshot()) ?? 0;
            if (_autoGpuDevice != device)
            {
                _factory.Dispose();
                device = _autoGpuDevice.Value;
                _factory = WhisperFactory.FromPath(path, FactoryOptions(device));
            }
        }

        var gpu = _model.UseGpu ? GpuDevices.Name(device) : null;
        Log.Info($"Loaded model '{Path.GetFileName(path)}' on runtime {LoadedRuntime}{(gpu is null ? "" : $" ({gpu})")}.");
        if (_model.UseGpu && LoadedRuntime != "Cuda" && !_cudaHintShown &&
            _model.Runtimes.Contains("Cuda", StringComparer.OrdinalIgnoreCase) && !CudaRuntime.IsInstalled(_model) && CudaRuntime.HasNvidiaDriver())
        {
            _cudaHintShown = true;
            Log.Info("NVIDIA GPU found: 'earshot gpu install' adds the CUDA runtime, about twice as fast as Vulkan.");
        }
    }

    private static bool _cudaHintShown;

    private WhisperFactoryOptions FactoryOptions(int device) => new()
    {
        UseGpu = _model.UseGpu,
        GpuDevice = device,
        UseFlashAttention = _model.UseGpu && _model.FlashAttention,
    };

    private static int? _autoGpuDevice;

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
