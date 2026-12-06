# Credential Manager

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** the Windows Credential Manager is a per-user vault built into Windows where a program
> can store a secret (a password, a token, an API key) under a name, encrypted by Windows with the user's logon,
> and read it back later — so the program never has to keep the secret in its own files.

## The problem it solves

Earshot can send meetings to an AI provider (Anthropic, OpenAI, Google). For that it needs the user's **API
key**: a string like `sk-…` that lets anyone who holds it spend the user's money on that provider. Earshot must
keep it between runs. Where?

| Option | Problem |
|---|---|
| In `config.json` | Plain text. Copied with backups, synced to cloud folders, pasted into bug reports, readable by anything that reads the file. |
| In an environment variable | Inherited by every child process; visible in many tools; easy to leak into logs. |
| Encrypted by Earshot with its own key | Where does Earshot keep *that* key? Same problem, one level down. |
| **Windows Credential Manager** | Encrypted by Windows with a key derived from the user's logon; stored outside the app's files; does not roam to other computers if asked not to; the user can see and delete entries in Control Panel. |

The `ApiKeyVault` class comment calls it "what Windows recommends for desktop apps".

## Analogy

> 💡 **Analogy.** A hotel's front-desk safe-deposit boxes. You hand the clerk an envelope with a label
> ("Earshot/openai"); the clerk locks it in a box only openable with your room key (your Windows logon). Later
> you ask for "Earshot/openai" and get it back. Other guests (other Windows users) cannot open your box, and
> the box does not travel with you to another hotel (another computer).
>
> Where it stops working: anyone who is already **in your room with your key** — a program running as you —
> can ask the clerk for your envelope too. The safe protects against other people and other computers, not
> against malware running as you.

## How it works

### Credentials, targets and blobs

A **credential** is a record with, among other fields:

| Field | Meaning | Earshot's value |
|---|---|---|
| `Type` | `CRED_TYPE_GENERIC` (1) for app secrets; other types are for Windows logons to servers/domains | `1` |
| `TargetName` | The unique name you look it up by | `Earshot/openai` |
| `CredentialBlob`, `CredentialBlobSize` | The secret itself, as bytes (up to 2,560 bytes for generic credentials) | UTF-8 bytes of the key (at most 512 characters) |
| `Persist` | How long it lives and where: session only, local machine, or enterprise (roams with a roaming profile) | `CRED_PERSIST_LOCAL_MACHINE` (2): "this computer only: never roams" |
| `UserName` | Free text for generic credentials | the provider ID |
| `Comment` | Free text | `Earshot: API key used to write meeting details` |

Windows stores the blob **encrypted with DPAPI** (the Data Protection API), whose key is derived from the
user's logon secret. Another Windows user on the same computer cannot decrypt it; copying the files to another
computer does not help either.

### The four Win32 functions

All in `advapi32.dll`, called from C# with [P/Invoke](p-invoke.md):

| Function | What it does |
|---|---|
| `CredWriteW(ref CREDENTIALW, flags)` | Creates or **replaces** the credential with that target and type. |
| `CredReadW(target, type, flags, out PCREDENTIALW)` | Returns a pointer to a credential allocated by Windows. Fails with `ERROR_NOT_FOUND` (1168) if there is none. |
| `CredDeleteW(target, type, flags)` | Deletes it; `ERROR_NOT_FOUND` if there was none. |
| `CredFree(pointer)` | Frees the memory `CredReadW` allocated. **Must** be called. |

The `W` means the Unicode (UTF-16) versions; Earshot declares `CharSet = CharSet.Unicode`.

### Worked example: saving and reading Earshot's OpenAI key

From [`ApiKeyVault.Save`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs):

```csharp
key = key.Trim();
if (Problem(key) is { } problem) throw new ArgumentException(problem, nameof(key));

var blob = Encoding.UTF8.GetBytes(key);
var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
try
{
    var credential = new Credential
    {
        Type = CredTypeGeneric,                       // 1
        TargetName = TargetOf(provider),              // "Earshot/openai"
        Comment = "Earshot: API key used to write meeting details",
        CredentialBlobSize = (uint)blob.Length,
        CredentialBlob = handle.AddrOfPinnedObject(),
        Persist = CredPersistLocalMachine,            // 2
        UserName = provider,
    };
    if (!CredWriteW(ref credential, 0))
        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
}
finally
{
    CryptographicOperations.ZeroMemory(blob);
    handle.Free();
}
```

Step by step:

1. **Validate** the key first (`Problem`): not empty, not over 512 characters, no whitespace, control or
   non-ASCII characters, at least 16 characters. Real keys are 40–200 ASCII characters (the code comment).
2. **Encode** to UTF-8 bytes. The blob is just bytes; Windows does not care what they mean.
3. **Pin** the array (`GCHandle.Alloc(…, Pinned)`) so the garbage collector cannot move it while Windows
   reads from its address.
