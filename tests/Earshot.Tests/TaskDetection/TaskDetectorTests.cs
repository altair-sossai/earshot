using Earshot.Core.Configuration;
using Earshot.Core.Pipeline;
using Earshot.Core.TaskDetection;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;

namespace Earshot.Tests.TaskDetection;

/// <summary>Following a meeting: what is sent to the model, the tasks file, the end of the meeting, and when it does nothing.</summary>
public class TaskDetectorTests
{
    /// <summary>A model that answers from a queue and keeps the prompts it got.</summary>
    private sealed class FakeModel(params string[] answers) : ITaskModel
    {
        private readonly Queue<string> _answers = new(answers);

        public List<string> Prompts { get; } = [];

        public string Name => "fake";

        public Task<string> AskAsync(string system, string user, CancellationToken cancellationToken)
        {
            lock (Prompts)
            {
                Prompts.Add(user);
                return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue() : """{"tasks": []}""");
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private const string ColumnTask = """
        {"tasks": [{"title": "Adicionar coluna 'último vencimento' na planilha de faturamento", "description": "Na planilha de faturamento, adicionar a coluna.", "quote": "adiciona uma coluna último vencimento", "requested_by": "Outros", "time": "00:00:10", "project": "Financeiro", "questions": ["Qual planilha?"], "confidence": "high"}]}
        """;

    private static (EarshotOptions Options, SessionInfo Session) Meeting(TempDirectory temp, bool enabled = true)
    {
        var options = TestOptions.In(temp);
        options.TaskDetection.Enabled = enabled;
        options.TaskDetection.Projects = [new TaskProject { Name = "Financeiro", Path = @"D:\Financeiro", Keywords = ["faturamento"] }];
        var session = new SessionStore(options.Output.AudioDir).Create("ms-teams", DateTimeOffset.Now - TimeSpan.FromMinutes(1));
        session.Title = "Daily";
        return (options, session);
    }

    private static LiveTranscript Said(params (int Second, string Speaker, string Text)[] lines) => new(
        TimeSpan.FromSeconds(lines.Max(l => l.Second) + 5),
        [.. lines.Select(l => new TranscriptSegment(TimeSpan.FromSeconds(l.Second), TimeSpan.FromSeconds(l.Second + 4), l.Speaker, l.Text))]);

    /// <summary>A turn of the local model that only says when it is taken and given back (the real one is a file of the install).</summary>
    private sealed class FakeTurn(List<string> events) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            events.Add("turn given back");
            return ValueTask.CompletedTask;
        }
    }

    private static TaskDetector Detector(EarshotOptions options, FakeModel model, List<string>? events = null) =>
        new(options, (_, _) => Task.FromResult<ITaskModel>(model), _ => null, localTurn: _ =>
        {
            events?.Add("turn taken");
            return Task.FromResult<IAsyncDisposable>(new FakeTurn(events ?? []));
        });

