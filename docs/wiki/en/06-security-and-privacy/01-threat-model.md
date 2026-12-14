# Threat model

[← Support and troubleshooting](../05-operations/04-support-and-troubleshooting.md) · [Home](../README.md) · Next: [Points of attention →](02-points-of-attention.md)

> Checked against the code on 2026-12-10 (commit `94c0968`, released as `v0.1.38`).

> 📖 **From scratch:** [Cryptographic hash](../08-concepts/cryptographic-hash.md),
> [Code signing](../08-concepts/code-signing.md), [Credential Manager](../08-concepts/credential-manager.md),
> [HTTP and loopback servers](../08-concepts/http-and-loopback-servers.md) and
> [JSON-RPC and MCP](../08-concepts/json-rpc-and-mcp.md).

A **threat model** is a structured answer to four questions: *What are we protecting? From whom? Where can they
reach it? What stops them, and what does not?* This page answers them for Earshot, from the code. It does not
judge or fix; the risks found while writing the wiki are compiled in
[Points of attention](02-points-of-attention.md).

| Public statements this page checks | Where |
|---|---|
| "Audio and transcripts stay on your computer." "Earshot sends no information about you or your meetings anywhere: no telemetry, no account." | README, *Privacy and consent* |
| "Its only network access is downloading what it needs (and, only if you choose one, an AI provider...)" | README, *Privacy and consent* |
| "Logs ... contain operational metadata only, never what was said." | README, `Log.cs` comment |
| Security scope: data written somewhere unexpected or readable by other users; network access beyond downloads and update checks; the self-update accepting a mismatched SHA-256; meeting content in logs or the status file | `SECURITY.md` |

---

## What it is for

Earshot records **conversations**, often with clients, colleagues and people who did not install it. Its
whole value is that this happens **locally**: no cloud service hears the meeting. So the threat model is mostly
about two things:

1. **Confidentiality of meeting content**: nothing should leave the machine or reach another user without the
   user's explicit choice.
2. **Integrity of the code that runs**: Earshot updates itself automatically and downloads native libraries and
   models; whoever controls those files controls a program that has the microphone.

> 💡 **Analogy.** Think of Earshot as a court stenographer who works from home. The threat model asks: who could
> read the notebooks on the desk (local files), who could listen through the window (network), and who could
> replace the stenographer with an impostor (updates and downloads). The analogy stops at the last point: a
> real impostor would be noticed; a swapped executable is not, unless something checks it.

---

## Assets

| Asset | Where it lives | Why it matters |
|---|---|---|
| **Meeting audio** (WAV/MP3 tracks per session) | `%LOCALAPPDATA%\Earshot\recordings\...` (or `Output.AudioDir`), optionally copied next to the transcript | The raw conversation |
| **Transcripts** (Markdown) and **summaries** | `Documents\Earshot\Transcripts` by default (or `Output.TranscriptsDir`) | The conversation in searchable text |
| **Screenshots** taken during meetings | Session folder, then next to the transcript | May show shared screens, documents, faces |
| **Meeting details** (subject, tags, people, summary) | Next to the transcript | Derived from the content |
| **Task lists** (`tasks.json`, then `<name>.tasks.json`) and the **live transcript** (`live.md`) | The recording folder while the meeting goes on; the task list then next to the transcript | Quotes of what was said, who asked, project folders; `live.md` is the meeting so far |
| **Voice prints** (`voices.json`) | Local data folder | Biometric-like data: embeddings that identify a person's voice |
| **AI provider API keys** | Windows Credential Manager, target `Earshot/<provider>` | Money and access to the user's AI account |
| **Settings** (`config.json`) | `%APPDATA%\Earshot` | Contains `OnSessionComplete` (a command that runs), `Updates.Repository` (where code comes from) and `TaskDetection.Tools` (links the shell opens on a click) |
| **The executables** | `%LOCALAPPDATA%\Programs\Earshot` | Run with the user's rights, hold the microphone |
| **Native runtimes and models** | Models folder; CUDA and llama.cpp folders | Native code (DLLs, `llama-server.exe`) and files parsed by native code |
| **Logs and `status.json`** | Local data folder | Must stay metadata only |

