using System.Globalization;
using System.Text;
using Earshot.Core.Configuration;
using Earshot.Core.Diagnostics;
using Earshot.Core.Output;
using Earshot.Core.Pipeline;
using Earshot.Core.Platform;
using Earshot.Core.Transcription;

namespace Earshot.Core.TaskDetection;

/// <summary>What task detection is doing, for status.json (counts and paths only, never what was said).</summary>
public sealed record TaskDetectionStatus(
    string State,
    int Count,
    int New,
    int Revision,
    string? File,
    string? LiveTranscript,
    string? Model,
    string? Problem,
    bool Paused);

/// <summary>
/// Task detection, beside the recording engine (<see cref="IMeetingCompanion"/>): while detection is on, it asks for a
/// live pass every few seconds with a short margin, sends the lines just transcribed to a language model, and writes
/// the tasks found to the meeting's <see cref="TaskFile"/>. When the meeting is transcribed, it reads what the live
/// passes had not reached yet and moves the file next to the transcript. Off: it does nothing at all.
/// </summary>
public sealed class TaskDetector : IMeetingCompanion, IAsyncDisposable
{
    /// <summary>Where the live transcript is written in the meeting's recording folder, for the MCP tool "live_transcript".</summary>
    public const string LiveFileName = "live.md";

    /// <summary>How much is left out at the end of the tracks with <see cref="TaskDetectionOptions.FastMargin"/>.</summary>
    public static readonly TimeSpan FastMargin = TimeSpan.FromSeconds(3);

    /// <summary>How much before the shortcut was pressed is read again for the task it marks.</summary>
    private static readonly TimeSpan MarkedWindow = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan ProblemCheckEvery = TimeSpan.FromSeconds(30);

    private const int MaxFailuresInARow = 3;

    private static readonly TimeSpan BackOff = TimeSpan.FromMinutes(1);

    private readonly EarshotOptions _options;
    private readonly Func<EarshotOptions, CancellationToken, Task<ITaskModel>> _createModel;
    private readonly Func<EarshotOptions, string?> _problem;
    private readonly Func<CancellationToken, Task<IAsyncDisposable>> _localTurn;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly Lock _problemGate = new();
    private readonly Dictionary<string, Meeting> _meetings = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private (DateTimeOffset At, string? Problem)? _lastProblem;
    private string? _lastFile;

    public TaskDetector(
        EarshotOptions options,
        Func<EarshotOptions, CancellationToken, Task<ITaskModel>>? createModel = null,
        Func<EarshotOptions, string?>? problem = null,
        TimeProvider? time = null,
        Func<CancellationToken, Task<IAsyncDisposable>>? localTurn = null)
    {
        _options = options;
        _createModel = createModel ?? ((o, ct) => TaskModels.CreateAsync(o, ct));
        _problem = problem ?? (o => TaskModels.Problem(o));
        _time = time ?? TimeProvider.System;
        _localTurn = localTurn ?? Details.LocalModelTurn.TakeAsync;
    }

    /// <summary>A task was found (on a worker thread): the tray shows it.</summary>
    public event Action<TaskFile, DetectedTask>? Found;

    /// <summary>A meeting's detection is done (its file is next to the transcript).</summary>
    public event Action<TaskFile, string>? Finished;

    private TaskDetectionOptions Settings => _options.TaskDetection;

    private bool Enabled => Settings.Enabled && _options.Transcription.Enabled;

    public LivePace? Pace(SessionInfo session)
    {
        if (!Enabled || Problem() is not null || IsPaused(session))
        {
            return null;
        }

        var interval = TimeSpan.FromSeconds(Settings.IntervalSeconds);
        return new LivePace(interval, interval, Settings.FastMargin ? FastMargin : Audio.PcmTrackReader.LiveMargin);
    }

    public void OnLivePass(SessionInfo session, LiveTranscript transcript)
    {
        if (!Enabled || Problem() is not null || IsPaused(session))
        {
            return;
        }

        var meeting = Track(session);
        WriteLiveTranscript(session, transcript);
        lock (_gate)
        {
            meeting.Latest = transcript;
            if (!meeting.Running.IsCompleted)
            {
                meeting.Pending = true;
                return;
            }

            meeting.Running = Task.Run(() => DetectLiveAsync(meeting));
        }
    }