4. Call `CredWriteW`. On failure, `Marshal.GetLastWin32Error()` (enabled by `SetLastError = true`) gives the
   Windows error code.
5. **Zero** the byte array afterwards, so this copy of the key does not linger in memory until the GC reuses it.

Reading ([`ApiKeyVault.Read`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)) is the mirror image:
`CredReadW` → `Marshal.PtrToStructure<Credential>` → copy `CredentialBlobSize` bytes from `CredentialBlob` →
UTF-8 decode → zero the copy → **always** `CredFree` in a `finally`. `ERROR_NOT_FOUND` (1168) means "no key"
and returns `null`; any other error throws `Win32Exception`.

```mermaid
sequenceDiagram
    participant A as Earshot app
    participant V as ApiKeyVault
    participant W as advapi32 (CredWriteW / CredReadW)
    participant D as DPAPI store (per user)
    A->>V: Save("openai", "sk-…")
    V->>V: Problem(key)? pin bytes
    V->>W: CredWriteW("Earshot/openai", blob, LOCAL_MACHINE)
    W->>D: encrypt with the user's logon key
    V->>V: zero bytes
    Note over A,D: later, in the recorder process (same user)
    V->>W: CredReadW("Earshot/openai")
    W->>D: decrypt
    W-->>V: pointer to CREDENTIALW
    V->>V: copy blob → string, zero copy, CredFree
```

### One entry per provider, per Earshot copy

The target name is `{prefix}/{provider}`. The prefix is `EarshotPaths.InstanceName("Earshot")`:

- normally just `Earshot` → `Earshot/anthropic`, `Earshot/openai`, `Earshot/google`;
- with `EARSHOT_HOME` set (a portable or test copy), `Earshot.` plus 16 hex characters of the SHA-256 of the
  home folder's full path → for example `Earshot.3F2A9C0D1B7E4A55/openai` (*illustrative* hash).

So a test copy never sees, overwrites or deletes the real keys
([Environment variables](environment-variables.md), [Cryptographic hash](cryptographic-hash.md)). The unit
tests use their own prefix, `EarshotTests.<12 hex>`, and remove their entries afterwards.

### Showing a key without showing it

The UI and CLI never show a stored key in full. `Hint` returns `…` and the **last 4 characters** (`…x9F2`),
enough to recognize which key it is:

```csharp
public string? Hint(string provider) => Read(provider) is { Length: > 4 } key ? "…" + key[^4..] : null;
```

`TryHint` does the same but returns `null` if the Credential Manager cannot be read, for places that only show
a state.

### What it does not protect against

The class's own remark: "Like any desktop secret store, it does not protect a key from a malicious program
already running as the same user." Any process running as you can call `CredReadW` with the same target.
That is why Earshot adds other layers: the key is only sent to the provider's own HTTPS host, never logged,
and scrubbed from error messages — and the README advises a **spending limit** on the provider's site.

> ⚠️ **Watch out.** A .NET `string` cannot be zeroed. `ApiKeyVault` zeroes its byte buffers, but the key
> returned by `Read` is a `string` that lives until the garbage collector reclaims it, and the SDK clients
> keep their own copy. Zeroing reduces copies; it does not remove them.

## Where it appears in Earshot

