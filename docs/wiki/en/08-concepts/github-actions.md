# GitHub Actions

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** GitHub Actions runs scripts you describe in YAML files, on machines GitHub provides,
> whenever something happens in your repository (a push, a pull request, a tag, another workflow finishing).

## The problem it solves

A program has to be built, tested and packaged the same way every time, on a clean machine, and the result has
to be published somewhere users can download it. Done by hand on the developer's PC, each of those steps can be
forgotten, done with the wrong SDK, or done with a local file that is not in the repository.

**Continuous integration (CI)** means: every change is built and tested automatically, on a clean machine, as
soon as it is pushed. **Continuous delivery (CD)** goes further: every change that passes is also packaged and
released. GitHub Actions is GitHub's built-in service for both. Earshot uses it for both, with no human step
between `git push` and a public release.

## Analogy

> 💡 **Analogy.** A workflow is a recipe card pinned to the kitchen wall with a trigger written on top ("when an
> order arrives"). Each time the trigger fires, GitHub hires a cook (a **runner**: a fresh virtual machine),
> gives them a copy of the pantry (the repository), and they follow the card step by step. If one step fails, the
> dish is thrown away and you get a red ✗. The analogy stops at the cook's memory: a runner forgets everything when
> the job ends, so anything to keep (a built file) must be explicitly uploaded.

## How it works

### The vocabulary

| Term | Meaning | Earshot example |
|---|---|---|
| **Workflow** | One YAML file in `.github/workflows/` | `ci.yml`, `auto-release.yml`, `release.yml` |
| **Event / trigger** (`on:`) | What starts a run | `push` to `main`, `pull_request`, `push` of a `v*` tag |
| **Run** | One execution of a workflow | "CI #212" *(number illustrative)* |
| **Job** | A group of steps that runs on **one** runner. Jobs of a workflow run in parallel unless one `needs` another | `tag` then `release` in `auto-release.yml` |
| **Step** | One command (`run:`) or one reusable **action** (`uses:`) | `dotnet test ...`, `actions/checkout@v5` |
| **Action** | A packaged step published in a repository, referenced as `owner/repo@version` | `actions/setup-dotnet@v5`, `signpath/github-action-submit-signing-request@v1` |
| **Runner** | The machine a job runs on. GitHub-hosted runners are fresh VMs (`windows-latest`, `ubuntu-latest`) | Windows for building, Ubuntu for tagging |
| **Expression** `${{ ... }}` | Evaluated by GitHub before the step runs | `${{ inputs.tag \|\| github.ref_name }}` |
| **Contexts** | Data available to expressions: `github`, `env`, `vars`, `secrets`, `steps`, `needs`, `inputs` | `github.event.workflow_run.head_sha` |
| **Secrets** / **variables** | Repository settings: secrets are encrypted and masked in logs; variables are plain | `secrets.SIGNPATH_API_TOKEN`, `vars.SIGNPATH_ORGANIZATION_ID` |
| **Artifact** | A file a run uploads to keep (for later jobs or other services) | `unsigned-executables` |
| **`GITHUB_TOKEN`** | A token GitHub creates for each run, with the permissions the workflow declares | `contents: read` in CI, `contents: write` for releases |

### Anatomy of a workflow (Earshot's `ci.yml`, shortened)

```yaml
name: CI                              # the name other workflows refer to

on:                                   # triggers
  push:
    branches: [main]
    paths-ignore: ['**.md', 'LICENSE'] # a docs-only push does not run CI
  pull_request:
    branches: [main]
  workflow_dispatch:                  # a "Run workflow" button

concurrency:                          # one run per branch at a time
  group: ci-${{ github.ref }}
  cancel-in-progress: true            # a newer push cancels the older run

permissions:
  contents: read                      # what GITHUB_TOKEN may do

jobs:
  build:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v5     # clone the repository
      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 11.0.x
      - name: Test
        run: dotnet test Earshot.slnx -c Release --no-build --logger "trx;LogFileName=results.trx"
      # ...
```

Each step's exit code decides: non-zero fails the step, which fails the job, which fails the run (unless the
step says otherwise).

### Workflows that start workflows

Two mechanisms connect Earshot's three workflows ([CI and release](../05-operations/02-ci-and-release.md)):

```mermaid
flowchart LR
    CI["ci.yml"] -->|"workflow_run: completed"| AR["auto-release.yml"]
    AR -->|"uses: ./.github/workflows/release.yml<br/>(workflow_call)"| RL["release.yml"]
    TAG["a person pushes v0.2.0"] -->|"push: tags v*"| RL
```

- **`workflow_run`**: "run me when workflow X completes". The new run gets the old run's data
  (`conclusion`, `event`, `head_sha`) and must check it: a completed run may have failed.
  `auto-release.yml` requires `conclusion == 'success' && event == 'push'`.
- **`workflow_call`** (a **reusable workflow**): a job can be a whole other workflow, with typed `inputs` and,
  with `secrets: inherit`, the caller's secrets. `auto-release.yml`'s `release` job is `release.yml`.

### The `GITHUB_TOKEN` rule that shapes Earshot's pipeline

Events caused by the run's own `GITHUB_TOKEN` (pushing a commit or a tag) **do not start new workflow runs**,
except `workflow_dispatch` and `repository_dispatch`. This prevents a workflow from triggering itself forever.
So when `auto-release.yml` pushes `v0.1.36` with its token, `release.yml`'s `push: tags` trigger does **not**
fire. That is why it calls `release.yml` explicitly. A tag pushed by a person, with their own credentials, does
fire it.

