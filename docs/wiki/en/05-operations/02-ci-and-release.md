# CI and release

[← Build and publish](01-build-and-publish.md) · [Home](../README.md) · Next: [Installer →](03-installer.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> 📖 **From scratch:** [GitHub Actions](../08-concepts/github-actions.md) (workflows, events, jobs, runners,
> tokens), [Code signing](../08-concepts/code-signing.md), [Cryptographic hash](../08-concepts/cryptographic-hash.md)
> and [Semantic versioning](../08-concepts/semantic-versioning.md).

Folder: [`.github/workflows/`](../../../../.github/workflows)

```
.github/
├── workflows/
│   ├── ci.yml              ← every push/PR: restore, build, test, publish both exes, run them, build and test the installer
│   ├── auto-release.yml    ← after CI succeeds on main: compute the next patch tag, push it, call release.yml
│   └── release.yml         ← a tag: test, publish, (sign), package with .sha256, build installer, (sign), GitHub release
├── ISSUE_TEMPLATE/         ← bug report and feature request forms (see Support)
└── pull_request_template.md
.signpath/
├── README.md               ← how to turn signing on (SignPath project, secrets, variables)
└── artifact-configurations/
    ├── executables.xml     ← what SignPath signs in the "unsigned-executables" artifact
    └── installer.xml       ← what SignPath signs in the "unsigned-installer" artifact
```

| Outside the workflows | Role |
|---|---|
| [`installer/build.ps1`](../../../../installer/build.ps1) | Builds and (on CI) tests the installer ([Installer](03-installer.md)) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | The consumer of release assets: `earshot update` and the automatic updater ([Updates](../03-modules/core-updates.md)) |
| [`AppInfo`](../../../../src/Earshot.Core/AppInfo.cs) | Reads the version the release injected |
| README "Code signing policy", "Building from source" | The public description of releases and signing |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md) | "Every push to `main` that passes CI is released automatically as the next patch version, so `main` must always be releasable" |

---

## What it is for

Earshot has no release manager and no release day. **Every commit pushed to `main` that passes CI becomes a
public release a few minutes later**, and every installed Earshot picks it up through its updater. That only works
if the pipeline is strict and automatic:

- CI proves the commit builds, passes all tests, publishes, **starts**, and produces an installer that installs
  and uninstalls cleanly.
- A separate workflow tags the commit with the next version, without a human.
- The release workflow builds the files **from that tag**, with the version **injected**, checks that the files
  report that version, optionally has them **code-signed**, hashes them, and publishes them where the updater
  looks.

```mermaid
flowchart TD
    P["git push to main"] --> CI["ci.yml<br/>build, test, publish, smoke test, installer test"]
    PR["pull request"] --> CI
    CI -->|"completed + success + event=push"| AR["auto-release.yml: tag job<br/>compute vX.Y.Z+1, push tag"]
    AR -->|"workflow_call (tag)"| REL["release.yml<br/>test, publish -p:Version, sign?, package, installer, sign?, hash, gh release"]
    T["git push tag v0.2.0<br/>(manual)"] -->|"push: tags v*"| REL
    WD["Actions UI: Run workflow<br/>(tag input)"] -->|workflow_dispatch| REL
    REL --> GH[("GitHub Release vX.Y.Z<br/>earshot-win-x64.exe (+.sha256)<br/>earshot-app-win-x64.exe (+.sha256)<br/>earshot-setup.exe (+.sha256)")]
    GH -->|"GET releases/latest"| U["earshot update / auto-update<br/>on users' machines"]
```

---

## `ci.yml`, line by line

```yaml
name: CI

on:
  push:
    branches: [main]
    paths-ignore: ['**.md', 'LICENSE']
  pull_request:
    branches: [main]
  workflow_dispatch:
```

**Triggers.**

- `push` to `main`, **except** when every changed file matches `**.md` or `LICENSE`. A commit that only edits
  the README, the user guides or this wiki does not run CI, and therefore (see below) is **not released**.
  Documentation does not need a new version of the program.
- `pull_request` targeting `main`: every PR is checked. No `paths-ignore` here, so a docs-only PR still runs CI.
- `workflow_dispatch`: a "Run workflow" button in the Actions tab, for re-running by hand.

```yaml
concurrency:
  group: ci-${{ github.ref }}
  cancel-in-progress: true
```