    public void OnRecordingEnded(SessionInfo session, bool discarded)
    {
        Meeting? meeting;
        lock (_gate)
        {
            if (!_meetings.TryGetValue(session.Id, out meeting))
            {
                return;
            }

            meeting.Ended = true;
            if (discarded)
            {
                _meetings.Remove(session.Id);
            }
        }

        if (discarded)
        {
            _ = meeting.Running.ContinueWith(_ => meeting.DisposeModelAsync(), TaskScheduler.Default);
            return;
        }

        Save(meeting, f => f.State = TaskFileState.Finishing);

        // The model is not needed until the final reading (it may be a local server holding graphics memory while the
        // meeting is transcribed, or forever if that transcription fails): stopped now, started again when needed.
        lock (_gate)
        {
            meeting.Running = meeting.Running.ContinueWith(_ => meeting.DisposeModelAsync(), TaskScheduler.Default).Unwrap();
        }
    }

    public async Task OnTranscribedAsync(SessionInfo session, string transcriptPath, CancellationToken cancellationToken)
    {
        Meeting? meeting;
        lock (_gate)
        {
            _meetings.TryGetValue(session.Id, out meeting);
        }

        if (meeting is null)
        {
            // Earshot restarted during the meeting: go on from the file the meeting left, if it was followed.
            if (!Enabled || TaskStore.Load(TaskStore.SessionPath(session.Directory)) is not { } left || left.Paused)
            {
                return;
            }

            meeting = Track(session);
            meeting.ReadUpTo = TimeSpan.FromSeconds(left.ReadSeconds);
        }

        IAsyncDisposable? turn = null;
        try
        {
            await meeting.Running;
            if (Enabled && !meeting.File.Paused && Problem() is null)
            {
                if (TaskModels.IsLocal(_options))
                {
                    // The meeting's details are written now too, with a local model as well: one at a time on the card.
                    turn = await _localTurn(cancellationToken);
                }

                await DetectFinalAsync(meeting, transcriptPath, cancellationToken);
            }

            // Moved under the task files' lock, from the file on disk: a task the app marked sent or dismissed since the
            // last check stays so.
            var final = TaskStore.PathOf(transcriptPath);
            var written = TaskStore.Move(meeting.FilePath, final, f =>
            {
                f.State = TaskFileState.Done;
                f.TranscriptPath = transcriptPath;
                f.Title = session.Title ?? f.Title;
            }, meeting.File);
            meeting.File = written;
            _lastFile = final;
            Log.Info($"Task detection of {session.Id}: {written.Tasks.Count} task(s) in {written.Checks} check(s), saved next to the transcript.");
            Notify(() => Finished?.Invoke(written, final));
        }
        finally
        {
            lock (_gate)
            {
                _meetings.Remove(session.Id);
            }

            await meeting.DisposeModelAsync();
            if (turn is not null)
            {
                await turn.DisposeAsync(); // only once the model is stopped
            }
        }
    }

    /// <summary>
    /// The shortcut "there is a task here": a placeholder card right away, and the 90 seconds before it are read again
    /// (at the next pass) for the task that was just discussed. Returns the placeholder, or null when no meeting is followed.
    /// </summary>
    public DetectedTask? MarkHere()
    {
        Meeting? meeting;
        lock (_gate)
        {
            meeting = _meetings.Values.FirstOrDefault(m => !m.Ended);
        }

        if (meeting is null)
        {
            return null;
        }

        var at = _time.GetUtcNow() - meeting.Session.StartedAt;
        var placeholder = new DetectedTask
        {
            Id = TaskStore.NewId(),
            Title = $"Task marked at {TranscriptWriter.FormatTime(at)}",
            At = TranscriptWriter.FormatTime(at),
            Marked = true,
            DetectedAt = _time.GetUtcNow(),
        };
        lock (_gate)
        {
            meeting.Marked = at;
        }

        Save(meeting, f => f.Tasks.Add(placeholder));
        Log.Info($"Task marked by the user at {placeholder.At}.");
        return placeholder;
    }

    /// <summary>What detection is doing, for status.json; null when it is off.</summary>
    public TaskDetectionStatus? Status()
    {
        if (!Settings.Enabled)
        {
            return null;
        }

        Meeting? meeting;
        lock (_gate)
        {
            meeting = _meetings.Values.FirstOrDefault(m => !m.Ended) ?? _meetings.Values.FirstOrDefault();
        }

        var problem = _options.Transcription.Enabled ? Problem() : "transcription is off";
        var file = meeting?.File;
        var state = problem is not null ? "setup"
            : meeting is null ? "ready"
            : file!.Paused ? "paused"
            : meeting.Failures > 0 ? "error"
            : meeting.Ended ? "finishing"
            : "listening";
        return new TaskDetectionStatus(
            state,
            file?.Tasks.Count ?? 0,
            file?.Tasks.Count(t => t.State == TaskState.New) ?? 0,
            file?.Revision ?? 0,
            meeting?.FilePath ?? _lastFile,
            meeting is null ? null : Path.Combine(meeting.Session.Directory, LiveFileName),
            meeting?.ModelName,
            problem ?? (meeting?.Failures > 0 ? file?.Error : null),
            file?.Paused ?? false);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        List<Meeting> meetings;
        lock (_gate)
        {
            meetings = [.. _meetings.Values];
        }

        foreach (var meeting in meetings)
        {
            try
            {
                await meeting.Running;
            }
            catch (Exception)
            {
                // Already logged.
            }

            await meeting.DisposeModelAsync();
        }

        _stop.Dispose();
    }

