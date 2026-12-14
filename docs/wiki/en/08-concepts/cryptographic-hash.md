# Cryptographic hash

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** a cryptographic hash function such as SHA-256 turns any amount of data into a short,
> fixed-size fingerprint (32 bytes) that changes completely when a single bit of the input changes, and from
> which nobody can build a different input with the same fingerprint.

## The problem it solves

Earshot downloads large files from the internet: a 100 MB update of itself, 600 MB of CUDA libraries, a 3 GB
language model. Three questions come up:

1. **Did the file arrive intact?** A connection that drops in the middle, a proxy that truncates, a disk error.
2. **Is it the file the publisher meant?** Someone on the network path, a compromised mirror, a cache that
   serves something else.
3. **Is it the *same* file as last time?** For example, "was this cache made with the same settings as now?"

Comparing the whole file with a known-good copy would answer all three, but you do not have a known-good copy:
that is why you are downloading it. A hash lets the publisher send a 64-character string instead of the whole
file. You compute the same fingerprint over what you received and compare.

Earshot also uses hashes for a quieter job: turning a long, awkward text (a folder path, a list of settings)
into a short, safe, stable name.

## Analogy

> 💡 **Analogy.** A fingerprint. Every person has one; it is tiny compared to the person; two people never share
> one in practice; and from a fingerprint you cannot rebuild the person. A police officer who has your
> fingerprint on file can check that the person in front of them is you without needing a second you to compare
> with.
>
> Where the analogy stops working: a real fingerprint does not change when you get a haircut. A hash changes
> completely when one bit of the input changes (the "avalanche effect"). And a fingerprint on file says nothing
> about *who filed it*: if a forger replaced the file card along with the person, the check passes. That last
> part is exactly the limit of a published checksum (see below).

## How it works

A hash function `H` takes bytes of any length and returns a fixed number of bytes. SHA-256 (from the SHA-2
family, standardized by NIST in FIPS 180-4) returns 256 bits = 32 bytes, usually written as 64 hexadecimal
characters.

A **cryptographic** hash must have three properties:

| Property | Meaning | What it gives Earshot |
|---|---|---|
| Preimage resistance | Given a hash, you cannot find *any* input that produces it | A published hash does not leak the file and cannot be "reversed" |
| Second-preimage resistance | Given an input, you cannot find a *different* input with the same hash | An attacker cannot craft a malicious `earshot.exe` that matches the real one's hash |
| Collision resistance | You cannot find *any two* inputs with the same hash | Nobody can prepare a good and a bad file that share a hash |

"Cannot" means "would take far more computing than exists". For SHA-256, no practical attack on any of the three
is known. (MD5 and SHA-1, older functions, are broken for collisions and should not be used for this.)

### A worked example with real values

The SHA-256 of the three bytes `abc` is the standard test vector:

```
SHA-256("abc") = ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad
SHA-256("abd") = a52d159f262b2c6ddb724a61840befc36eb30c88877a4030b65cbe86298449c9
```

One letter changed by one bit (`c` = `0x63`, `d` = `0x64`), and the two fingerprints share nothing visible:
that is the avalanche effect.

### Inside: how SHA-256 processes a stream

SHA-256 reads its input in **64-byte blocks**. It keeps a 32-byte internal state, and for each block it mixes
the block into the state through 64 rounds of additions, rotations and bitwise operations. After the last block
(padded with the input's length), the state *is* the hash. Two consequences matter to programmers:

- You can feed the data **in pieces** of any size and get exactly the same hash as feeding it all at once.
  .NET exposes this as `IncrementalHash`: `AppendData(piece)` many times, then `GetHashAndReset()`.
- Hashing is fast (hundreds of MB per second on a modern CPU, with hardware SHA instructions even more), so it
  can run *while* downloading at no visible cost.

```mermaid
flowchart LR
    N["network: 1 MB pieces"] --> B[buffer]
    B --> H["IncrementalHash.AppendData"]
    B --> F["FileStream.WriteAsync"]
    H --> R["GetHashAndReset → 32 bytes"]
    R --> C{"= published .sha256 ?"}
    C -- yes --> OK[install]
    C -- no --> X[delete the file, refuse]
```

### Published checksum vs signature

A checksum file published **next to** the download (`earshot-win-x64.exe.sha256` in the same GitHub release)
proves that the bytes you received are the bytes that were uploaded. It protects against corruption and against
anyone who can tamper with the download *in transit* but not with the release itself. Over HTTPS, the transit
is already protected, so the checksum's main gift is catching truncated or corrupted downloads, and catching a
mismatch between what the release page says and what a redirect served.

It does **not** prove who built the file: whoever can upload to the release can upload a matching checksum. That
is the job of a digital signature, which uses a private key the attacker does not have. See
[Code signing](code-signing.md).

A **pinned** hash is stronger: the expected hash is written in Earshot's own source code (for CUDA, llama.cpp
and the language models). An attacker would have to change both the remote file and the Earshot binary you
already trust.

### Truncated hashes as names

Sometimes the full 32 bytes are more than needed. Taking the first 8 bytes (16 hex characters, 64 bits) still
gives a name that two *different* inputs share with negligible probability when there are few inputs: by the
"birthday bound", collisions become likely only around 2^32 (about 4 billion) different inputs. Earshot has, at
most, a handful of data folders or settings combinations per machine. Truncation is fine for naming; it would
not be fine for security.

## Where it appears in Earshot

