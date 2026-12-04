# Contributing to Earshot

Thanks for helping! Bug reports, ideas and pull requests are all welcome.

## Reporting a problem

Open an [issue](https://github.com/altair-sossai/earshot/issues/new/choose) and include:

- the Earshot version (`earshot status`) and your Windows version;
- the meeting app (Teams, Meet in Chrome/Edge, Zoom...) and whether you use headphones;
- what you expected and what happened;
- the relevant lines of `%LOCALAPPDATA%\Earshot\logs\earshot-<date>.log`.

**Never attach recordings or transcripts of real meetings**, and check that log excerpts and screenshots
do not show names or other private information. The logs contain operational metadata only, never what
was said, but file paths may include your user name.

Security problems: see [SECURITY.md](SECURITY.md) instead of opening a public issue.

Everyone taking part is expected to follow the [code of conduct](CODE_OF_CONDUCT.md).

## Development

Requires Windows 10/11 x64 and the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build
dotnet test
dotnet run --project src/Earshot.Cli -- run --foreground
```

To try a change while your installed Earshot keeps recording, give the development copy its own data
folder: `$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"` before `dotnet run`. It gets its own configuration,
logs, recordings, lock and `earshot stop`, and does not interfere with the installed one.

| Folder | What lives there |
|---|---|
| `src/Earshot.Core` | Detection, audio, transcription, diarization, pipeline, retention, updates (no UI) |
| `src/Earshot.Cli` | Console app (Spectre.Console): commands, live dashboard, tray icon, screenshot shortcut |
| `tests/Earshot.Tests` | Unit and integration tests (synthetic audio only) |
| `skills/analyze-meeting` | The agent skill (Claude Code, Codex, Copilot...) installed by `earshot skill install` |

Guidelines:

- Keep `Earshot.Core` free of UI code; Windows UI (tray, hotkeys, capture) belongs in `Earshot.Cli`.
- Warnings are errors (`TreatWarningsAsErrors`); follow `.editorconfig`.
- Add or update tests for behavior changes. Tests must not need a microphone, a GPU, the network or real
  meetings.
- New settings go in `EarshotOptions`, `ConfigValidator` (when they can be invalid),
  `config.example.json` (a test checks it lists every key with its default) and the README tables.
- User-facing changes: update `README.md` and `README.pt-BR.md`.
- Privacy is a feature: nothing leaves the machine except model downloads and update checks, and logs
  never contain transcript text.

## Pull requests

1. Fork the repository and create a branch from `main`.
2. Make the change with tests; run `dotnet test`.
3. Open the pull request describing what changed and how you tested it (the template has a checklist).

Every push to `main` that passes CI is released automatically as the next patch version, so `main` must
always be releasable.

By contributing you agree that your contribution is licensed under the project's
[MIT No Attribution](LICENSE) license.