**Concurrency.** Runs with the same `group` cannot run at the same time. The group is per ref
(`refs/heads/main`, `refs/pull/12/merge`...). With `cancel-in-progress: true`, a new push **cancels** the CI run
still going for the previous push on the same branch. On `main`, a cancelled run concludes as `cancelled`, not
`success`, so it is never released; the newer run includes its changes anyway.

```yaml
permissions:
  contents: read
```

**Permissions.** The automatic `GITHUB_TOKEN` of this workflow can only read the repository. CI never needs to
write; a compromised build step (a malicious package, for example) cannot push code or tags with it.

```yaml
jobs:
  build:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v5

      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 11.0.x
```

One job on a GitHub-hosted **Windows** runner (Earshot is Windows-only; the WPF and WASAPI code needs it).
`checkout@v5` and `setup-dotnet@v5` are the Node 24 versions of these actions (commit `58442cb`, 2026-12-02).
`11.0.x` installs the newest .NET 11 SDK patch.

```yaml
      - name: Restore
        run: dotnet restore Earshot.slnx

      - name: Build
        run: dotnet build Earshot.slnx -c Release --no-restore

      - name: Test
        run: dotnet test Earshot.slnx -c Release --no-build --logger "trx;LogFileName=results.trx"
```

Restore once, build once (warnings are errors), test the already-built binaries (`--no-build`). The `trx`
logger writes a test results file (Visual Studio's XML format) in each test project's `TestResults` folder; the
workflow does not upload it, so it is only useful when debugging a run.

```yaml
      - name: Publish (smoke test)
        run: dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained -o publish

      - name: Publish the app (smoke test)
        run: dotnet publish src/Earshot.App/Earshot.App.csproj -c Release -r win-x64 --self-contained -o publish-app
```

**Publish both executables exactly as a release would** (trimming, single file, ReadyToRun). Tests run on normal,
untrimmed builds; only a real publish can show that trimming removed something or that single-file publishing
fails. The version is the default `0.1.0`.

```yaml
      - name: Run the published executable
        shell: pwsh
        run: |
          ./publish/earshot.exe --version
          ./publish/earshot.exe models list
          if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```

**Smoke test.** A smoke test answers one question: "does it start at all?". `--version` and `models list` load
the configuration, the model catalog, Spectre.Console's tables: enough to catch a trimmed-away type or a
missing native library at startup. `$LASTEXITCODE` is PowerShell's exit code of the last native command; the
explicit check fails the step when `models list` fails.

```yaml
      - name: Build and test the installer
        shell: pwsh
        run: ./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version (./publish/earshot.exe --version).Trim() -Out installer-out/earshot-setup.exe
```

Builds `earshot-setup.exe` from the two published files, with the version the exe reports. On CI
(`$env:CI = 'true'` on GitHub runners) `build.ps1` also **installs it silently into a temp folder, checks the
installed version, the uninstall entry, the PATH and the Start menu shortcut, uninstalls it, and checks that
everything is gone and PATH is exactly as before** ([Installer](03-installer.md#the--test-mode-used-by-ci)). Added
by commit `f53d1c5` (2026-12-04): "CI builds the installer too and checks that it installs, reports the right
version and uninstalls cleanly."

Nothing is uploaded: CI's files are thrown away. Releases are always rebuilt from the tag.

---

## `auto-release.yml`, line by line

```yaml
name: Auto release

# After CI succeeds on main, tag the next patch version and publish it.
on:
  workflow_run:
    workflows: [CI]
    types: [completed]
    branches: [main]
```

**`workflow_run`** fires when *another workflow* finishes. Here: when a run of the workflow named `CI` on branch
`main` completes (with any conclusion). The event carries the finished run's data:
`github.event.workflow_run.conclusion`, `.event`, `.head_sha`. A `workflow_run` workflow always runs the version
of the file on the default branch.

```yaml
permissions:
  contents: write

concurrency:
  group: auto-release
  cancel-in-progress: false
```

`contents: write` lets the job push a tag and lets the release job create the GitHub release. The concurrency
group serializes auto-releases, **without** cancelling a running one: two tags must never be computed at the
same time, or both could pick the same number.

```yaml
jobs:
  tag:
    if: github.event.workflow_run.conclusion == 'success' && github.event.workflow_run.event == 'push'
    runs-on: ubuntu-latest
    outputs:
      tag: ${{ steps.next.outputs.tag }}
```

- Runs only when CI **succeeded** and was triggered by a **push** (not a pull request, not a manual
  `workflow_dispatch` run). Checking `event == 'push'` is what keeps a green pull request from being released.
- `ubuntu-latest`: tagging is plain `git` and `bash`, cheaper and faster on Linux.
- `outputs.tag` exposes the computed tag to the next job (empty when no tag was made).

```yaml
    steps:
      - uses: actions/checkout@v5
        with:
          fetch-depth: 0
```

`fetch-depth: 0` fetches the **full history and all tags**; the default shallow clone has no tags, and the
script needs them to find the latest version.

### The tag computation script

```bash
git fetch --tags --force
if [ "$(git rev-parse origin/main)" != "$SHA" ]; then
  echo "A newer commit is on main; it will be released by its own run."; exit 0
fi
if git tag --points-at "$SHA" | grep -q '^v'; then
  echo "Commit already tagged."; exit 0
fi
latest="$(git tag -l 'v*' --sort=-v:refname | grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$' | head -n 1)"
if [ -z "$latest" ]; then
  tag="v0.1.0"
else
  IFS=. read -r major minor patch <<< "${latest#v}"
  tag="v${major}.${minor}.$((patch + 1))"
fi
git tag "$tag" "$SHA"
git push origin "$tag"
echo "tag=$tag" >> "$GITHUB_OUTPUT"
```

`SHA` is `github.event.workflow_run.head_sha`, the commit CI tested.

| Line | What it does | Why |
|---|---|---|
| `git fetch --tags --force` | Gets every tag from the remote, overwriting local ones | Tags pushed by earlier runs or by hand must be seen |
| `rev-parse origin/main != $SHA` → exit 0 | If `main` has moved past the tested commit, do nothing | The newer commit has (or will have) its own CI run and release; releasing the older one now would publish a version that is immediately outdated, and two runs could race for the same number |
| `tag --points-at $SHA \| grep '^v'` → exit 0 | If the commit already has a `v` tag, do nothing | Re-running CI on a released commit must not create a second version of the same code |
| `git tag -l 'v*' --sort=-v:refname` | Lists `v` tags sorted by **version** (descending), not alphabetically | Alphabetically `v0.1.9` > `v0.1.35`; version sort gets it right |
| `grep -E '^v[0-9]+\.[0-9]+\.[0-9]+$'` | Keeps only plain `vMAJOR.MINOR.PATCH` | A pre-release like `v0.2.0-rc.1` must not be the base for the next patch |
| `head -n 1` | The highest | |
| `tag="v0.1.0"` | First release ever | |
| `IFS=. read -r major minor patch <<< "${latest#v}"` | `${latest#v}` strips the `v`; `IFS=.` splits `0.1.35` into three variables | Bash string handling without external tools |
| `tag="v${major}.${minor}.$((patch + 1))"` | `v0.1.36` | Auto-release only ever bumps the **patch** number. A minor or major bump is done by pushing a tag by hand (`git tag v0.2.0 && git push origin v0.2.0`); the next automatic one then becomes `v0.2.1` |
| `git tag "$tag" "$SHA"; git push origin "$tag"` | Creates and pushes a lightweight tag on the tested commit | |
| `echo "tag=$tag" >> "$GITHUB_OUTPUT"` | Sets the step output `tag` | Read by `outputs.tag` above |

> 💡 **Worked example.** Tags `v0.1.9`, `v0.1.34`, `v0.1.35`, `v0.2.0-rc.1` exist. Version sort descending:
> `v0.2.0-rc.1`, `v0.1.35`, `v0.1.34`, `v0.1.9`. The regex removes the rc. `latest = v0.1.35` → `tag = v0.1.36`.
> *(Tag list illustrative; `v0.1.35` was the latest tag when this wiki was written; `f83b4a4` was then released as `v0.1.36`.)*

### Calling the release workflow

```yaml
  release:
    needs: tag
    if: needs.tag.outputs.tag != ''
    uses: ./.github/workflows/release.yml
    with:
      tag: ${{ needs.tag.outputs.tag }}
    secrets: inherit # the code signing token (see release.yml)
    permissions:
      contents: write
      id-token: write
      attestations: write
```

- `needs: tag` and the `if`: only when the first job really created a tag.
- **`uses: ./.github/workflows/release.yml`** is a **reusable workflow call** (`workflow_call`): the release
  workflow runs as a job of this workflow, with `tag` as input.
- `secrets: inherit` passes the repository secrets (here, `SIGNPATH_API_TOKEN`) to the called workflow, which
  otherwise would not see them (commit `022c4a9`: "the SIGNPATH_API_TOKEN secret, now passed on by the
  automatic release"). Repository *variables* (`vars.*`) are visible to called workflows without this.
- `permissions`: a called workflow cannot have more permissions than the job that calls it, so the ones `release.yml`
  needs are repeated here (`id-token` and `attestations` are for the build provenance).

### Why call it, instead of letting the pushed tag trigger it?

`release.yml` also triggers on `push: tags: ['v*']`. But the tag above is pushed with the workflow's
`GITHUB_TOKEN`, and **GitHub does not start new workflow runs for events caused by `GITHUB_TOKEN`** (except
`workflow_dispatch` and `repository_dispatch`), precisely to prevent workflows from triggering each other in
loops. So the pushed tag starts nothing; the explicit `workflow_call` is what runs the release. A tag pushed by
a **person** does trigger `release.yml` through `push: tags`.

```mermaid
sequenceDiagram
    participant Dev as Developer
    participant GH as GitHub
    participant CI as ci.yml
    participant AR as auto-release.yml
    participant RL as release.yml
    Dev->>GH: git push (main)
    GH->>CI: push event
    CI-->>GH: completed, success
    GH->>AR: workflow_run event (head_sha)
    AR->>AR: tag job: v0.1.36 on head_sha
    AR->>GH: git push origin v0.1.36 (GITHUB_TOKEN: triggers nothing)
    AR->>RL: workflow_call(tag=v0.1.36), secrets inherited
    RL->>GH: gh release create v0.1.36 + 6 files
```

---

## `release.yml`, line by line

### Triggers and job settings

```yaml
on:
  push:
    tags: ['v*']
  workflow_dispatch:
    inputs:
      tag:
        description: 'Tag to release (e.g. v0.2.0). Created on the current commit if it does not exist.'
        required: true
  workflow_call:
    inputs:
      tag:
        required: true
        type: string

permissions:
  contents: write
  id-token: write # with attestations: the build provenance of the release files
  attestations: write
```

Three ways in: a tag pushed by a person, the "Run workflow" button with a tag name (also used to **re-run** a
failed release: an existing release is updated, see the last step), or a call from `auto-release.yml`.

```yaml
# Code signing (SignPath Foundation, see "Code signing policy" in the README) runs only once the repository has
# the variable SIGNPATH_ORGANIZATION_ID and the secret SIGNPATH_API_TOKEN; until then releases are unsigned.
# Each signing request waits for an approver in SignPath (one per release), so the release waits too.
jobs:
  release:
    runs-on: windows-latest
    env:
      TAG: ${{ inputs.tag || github.ref_name }}
      SIGN: ${{ vars.SIGNPATH_ORGANIZATION_ID != '' }}
```

- `TAG`: the input when there is one (dispatch or call), otherwise the pushed ref's short name (`v0.2.0` for a
  tag push). `||` in a GitHub expression returns the first truthy value.
- `SIGN`: the expression evaluates to `true` or `false`; as an environment variable it becomes the string
  `'true'` / `'false'`, compared later with `if: env.SIGN == 'true'`. **Signing is switched on by configuration,
  not by editing the workflow**: as soon as the repository variable `SIGNPATH_ORGANIZATION_ID` exists, every
  signing step runs.

### Version resolution

```yaml
      - uses: actions/checkout@v5
        with:
          fetch-depth: 0

      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 11.0.x

      - name: Resolve version
        id: version
        shell: bash
        run: |
          if [[ ! "$TAG" =~ ^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
            echo "Invalid tag '$TAG' (expected vMAJOR.MINOR.PATCH)"; exit 1
          fi
          echo "version=${TAG#v}" >> "$GITHUB_OUTPUT"
          if [[ "$TAG" == *-* ]]; then echo "prerelease=--prerelease" >> "$GITHUB_OUTPUT"; fi
```

- The regex accepts `v1.2.3` and `v1.2.3-rc.1` (a [SemVer](../08-concepts/semantic-versioning.md) pre-release
  suffix) and rejects anything else (`v1.2`, `release-5`...). A wrong tag stops the release at once.
- `version` = the tag without `v` (`0.1.36`), used for `-p:Version`.
- A tag with `-` becomes a GitHub **pre-release** (`--prerelease` flag), which `releases/latest` ignores, so
  installed Earshots do not update to it unless `Updates.IncludePrereleases` is on.

```yaml
      - name: Create tag (manual runs)
        if: github.event_name == 'workflow_dispatch'
        shell: bash
        run: |
          if ! git rev-parse -q --verify "refs/tags/$TAG" >/dev/null; then
            git tag "$TAG" "$GITHUB_SHA"
            git push origin "$TAG"
          fi
```

Only for a manual run: if the tag does not exist yet, create it on the commit the run was started from (the
branch chosen in the "Run workflow" form) and push it. (Pushed with `GITHUB_TOKEN`, so it does not trigger the
`push: tags` path a second time.)

### Test and publish with the version injected

```yaml
      - name: Test
        run: dotnet test Earshot.slnx -c Release

      - name: Publish single-file executable
        run: >
          dotnet publish src/Earshot.Cli/Earshot.Cli.csproj -c Release -r win-x64 --self-contained
          -p:Version=${{ steps.version.outputs.version }} -o publish

      - name: Publish the app
        run: >
          dotnet publish src/Earshot.App/Earshot.App.csproj -c Release -r win-x64 --self-contained
          -p:Version=${{ steps.version.outputs.version }} -o publish-app
```

The tests run again: a manual tag may point at a commit CI never saw. `-p:Version=0.1.36` overrides the
`<Version>0.1.0</Version>` of `Directory.Build.props`. The SDK derives from it `AssemblyVersion`,
`FileVersion` and `InformationalVersion`; [`AppInfo.Version`](../../../../src/Earshot.Core/AppInfo.cs) reads the
informational version, which is exactly `0.1.36` because `IncludeSourceRevisionInInformationalVersion=false`.
(`>` in YAML folds the two lines into one command.)

### Signing the executables (only when configured)

```yaml
      # The executables are signed before the installer is built, so the installer holds the signed ones.
      - name: Collect the executables to sign
        if: env.SIGN == 'true'
        shell: pwsh
        run: |
          New-Item -ItemType Directory -Force to-sign | Out-Null
          Copy-Item publish/earshot.exe, publish-app/earshot-app.exe to-sign/

      - name: Upload the executables to sign
        id: unsigned-exes
        if: env.SIGN == 'true'
        uses: actions/upload-artifact@v4
        with:
          name: unsigned-executables
          path: to-sign/
          if-no-files-found: error

      - name: Sign the executables
        if: env.SIGN == 'true'
        uses: signpath/github-action-submit-signing-request@v1
        with:
          api-token: ${{ secrets.SIGNPATH_API_TOKEN }}
          organization-id: ${{ vars.SIGNPATH_ORGANIZATION_ID }}
          project-slug: ${{ vars.SIGNPATH_PROJECT_SLUG || 'earshot' }}
          signing-policy-slug: ${{ vars.SIGNPATH_POLICY_SLUG || 'release-signing' }}
          artifact-configuration-slug: executables
          github-artifact-id: ${{ steps.unsigned-exes.outputs.artifact-id }}
          wait-for-completion: true
          wait-for-completion-timeout-in-seconds: 86400
          output-artifact-directory: signed

      - name: Use the signed executables
        if: env.SIGN == 'true'
        shell: pwsh
        run: |
          foreach ($file in 'signed/earshot.exe', 'signed/earshot-app.exe') {
            $signature = Get-AuthenticodeSignature $file
            if ($signature.Status -ne 'Valid') { throw "$file is not signed ($($signature.Status))" }
          }
          Copy-Item signed/earshot.exe publish/earshot.exe -Force
          Copy-Item signed/earshot-app.exe publish-app/earshot-app.exe -Force
```

How [code signing](../08-concepts/code-signing.md) through **SignPath** works here:

1. The two exes are put in a folder and uploaded as a **workflow artifact** named `unsigned-executables` (a zip
   stored by GitHub for this run). The step's output `artifact-id` identifies it.
2. The SignPath action submits a **signing request**: "sign artifact `<id>` of this run, using the artifact
   configuration `executables` of project `earshot`, under the policy `release-signing`". SignPath downloads
   the artifact from GitHub itself, which lets it verify that the files really come from this repository's
   workflow (GitHub Actions is registered as the project's *trusted build system*).
3. The policy needs **manual approval**: a person approves the request in SignPath. `wait-for-completion` makes
   the step wait (up to `86400` s = 24 h) and then download the signed files into `signed/`.
4. `Get-AuthenticodeSignature` checks each file: `Valid` means signed, untampered, and chaining to a trusted
   root. Anything else fails the release. Only then do the signed files replace the unsigned ones.

The artifact configuration tells SignPath what is inside the zip and what to do with each file
([`.signpath/artifact-configurations/executables.xml`](../../../../.signpath/artifact-configurations/executables.xml)):

```xml
<artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
  <zip-file>
    <pe-file path="earshot.exe" product-name="Earshot">
      <authenticode-sign />
    </pe-file>
    <pe-file path="earshot-app.exe" product-name="Earshot">
      <authenticode-sign />
    </pe-file>
  </zip-file>
</artifact-configuration>
```

`pe-file` = a Windows executable (Portable Executable format); `product-name="Earshot"` is a restriction on the
file's metadata: SignPath only signs it if its version resource names the product `Earshot` (set by
`<Product>Earshot</Product>` in `Directory.Build.props`). `.signpath/README.md` also asks for the product
version to be enforced in SignPath's editor ("every file of a build reports the release's version");
`authenticode-sign` = sign it with Microsoft's Authenticode format. A file the zip does not declare, or a
declared one that is missing, makes SignPath reject the request. The `installer.xml` configuration is the same
with `earshot-setup.exe`.

`vars.SIGNPATH_PROJECT_SLUG || 'earshot'` and `vars.SIGNPATH_POLICY_SLUG || 'release-signing'`: defaults that
optional repository variables can override. [`.signpath/README.md`](../../../../.signpath/README.md) lists the
one-time setup (create the project, paste the two XML files, set the secret and variable, edit the README's
signing status).

> ⚠️ **Watch out.** At the time of this commit the signing is **not active** (README, *Code signing policy*:
> the SignPath Foundation asks for more public visibility first); every `if: env.SIGN == 'true'` step is skipped and releases are unsigned.

### Packaging and the `.sha256` files

```yaml
      - name: Package
        shell: pwsh
        run: |
          New-Item -ItemType Directory -Force artifacts | Out-Null
          Copy-Item publish/earshot.exe artifacts/earshot-win-x64.exe
          $hash = (Get-FileHash artifacts/earshot-win-x64.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-win-x64.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-win-x64.exe.sha256
          Copy-Item publish-app/earshot-app.exe artifacts/earshot-app-win-x64.exe
          $hash = (Get-FileHash artifacts/earshot-app-win-x64.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-app-win-x64.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-app-win-x64.exe.sha256
          $appVersion = (Get-Item publish-app/earshot-app.exe).VersionInfo.ProductVersion
          if (-not $appVersion.StartsWith('${{ steps.version.outputs.version }}')) { throw "The app reports version '$appVersion'" }
          $reported = (./publish/earshot.exe --version).Trim()
          if ($reported -ne '${{ steps.version.outputs.version }}') { throw "Executable reports version '$reported'" }
```

- **Asset names carry the platform** (`earshot-win-x64.exe`), while the installed files are `earshot.exe` and
  `earshot-app.exe`. The updater downloads by asset name and writes the installed name.
- **The `.sha256` file format** is the one of the Unix `sha256sum` tool: `<64 lowercase hex>  <file name>` (two
  spaces), ASCII, no newline. [`UpdateService.ParseChecksum`](../../../../src/Earshot.Core/Updates/UpdateService.cs)
  takes the first whitespace-separated token and requires 64 hex digits.
- **Version checks on the real files:** the app's `ProductVersion` must start with the version (the file's
  product version may carry more, so `StartsWith`), and `earshot.exe --version` must equal it exactly. This also
  proves the signed files (when signing is on) are the ones just built.

### The installer, signed and hashed last

```yaml
      # The installer is for new users; "earshot update" keeps using earshot-win-x64.exe (and
      # earshot-app-win-x64.exe for the app installed next to it).
      - name: Build and test the installer
        shell: pwsh
        run: |
          ./installer/build.ps1 -Exe publish/earshot.exe -AppExe publish-app/earshot-app.exe -Version '${{ steps.version.outputs.version }}' -Out artifacts/earshot-setup.exe
```

Built from the (possibly signed) executables, so the installer contains signed files; tested like in CI. Then,
when signing is on, the same upload → sign → verify → replace sequence runs for `earshot-setup.exe` with the
`installer` artifact configuration. The uninstaller that NSIS generates (`uninstall.exe`) is written at install
time and is not signed (`.signpath/README.md` says so).

```yaml
      # Hashes last: "earshot update" checks the file it downloads against them.
      - name: Hash the installer
        shell: pwsh
        run: |
          $hash = (Get-FileHash artifacts/earshot-setup.exe -Algorithm SHA256).Hash.ToLowerInvariant()
          "$hash  earshot-setup.exe" | Set-Content -NoNewline -Encoding ascii artifacts/earshot-setup.exe.sha256
```

**Order matters:** signing modifies a file (the signature is embedded in it), which changes its SHA-256. Every
hash is therefore computed **after** the file's last signing. The executables are hashed in *Package*, after
their signing; the installer here, after its own.

### Attesting where the files came from

```yaml
      # Anyone can check that a file came from this workflow: "gh attestation verify" (see the README).
      - name: Attest the build provenance
        uses: actions/attest@v4
        with:
          subject-path: artifacts/*.exe
```

- An **artifact attestation** is a statement signed by GitHub: "the file with this SHA-256 was built by this workflow,
  from this commit". It is kept by GitHub and in a public log, not in the release.
- It runs after the last change to the files (signing, when active), because it is tied to their SHA-256, and before
  the release is created: without attestations there is no release.
- `id-token: write` lets the job prove which workflow it is; `attestations: write` lets it save the result.
- To check a file (the reusable workflow is the signer, so it is named):
  `gh attestation verify earshot-setup.exe --repo altair-sossai/earshot --signer-workflow altair-sossai/earshot/.github/workflows/release.yml`.
- `earshot update` does **not** check it: it compares the SHA-256 only.

### Creating the GitHub release

```yaml
      - name: Create GitHub release
        shell: bash
        env:
          GH_TOKEN: ${{ github.token }}
        run: |
          if gh release view "$TAG" >/dev/null 2>&1; then
            gh release upload "$TAG" artifacts/* --clobber
          else
            gh release create "$TAG" artifacts/* --title "$TAG" --generate-notes --verify-tag ${{ steps.version.outputs.prerelease }}
          fi
```

- `gh` is the GitHub CLI, preinstalled on runners; `GH_TOKEN` authenticates it with the workflow token.
- If the release already exists (a re-run), **re-upload** the six files, replacing those with the same name
  (`--clobber`). Otherwise **create** it with `--title` the tag, `--generate-notes` (GitHub writes the notes
  from the commits and PRs since the previous release), `--verify-tag` (fail if the tag does not exist instead
  of creating one), and `--prerelease` when the tag has a suffix.

The six assets of every release:

| Asset | For |
|---|---|
| `earshot-setup.exe` + `.sha256` | New users (README: "Download `earshot-setup.exe`") |
| `earshot-win-x64.exe` + `.sha256` | `earshot update` and users who prefer no installer |
| `earshot-app-win-x64.exe` + `.sha256` | `earshot update` when the app is installed next to the CLI |

---

## How `earshot update` consumes the release

The other end of this pipeline is [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs)
(full walkthrough in [Updates](../03-modules/core-updates.md)):

```mermaid
sequenceDiagram
    participant E as earshot.exe (installed)
    participant API as api.github.com
    participant DL as github.com (release assets)
    E->>API: GET /repos/altair-sossai/earshot/releases/latest
    API-->>E: tag_name v0.1.36, assets [...]
    E->>E: SelectUpdate: newer than AppInfo.Version? has earshot-win-x64.exe?
    E->>DL: GET earshot-win-x64.exe.sha256 (HTTPS required)
    E->>DL: GET earshot-win-x64.exe (HTTPS, ≤ 512 MB) → earshot.exe.new, SHA-256 while writing
    E->>E: hash == published? else delete and fail
    opt app installed next to it
        E->>DL: same for earshot-app-win-x64.exe → earshot-app.exe.new
    end
    E->>E: rename earshot.exe → .old, .new → earshot.exe (roll back on error)
    E->>E: restart with --after-update <pid>, new process deletes .old
```

The contract between workflow and updater, as code:

```csharp
public const string AssetName = "earshot-win-x64.exe";
public const string ChecksumAssetName = AssetName + ".sha256";
public const string AppAssetName = "earshot-app-win-x64.exe";
public const string AppChecksumAssetName = AppAssetName + ".sha256";
```

- The release is read from `releases/latest` (or the last 15 releases with `IncludePrereleases`), from the
  repository in `Updates.Repository` (default `altair-sossai/earshot`).
- Versions are compared numerically (`AppInfo.TryParseVersion` trims a leading `v` and drops a `-suffix` or
  `+metadata`).
- When the release publishes a `.sha256`, it must be served over HTTPS and be readable, or the update **stops**
  (commit `babb5a0`: "a published checksum that cannot be read, or is not served over HTTPS, stops the update
  instead of skipping the check"). `UpdateServiceTests` covers mismatch, unreadable and non-HTTPS checksums.
- A release **without** a `.sha256` asset is refused too. Every release this workflow creates has one; see the
  [threat model](../06-security-and-privacy/01-threat-model.md) for what a checksum leaves open.

> ⚠️ **Watch out.** Renaming an asset in `release.yml` silently breaks updates for every installed copy (they
> would find no `earshot-win-x64.exe` and report no update). The asset names are a public API.

---

## What if...?

| Situation | What happens |
|---|---|
| A push only changes `.md` files | CI does not run, no release. The change reaches users with the next code release |
| A docs-only commit lands on `main` while CI runs for a code commit | When that CI finishes, `origin/main` is the docs commit, not the tested one: the tag job exits ("A newer commit is on main...") and the docs commit never runs CI. **The code commit is not released until the next code push.** (Recorded in the findings) |
| Two pushes in quick succession | The first CI run is cancelled (`cancel-in-progress`), the second is released with both changes |
| Tests fail on `main` | CI fails, no tag, no release. `main` must be fixed (CONTRIBUTING: "`main` must always be releasable") |
| The tag was pushed but the release job failed | Re-running CI says "Commit already tagged". Use *Actions → Release → Run workflow* with the tag: it rebuilds and creates (or re-uploads to) the release |
| A minor or major version is wanted | Push a tag by hand (`git tag v0.2.0 && git push origin v0.2.0`) or run *Release* with `v0.2.0`; auto-release continues from `v0.2.1` |
| A pre-release is wanted | Tag `v0.2.0-rc.1`: published as a GitHub pre-release, ignored by `releases/latest` |
| Signing is configured but the approver does not approve | The signing step waits (its own timeout is 24 h, but a GitHub-hosted job is limited to 6 h), then the release job fails and nothing is published |
| A signed file comes back invalid | `Get-AuthenticodeSignature` is not `Valid` → `throw`, release fails |
| The published exe reports the wrong version | The *Package* step throws before anything is published |

---

## Self-check

1. Why does a tag pushed by `auto-release.yml` not trigger `release.yml`'s `push: tags` trigger, and how is the release started instead?
   <details><summary>Answer</summary>Events caused by <code>GITHUB_TOKEN</code> do not start new workflow runs (to avoid loops). The auto-release workflow calls <code>release.yml</code> directly as a reusable workflow (<code>workflow_call</code>).</details>
2. What do the two early `exit 0` lines of the tag script protect against?
   <details><summary>Answer</summary>Releasing a commit that is no longer the tip of <code>main</code> (a newer one will be released by its own run, and two runs could pick the same number), and tagging an already-released commit again.</details>
3. Why is `--sort=-v:refname` needed, and why the regex after it?
   <details><summary>Answer</summary>Version sort orders <code>v0.1.35</code> above <code>v0.1.9</code> (alphabetical order would not). The regex drops pre-release tags so they are never the base of the next patch.</details>
4. Why are the `.sha256` files computed after signing?
   <details><summary>Answer</summary>Signing embeds the signature in the file, changing its bytes and therefore its hash. The updater compares the downloaded file with the published hash, so the hash must be of the final, signed file.</details>
5. How does the workflow turn signing on without editing YAML?
   <details><summary>Answer</summary><code>SIGN</code> is <code>vars.SIGNPATH_ORGANIZATION_ID != ''</code>; every signing step has <code>if: env.SIGN == 'true'</code>. Creating the repository variable (and the secret) turns them on.</details>
6. Which checks prove the published files are the right version?
   <details><summary>Answer</summary><code>earshot.exe --version</code> must equal the version, the app's <code>ProductVersion</code> must start with it, and the installer test checks the installed exe's <code>--version</code> and the uninstall entry's <code>DisplayVersion</code>.</details>
7. What would happen to installed copies if `earshot-win-x64.exe` were renamed in the workflow?
   <details><summary>Answer</summary><code>SelectUpdate</code> skips releases without that asset, so they would never see an update.</details>

📚 Going deeper:
[Events that trigger workflows](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows) ·
[`workflow_run`](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows#workflow_run) ·
[Reusable workflows](https://docs.github.com/actions/sharing-automations/reusing-workflows) ·
[`GITHUB_TOKEN` and triggering workflows](https://docs.github.com/actions/security-for-github-actions/security-guides/automatic-token-authentication) ·
[Concurrency](https://docs.github.com/actions/writing-workflows/choosing-what-your-workflow-does/control-the-concurrency-of-workflows-and-jobs) ·
[SignPath GitHub action](https://github.com/signpath/github-action-submit-signing-request) ·
[`gh release create`](https://cli.github.com/manual/gh_release_create)
