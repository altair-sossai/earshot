# Semantic versioning

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** semantic versioning (SemVer) writes a version as `MAJOR.MINOR.PATCH`, optionally followed
> by `-prerelease` and `+build`, so that both people and programs can tell which of two versions is newer and
> roughly how big the change is.

## The problem it solves

A program that updates itself must answer one question many times a day: "is the version on the server newer
than mine?". With free-form version names ("Earshot December", "v2-final-fixed") a program cannot answer it. With
numbers it can, but only if everyone agrees on what the numbers mean and how to compare them.

Comparing them is also less obvious than it looks. As **text**, `"0.1.10"` is *smaller* than `"0.1.9"`
(because the character `1` sorts before `9`). As **versions**, `0.1.10` is newer. A program must compare the
parts as numbers, one by one.

## Analogy

> 💡 **Analogy.** Editions of a book. The *major* number is a new edition with chapters rewritten (old notes may
> not match the page numbers any more). The *minor* number is a reprint with an added chapter (old notes still
> work). The *patch* number is a reprint that only fixes typos. A "review copy" (prerelease) is printed before
> the real edition and comes before it, even though it has the same edition number.
>
> Where it stops working: books do not compare themselves. Programs do, and SemVer has precise rules for the
> review copies (`1.0.0-alpha < 1.0.0-alpha.1 < 1.0.0-beta < 1.0.0`) that a simple program may not follow;
> Earshot is one of them (see below).

## How it works