### Permissions: least privilege

`permissions:` sets what the `GITHUB_TOKEN` can do. CI declares `contents: read`: if a dependency's build script
were malicious, the token it could steal can only read the (public) code. The release workflows need
`contents: write` to push tags and create releases. A called workflow can never get more than its caller job
grants.

### Concurrency

A `concurrency.group` is a name; at most one run (or job) with that name runs at a time.

| Setting | Effect | Earshot |
|---|---|---|
| `cancel-in-progress: true` | A new run cancels the running one | CI: per branch, only the newest push matters |
| `cancel-in-progress: false` | A new run waits for the running one | Auto release: two tag computations must never overlap |

### Hosted-runner limits worth knowing

| Limit | Value | Relevance |
|---|---|---|
| Job execution time on GitHub-hosted runners | 6 hours | `release.yml` waits for a human signing approval; its own timeout is 24 h, but the job would be stopped at 6 h |
| Runner state | Fresh VM each job | `release.yml` rebuilds from the tag instead of reusing CI's files |
| `CI` environment variable | `true` on runners | `installer/build.ps1` runs its install test only when it is set |

📚 Source: [Usage limits](https://docs.github.com/actions/administering-github-actions/usage-limits-billing-and-administration).

## Where it appears in Earshot

| File | What it does with Actions |
|---|---|
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml) | Build, test, publish both exes, smoke-run them, build and test the installer on every push/PR |
| [`.github/workflows/auto-release.yml`](../../../../.github/workflows/auto-release.yml) | `workflow_run` after CI: compute and push the next patch tag; `workflow_call` the release |
| [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Three triggers; version injection; optional SignPath signing; `.sha256`; `gh release create` |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Uses `$env:CI` to decide whether to run the install test |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `ContinuousIntegrationBuild` when `GITHUB_ACTIONS` is `true` (reproducible paths in the binaries) |
| [`.signpath/`](../../../../.signpath) | GitHub Actions is the "trusted build system" SignPath accepts artifacts from |
| `CONTRIBUTING.md` | "Every push to `main` that passes CI is released automatically" |

## 🧪 Try it

Read-only, with the GitHub CLI (`gh`, logged in) from the repository folder:

```powershell
gh workflow list                                   # the three workflows and their state
gh run list --workflow CI --limit 5                # the last CI runs: event, branch, conclusion
gh run list --workflow "Auto release" --limit 5    # which ones produced a tag
gh release view --json tagName,assets --jq '.tagName, .assets[].name'   # what the updater will find
```

Or, without `gh`, look at the expression engine's input: every run page on GitHub has a "Set up job" step that
lists the token permissions it received; compare CI's (`Contents: read`) with Release's (`Contents: write`).

## Going deeper

- 📚 [Understanding GitHub Actions](https://docs.github.com/actions/about-github-actions/understanding-github-actions)
- 📚 [Workflow syntax](https://docs.github.com/actions/writing-workflows/workflow-syntax-for-github-actions)
- 📚 [Events that trigger workflows (`workflow_run`, `workflow_dispatch`)](https://docs.github.com/actions/writing-workflows/choosing-when-your-workflow-runs/events-that-trigger-workflows)
- 📚 [Reusing workflows (`workflow_call`, `secrets: inherit`)](https://docs.github.com/actions/sharing-automations/reusing-workflows)
- 📚 [`GITHUB_TOKEN`: permissions and triggering rules](https://docs.github.com/actions/security-for-github-actions/security-guides/automatic-token-authentication)
- 📚 [Security hardening for GitHub Actions](https://docs.github.com/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions)
- In this wiki: [CI and release](../05-operations/02-ci-and-release.md), [Code signing](code-signing.md),
  [Semantic versioning](semantic-versioning.md).

## Self-check

1. What is the difference between a job and a step?
   <details><summary>Answer</summary>A job runs on one runner (a fresh machine) and contains steps; steps run in order on that machine and share its files. Separate jobs do not share files unless they upload/download artifacts or outputs.</details>
2. Why does `auto-release.yml` check `conclusion == 'success'`?
   <details><summary>Answer</summary><code>workflow_run</code> with <code>types: [completed]</code> fires for every finished run, including failed and cancelled ones.</details>
3. Why does the tag pushed by `auto-release.yml` not start `release.yml`?
   <details><summary>Answer</summary>Events created with <code>GITHUB_TOKEN</code> do not trigger new workflow runs (loop prevention). The workflow calls <code>release.yml</code> directly instead.</details>
4. What does `secrets: inherit` do, and why does Earshot need it?
   <details><summary>Answer</summary>It passes the caller's secrets to a reusable workflow. Without it <code>release.yml</code>, when called, would not see <code>SIGNPATH_API_TOKEN</code>.</details>
5. CI uses `cancel-in-progress: true`, auto-release uses `false`. Why the difference?
   <details><summary>Answer</summary>For CI only the newest push on a branch matters, so older runs can be dropped. For tagging, cancelling a run midway could leave a pushed tag without a release, and parallel runs could compute the same number; runs must wait in line instead.</details>
6. What does `permissions: contents: read` protect against?
   <details><summary>Answer</summary>A compromised step (for example a malicious package's build script) stealing a token that can push code or tags.</details>