    /// <summary>Why the model cannot be used (no key...), checked at most every <see cref="ProblemCheckEvery"/>.</summary>
    private string? Problem()
    {
        lock (_problemGate)
        {
            var now = _time.GetUtcNow();
            if (_lastProblem is { } last && now - last.At < ProblemCheckEvery)
            {
                return last.Problem;
            }

            string? problem;
            try
            {
                problem = _problem(_options);
            }
            catch (Exception ex)
            {
                problem = ex.Message;
            }

            _lastProblem = (now, problem);
            return problem;
        }
    }

    private bool IsPaused(SessionInfo session)
    {
        lock (_gate)
        {
            if (_meetings.TryGetValue(session.Id, out var meeting))
            {
                // The app may pause it: read the file again when it changed.
                meeting.Refresh();
                return meeting.File.Paused;
            }
        }

        return TaskStore.Load(TaskStore.SessionPath(session.Directory)) is { Paused: true };
    }

    private Meeting Track(SessionInfo session)
    {
        lock (_gate)
        {
            if (_meetings.TryGetValue(session.Id, out var meeting))
            {
                return meeting;
            }

            var path = TaskStore.SessionPath(session.Directory);
            var file = TaskStore.Update(path, f => f.Title = session.Title ?? f.Title, () => new TaskFile
            {
                SessionId = session.Id,
                App = session.App,
                Title = session.Title,
                StartedAt = session.StartedAt,
                State = TaskFileState.Live,
            }) ?? new TaskFile();
            meeting = new Meeting(session, path, file);
            _meetings[session.Id] = meeting;
            Log.Info($"Task detection follows {session.Id} ({TaskModels.ModelId(_options)} via {TaskModels.Provider(_options)}).");
            return meeting;
        }
    }

    private async Task DetectLiveAsync(Meeting meeting)
    {
        while (!_stop.IsCancellationRequested)
        {
            LiveTranscript transcript;
            TimeSpan? marked;
            lock (_gate)
            {
                transcript = meeting.Latest;
                marked = meeting.Marked;
                meeting.Pending = false;
            }

            if (meeting.Failures >= MaxFailuresInARow && _time.GetUtcNow() - meeting.FailedAt < BackOff)
            {
                return;
            }

            var from = marked is { } at && at - MarkedWindow < meeting.ReadUpTo ? at - MarkedWindow : meeting.ReadUpTo;
            var fresh = transcript.Segments.Where(s => s.End > from).ToList();
            if (fresh.Count > 0 || (marked is { } m && transcript.Covered >= m))
            {
                var done = await CheckAsync(meeting, transcript.Segments, fresh, from, marked, final: false, _stop.Token);
                if (done && marked is not null && transcript.Covered >= marked)
                {
                    lock (_gate)
                    {
                        if (meeting.Marked == marked)
                        {
                            meeting.Marked = null;
                        }
                    }
                }
            }

            lock (_gate)
            {
                if (!meeting.Pending)
                {
                    return;
                }
            }
        }
    }