---

## Actors and trust boundaries

```mermaid
flowchart LR
    subgraph PC["The user's PC (one Windows user session)"]
        E["Earshot processes<br/>earshot.exe, earshot-app.exe"]
        F[("Files: audio, transcripts,<br/>voices, config, logs")]
        CM[("Credential Manager")]
        L["llama-server.exe<br/>127.0.0.1, one-time key"]
        A["AI agent / MCP client<br/>(user's choice)"]
        AG["Codex / Claude app<br/>(user's choice)"]
        O["Other programs of the same user"]
        E --- F
        E --- CM
        E --> L
        A -->|"stdio: earshot mcp"| E
        E -->|"a click: codex:// claude:// link<br/>(prompt written, not sent)"| AG
        O -.->|"same rights"| F
    end
    E -->|"HTTPS"| GH["GitHub<br/>releases API + assets"]
    E -->|"HTTPS"| HF["Hugging Face<br/>models"]
    E -->|"HTTPS, only with earshot gpu install"| NV["NuGet + NVIDIA"]
    E -->|"HTTPS, only if a provider is chosen<br/>(details; task detection: every few seconds)"| AI["Anthropic / OpenAI / Google"]
    OU["Other Windows users"] -.->|"blocked by profile ACLs"| F
```

| Actor | Trusted? | What they can do |
|---|---|---|
| The user | Yes | Everything; Earshot acts on their behalf |
| **Other programs running as the same user** | Not trusted, but **not defended against** | Same file and registry rights as Earshot; Windows gives no isolation between them |
| Other Windows users on the PC (non-admin) | No | Blocked by the default permissions of the user profile folders |
| Administrators / malware with admin rights | — | Out of scope: can read anything |
| The network (Wi-Fi, proxies) | No | Sees connections; HTTPS protects the content and the server identity |
| GitHub, Hugging Face, NuGet, NVIDIA | Partly: they deliver code and models | A compromised account or file there is a supply-chain attack |
| The AI provider the user chose | Trusted with the transcript text by the user's choice | Receives transcripts and the vocabulary; with task detection, the lines just said, while the meeting goes on |
| The AI agent connected over MCP (`earshot connect`, *Connect*, or by hand) | Trusted by the user's choice | Can search and read every transcript; with task detection on, also the live transcript and the tasks |
| The Codex or Claude app, or a tool of the user's (`TaskDetection.Tools`) | Trusted by the user's choice, one click at a time | Receives one task's prompt (title, description, quote, who asked, folder) in the link that opens it; the user reads it and sends it there |
| Other meeting participants | — | Their voices are recorded; consent is the user's responsibility (README) |

---

## Every network access, and its protections

All network code was found by searching for `https://`, `HttpClient` and `GetAsync` across `src/`.

