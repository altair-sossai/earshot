using System.Collections.Concurrent;
using System.Globalization;
using Earshot.Core.Audio;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Pipeline;
using Earshot.Core.Transcription;
using SherpaOnnx;

namespace Earshot.Core.Diarization;

/// <summary>A stretch of audio attributed to one (anonymous) speaker.</summary>
public readonly record struct SpeakerTurn(TimeSpan Start, TimeSpan End, int Speaker);

public interface ISpeakerDiarizer : IDisposable
{
    /// <summary>Finds who spoke when in a 16 kHz mono WAV track, reporting progress from 0 to 1.</summary>
    IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Diarizes, ahead of time, what is already recorded of a track still being written, so that
    /// <see cref="Diarize"/> has only the rest to do when it ends. Returns how far the track is diarized.
    /// </summary>
    TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken) => TimeSpan.Zero;
}

/// <summary>
/// Offline speaker diarization with sherpa-onnx: pyannote segmentation + speaker embeddings + clustering, on the
/// CPU, fully local. A track is diarized in windows (<see cref="TranscriptionOptions.DiarizationWindowMinutes"/>), each on its own (while the meeting is
/// recorded, see <see cref="Prediarize"/>), and the windows' speakers are then joined by their voice prints.
/// Measured on real calls, this agrees with diarizing the whole track at once as closely as a small change of
/// settings does, and leaves only the last window to do when a meeting ends.
/// </summary>
public sealed class SherpaSpeakerDiarizer : ISpeakerDiarizer
{

    /// <summary>The end of a track being recorded is left alone for this long (it is still being written).</summary>
    internal static readonly TimeSpan LiveMargin = TimeSpan.FromSeconds(30);

    /// <summary>A print for joining windows may come from this little speech (a print for recognizing a voice needs more).</summary>
    private static readonly TimeSpan MinLinkSpeech = TimeSpan.FromSeconds(0.5);

    /// <summary>One diarization of a track at a time (the one while recording and the final one share its cache).</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);

    private readonly ModelOptions _model;
    private readonly TranscriptionOptions _options;
    private readonly bool _useCache;
    private readonly int _threads;
    private readonly TimeSpan _window;
    private OfflineSpeakerDiarization? _diarization;
    private SherpaVoiceEmbedder? _embedder;
    private int _numClusters = int.MinValue;

    /// <param name="useCache">Keep the diarized windows beside the track (Earshot's own recordings only).</param>
    /// <param name="background">Runs beside a meeting being recorded: fewer threads, so the call keeps its CPU.</param>
    public SherpaSpeakerDiarizer(ModelOptions model, TranscriptionOptions options, bool useCache = false, bool background = false)
    {
        _model = model;
        _options = options;
        _useCache = useCache;
        _window = WindowOf(options);
        _threads = background
            ? Math.Clamp(Environment.ProcessorCount / 4, 1, 4)
            : Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
    }

    /// <summary>How much of a track is diarized at a time; <see cref="TimeSpan.MaxValue"/> = all of it at once.</summary>
    public static TimeSpan WindowOf(TranscriptionOptions options) =>
        options.DiarizationWindowMinutes > 0 ? TimeSpan.FromMinutes(options.DiarizationWindowMinutes) : TimeSpan.MaxValue;

    /// <summary>How alike two windows' speakers must be to be one person: follows the clustering threshold (higher = fewer speakers).</summary>
    public static float LinkSimilarity(TranscriptionOptions options) => Math.Clamp(1.2f - options.DiarizationThreshold, 0.1f, 0.95f);