| Class | What it does with a hash | Link |
|---|---|---|
| `HashedDownload` | Computes SHA-256 of every download while writing it, with `IncrementalHash`; returns lowercase hex | [Updates](../03-modules/core-updates.md#hasheddownload) |
| `UpdateService.DownloadFileAsync` | Fetches `<asset>.sha256` over HTTPS first; refuses an unreadable checksum; compares; deletes on mismatch | [Updates](../03-modules/core-updates.md) |
| `UpdateService.ParseChecksum` | Accepts `sha256sum` format: first word, exactly 64 hex digits | [Updates](../03-modules/core-updates.md) |
| `release.yml` (Package step) | `Get-FileHash -Algorithm SHA256`, writes `"<hash>  <file>"` for both executables and the installer | [CI and release](../05-operations/02-ci-and-release.md) |
| `CudaRuntime`, `DetailsSetup` | Compare downloads with hashes **pinned** in the source | [Transcription](../03-modules/core-transcription.md), [Meeting details](../03-modules/core-details.md) |
| `ModelDownloader` | Has no hash to compare with: checks only that the whole file arrived (Whisper and speaker models) | [Transcription](../03-modules/core-transcription.md) |
| `EarshotPaths.InstanceName` | SHA-256 of the upper-cased full `EARSHOT_HOME` path, first 8 bytes → suffix of kernel object names, the vault prefix and the startup entry | [Configuration](../03-modules/core-configuration.md#earshot_home-and-the-per-copy-names) |
| `CacheKey.For` | SHA-256 of the settings joined with `\u001f`, first 16 hex characters → key of the transcription and diarization caches | [Shared helpers](../03-modules/core-shared.md#jsoncachefile-icachedata-and-cachekey) |

Two real values from Earshot:

```
EarshotPaths.KernelObjectName("Run", @"C:\EarshotA")
  normalized: "C:\EARSHOTA"
  SHA-256:    9800038960192DE4FEAF242C6D412DA0AE586CF08BF224DCE1E493DB207061E0
  name:       Local\Earshot.Run.9800038960192DE4

CacheKey.For("model", "pt", null)
  input:      "model" + U+001F + "pt" + U+001F + ""
  result:     A58671AD14EE9862          (pinned by a test: old caches stay valid)
```

## 🧪 Try it

Hash a file with PowerShell (any file; this one is harmless):

```powershell
Get-FileHash -Algorithm SHA256 $env:WINDIR\notepad.exe
```

Check a downloaded Earshot release the way `UpdateService` does (download both files from the release page into
a folder first):

```powershell
$expected = (Get-Content .\earshot-win-x64.exe.sha256 -Raw).Split(' ', [StringSplitOptions]::RemoveEmptyEntries)[0]
$actual = (Get-FileHash .\earshot-win-x64.exe -Algorithm SHA256).Hash
if ($actual -ieq $expected) { 'OK: the file matches its published checksum' } else { 'MISMATCH: do not run it' }
```

See the avalanche effect and Earshot's per-folder names with a tiny C# program. Save as `hash.cs` and run
`dotnet run hash.cs` (.NET 10 or later):

```csharp
using System.Security.Cryptography;
using System.Text;

static string Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

Console.WriteLine(Hex("abc"));
Console.WriteLine(Hex("abd"));

// Same rule as EarshotPaths.InstanceName:
string home = @"C:\EarshotA";
string normalized = Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant();
byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
Console.WriteLine(@"Local\Earshot.Run." + Convert.ToHexString(hash, 0, 8));

// Feeding pieces gives the same hash as feeding everything:
using var incremental = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
incremental.AppendData("a"u8);
incremental.AppendData("bc"u8);
Console.WriteLine(Convert.ToHexStringLower(incremental.GetHashAndReset()));
```

The first and last lines are equal; the second shares nothing with them.

## Going deeper

- 📚 [NIST FIPS 180-4, Secure Hash Standard](https://csrc.nist.gov/pubs/fips/180-4/upd1/final) — the definition
  of SHA-256.
- 📚 [`SHA256` class (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.security.cryptography.sha256)
  and [`IncrementalHash`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.incrementalhash).
- 📚 [`Get-FileHash` (Microsoft Learn)](https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/get-filehash).
- 📚 [RFC 6234](https://www.rfc-editor.org/rfc/rfc6234) — US Secure Hash Algorithms, with sample code and test
  vectors.
- 📚 [GitHub: verifying release artifacts](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)
  — what a release and its assets are.

## Self-check

1. Why can Earshot hash a 3 GB download without reading the file a second time?
   <details><summary>Answer</summary>SHA-256 processes data block by block with an internal state, so
   <code>IncrementalHash.AppendData</code> can be fed each 1 MB piece as it arrives; the final hash equals the
   hash of the whole file.</details>
2. The `.sha256` file and the `.exe` come from the same GitHub release. What does comparing them protect
   against, and what not?
   <details><summary>Answer</summary>It catches truncated or corrupted downloads and anything changed on the way.
   It does not protect against someone who can publish to the release itself, since they can publish a
   matching checksum; that needs a signature.</details>
3. Why did commit `babb5a0` make an unreadable checksum stop the update instead of skipping the check?
   <details><summary>Answer</summary>If an error page (for example a rate-limit page) in place of the checksum
   meant "skip", an attacker or a glitch could disable verification just by making the checksum unreadable. A
   check that cannot be performed must count as failed.</details>
4. `EarshotPaths.InstanceName` keeps only 8 of the 32 bytes. Why is that acceptable there but would not be for
   verifying downloads?
   <details><summary>Answer</summary>For naming a handful of data folders, 64 bits make an accidental collision
   practically impossible. For security, an attacker searches deliberately, and 64 bits are within reach of
   large computations; the full 256 bits are needed.</details>
5. What is the difference between a published checksum and a pinned one in Earshot?
   <details><summary>Answer</summary>A published checksum is downloaded from the same release as the file
   (updates). A pinned checksum is written in Earshot's source code (CUDA, llama.cpp, language models), so an
   attacker would also have to change the Earshot binary already installed.</details>