| Class | What it does with it |
|---|---|
| [`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) ([Platform](../03-modules/core-platform.md)) | The only code that calls `CredWriteW`, `CredReadW`, `CredDeleteW`, `CredFree`. `Save`, `Read`, `Has`, `Hint`, `TryHint`, `Remove`, `Problem`, `TargetOf`. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) | Reads the provider's key at the start of a batch; `Problem` uses `Has` to say "there is no … API key". |
| [`ApiKeySection`](../../../../src/Earshot.App/ViewModels/AiSections.cs) ([App pages](../03-modules/app-pages.md)) | The only place a key is **saved**: from the AI summaries page's password box; then tests it; removes it after confirmation. |
| [`DetailsKeyCommand`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | `earshot details key`: lists hints and target names, tests (`--test`), removes (`--remove`). **Never adds**: keys typed on a command line end up in shell history. |
| [`DetailsModelsCommand`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | Shows `key …x9F2` or `no key` per provider. |
| [`EarshotPaths.InstanceName`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Gives a copy with its own `EARSHOT_HOME` its own prefix. |
| [`TestVault`](../../../../tests/Earshot.Tests/Support/TestVault.cs) | Tests' vault with a random prefix, cleaned up in `Dispose`. |

## 🧪 Try it

> 🧪 **List the generic credentials** (yours, including Earshot's if you saved a key) in PowerShell:
>
> ```powershell
> cmdkey /list | Select-String -Context 0,3 "Earshot"
> ```
>
> Or open **Control Panel → Credential Manager → Windows Credentials → Generic Credentials**.

> 🧪 **Write, read and delete a demo credential** with the same API Earshot uses. It uses its own target name,
> `EarshotWikiDemo/test`, so it never touches Earshot's entries. Save as `cred.cs`, run `dotnet run cred.cs`:
>
> ```csharp
> using System.ComponentModel;
> using System.Runtime.InteropServices;
> using System.Text;
>
> const string Target = "EarshotWikiDemo/test";
> var secret = Encoding.UTF8.GetBytes("demo-secret-0123456789");
> var pin = GCHandle.Alloc(secret, GCHandleType.Pinned);
> try
> {
>     var c = new Credential { Type = 1, TargetName = Target, CredentialBlobSize = (uint)secret.Length,
>                              CredentialBlob = pin.AddrOfPinnedObject(), Persist = 2, UserName = "demo" };
>     if (!CredWriteW(ref c, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
> }
> finally { pin.Free(); }
>
> if (CredReadW(Target, 1, 0, out var p))
> {
>     var read = Marshal.PtrToStructure<Credential>(p);
>     var bytes = new byte[read.CredentialBlobSize];
>     Marshal.Copy(read.CredentialBlob, bytes, 0, bytes.Length);
>     CredFree(p);
>     Console.WriteLine($"Read back: {Encoding.UTF8.GetString(bytes)}");
> }
>
> Console.WriteLine("Look for it with 'cmdkey /list', then press Enter to delete it.");
> Console.ReadLine();
> Console.WriteLine(CredDeleteW(Target, 1, 0) ? "Deleted." : $"Not deleted (error {Marshal.GetLastWin32Error()}).");
> Console.WriteLine(CredReadW(Target, 1, 0, out _) ? "Still there?!" : $"Gone: error {Marshal.GetLastWin32Error()} (1168 = not found).");
>
> [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
> static extern bool CredWriteW(ref Credential credential, uint flags);
> [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
> static extern bool CredReadW(string target, uint type, uint flags, out nint credential);
> [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
> static extern bool CredDeleteW(string target, uint type, uint flags);
> [DllImport("advapi32.dll")]
> static extern void CredFree(nint buffer);
>
> [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
> struct Credential
> {
>     public uint Flags; public uint Type; public string TargetName; public string? Comment; public long LastWritten;
>     public uint CredentialBlobSize; public nint CredentialBlob; public uint Persist; public uint AttributeCount;
>     public nint Attributes; public string? TargetAlias; public string? UserName;
> }
> ```
>
> The struct is the same as Earshot's: `LastWritten` is a Windows `FILETIME` (two 32-bit halves), declared as
> one `long`.

## Going deeper

- 📚 [CredWriteW](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credwritew),
  [CredReadW](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credreadw),
  [CREDENTIALW](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw) (types, persist
  values, blob size limit) on Microsoft Learn.
- 📚 [Data Protection API (DPAPI)](https://learn.microsoft.com/dotnet/standard/security/how-to-use-data-protection).
- 📚 [`cmdkey`](https://learn.microsoft.com/windows-server/administration/windows-commands/cmdkey).
- Related: [P/Invoke](p-invoke.md), [Environment variables](environment-variables.md),
  [Threat model](../06-security-and-privacy/01-threat-model.md).

## Self-check

1. Why does Earshot keep API keys in the Credential Manager rather than in `config.json`?
   <details><summary>Answer</summary>`config.json` is plain text that gets copied, synced and shared. The
   Credential Manager stores the key encrypted by Windows (DPAPI) for this user, outside Earshot's files, on this
   computer only, and lets the user see and delete it.</details>

2. What does `CRED_PERSIST_LOCAL_MACHINE` mean, and why did Earshot choose it?
   <details><summary>Answer</summary>The credential persists across logons on this computer but does not roam
   with a roaming profile to other computers. Earshot's comment: "this computer only: never roams to other
   computers with the profile".</details>

3. Why does `Save` pin the byte array before calling `CredWriteW`, and zero it afterwards?
   <details><summary>Answer</summary>Pinning stops the garbage collector from moving the array while Windows
   reads from its address. Zeroing removes that copy of the key from memory instead of leaving it until the GC
   reuses the space.</details>

4. A test copy of Earshot runs with `EARSHOT_HOME=C:\Temp\earshot-dev`. Can it read the installed Earshot's
   OpenAI key?
   <details><summary>Answer</summary>Not through Earshot: its prefix becomes `Earshot.<16 hex of the SHA-256 of
   the path>`, so it looks for `Earshot.XXXX…/openai`, not `Earshot/openai`. (Any program running as the same
   user could still read either entry with `CredReadW` directly.)</details>

5. What does the Credential Manager *not* protect against?
   <details><summary>Answer</summary>A malicious program already running as the same user: it can call
   `CredReadW` for the same target. That is why Earshot also restricts where the key is sent, never logs it, and
   the README recommends a spending limit.</details>

6. Why can `earshot details key` remove and test keys but not add them?
   <details><summary>Answer</summary>A key typed as a command-line argument stays in the shell's history and is
   visible in the process list; the app's password box avoids both (the `DetailsKeyCommand` comment: "so they
   stay out of the shell's history and of other programs' sight").</details>