    private static async Task<TaskFile> WaitForTasks(string path, int count)
    {
        for (var i = 0; i < 200; i++)
        {
            if (TaskStore.Load(path) is { } file && file.Tasks.Count >= count && file.Checks > 0)
            {
                return file;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("No tasks were written.");
    }

    [Fact]
    public async Task Finds_a_task_in_the_new_lines_and_writes_it_with_its_project_folder()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel(ColumnTask);
        await using var detector = Detector(options, model);

        Assert.Equal(TimeSpan.FromSeconds(15), detector.Pace(session)!.Interval);
        Assert.Equal(TaskDetector.FastMargin, detector.Pace(session)!.Margin);
        detector.OnLivePass(session, Said((10, "Outros", "Pega a planilha de faturamento e adiciona uma coluna último vencimento.")));

        var file = await WaitForTasks(TaskStore.SessionPath(session.Directory), 1);
        var task = Assert.Single(file.Tasks);
        Assert.Equal("Financeiro", task.Project);
        Assert.Equal(@"D:\Financeiro", task.Folder);
        Assert.Equal("00:00:10", task.At);
        Assert.Equal(["Qual planilha?"], task.Questions);
        Assert.NotNull(task.DelaySeconds);
        Assert.Contains("NEW lines:\r\n[00:00:10] Outros: Pega a planilha", model.Prompts[0].Replace("\r\n", "\n").Replace("\n", "\r\n"));
        Assert.True(File.Exists(Path.Combine(session.Directory, TaskDetector.LiveFileName)));
        Assert.Equal(1, detector.Status()!.New);
    }

    [Fact]
    public async Task Sends_only_lines_not_read_yet_and_does_not_list_a_task_twice()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel(ColumnTask, ColumnTask);
        await using var detector = Detector(options, model);

        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna último vencimento.")));
        await WaitForTasks(TaskStore.SessionPath(session.Directory), 1);
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna último vencimento."), (40, "Eu", "Ok, faço hoje a coluna de vencimento.")));
        for (var i = 0; i < 200 && TaskStore.Load(TaskStore.SessionPath(session.Directory))!.Checks < 2; i++)
        {
            await Task.Delay(25);
        }

        Assert.Single(TaskStore.Load(TaskStore.SessionPath(session.Directory))!.Tasks);
        var second = model.Prompts[1];
        var fresh = second[second.IndexOf("NEW lines:", StringComparison.Ordinal)..];
        Assert.Contains("Ok, faço hoje", fresh, StringComparison.Ordinal);
        Assert.DoesNotContain("Adiciona uma coluna", fresh, StringComparison.Ordinal); // now only context
        Assert.Contains("Tasks already found", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task At_the_end_reads_what_the_live_passes_had_not_reached_and_moves_the_file_next_to_the_transcript()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel("""{"tasks": []}""", ColumnTask);
        await using var detector = Detector(options, model);
        detector.OnLivePass(session, Said((5, "Eu", "Bom dia.")));
        await WaitForTasks(TaskStore.SessionPath(session.Directory), 0);

        var transcript = temp.Combine("transcripts", "0900-teams.md");
        Directory.CreateDirectory(Path.GetDirectoryName(transcript)!);
        File.WriteAllLines(transcript, ["# Daily", "", "**[00:00:05] Eu:** Bom dia.", "", "**[00:00:30] Outros:** Adiciona uma coluna último vencimento."]);
        detector.OnRecordingEnded(session, discarded: false);
        await detector.OnTranscribedAsync(session, transcript, CancellationToken.None);

        var file = TaskStore.Load(TaskStore.PathOf(transcript))!;
        Assert.Equal(TaskFileState.Done, file.State);
        Assert.Equal(transcript, file.TranscriptPath);
        Assert.True(Assert.Single(file.Tasks).Final);
        Assert.False(File.Exists(TaskStore.SessionPath(session.Directory)));
        Assert.DoesNotContain("Bom dia", model.Prompts[1][model.Prompts[1].IndexOf("NEW lines:", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_task_sent_while_the_meeting_is_transcribed_stays_sent_and_is_found_once_its_file_moved()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel(ColumnTask);
        await using var detector = Detector(options, model);
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna último vencimento.")));
        var live = await WaitForTasks(TaskStore.SessionPath(session.Directory), 1);
        var id = live.Tasks[0].Id;
        detector.OnRecordingEnded(session, discarded: false);

        // The app marks it sent while the meeting is being transcribed: the detector's copy of the file is now behind.
        var transcripts = temp.Combine("transcripts");
        TaskStore.UpdateMeeting(TaskStore.SessionPath(session.Directory), session.Id, transcripts, f => f.Find(id)!.State = TaskState.Sent);

        var transcript = Path.Combine(transcripts, "0900-teams.md");
        Directory.CreateDirectory(transcripts);
        File.WriteAllLines(transcript, ["# Daily", "", "**[00:00:10] Outros:** Adiciona uma coluna último vencimento."]);
        await detector.OnTranscribedAsync(session, transcript, CancellationToken.None);
        Assert.Equal(TaskState.Sent, TaskStore.Load(TaskStore.PathOf(transcript))!.Find(id)!.State);

        // A card the page read before the move still reaches its task, now next to the transcript.
        var changed = TaskStore.UpdateMeeting(TaskStore.SessionPath(session.Directory), session.Id, transcripts, f => f.Find(id)!.State = TaskState.Dismissed);
        Assert.NotNull(changed);
        Assert.Equal(TaskState.Dismissed, TaskStore.Load(TaskStore.PathOf(transcript))!.Find(id)!.State);
    }

    [Fact]
    public async Task A_time_written_as_minutes_and_seconds_is_not_read_as_hours()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel(ColumnTask.Replace("\"00:00:10\"", "\"00:10\"", StringComparison.Ordinal));
        await using var detector = Detector(options, model);
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna último vencimento.")));

        var file = await WaitForTasks(TaskStore.SessionPath(session.Directory), 1);
        Assert.Equal("00:00:10", file.Tasks[0].At);
    }

    [Fact]
    public async Task The_log_never_holds_what_was_said()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var logged = new List<string>();
        void Keep(Earshot.Core.Diagnostics.LogEntry entry)
        {
            lock (logged)
            {
                logged.Add(entry.Message);
            }
        }

        Earshot.Core.Diagnostics.Log.Written += Keep;
        try
        {
            await using var detector = Detector(options, new FakeModel(ColumnTask));
            detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna último vencimento.")));
            var file = await WaitForTasks(TaskStore.SessionPath(session.Directory), 1);
            lock (logged)
            {
                Assert.Contains(logged, m => m.Contains(file.Tasks[0].Id, StringComparison.Ordinal));
                Assert.DoesNotContain(logged, m => m.Contains("vencimento", StringComparison.OrdinalIgnoreCase));
            }
        }
        finally
        {
            Earshot.Core.Diagnostics.Log.Written -= Keep;
        }
    }

    [Theory]
    [InlineData("local", true)]
    [InlineData("anthropic", false)]
    public async Task With_the_local_model_the_final_reading_waits_its_turn_on_the_graphics_card(string provider, bool waits)
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        options.TaskDetection.Provider = provider;
        var events = new List<string>();
        await using var detector = Detector(options, new FakeModel("""{"tasks": []}""", ColumnTask), events);
        detector.OnLivePass(session, Said((5, "Eu", "Bom dia.")));
        await WaitForTasks(TaskStore.SessionPath(session.Directory), 0);
        Assert.Empty(events); // live checks never wait: the meeting's details are written after it

        var transcript = temp.Combine("transcripts", "0900-teams.md");
        Directory.CreateDirectory(Path.GetDirectoryName(transcript)!);
        File.WriteAllLines(transcript, ["# Daily", "", "**[00:00:30] Outros:** Adiciona uma coluna último vencimento."]);
        detector.OnRecordingEnded(session, discarded: false);
        await detector.OnTranscribedAsync(session, transcript, CancellationToken.None);

        Assert.Single(TaskStore.Load(TaskStore.PathOf(transcript))!.Tasks);
        Assert.Equal(waits ? ["turn taken", "turn given back"] : [], events);
    }

    [Fact]
    public async Task Off_it_does_nothing_at_all()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp, enabled: false);
        var model = new FakeModel(ColumnTask);
        await using var detector = Detector(options, model);