| # | Destination | When | What is sent | What is received | Protections | Gaps |
|---|---|---|---|---|---|---|
| 1 | `api.github.com/repos/<Updates.Repository>/releases...` | Update check: at start/periodically when `Updates.AutoCheck` (default **on**), and `earshot update` | Nothing personal; user agent `Earshot/<version>` | Release list (JSON) | HTTPS | The repository name is configurable |
| 2 | GitHub release assets (`earshot-win-x64.exe`, `earshot-app-win-x64.exe`, `.sha256`) | When an update is found; installed automatically when `Updates.AutoInstall` (default **on**) | — | **Executables** | HTTPS required for asset and checksum; SHA-256 compared when a `.sha256` is published; unreadable or non-HTTPS checksum stops the update; ≤ 512 MB; `.new` file with `CreateNew`; rename swap with rollback | The checksum comes from the **same release** (protects against corruption and tampering in transit, not against a compromised release); a release **without** a `.sha256` is accepted; no Authenticode check of the downloaded exe; releases are not signed yet |
| 3 | `huggingface.co/ggerganov/whisper.cpp/resolve/main/<model>` | Model download (first run, `models download`) | — | Whisper model (~1 GB) | HTTPS; byte count compared with `Content-Length`; `.partial` file, continued with `Range` after an interruption, then rename | **No pinned hash** (the hash is computed and discarded); `main` is a moving branch |
| 4 | `huggingface.co/csukuangfj/...segmentation.../model.onnx` and `github.com/k2-fsa/sherpa-onnx/releases/...` | When diarization is turned on | — | Diarization models (~32 MB) | Same as row 3 | No hash |
| 5 | Silero VAD model, through Whisper.net's `WhisperGgmlDownloader` | First transcription setup | — | VAD model | The library's HTTPS download; `.partial` then rename | No hash in Earshot's code |
| 6 | `api.nuget.org` (whisper.net CUDA package) and `developer.download.nvidia.com` (CUDA runtime, cuBLAS) | Only `earshot gpu install` | — | **Native DLLs** (~600 MB) | HTTPS; **pinned SHA-256 and size** per package ([`CudaRuntime`](../../../../src/Earshot.Core/Transcription/CudaRuntime.cs)) | — |
| 7 | `github.com/ggml-org/llama.cpp/releases/download/b13004/...` and Hugging Face GGUF models | Only when the user downloads the local language model for meeting details | — | `llama-server.exe` + DLLs, a GGUF model | HTTPS; **pinned SHA-256 and size** ([`DetailsCatalog`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs), checked in [`DetailsSetup`](../../../../src/Earshot.Core/Details/DetailsSetup.cs)) | — |
| 8 | `api.anthropic.com`, `api.openai.com`, `generativelanguage.googleapis.com` | Only when the user chose a provider and saved a key | **Transcript text, vocabulary**, the API key | Generated details | HTTPS + host allow-list + default port enforced by the `Guard` handler; key redacted from error messages | Redirects are followed by the inner handler, below the Guard (see Inside) |
| 9 | `127.0.0.1:<random port>` (llama-server) | While writing details with the local model, or detecting tasks with it (`TaskModels`, stopped when the meeting ends) | Transcript text | Generated details, tasks | Loopback only, one-time key, `--offline` | Port chosen by "bind to 0 then close" (see Inside) |
| 10 | The same three provider hosts, through the same `ApiDetails` client (`TaskModels.CreateAsync`) | Only with `TaskDetection.Enabled` and a provider: every `TaskDetection.IntervalSeconds` (15 s) while a meeting is recorded, and once on its final transcript | **The lines just transcribed** and the `ContextMinutes` (2) before them, the meeting's title, the titles of the tasks already found, the user's project names and keywords, the API key | Tasks (JSON following `TaskPrompt.Schema()`) | Same Guard, HTTPS, redaction as row 8 | With the default `TaskDetection.Provider = "summaries"`, the provider is the one chosen for AI summaries: choosing a provider there also sends live meeting text once detection is on |

What does **not** exist in the code: telemetry, crash reporting, analytics, accounts, licence checks, remote
configuration. No code path sends audio anywhere.

> ⚠️ **Watch out.** `CONTRIBUTING.md` ("nothing leaves the machine except model downloads and update checks")
> and the `SECURITY.md` scope list are narrower than the README: they do not mention the optional AI providers,
> the CUDA download or llama.cpp. The README's *Privacy and consent* list is the complete one.

### Inside: the update path

The update path is the most powerful one: it replaces the program itself, automatically, by default.
[`UpdateService.DownloadFileAsync`](../../../../src/Earshot.Core/Updates/UpdateService.cs):