    public IReadOnlyList<SpeakerTurn> Diarize(string wavPath, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
        gate.Wait(cancellationToken);
        try
        {
            TimeSpan duration;
            using (var reader = Open(wavPath))
            {
                duration = reader.Duration;
            }

            var windows = Windows(duration, _window);
            var link = windows.Count > 1;
            var cache = _useCache ? DiarizationCache.Load(wavPath, CacheKey()) : DiarizationCache.InMemory(CacheKey());
            var done = new List<DiarizedWindow>();
            var reused = 0;
            for (var i = 0; i < windows.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (start, end) = windows[i];
                var window = cache.Window(start, end);
                if (window is null)
                {
                    var index = i;
                    var windowProgress = progress is null ? null : new InlineProgress<double>(p => progress.Report((index + p) / windows.Count));
                    window = DiarizeWindow(wavPath, start, end, link, windowProgress);
                    cache.SetWindow(window);
                }
                else
                {
                    reused++;
                    if (link && window.Prints is null)
                    {
                        window = window with { Prints = Prints(wavPath, window.Turns) };
                        cache.SetWindow(window);
                    }
                }

                done.Add(window);
                progress?.Report((double)(i + 1) / windows.Count);
            }

            cache.Save();
            var turns = link ? Join(done) : done.SelectMany(w => w.Turns).ToList();
            progress?.Report(1);
            Log.Info($"Diarization of '{Path.GetFileName(wavPath)}': {turns.Select(t => t.Speaker).Distinct().Count()} speaker(s), {turns.Count} turn(s)" +
                     (reused > 0 ? $"; {reused} of {windows.Count} windows were already diarized (while recording or before)." : "."));
            return turns;
        }
        finally
        {
            gate.Release();
        }
    }

    public TimeSpan Prediarize(string wavPath, CancellationToken cancellationToken)
    {
        if (!_useCache || _window == TimeSpan.MaxValue)
        {
            return TimeSpan.Zero;
        }

        TimeSpan stable;
        using (var reader = Open(wavPath))
        {
            stable = reader.Duration - LiveMargin;
        }

        var covered = TimeSpan.Zero;
        var gate = Gates.GetOrAdd(Path.GetFullPath(wavPath), _ => new SemaphoreSlim(1, 1));
        for (var start = TimeSpan.Zero; start + _window <= stable; start += _window)
        {
            cancellationToken.ThrowIfCancellationRequested();
            gate.Wait(cancellationToken);
            try
            {
                var cache = DiarizationCache.Load(wavPath, CacheKey());
                if (cache.Window(start, start + _window) is null)
                {
                    cache.SetWindow(DiarizeWindow(wavPath, start, start + _window, withPrints: true, null));
                    cache.Save();
                }
            }
            finally
            {
                gate.Release();
            }

            covered = start + _window;
        }

        return covered;
    }

    /// <summary>The windows a track of <paramref name="duration"/> is diarized in: every <paramref name="window"/>, the last one shorter.</summary>
    public static IReadOnlyList<(TimeSpan Start, TimeSpan End)> Windows(TimeSpan duration, TimeSpan window)
    {
        var windows = new List<(TimeSpan, TimeSpan)>();
        for (var start = TimeSpan.Zero; start < duration; start = window == TimeSpan.MaxValue ? duration : start + window)
        {
            windows.Add((start, window != TimeSpan.MaxValue && start + window < duration ? start + window : duration));
        }

        return windows;
    }

    /// <summary>The meeting's speakers from its windows' speakers, joined by voice.</summary>
    private List<SpeakerTurn> Join(IReadOnlyList<DiarizedWindow> windows)
    {
        var locals = new List<LocalSpeaker>();
        var index = new Dictionary<(int Window, int Speaker), int>();
        for (var w = 0; w < windows.Count; w++)
        {
            foreach (var speaker in windows[w].Turns.Select(t => t.Speaker).Distinct().Order())
            {
                index[(w, speaker)] = locals.Count;
                locals.Add(new LocalSpeaker(w, windows[w].Prints?.GetValueOrDefault(speaker)));
            }
        }

        var global = SpeakerLinker.Link(locals, LinkSimilarity(_options), _options.Speakers);
        return windows
            .SelectMany((window, w) => window.Turns.Select(t => t with { Speaker = global[index[(w, t.Speaker)]] }))
            .OrderBy(t => t.Start)
            .ToList();
    }