The [SemVer 2.0.0 specification](https://semver.org/) says:

```
MAJOR.MINOR.PATCH[-PRERELEASE][+BUILD]
  1  .  2  .  3   -beta.1      +sha.5114f85
```

| Part | Increment when... |
|---|---|
| `MAJOR` | you make incompatible changes |
| `MINOR` | you add functionality in a backward-compatible way |
| `PATCH` | you make backward-compatible bug fixes |
| `-PRERELEASE` | (optional) the version is not yet stable: `-alpha`, `-beta.2`, `-rc.1` |
| `+BUILD` | (optional) build metadata, such as a commit id; **ignored** when comparing |

Comparison rules:

1. Compare `MAJOR`, then `MINOR`, then `PATCH`, **as numbers**: `0.1.9 < 0.1.10 < 0.2.0 < 1.0.0`.
2. If they are equal, a version **with** a prerelease is **lower** than the one without: `1.2.3-beta < 1.2.3`.
3. Two prereleases compare identifier by identifier: `1.2.3-beta.2 < 1.2.3-beta.10 < 1.2.3-rc.1`.
4. Build metadata never changes the order: `1.2.3+abc` equals `1.2.3+def`.

Before `1.0.0`, SemVer says "anything may change at any time". Earshot's `0.1.x` versions are in that phase:
the numbers go up with each release, without a promise of compatibility.

### How Earshot compares versions

Earshot does **not** implement full SemVer comparison. It converts a tag to `System.Version` (which has up to
four numeric parts: major, minor, build, revision) after cutting off any suffix:

```csharp
var text = value.Trim().TrimStart('v', 'V');
var end = text.IndexOfAny(['+', '-']);
if (end >= 0)
{
    text = text[..end];
}

if (!System.Version.TryParse(text, out var parsed))
{
    return false;
}
```

(from [`AppInfo.TryParseVersion`](../03-modules/core-shared.md#appinfo))

A worked example with the update selection (`UpdateService.SelectUpdate`, which keeps the release whose version
is strictly greater than ours and than any other candidate):

| Our version | Release tag | Parsed | Offered? | Full SemVer would say |
|---|---|---|---|---|
| `0.1.35` | `v0.1.36` | `0.1.36` | yes | newer: yes |
| `0.1.9` | `v0.1.10` | `0.1.10` | yes (numeric compare) | yes |
| `0.1.35` | `v0.1.35` | `0.1.35` | no (equal) | no |
| `0.1.35` | `v0.2.0-beta.1` (prereleases on) | `0.2.0` | yes | yes |
| `0.2.0-beta.1` | `v0.2.0` (prereleases on) | `0.2.0` | **no** (equal) | **yes**: `0.2.0` is newer than its beta |
| `0.2.0-beta.1` | `v0.2.0-beta.2` (prereleases on) | `0.2.0` | **no** (equal) | **yes** |

The last two rows show the price of the simplification: a user who opted into prereleases and installed a beta
is not moved to the final release of the same number, nor to the next beta, until a *higher* number is
published. With the default settings (`Updates.IncludePrereleases = false`) Earshot asks GitHub only for
`releases/latest`, which never returns a prerelease, so stable users never meet this case.

> ⚠️ **Watch out.** `System.Version` treats a missing part as `-1`: `new Version("1.2") < new Version("1.2.0")`.
> Earshot's release workflow only accepts three-part tags, so it never compares a two-part version with a
> three-part one.

### Where the version number comes from

```mermaid
flowchart LR
    T["git tag v0.1.35"] --> W["release.yml: checks ^v[0-9]+\.[0-9]+\.[0-9]+(-...)?$"]
    W --> B["dotnet publish -p:Version=0.1.35"]
    B --> A["[assembly: AssemblyInformationalVersion(0.1.35)]"]
    A --> I["AppInfo.Version = 0.1.35"]
    W --> R["GitHub release v0.1.35<br/>(--prerelease if the tag has '-')"]
    R --> U["UpdateService reads tag_name"]
```

- The tag is the single source of truth. `release.yml` validates it with
  `^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$`, strips the `v`, and passes the rest as the MSBuild `Version`.
- A tag with a `-` creates a GitHub *prerelease* (`gh release create ... --prerelease`).
- The SDK writes the version into the assembly; `AppInfo.ReadVersion` reads it back and drops any `+build`.
- A local build that is not given a version reports `0.1.0` (`Directory.Build.props`).
- After CI succeeds on `main`, `auto-release.yml` takes the highest `vX.Y.Z` tag, adds 1 to the patch number
  (`v0.1.35` → `v0.1.36`; `v0.1.0` when there is none), pushes the tag and calls `release.yml` with it; see
  [CI and release](../05-operations/02-ci-and-release.md).

## Where it appears in Earshot

| Class / file | What it does with versions | Link |
|---|---|---|
| `AppInfo.Version` / `ParsedVersion` | Reads the assembly's informational version, without `+build`; parses it | [Shared helpers](../03-modules/core-shared.md#appinfo) |
| `AppInfo.TryParseVersion` | `v1.2.3`, `1.2.3-beta.1`, `1.2.3+abc` → `System.Version(1, 2, 3)` | [Shared helpers](../03-modules/core-shared.md#appinfo) |
| `UpdateService.SelectUpdate` | Skips drafts, prereleases (unless opted in), unparsable tags; keeps the highest version above ours | [Updates](../03-modules/core-updates.md#selectupdate--picking-the-release) |
| `UpdateService.CreateClient` | Sends `User-Agent: Earshot/<version>` | [Updates](../03-modules/core-updates.md) |
| `AppUpdater.AppOnDiskIsNewer`, `DashboardWindow.IsOutdated` | Reopen a window when the recorder reports a higher version | [Updates](../03-modules/core-updates.md#3-from-the-app) |
| `release.yml` | Validates the tag format, sets `Version`, marks prereleases | [CI and release](../05-operations/02-ci-and-release.md) |
| `Directory.Build.props` | Default `0.1.0`; no git commit appended to the informational version | [Build and publish](../05-operations/01-build-and-publish.md) |

## 🧪 Try it

See why text comparison is wrong and how `System.Version` and Earshot's parser behave. Save as `ver.cs` and run
`dotnet run ver.cs` (.NET 10 or later):

```csharp
Console.WriteLine(string.Compare("0.1.10", "0.1.9", StringComparison.Ordinal) < 0); // True: as text, 10 < 9
Console.WriteLine(new Version("0.1.10") > new Version("0.1.9"));                    // True: as versions
Console.WriteLine(new Version("1.2") < new Version("1.2.0"));                         // True: missing part = -1

static Version? Parse(string tag)
{
    var text = tag.Trim().TrimStart('v', 'V');
    var end = text.IndexOfAny(['+', '-']);
    if (end >= 0) text = text[..end];
    return Version.TryParse(text, out var v) ? v : null;
}

foreach (var tag in new[] { "v0.1.35", "0.2.0-beta.1", "0.2.0+abc", "garbage" })
{
    Console.WriteLine($"{tag,-14} -> {Parse(tag)?.ToString() ?? "(not a version)"}");
}

Console.WriteLine(Parse("0.2.0-beta.1") == Parse("0.2.0")); // True in Earshot; full SemVer says beta < final
```

Check which version an installed Earshot reports (does not start recording):

```powershell
earshot --version
```

## Going deeper

- 📚 [Semantic Versioning 2.0.0](https://semver.org/) — the specification, with the precedence rules in section 11.
- 📚 [`System.Version` (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.version) — four parts,
  comparison, `-1` for undefined parts.
- 📚 [Versioning in .NET (Microsoft Learn)](https://learn.microsoft.com/dotnet/core/versions/) and
  [MSBuild `Version`, `InformationalVersion`](https://learn.microsoft.com/dotnet/standard/assembly/versioning).
- 📚 [GitHub REST API: get the latest release](https://docs.github.com/rest/releases/releases#get-the-latest-release)
  — "the most recent non-prerelease, non-draft release".
- 📚 [NuGet package versioning](https://learn.microsoft.com/nuget/concepts/package-versioning) — a full SemVer
  implementation in the .NET ecosystem, for comparison.

## Self-check

1. Why must `0.1.10` and `0.1.9` be compared as numbers part by part?
   <details><summary>Answer</summary>As text, character by character, <code>"1"</code> &lt; <code>"9"</code>, so
   <code>0.1.10</code> would look older than <code>0.1.9</code>.</details>
2. In full SemVer, which is newer: `1.4.0-rc.1` or `1.4.0`? And in Earshot?
   <details><summary>Answer</summary>SemVer: <code>1.4.0</code> (a prerelease is lower than its release). Earshot:
   they are equal, because the suffix is cut off before comparing.</details>
3. A stable user runs `0.1.35` with default settings, and `v0.2.0-beta.1` is published. Is it offered?
   <details><summary>Answer</summary>No. With <code>IncludePrereleases = false</code> Earshot asks GitHub for
   <code>releases/latest</code>, which never returns a prerelease, and <code>SelectUpdate</code> also skips
   prereleases.</details>
4. What happens to `+build` metadata in Earshot?
   <details><summary>Answer</summary><code>Directory.Build.props</code> stops the SDK from appending the commit,
   <code>AppInfo.ReadVersion</code> cuts at <code>+</code> anyway, and <code>TryParseVersion</code> ignores it, in
   line with SemVer's rule that build metadata does not affect order.</details>
5. Where is the version number of a release decided, and how does it reach `AppInfo.Version`?
   <details><summary>Answer</summary>In the git tag. <code>release.yml</code> validates it, removes the
   <code>v</code> and builds with <code>-p:Version=...</code>; the SDK writes it into
   <code>AssemblyInformationalVersion</code>, which <code>AppInfo</code> reads at run time.</details>