```csharp
if (asset.Scheme != Uri.UriSchemeHttps)
{
    throw new InvalidOperationException("Updates must be downloaded over HTTPS.");
}

SafeFile.TryDelete(target);

string? expectedHash = null;
if (checksum is not null)
{
    if (checksum.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Update checksums must be downloaded over HTTPS.");
    }

    // A published checksum that cannot be read is a failed check, never a skipped one.
    var checksumText = await _http.GetStringAsync(checksum, cancellationToken);
    expectedHash = ParseChecksum(checksumText)
        ?? throw new InvalidDataException("The update's published SHA-256 checksum could not be read.");
}
// ... download to target with FileMode.CreateNew, at most MaxDownloadBytes, hashing while writing ...
if (expectedHash is not null && !actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
{
    SafeFile.TryDelete(target);
    throw new InvalidDataException("Downloaded update does not match its published SHA-256 checksum.");
}
```

What each check defeats:

| Check | Defeats |
|---|---|
| HTTPS only (asset and checksum) | A network attacker replacing the file in transit |
| SHA-256 vs published `.sha256` | A truncated or corrupted download; a file swapped on a mirror/CDN but not the checksum |
| Unreadable checksum = failure (commit `babb5a0`) | An attacker who can break the checksum file making the check silently skip |
| `MaxDownloadBytes` = 512 MB | Filling the disk |
| `FileMode.CreateNew` on a freshly deleted `.new` | Writing into a file someone else pre-created |
| `Swap` refuses links, renames with rollback | Replacing a symbolic link target; leaving no working exe |

What it does **not** defeat: anyone able to **publish a release** in the repository (a stolen GitHub token, a
compromised CI step with `contents: write`) can publish a matching exe and `.sha256`. Code signing would add an
independent check only if the updater verified the signature, and today it does not (and signing is not
active yet). `Updates.Repository` in `config.json` also decides where updates come from; changing it requires
writing the user's settings, which is the same-user boundary below.

### Inside: the AI provider guard

[`ApiDetails`](../../../../src/Earshot.Core/Details/ApiDetails.cs) builds one `HttpClient` for the providers'
SDKs, with a `DelegatingHandler` in front:

```csharp
private sealed class Guard(Uri? testServer) : DelegatingHandler
{
    public HttpStatusCode? LastStatus { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
        {
            throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
        }
        // ... (tests: rewrite to the local fake server) ...
        var response = await base.SendAsync(request, cancellationToken);
        LastStatus = response.IsSuccessStatusCode ? null : response.StatusCode;
        return response;
    }
}
```

- An **allow-list** (only these three hosts, HTTPS, port 443) rather than a block-list: whatever an SDK does
  internally (telemetry, a different base URL from an environment variable), it cannot send the key or the
  transcript anywhere else through this client.
- Errors are passed through `Redact`: the exact key is replaced with `[key]`, then anything that looks like a key
  (`sk-...`, `AIza...`, `x-api-key...`), then the message is cut to 400 characters.