        Assert.Null(detector.Pace(session));
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna.")));
        var transcript = temp.Combine("t.md");
        File.WriteAllText(transcript, "**[00:00:10] Outros:** Adiciona uma coluna.");
        detector.OnRecordingEnded(session, discarded: false);
        await detector.OnTranscribedAsync(session, transcript, CancellationToken.None);

        Assert.Empty(model.Prompts);
        Assert.Null(detector.Status());
        Assert.False(Directory.Exists(session.Directory) && Directory.EnumerateFiles(session.Directory).Any(f => !f.EndsWith("session.json", StringComparison.Ordinal)));
        Assert.False(File.Exists(TaskStore.PathOf(transcript)));
    }

    [Fact]
    public async Task Without_a_usable_model_it_asks_for_no_faster_pace()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        await using var detector = new TaskDetector(options, (_, _) => throw new InvalidOperationException(), _ => "there is no key", localTurn: _ => throw new InvalidOperationException("no turn without a model"));

        Assert.Null(detector.Pace(session));
        Assert.Equal("setup", detector.Status()!.State);
    }

    [Fact]
    public async Task A_meeting_paused_in_its_file_is_no_longer_read()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel(ColumnTask);
        await using var detector = Detector(options, model);
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna.")));
        await WaitForTasks(TaskStore.SessionPath(session.Directory), 1);

        TaskStore.Update(TaskStore.SessionPath(session.Directory), f => f.Paused = true);
        File.SetLastWriteTimeUtc(TaskStore.SessionPath(session.Directory), DateTime.UtcNow.AddSeconds(5));
        Assert.Null(detector.Pace(session));
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna."), (60, "Eu", "Outra coisa.")));
        await Task.Delay(200);
        Assert.Single(model.Prompts);
    }

    [Fact]
    public async Task The_shortcut_adds_a_card_and_reads_the_minute_before_again()
    {
        using var temp = new TempDirectory();
        var (options, session) = Meeting(temp);
        var model = new FakeModel("""{"tasks": []}""", ColumnTask);
        await using var detector = Detector(options, model);
        detector.OnLivePass(session, Said((10, "Outros", "Adiciona uma coluna último vencimento.")));
        await WaitForTasks(TaskStore.SessionPath(session.Directory), 0);

        var marked = detector.MarkHere();
        Assert.NotNull(marked);
        Assert.True(TaskStore.Load(TaskStore.SessionPath(session.Directory))!.Find(marked.Id)!.Marked);

        detector.OnLivePass(session, new LiveTranscript(TimeSpan.FromMinutes(2), Said((10, "Outros", "Adiciona uma coluna último vencimento.")).Segments));
        for (var i = 0; i < 200 && model.Prompts.Count < 2; i++)
        {
            await Task.Delay(25);
        }

        await Task.Delay(100);
        Assert.Contains("pressed the shortcut", model.Prompts[1], StringComparison.Ordinal);
        Assert.Contains("Adiciona uma coluna", model.Prompts[1][model.Prompts[1].IndexOf("NEW lines:", StringComparison.Ordinal)..], StringComparison.Ordinal);
        var file = TaskStore.Load(TaskStore.SessionPath(session.Directory))!;
        Assert.True(Assert.Single(file.Tasks).Marked); // the placeholder gave way to the task found
    }

    [Theory]
    [InlineData("Adicionar coluna último vencimento na planilha", "Adicionar a coluna 'último vencimento' na planilha de faturamento", true)]
    [InlineData("Adicionar coluna último vencimento", "Enviar relatório de vendas ao cliente", false)]
    public void Tells_when_two_titles_name_the_same_task(string a, string b, bool same) => Assert.Equal(same, TaskPrompt.SameTask(a, b));

    [Fact]
    public void Reads_the_answer_even_with_text_around_it_and_rejects_one_without_json()
    {
        var tasks = TaskPrompt.Parse("Here you go:\n" + ColumnTask + "\nDone.");
        Assert.Equal("Outros", Assert.Single(tasks).RequestedBy);
        Assert.Empty(TaskPrompt.Parse("""{"tasks": []}"""));
        Assert.Throws<InvalidDataException>(() => TaskPrompt.Parse("no tasks"));
    }
}
