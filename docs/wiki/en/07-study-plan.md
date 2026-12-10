# Study plan

[← Points of attention](06-security-and-privacy/02-points-of-attention.md) · [Home](README.md) · Next: [Concepts →](08-concepts/README.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

A route in **8 stages** to master Earshot, preceded by a stage 0 for anyone who has never studied digital audio
or speech recognition. Each stage has reading, practice and questions (answers at the end of the page).
Estimated time: 20 to 30 hours.

> ⚠️ **Before any practice:** your installed Earshot may be recording. Every exercise below runs a copy of
> Earshot built from source with its own data folder, so it never touches your real meetings, settings or lock:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-study"
> ```
>
> Set it in each new terminal before `dotnet run`. Never run `earshot stop` without it: that would stop the
> real recorder.

---

## Stage 0 — Concepts from zero (3–4 h, skip what you already know)

- [ ] [Concepts: where to start](08-concepts/README.md#where-to-start) ⭐ (the map and the reading order)
- [ ] Sound: [Sampling and PCM](08-concepts/sampling-and-pcm.md), [WAV file format](08-concepts/wav-file-format.md), [RMS and decibels](08-concepts/rms-and-decibels.md), [MP3 and audio compression](08-concepts/mp3-and-audio-compression.md)
- [ ] Windows audio: [Audio endpoints and sessions](08-concepts/audio-endpoints-and-sessions.md), [COM interop](08-concepts/com-interop.md), [Windows registry](08-concepts/windows-registry.md)
- [ ] Machine learning: [Spectrogram and mel scale](08-concepts/spectrogram-and-mel.md), [Neural network inference](08-concepts/neural-network-inference.md), [Model quantization](08-concepts/model-quantization.md), [Embeddings and cosine similarity](08-concepts/embeddings-and-cosine-similarity.md), [Clustering](08-concepts/clustering.md)
- [ ] Processes: [Process and thread](08-concepts/process-and-thread.md), [Async/await and cancellation](08-concepts/async-await-and-cancellation.md), [Named kernel objects](08-concepts/named-kernel-objects.md)

**Practice**

- [ ] Do the **🧪 Try it** of each page you read. The other concepts (MCP, job objects, WCAG...) are in the
  [full list](08-concepts/README.md), to look up when they appear in later stages.

## Stage 1 — The big picture (1–2 h)

- [ ] [What Earshot does](01-overview/01-what-earshot-does.md)
- [ ] [The life of a meeting](01-overview/03-life-of-a-meeting.md) ⭐
- [ ] [Architecture](01-overview/02-architecture.md)
- [ ] Skim the [Glossary](01-overview/04-glossary.md)

**Practice**

- [ ] Build and run the tests (see [Tests](04-tests/01-tests.md) for what they touch on your machine):

  ```powershell
  dotnet test
  ```

- [ ] With `EARSHOT_HOME` set, run `dotnet run --project src/Earshot.Cli -- status` and
  `dotnet run --project src/Earshot.Cli -- config show`. Find each folder it prints inside `EARSHOT_HOME`.
- [ ] Read [`RecordingEngine.cs`](../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) from top to bottom,
  following the sequence diagram of the life of a meeting.

**Questions**

1. Which process records a meeting when the app window is open: `earshot-app.exe` or `earshot.exe`? Why can
   a meeting never be recorded twice?
2. What does Earshot send over the network by default, and what does it never send?
3. Where does a meeting's audio live while it is being recorded, and where does the transcript go?

## Stage 2 — Hearing the meeting: detection and audio (3–4 h)

- [ ] [Digital audio](02-fundamentals/01-digital-audio.md)
- [ ] [Windows audio and WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) ⭐
- [ ] [Detection](03-modules/core-detection.md)
- [ ] [Audio](03-modules/core-audio.md) ⭐

**Practice**

- [ ] Open **Settings → System → Privacy & security → Microphone** while a call is going on, then look at the
  registry key the detection page shows. It is the same information Earshot polls.
- [ ] Record a short test with the study copy: `dotnet run --project src/Earshot.Cli -- record` (Enter stops).
  Open `me.wav` and `others.wav` in Audacity: same length? Where is the silence padding?
- [ ] Run the WAV header 🧪 of [WAV file format](08-concepts/wav-file-format.md) on one of the tracks.

**Questions**

4. Why are there two tracks instead of one stereo file?
5. The loopback delivers nothing while the computer is silent. How do the two tracks stay aligned anyway?
6. How does `MicActivityTracker` decide that a meeting ended, and that a new one began in another app?
7. Why does `IgnoredApps = ["steam"]` not hide `MSTeams`?

## Stage 3 — From sound to text: Whisper (3–4 h)

- [ ] [Speech recognition with Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) ⭐
- [ ] [Voice activity detection](08-concepts/voice-activity-detection.md), [GPU runtimes](08-concepts/gpu-runtimes-cuda-vulkan.md), [Hallucinations and echo](08-concepts/hallucinations-and-echo.md)
- [ ] [Transcription](03-modules/core-transcription.md)

**Practice**

- [ ] Transcribe a stretch of the test recording twice, once with each model you have:
  `dotnet run --project src/Earshot.Cli -- transcribe <path>\others.wav --from 0:00 --to 0:30 --no-save`.
- [ ] Run `dotnet run --project src/Earshot.Cli -- gpu` and find the log line that says which runtime and GPU
  were chosen.
- [ ] Add a word with `vocabulary add` and read how much of Whisper's prompt budget it takes.

**Questions**

8. Why is a speech chunk at most 28 s long?
9. Which runtime order does Earshot try, and how does it tell a dedicated GPU from an integrated one?
10. When is a cached chunk (`*.chunks.json`) reused, and why must the bounds match exactly?
11. Why is beam search off by default?

## Stage 4 — Who said it: diarization and voices (2–3 h)

- [ ] [Speaker diarization](02-fundamentals/04-speaker-diarization.md)
- [ ] [Diarization](03-modules/core-diarization.md)

**Practice**

- [ ] Do the cosine-similarity 🧪 of [Embeddings and cosine similarity](08-concepts/embeddings-and-cosine-similarity.md)
  and the clustering 🧪 of [Clustering](08-concepts/clustering.md) by hand, then compare with `SpeakerLinker`.

**Questions**

12. Why is the *Others* track diarized in 10-minute windows, and how are the windows' speakers joined?
13. What is stored when you teach Earshot a voice? What is never stored?
14. What happens to the transcript when diarization fails?

## Stage 5 — The heart: the pipeline and the transcript (4–5 h)

- [ ] [Concurrency and processes](02-fundamentals/07-concurrency-and-processes.md)
- [ ] [Producer-consumer queue](08-concepts/producer-consumer-queue.md), [Atomic file writes](08-concepts/atomic-file-writes.md)
- [ ] [Pipeline](03-modules/core-pipeline.md) ⭐⭐ (the longest and most important page)
- [ ] [Output](03-modules/core-output.md), [Markdown and YAML front matter](08-concepts/markdown-and-yaml-front-matter.md), [Text normalization and search](08-concepts/text-normalization-and-search.md)
- [ ] [Retention](03-modules/core-retention.md)

**Practice**

- [ ] With the study copy recording (`record`, outside any real meeting: the copy has its own lock, so it
  would record a real call too), kill the process in Task Manager, start the copy again with `run --foreground`
  and watch the log: the interrupted session is found and transcribed.
- [ ] Open `session.json` of a recording at each status (Recording, Pending, Done).
- [ ] Run `cleanup --dry-run` and check, in `RetentionService`, why each file listed would be deleted.

**Questions**

15. Where is the real, durable transcription queue? What does the `Channel<SessionInfo>` add?
16. What happens to a transcription in progress when you run `earshot stop`?
17. How does the engine notice that the computer slept during a call?
18. Which line of a transcript lets retention know it may delete the file?

## Stage 6 — Summaries, agents and MCP (2–3 h)

- [ ] [Language models, local and API](02-fundamentals/05-language-models-local-and-api.md)
- [ ] [Large language models](08-concepts/large-language-models.md), [HTTP and loopback servers](08-concepts/http-and-loopback-servers.md), [Credential Manager](08-concepts/credential-manager.md)
- [ ] [Meeting details](03-modules/core-details.md)
- [ ] [Task detection](03-modules/core-task-detection.md) (optional feature, off by default)
- [ ] [JSON-RPC and MCP](08-concepts/json-rpc-and-mcp.md) and the MCP section of [Output](03-modules/core-output.md)
- [ ] [Agent skill](03-modules/agent-skill.md)

**Practice**

- [ ] Talk to `earshot mcp` by hand: start it with the study copy and paste an `initialize` request and a
  `tools/list` request, one JSON per line (the MCP concept page shows the messages).
- [ ] With the study copy, record a short test with `record` (ask for something out loud: "add a column to the
  sheet") and run `dotnet run --project src/Earshot.Cli -- tasks replay <recording id>` (it needs the local
  language model downloaded or a provider key saved, and turns detection on for that run only): the meeting is
  played again as if live, and each task found is shown with how long after it was said. Then
  `config set TaskDetection.Enabled true` and run `tools/list` again: three more tools.

**Questions**

19. Why does the local model run as a separate `llama-server.exe` process, and how is it tied to Earshot's
    lifetime?
20. List three things Earshot does so that an API key cannot leak or go to the wrong host.
21. Why is the model's answer never trusted as is? Name two checks applied to it.

## Stage 7 — The windows: CLI, tray and app (3–4 h)

- [ ] [Console apps with Spectre](02-fundamentals/09-console-apps-with-spectre.md), [CLI: program and commands](03-modules/cli-program-and-commands.md)
- [ ] [Message loop and STA](08-concepts/message-loop-and-sta.md), [CLI: background and tray](03-modules/cli-background-and-tray.md), [CLI: screenshots](03-modules/cli-screenshots.md)
- [ ] [WPF and MVVM](02-fundamentals/08-wpf-and-mvvm.md), [App: shell and services](03-modules/app-shell-and-services.md), [App: pages](03-modules/app-pages.md)
- [ ] [Configuration](03-modules/core-configuration.md), [Platform](03-modules/core-platform.md)

**Practice**

- [ ] Run `dotnet run --project src/Earshot.Cli -- cleanup --dryrun` (one dash missing) and read why it fails.
- [ ] Turn on Narrator and move through the Recording settings page of the app: what does it say for each
  row? Compare with `SettingRow`.
- [ ] Change a setting in the app and watch the recorder's log pick it up without a restart.

**Questions**

22. Why do the tray icon and the screenshot hotkey each need their own STA thread inside a console program?
23. What makes an unknown option an error in the CLI, and which bug motivated it?
24. How does the app keep its accent color readable whatever color Windows uses?
25. Which settings need a restart, and how does the user learn that?

## Stage 8 — Shipping it: build, CI, installer, updates, security (2–3 h)

- [ ] [.NET publishing](02-fundamentals/06-dotnet-publishing.md)
- [ ] [Build and publish](05-operations/01-build-and-publish.md), [CI and release](05-operations/02-ci-and-release.md) ⭐, [Installer](05-operations/03-installer.md)
- [ ] [Updates](03-modules/core-updates.md), [Cryptographic hash](08-concepts/cryptographic-hash.md), [Code signing](08-concepts/code-signing.md)
- [ ] [Tests](04-tests/01-tests.md)
- [ ] [Threat model](06-security-and-privacy/01-threat-model.md), [Points of attention](06-security-and-privacy/02-points-of-attention.md)
- [ ] [Support and troubleshooting](05-operations/04-support-and-troubleshooting.md)

**Practice**

- [ ] Publish both executables locally and compare their sizes with and without `-p:EarshotTrim=false`.
- [ ] On GitHub, open the last run of the *CI*, *Auto release* and *Release* workflows and match each step to
  the CI page.
- [ ] Download a release asset and its `.sha256` and check it with `Get-FileHash`.

**Questions**

26. Which commits produce a new release, and which do not?
27. Why can `earshot.exe` not be published with Native AOT?
28. How does Earshot replace its own running executable, and what happens if the new one fails to start?
29. Pick one item from [Points of attention](06-security-and-privacy/02-points-of-attention.md) and write the
    test that would prove it.

---

## Answers

<details><summary>Stage 1</summary>

1. `earshot.exe`, running as `earshot run --background` (the tray icon). The app never records: it starts the
   recorder when it is not running and talks to it. The recorder holds the named mutex `Local\Earshot.Run`;
   a second recorder cannot take it and exits. See [Architecture](01-overview/02-architecture.md).
2. By default: model downloads (Hugging Face, GitHub) when you choose them, and the update check against
   GitHub Releases. Never: audio, transcripts, telemetry. Transcript text goes out only if you choose an AI
   provider for meeting details, or turn task detection on with a provider. See
   [What Earshot does](01-overview/01-what-earshot-does.md).
3. While recording: `Output.AudioDir` (`%LOCALAPPDATA%\Earshot\recordings\<id>\me.wav` and `others.wav`),
   written straight there. The transcript goes to `Output.TranscriptsDir`, one folder per day.

</details>

<details><summary>Stage 2</summary>

4. Your microphone and the computer's sound come from different devices with different formats and clocks;
   keeping them apart is what makes *Me* vs *Others* always reliable and lets each be transcribed and filtered
   (echo) on its own. See [Audio](03-modules/core-audio.md).
5. Both tracks are written against one shared clock (`Stopwatch`): when a track falls behind by more than
   300 ms, silence is written; a timer pads the loopback every 2 s while the computer is silent.
6. After `Trigger.GraceSeconds` (20 s) with no relevant app holding the microphone; when the app that started
   the session releases the microphone while another app holds it, a *Switched* event starts a new session.
   See [Detection](03-modules/core-detection.md).
7. Since commit `e4925b2`, a pattern must match the **start of a word** of the app name or path, not any
   substring: `steam` starts a word in `Steam\steamapps\...` but not in `MSTeams`.

</details>

<details><summary>Stage 3</summary>

8. Whisper's encoder reads fixed 30-second windows; capping chunks at 28 s keeps each chunk, with its padding,
   inside one window, so no speech is cut. See [Transcription](03-modules/core-transcription.md).
9. `Cuda`, `Vulkan`, `Cpu` (CPU always last). The integrated GPU is the one whisper.cpp's Vulkan log marks
   with `uma: 1`; Earshot then reloads the model on the dedicated one.
10. Only when the settings that change the text (model, language, prompt, vocabulary, VAD...) produce the same
    cache key **and** the chunk's start and end are exactly the same; that is what makes a transcript made
    during the meeting identical to one made after it.
11. Measured: about 40% slower with no better text, and it sometimes dropped a phrase.

</details>

<details><summary>Stage 4</summary>

12. So most of the work is done while the meeting is still going on: only the last window is left at the end
    (a 75-minute call went from ~12 min to under 2 min). Windows' speakers are joined by comparing their voice
    prints (`SpeakerLinker`), never joining two speakers of the same window.
13. Only voice prints (vectors of numbers) in `voices.json`; never audio.
14. Nothing is lost: the transcript is written with the generic labels (*Others*/*Speaker N*).

</details>

<details><summary>Stage 5</summary>

15. On disk: each recording folder's `session.json` with its status (Pending, Transcribing, Done, Failed). The
    channel only hands sessions from the poll loop to the single worker inside one run; at start, unfinished
    sessions are found on disk again. See [Pipeline](03-modules/core-pipeline.md).
16. The current meeting is ended and kept as Pending; the worker stops; a cancelled transcription goes back to
    Pending with its attempt given back, and is transcribed on the next start.
17. Two poll ticks more than 60 s apart (`SleepGapThreshold`): the meeting ends at the last tick before the
    gap and the silence padded during the sleep is cut off.
18. The marker in the front matter (`generator: Earshot ...`) for Markdown, or `-- Generated by Earshot` for
    text. Files without it are never deleted. See [Retention](03-modules/core-retention.md).

</details>

<details><summary>Stage 6</summary>

19. llama.cpp is a native program with its own GPU runtime; running it as a separate process keeps it out of
    Earshot's memory and lets it be stopped right after the job. It is put in a job object with
    kill-on-close, so it dies with Earshot, even on a crash. See [Meeting details](03-modules/core-details.md).
20. Any three of: stored only in the Credential Manager, never in files or logs; typed only in a password box,
    never on the command line; sent only over HTTPS to a fixed allow-list of hosts (environment variables that
    change the base URL are ignored); key-like text is removed from error messages; only the last characters are
    ever shown.
21. Models can produce wrong or invented content. Checks include: only the text between the first `{` and the
    last `}` is parsed; people are kept only if their names are said in the transcript; generic tags are
    dropped; every field is capped in length.

</details>

<details><summary>Stage 7</summary>

22. Both use Windows features that send window messages to the thread that created them (the notification
    icon, `RegisterHotKey`); that thread must run a message loop, and a console program's main thread does not.
    See [Message loop and STA](08-concepts/message-loop-and-sta.md).
23. Strict parsing in Spectre.Console.Cli (commit `95406e0`): `cleanup --dryrun` used to ignore the misspelled
    option and delete for real.
24. `ThemeService` mixes any accent toward black or white in 5% steps until its contrast with the text reaches
    4.5:1 (WCAG AA). See [Color contrast](08-concepts/color-contrast-wcag.md).
25. `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots`, `Updates`
    (the `LiveConfig` restart-only list). `earshot config set` and the log say so; the app shows a restart
    banner. See [Configuration](03-modules/core-configuration.md).

</details>

<details><summary>Stage 8</summary>

26. A push to `main` that changes something besides `**.md` and `LICENSE` runs CI; when CI passes,
    `auto-release.yml` tags the next patch version and calls `release.yml`. Documentation-only commits run
    nothing. A `v*` tag push or a manual run releases any version. See [CI and release](05-operations/02-ci-and-release.md).
27. The tray icon uses Windows Forms and the app uses WPF; neither supports Native AOT. Earshot uses trimming
    plus ReadyToRun instead. See [.NET publishing](02-fundamentals/06-dotnet-publishing.md).
28. It downloads `earshot.exe.new`, checks its SHA-256, renames the running exe to `.old`, moves the new one
    into place and starts it with `--after-update <pid>`; if a step fails, the old exe is moved back. See
    [Updates](03-modules/core-updates.md).
29. Open answer. A good test names the input, the expected output and the current (wrong) output.

</details>