- The key itself is stored with `CredWriteW` as a generic credential with `CRED_PERSIST_LOCAL_MACHINE` ("never
  roams to other computers with the profile"), encrypted by Windows for the user
  ([`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)); only `…` plus the last 4 characters are
  ever shown.

Limits: the Guard sees only the **first** request. The inner `SocketsHttpHandler` follows HTTP redirects by
itself (its default), so a redirect from an allowed host to another host would not pass through the Guard again.
.NET removes the `Authorization` header on such a redirect, but the providers that send the key in a custom
header are not covered by that rule. This needs an allowed host to send the redirect, so the practical risk is
low; it is noted in the findings. A key read back into a .NET `string` cannot be wiped from memory.

### Inside: the local language model server

[`LlamaServer`](../../../../src/Earshot.Core/Details/LlamaServer.cs) runs `llama-server.exe`, an HTTP server, on
the user's own machine. An HTTP server is a door; the code narrows it:

| Measure | Code | Against |
|---|---|---|
| `--host 127.0.0.1` | Arguments | Other machines on the network |
| A random port | `FreePort()`: a `TcpListener` on port 0, read its port, close it | Fixed-port collisions and guessing |
| A one-time key (24 random bytes, hex) | `RandomNumberGenerator.GetBytes(24)`; the client sends `Authorization: Bearer <key>` | Other local programs calling the server |
| Key in the **environment** (`LLAMA_API_KEY`), not the command line | "not on the command line, where other programs could read it" | Any process listing command lines |
| `--offline` | Arguments | llama.cpp downloading anything |
| `--no-webui`, `--no-slots`, `--parallel 1` | Arguments | Extra endpoints and state |
| Job object (`ChildProcessJob`) | Killed with Earshot | An orphan server listening after Earshot exits |
| Started per batch, stopped right after | `DisposeAsync` kills the tree | Exposure time |

Limits: between closing the probe listener and llama-server binding the port, another local program could take
that port and pose as the server; Earshot would then send it the transcript (the key protects the server, not
the client). This needs malicious code already running as the user, which is out of scope below.

### Inside: handing a task to an agent

A task leaves Earshot only when the user clicks *Send* on its card ([`AgentHandoff`](../../../../src/Earshot.Core/TaskDetection/AgentHandoff.cs)).
The app copies the prompt and opens a link with the shell (`Process.Start` with `UseShellExecute`):
`codex://new?prompt=…&path=…`, `claude://code/new?…` or `claude://claude.ai/new?q=…`, each value encoded with
`Uri.EscapeDataString`. The agent's app opens with the prompt **written and not sent**: the user reads it and
sends it there. A tool of the user's own is a name and a link with `{prompt}`; before it is used, and when the
settings are validated, the link must pass `LinkProblem`:

```csharp
public static string? LinkProblem(string? link)
{
    if (string.IsNullOrWhiteSpace(link))
    {
        return "is empty";
    }

    if (link.Length > 2000)
    {
        return "is longer than 2000 characters";
    }

    if (!link.Contains("{prompt}", StringComparison.Ordinal))
    {
        return "must contain {prompt}";
    }

    if (Scheme(link) is not { } scheme)
    {
        return "must start with a scheme such as https: or myapp:";
    }

    return scheme is "file" ? "cannot open a file" : null;
}
```

The scheme must have two letters or more (`^([A-Za-z][A-Za-z0-9+.-]+):`), so `C:\Windows\notepad.exe {prompt}` (a
drive letter) and `notepad.exe {prompt}` (no scheme) are refused like `file:`: the shell would run them as
programs. What it does not refuse: any other scheme a program registered on the computer. A tool's link is
therefore like `OnSessionComplete`: whoever can write `config.json` chooses what a click opens.

### Inside: MCP, letting an agent read meetings

`earshot mcp` ([`McpServer`](../../../../src/Earshot.Core/Output/McpServer.cs)) speaks JSON-RPC over
**stdin/stdout** to the agent that started it: there is no network port. Its tools (`search_meetings`,
`list_meetings`, `read_meeting`, `recording_status`) are declared with:

```csharp
private static JsonObject ReadOnly() => new() { ["readOnlyHint"] = true, ["openWorldHint"] = false };
```

(hints to the client that the tools change nothing and touch no outside world). With task detection on
(`tasksEnabled`, read from `config.json` at each call) three more tools appear, read-only too: `live_transcript`
reads the `live.md` that `status.json` names (`Tasks.LiveTranscript`), only while the recorder is fresh and
recording; `list_tasks` and `get_task` read the task files. `get_task` quotes the lines around a task from its
transcript only when that transcript is inside the transcripts folder, and from the live transcript only for a
task of the meeting still going on (commit `94c0968`). The live path itself is taken from `status.json` as it is.
`read_meeting` goes through
[`TranscriptLibrary.Read`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs):

```csharp
var root = System.IO.Path.GetFullPath(transcriptsDir);
var full = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(path) ? path : System.IO.Path.Combine(root, path));
var inside = full.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
if (!inside || MeetingSummary.IsSummary(full) || Entry(new FileInfo(full), new MeetingFilter()) is not { } meeting)
{
    return null;
}
```

An agent asking for `..\..\Windows\win.ini` or any absolute path gets nothing: the normalized path must be
**inside** the transcripts folder (the separator after the root prevents `Transcripts-old` from matching
`Transcripts`), must not be a summary, and must parse as an Earshot transcript. The real boundary, though, is the
user's decision: once connected, the agent can read **every** meeting, and a cloud agent sends what it reads to
its provider (README: "That is your decision, one transcript at a time").

---

## Local risks

| Risk | Situation in the code |
|---|---|
| **Other Windows users reading the data** | All data is under the user's profile (`%APPDATA%`, `%LOCALAPPDATA%`, `Documents`), whose default permissions exclude other non-admin users. Earshot sets **no explicit ACLs** (no `SetAccessControl` anywhere): if the user points `Output.TranscriptsDir` or `Output.AudioDir` to a shared folder (`C:\Shared`, a network drive), the files inherit that folder's permissions |
| **Cloud sync of Documents** | The default transcripts folder is `Documents\Earshot\Transcripts`. If Windows backs up *Documents* to OneDrive, transcripts leave the machine through that sync. Nothing in the code or docs mentions this (recorded in the findings) |
| **Same-user programs** | Can read every file, read the API key through the Credential Manager API, edit `config.json`, signal Earshot's named events (`Local\Earshot.*`: stop, skip which deletes the current meeting, retry, pause), or take its lock. Windows offers no boundary here; out of scope |
| **`Output.OnSessionComplete`** | Runs `cmd.exe /d /s /c "<command>"` hidden, with the meeting's paths in environment variables, for up to 30 min ([`SessionHook`](../../../../src/Earshot.Core/Pipeline/SessionHook.cs)). It is a feature, not a flaw, but it means `config.json` is code: whoever can write it can run commands at every meeting end |
| **`Updates.Repository`** | Same: a setting that decides where the next executable comes from |
| **Logs and `status.json`** | Hold metadata by design. They do contain app names, file names (with meeting titles by default), paths (with the user name), exception messages and, with meeting details on, the generated subject and tags ([Support](../05-operations/04-support-and-troubleshooting.md)). The task part of `status.json` (`TaskDetectionStatus`) is counts and paths only; the detector logs a task by its id |
| **Task lists, `live.md`, balloons, clipboard** | The task files and `live.md` are plain files like the transcripts (`live.md` is rewritten at every live pass, in the recording folder). The *Task detected* balloon shows the task's title. Each *Send* or *Copy* puts the prompt (with its quote) on the clipboard, where Windows' clipboard history can keep it |
| **Single-file extraction** | The self-contained bundle extracts some native DLLs to a per-user temp folder at first start ([.NET publishing](../02-fundamentals/06-dotnet-publishing.md)); a same-user program could plant DLLs there. Same-user scope |
| **Temp files of the installer** | `path.ps1` is extracted to NSIS's private plugins folder and run with `-ExecutionPolicy Bypass`; same-user scope |
| **Deleting data** | Retention never deletes failed meetings; the uninstaller never deletes transcripts; `cleanup` has a `--dry-run` and stops on a mistyped option (commit `95406e0`) |
| **Settings of other programs** | `earshot connect` adds one entry, `earshot`, to Claude's and Codex's settings, only on the user's command or click (the first run assumes no assistant). The rest of the file stays, a copy is kept next to it, and a file Earshot cannot read is left alone; removing or uninstalling takes out only the entry of this installation ([Agent skill](../03-modules/agent-skill.md#connecting-claude-and-codex-earshot-connect)) |
| **Voice prints** | `voices.json` holds speaker embeddings; it stays local and is deleted with "Also delete settings, models, voices and recordings" at uninstall |

---

## Out of scope (by design)

- **Malware running as the user or as administrator.** It can read the microphone and every file itself;
  Earshot cannot protect against it, and no desktop app can.
- **Physical access** to an unlocked PC, or a stolen unencrypted disk (BitLocker is the user's/OS's job).
- **The meeting platforms** (Teams, Meet, Zoom) and their own recordings.
- **What the user does with a transcript** after it is written: sharing it, pasting it into a chat assistant,
  the `OnSessionComplete` command they wrote, the AI provider's own data policy.
- **Consent of the other participants.** Earshot cannot know it; the README tells the user to inform them and
  follow GDPR, LGPD and recording-consent laws.

---

## Summary

| Area | Strong | Weak or open |
|---|---|---|
| Network | No telemetry; every connection HTTPS; AI hosts allow-listed; llama.cpp offline and loopback | Whisper, diarization and VAD downloads unpinned |
| Code integrity | Pinned hashes for CUDA and llama.cpp; update checksum mandatory when published | Auto-install by default; checksum from the same release; no signature verification; signing not active |
| Local data | Everything under the user profile; logs metadata by design; strict MCP path check | No explicit ACLs; Documents may sync to the cloud; logs carry titles and generated subjects; task titles in balloons |
| Task detection | Off by default; local model possible; nothing sent to an agent without a click; tool links checked | With a provider, meeting text leaves every few seconds; any registered scheme accepted in a tool's link |
| Secrets | API keys in Credential Manager, local-machine persistence, redacted errors | Key held as a .NET string; redirect behavior below the Guard |

---

## Self-check

1. Why is the update path the most sensitive network access?
   <details><summary>Answer</summary>It downloads and installs executables automatically by default (<code>Updates.AutoInstall</code>), replacing the program that holds the microphone and every meeting.</details>
2. What does the `.sha256` check protect against, and what not?
   <details><summary>Answer</summary>Corruption and tampering between GitHub and the user (and a swapped file without a matching checksum). Not a compromised release, because the checksum is published by the same release.</details>
3. Which downloads have pinned hashes in the code, and which do not?
   <details><summary>Answer</summary>Pinned: the CUDA packages and the llama.cpp server and language models. Not pinned: Whisper and diarization models (length check only) and the VAD model.</details>
4. How does the Guard differ from a block-list, and why is that better here?
   <details><summary>Answer</summary>It allows only three HTTPS hosts on the default port and refuses everything else, so unknown SDK behavior or configuration cannot send the key or the transcript anywhere new.</details>
5. Why is the llama-server key passed in an environment variable?
   <details><summary>Answer</summary>Command lines of processes can be read by other programs; the environment block of another process is much harder to read, and the code comment says exactly that.</details>
6. What prevents an MCP client from reading `C:\Windows\win.ini` through `read_meeting`?
   <details><summary>Answer</summary><code>TranscriptLibrary.Read</code> normalizes the path and requires it to start with the transcripts folder plus a separator, not be a summary, and parse as an Earshot transcript.</details>
7. Why are same-user programs "out of scope", and which Earshot settings make that boundary matter?
   <details><summary>Answer</summary>Windows gives them the same rights as Earshot, so no app-level measure stops them. <code>OnSessionComplete</code> and <code>Updates.Repository</code> turn write access to <code>config.json</code> into running code (and <code>TaskDetection.Tools</code> into what a click opens).</details>
8. Why does `LinkProblem` refuse `C:\Windows\notepad.exe {prompt}` although it is a valid path?
   <details><summary>Answer</summary>The link is opened with the shell, which would run a path or a program. Only links with a scheme of two letters or more (not a drive letter), other than <code>file:</code>, and with <code>{prompt}</code> are accepted.</details>

📚 Going deeper:
[OWASP threat modeling](https://owasp.org/www-community/Threat_Modeling) ·
[Microsoft threat modeling](https://learn.microsoft.com/azure/security/develop/threat-modeling-tool) ·
[`HttpClientHandler` redirects](https://learn.microsoft.com/dotnet/api/system.net.http.httpclienthandler.allowautoredirect) ·
[Credential Manager `CredWriteW`](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credwritew) ·
[MCP tool annotations](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)