    private async Task DetectFinalAsync(Meeting meeting, string transcriptPath, CancellationToken cancellationToken)
    {
        var lines = ReadTranscript(transcriptPath);
        var from = meeting.Marked is { } at && at - MarkedWindow < meeting.ReadUpTo ? at - MarkedWindow : meeting.ReadUpTo;
        var fresh = lines.Where(s => s.Start >= from).ToList();
        if (fresh.Count == 0 && meeting.Marked is null)
        {
            return;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        await CheckAsync(meeting, lines, fresh, from, meeting.Marked, final: true, linked.Token);
    }

    /// <summary>One question to the model; returns whether it was answered.</summary>
    private async Task<bool> CheckAsync(Meeting meeting, IReadOnlyList<TranscriptSegment> all, List<TranscriptSegment> fresh, TimeSpan from, TimeSpan? marked, bool final, CancellationToken cancellationToken)
    {
        var context = all.Where(s => s.End <= from && s.End > from - TimeSpan.FromMinutes(Settings.ContextMinutes)).ToList();
        try
        {
            meeting.Model ??= await _createModel(_options, cancellationToken);
            meeting.ModelName = meeting.Model.Name;
            var system = TaskPrompt.System(Settings, _options.Output, _options.Transcription.Language);
            var user = TaskPrompt.User(meeting.Session.Title ?? meeting.File.Title, context, fresh, meeting.File.Tasks, marked);
            var asked = System.Diagnostics.Stopwatch.StartNew();
            var answer = await meeting.Model.AskAsync(system, user, cancellationToken);
            var answered = asked.Elapsed.TotalSeconds;
            var found = TaskPrompt.Parse(answer);
            var now = _time.GetUtcNow();
            var added = new List<DetectedTask>();
            var file = Save(meeting, f =>
            {
                f.Checks++;
                f.CheckSeconds = Math.Round(f.CheckSeconds + answered, 2);
                f.Error = null;
                f.ReadSeconds = Math.Max(f.ReadSeconds, (fresh.Count > 0 ? fresh.Max(s => s.End) : from).TotalSeconds);
                foreach (var task in found)
                {
                    if (f.Tasks.Any(t => !string.IsNullOrEmpty(t.Quote) && TaskPrompt.SameTask(t.Title, task.Title)))
                    {
                        continue;
                    }

                    var detected = ToDetected(meeting, task, fresh, now, final, marked is not null);
                    f.Tasks.Add(detected);
                    added.Add(detected);
                }

                if (marked is not null && added.Count > 0)
                {
                    // The model found the task the user marked: the placeholder is no longer needed.
                    f.Tasks.RemoveAll(t => t.Marked && string.IsNullOrEmpty(t.Quote) && t.State == TaskState.New);
                }
                else if (marked is { } at && f.Tasks.FirstOrDefault(t => t.Marked && string.IsNullOrEmpty(t.Quote) && t.Description.Length == 0) is { } placeholder)
                {
                    placeholder.Description = Excerpt(all.Where(s => s.End > at - MarkedWindow && s.Start <= at));
                }
            });
            meeting.ReadUpTo = fresh.Count > 0 ? fresh.Max(s => s.End) : from > meeting.ReadUpTo ? from : meeting.ReadUpTo;
            meeting.Failures = 0;
            Log.Debug($"Task check of {meeting.Session.Id} up to {TranscriptWriter.FormatTime(meeting.ReadUpTo)}: {fresh.Count} new line(s), {added.Count} task(s), answered in {answered:0.0}s.");
            foreach (var task in added)
            {
                var when = task.DelaySeconds is { } delay ? $"{delay:0}s after it was said" : "in the final reading";
                // Only when and how: the title comes from what was said, and the log never holds that.
                Log.Info($"Task {task.Id} found in {meeting.Session.Id} at {task.At} ({when}, {task.Confidence} confidence).");
                if (file is not null)
                {
                    Notify(() => Found?.Invoke(file, task));
                }
            }

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            meeting.Failures++;
            meeting.FailedAt = _time.GetUtcNow();
            Log.Warning($"Task check of {meeting.Session.Id} failed ({meeting.Failures} in a row): {ex.Message}");
            Save(meeting, f => f.Error = ex.Message);
            if (meeting.Model is not null && meeting.Failures >= MaxFailuresInARow)
            {
                await meeting.DisposeModelAsync(); // started again at the next check
            }

            return false;
        }
    }

    private DetectedTask ToDetected(Meeting meeting, FoundTask task, List<TranscriptSegment> fresh, DateTimeOffset now, bool final, bool marked)
    {
        // "00:12:34" as asked, or "12:34" (minutes and seconds, never hours and minutes).
        var at = TranscriptWriter.TryParseTime(task.At, out var time) ? time : fresh.Count > 0 ? fresh[0].Start : TimeSpan.Zero;
        var said = fresh.Where(s => s.Start <= at + TimeSpan.FromSeconds(1)).Select(s => s.End).DefaultIfEmpty(at).Max();
        var project = FindProject(task);
        return new DetectedTask
        {
            Id = TaskStore.NewId(),
            Title = task.Title,
            Description = task.Description,
            Quote = task.Quote,
            RequestedBy = task.RequestedBy,
            At = TranscriptWriter.FormatTime(at),
            Project = project?.Name,
            Folder = project?.Path ?? Settings.DefaultFolder,
            Questions = [.. task.Questions],
            Confidence = task.Confidence,
            DetectedAt = now,
            DelaySeconds = final ? null : Math.Max(0, Math.Round((now - (meeting.Session.StartedAt + said)).TotalSeconds, 1)),
            Marked = marked,
            Final = final,
        };
    }

    /// <summary>The project the model named, or the one whose keywords the task mentions.</summary>
    private TaskProject? FindProject(FoundTask task)
    {
        var projects = Settings.Projects;
        if (projects.FirstOrDefault(p => p.Name.Equals(task.Project, StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            return named;
        }

        var text = $"{task.Title} {task.Description} {task.Quote}";
        return projects.FirstOrDefault(p => p.Keywords.Any(k => k.Length > 0 && text.Contains(k, StringComparison.OrdinalIgnoreCase)));
    }

    private static string Excerpt(IEnumerable<TranscriptSegment> lines) =>
        string.Join("\n", lines.Select(s => $"[{TranscriptWriter.FormatTime(s.Start)}] {s.Speaker}: {s.Text}"));

    private TaskFile? Save(Meeting meeting, Action<TaskFile> change)
    {
        try
        {
            var file = TaskStore.Update(meeting.FilePath, change, () => meeting.File);
            if (file is not null)
            {
                meeting.File = file;
                meeting.Stamp = Stamp(meeting.FilePath);
            }

            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Could not save the tasks of {meeting.Session.Id}: {ex.Message}");
            change(meeting.File);
            return meeting.File;
        }
    }

    private static void WriteLiveTranscript(SessionInfo session, LiveTranscript transcript)
    {
        try
        {
            var text = new StringBuilder();
            text.AppendLine(CultureInfo.InvariantCulture, $"# {session.Title ?? session.App} (live, up to {TranscriptWriter.FormatTime(transcript.Covered)})");
            text.AppendLine();
            foreach (var line in transcript.Segments)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"**[{TranscriptWriter.FormatTime(line.Start)}] {line.Speaker}:** {line.Text}");
                text.AppendLine();
            }

            SafeFile.WriteAllTextAtomic(Path.Combine(session.Directory, LiveFileName), text.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"Could not write the live transcript of {session.Id}: {ex.Message}");
        }
    }

    /// <summary>The spoken lines of a written transcript.</summary>
    internal static IReadOnlyList<TranscriptSegment> ReadTranscript(string path)
    {
        var lines = new List<TranscriptSegment>();
        foreach (var line in File.ReadLines(path))
        {
            if (TranscriptFormat.TryParseLine(line, out var time, out var speaker, out var text) && TranscriptWriter.TryParseTime(time, out var start))
            {
                if (lines.Count > 0 && lines[^1].End == lines[^1].Start)
                {
                    lines[^1] = lines[^1] with { End = start };
                }

                lines.Add(new TranscriptSegment(start, start, speaker, text));
            }
        }

        if (lines.Count > 0)
        {
            lines[^1] = lines[^1] with { End = lines[^1].Start + TimeSpan.FromSeconds(5) };
        }

        return lines;
    }

    private static DateTime Stamp(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    private static void Notify(Action notify)
    {
        try
        {
            notify();
        }
        catch (Exception ex)
        {
            Log.Warning($"Could not show a detected task: {ex.Message}");
        }
    }

    /// <summary>A meeting being followed: its file, how far it was read, the model, and the check under way.</summary>
    private sealed class Meeting(SessionInfo session, string filePath, TaskFile file)
    {
        public SessionInfo Session { get; } = session;

        public string FilePath { get; } = filePath;

        public TaskFile File { get; set; } = file;

        public DateTime Stamp { get; set; }

        public LiveTranscript Latest { get; set; } = LiveTranscript.Empty;

        public TimeSpan ReadUpTo { get; set; }

        public TimeSpan? Marked { get; set; }

        public Task Running { get; set; } = Task.CompletedTask;

        public bool Pending { get; set; }

        public bool Ended { get; set; }

        public int Failures { get; set; }

        public DateTimeOffset FailedAt { get; set; }

        public ITaskModel? Model { get; set; }

        public string? ModelName { get; set; }

        /// <summary>Reads the file again when another process (the app) changed it.</summary>
        public void Refresh()
        {
            var stamp = TaskDetector.Stamp(FilePath);
            if (stamp != Stamp && TaskStore.Load(FilePath) is { } fresh)
            {
                File = fresh;
                Stamp = stamp;
            }
        }

        public async Task DisposeModelAsync()
        {
            if (Model is { } model)
            {
                Model = null;
                try
                {
                    await model.DisposeAsync();
                }
                catch (Exception ex)
                {
                    Log.Debug($"Could not stop the task model: {ex.Message}");
                }
            }
        }
    }
}