    private DiarizedWindow DiarizeWindow(string wavPath, TimeSpan start, TimeSpan end, bool withPrints, IProgress<double>? progress)
    {
        float[] samples;
        using (var reader = Open(wavPath))
        {
            var first = (long)(start.TotalSeconds * reader.SampleRate);
            var count = (long)((end - start).TotalSeconds * reader.SampleRate);
            samples = reader.Read(first, (int)Math.Min(count, int.MaxValue));
        }

        var turns = new List<SpeakerTurn>();
        if (samples.Length > 0)
        {
            // A known number of speakers holds for the whole meeting, not for each of its windows.
            var diarization = Diarization(withPrints ? -1 : _options.Speakers > 0 ? _options.Speakers : -1);
            // Called from the native side after each chunk; returning 0 lets it continue.
            OfflineSpeakerDiarizationProgressCallback callback = (processed, total, _) =>
            {
                if (total > 0)
                {
                    progress?.Report(Math.Clamp((double)processed / total, 0, 1));
                }

                return 0;
            };
            var segments = diarization.ProcessWithCallback(samples, callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            turns.AddRange(segments.Select(s => new SpeakerTurn(start + TimeSpan.FromSeconds(s.Start), start + TimeSpan.FromSeconds(s.End), s.Speaker)));
        }

        return new DiarizedWindow(start, end, turns, withPrints ? Prints(wavPath, turns) : null);
    }

    /// <summary>A voice print of each speaker of a window, from their longest turns.</summary>
    private Dictionary<int, float[]> Prints(string wavPath, IReadOnlyList<SpeakerTurn> turns)
    {
        var embedder = _embedder ??= new SherpaVoiceEmbedder(_model, _threads);
        var prints = new Dictionary<int, float[]>();
        foreach (var speaker in turns.GroupBy(t => t.Speaker))
        {
            var print = embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, TimeSpan.FromSeconds(1)))
                        ?? embedder.Embed(wavPath, SpeakerRecognizer.Sample(speaker, SpeakerRecognizer.SampleLength, TimeSpan.FromSeconds(0.2)), MinLinkSpeech);
            if (print is not null)
            {
                prints[speaker.Key] = print;
            }
        }

        return prints;
    }

    private static PcmTrackReader Open(string wavPath)
    {
        var reader = new PcmTrackReader(wavPath);
        if (reader.SampleRate != TrackWriter.SampleRate)
        {
            reader.Dispose();
            throw new InvalidDataException($"Expected {TrackWriter.SampleRate} Hz audio.");
        }

        return reader;
    }

    /// <summary>Settings that change a window's result: windows diarized with others are not reused.</summary>
    private string CacheKey() => Earshot.Core.CacheKey.For(
        "diarization-1",
        _window.Ticks.ToString(CultureInfo.InvariantCulture),
        FileSize(ModelCatalog.SegmentationPath(_model)),
        FileSize(ModelCatalog.SpeakerEmbeddingPath(_model)),
        _options.DiarizationThreshold.ToString(CultureInfo.InvariantCulture),
        _options.Speakers.ToString(CultureInfo.InvariantCulture));

    private static string FileSize(string path) => File.Exists(path) ? new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture) : "";

    private OfflineSpeakerDiarization Diarization(int numClusters)
    {
        if (_diarization is null)
        {
            _diarization = new OfflineSpeakerDiarization(Config(numClusters));
            _numClusters = numClusters;
        }
        else if (_numClusters != numClusters)
        {
            _diarization.SetConfig(Config(numClusters));
            _numClusters = numClusters;
        }

        return _diarization;
    }

    private OfflineSpeakerDiarizationConfig Config(int numClusters)
    {
        var segmentation = ModelCatalog.SegmentationPath(_model);
        var embedding = ModelCatalog.SpeakerEmbeddingPath(_model);
        foreach (var file in new[] { segmentation, embedding })
        {
            if (!File.Exists(file))
            {
                throw new FileNotFoundException($"Diarization model not found at '{file}'. Run 'earshot models download'.", file);
            }
        }

        var config = new OfflineSpeakerDiarizationConfig();
        config.Segmentation.Pyannote.Model = segmentation;
        config.Segmentation.NumThreads = _threads;
        config.Segmentation.Provider = "cpu";
        config.Embedding.Model = embedding;
        config.Embedding.NumThreads = _threads;
        config.Embedding.Provider = "cpu";
        config.Clustering.NumClusters = numClusters;
        config.Clustering.Threshold = _options.DiarizationThreshold;
        config.MinDurationOn = 0.3f;
        config.MinDurationOff = 0.5f;
        return config;
    }

    public void Dispose()
    {
        _diarization?.Dispose();
        _diarization = null;
        _embedder?.Dispose();
        _embedder = null;
    }
}
