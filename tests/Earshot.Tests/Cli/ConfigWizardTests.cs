using Earshot.Cli.Commands;
using Earshot.Core.Configuration;
using Earshot.Core.Transcription;
using Earshot.Tests.Support;
using Spectre.Console;
using Spectre.Console.Testing;

namespace Earshot.Tests.Cli;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class StaticConsoleCollection
{
    /// <summary>Tests that swap <see cref="AnsiConsole.Console"/>, which every command writes to: one at a time, alone.</summary>
    public const string Name = "Static console";
}

/// <summary>"earshot config wizard": the questions, in order, and what is saved.</summary>
[Collection(StaticConsoleCollection.Name)]
public class ConfigWizardTests
{
    [Fact]
    public void Asks_each_question_in_order_and_saves_the_answers()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        var start = new EarshotOptions();
        start.Model.Directory = temp.Combine("models");
        start.Transcription.Diarization = false;
        store.Save(start);

        var console = new TestConsole().Interactive();
        console.Profile.Width = 200;
        console.Input.PushKey(ConsoleKey.DownArrow); // language: the one after the current ("auto"): Português
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.Enter); // model: the current one
        console.Input.PushKey(ConsoleKey.Enter); // models folder: as it is
        console.Input.PushKey(ConsoleKey.DownArrow); // record: all the time
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushKey(ConsoleKey.Enter); // microphone: the meeting app's
        console.Input.PushTextWithEnter("n"); // what the computer plays: no
        console.Input.PushTextWithEnter("y"); // tell the participants apart: yes
        console.Input.PushTextWithEnter("Pessoa {n}");
        console.Input.PushTextWithEnter(temp.Combine("transcripts"));
        console.Input.PushTextWithEnter(temp.Combine("recordings"));
        console.Input.PushTextWithEnter("Earshot, Whisper");
        console.Input.PushTextWithEnter("Me, Both"); // refused, asked again
        console.Input.PushTextWithEnter("me, others");
        console.Input.PushTextWithEnter("y"); // keep the original recordings
        console.Input.PushTextWithEnter("7");
        console.Input.PushTextWithEnter("n"); // the transcripts too: no, only the audio
        console.Input.PushTextWithEnter("n"); // install updates: no

        EarshotOptions? saved;
        var before = AnsiConsole.Console;
        AnsiConsole.Console = console;
        try
        {
            saved = ConfigWizardCommand.RunWizard(store);
        }
        finally
        {
            AnsiConsole.Console = before;
        }

        Assert.NotNull(saved);
        Assert.Contains("Use Meeting, Me and/or Others", console.Output, StringComparison.Ordinal);
        Assert.Contains($"Saved {store.Path}", console.Output, StringComparison.Ordinal);
        var read = store.Load();
        Assert.Equal("pt", read.Transcription.Language);
        Assert.Equal(start.Model.Name, read.Model.Name);
        Assert.Equal(temp.Combine("models"), read.Model.Directory);
        Assert.Equal(TriggerMode.Continuous, read.Trigger.Mode);
        Assert.Null(read.Audio.MicDevice);
        Assert.False(read.Audio.CaptureSystemAudio);
        Assert.True(read.Transcription.Diarization);
        Assert.Equal("Pessoa {n}", read.Output.SpeakerLabelTemplate);
        Assert.Equal(temp.Combine("transcripts"), read.Output.TranscriptsDir);
        Assert.Equal(temp.Combine("recordings"), read.Output.AudioDir);
        Assert.Equal("Earshot, Whisper", read.Transcription.InitialPrompt);
        Assert.Equal(["me", "others"], read.Output.TranscriptAudio);
        Assert.True(read.Audio.KeepAudio);
        Assert.Equal(7, read.Retention.Days);
        Assert.False(read.Retention.DeleteTranscripts);
        Assert.True(read.Retention.DeleteTranscriptAudio);
        Assert.False(read.Updates.AutoInstall);
        Assert.Equal(start.Updates.AutoCheck, read.Updates.AutoCheck);
    }

    [Fact]
    public void The_models_already_downloaded_are_marked_in_the_list()
    {
        using var temp = new TempDirectory();
        var store = new ConfigStore(temp.Combine("config.json"));
        var start = new EarshotOptions();
        start.Model.Directory = temp.Combine("models");
        start.Transcription.Diarization = false;
        store.Save(start);
        Directory.CreateDirectory(start.Model.Directory);
        File.WriteAllText(ModelCatalog.FilePath(start.Model, ModelCatalog.Find(start.Model.Name)!), "model");

        var (saved, output) = Run(store, start.Model.Directory);

        Assert.NotNull(saved);
        Assert.Contains(start.Model.Name, output, StringComparison.Ordinal);
        Assert.Contains("[downloaded]", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Models_move_to_the_new_folder_only_once_the_answers_are_valid()
    {
        using var temp = new TempDirectory();
        var home = Environment.GetEnvironmentVariable(EarshotPaths.HomeVariable);
        Environment.SetEnvironmentVariable(EarshotPaths.HomeVariable, temp.Combine("home")); // not the Earshot running here
        try
        {
            var store = new ConfigStore(temp.Combine("config.json"));
            var start = new EarshotOptions();
            start.Model.Directory = temp.Combine("models");
            start.Transcription.Diarization = false;
            start.Updates.Repository = "not a repository"; // not asked: the answers cannot be saved
            store.Save(start);
            Directory.CreateDirectory(start.Model.Directory);
            File.WriteAllText(Path.Combine(start.Model.Directory, "ggml-base.bin"), "model");
            var newFolder = temp.Combine("new-models");

            var (refused, output) = Run(store, newFolder);

            Assert.Null(refused);
            Assert.Contains("Updates.Repository", output, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(start.Model.Directory, "ggml-base.bin")), "the saved settings still point here");
            Assert.False(Directory.Exists(newFolder) && Directory.EnumerateFiles(newFolder).Any());

            start.Updates.Repository = new EarshotOptions().Updates.Repository;
            store.Save(start);

            var (saved, _) = Run(store, newFolder);

            Assert.NotNull(saved);
            Assert.Equal(newFolder, store.Load().Model.Directory);
            Assert.True(File.Exists(Path.Combine(newFolder, "ggml-base.bin")));
        }
        finally
        {
            Environment.SetEnvironmentVariable(EarshotPaths.HomeVariable, home);
        }
    }

    /// <summary>The wizard with the current answers kept, but the models folder and the folders it requires.</summary>
    private static (EarshotOptions? Saved, string Output) Run(ConfigStore store, string modelsFolder)
    {
        var console = new TestConsole().Interactive();
        console.Profile.Width = 200;
        console.Input.PushKey(ConsoleKey.Enter); // language
        console.Input.PushKey(ConsoleKey.Enter); // model
        console.Input.PushTextWithEnter(modelsFolder);
        console.Input.PushKey(ConsoleKey.Enter); // record
        console.Input.PushKey(ConsoleKey.Enter); // microphone
        console.Input.PushTextWithEnter("n"); // what the computer plays
        console.Input.PushTextWithEnter("n"); // tell the participants apart
        console.Input.PushTextWithEnter(Path.Combine(Path.GetDirectoryName(store.Path)!, "transcripts"));
        console.Input.PushTextWithEnter(Path.Combine(Path.GetDirectoryName(store.Path)!, "recordings"));
        console.Input.PushTextWithEnter("");
        console.Input.PushTextWithEnter("me");
        console.Input.PushTextWithEnter("y"); // keep the original recordings
        console.Input.PushTextWithEnter("7");
        console.Input.PushTextWithEnter("y"); // the transcripts too
        console.Input.PushTextWithEnter("n"); // install updates
        console.Input.PushTextWithEnter("n"); // start at logon, when asked

        var before = AnsiConsole.Console;
        AnsiConsole.Console = console;
        try
        {
            return (ConfigWizardCommand.RunWizard(store), console.Output);
        }
        finally
        {
            AnsiConsole.Console = before;
        }
    }
}
