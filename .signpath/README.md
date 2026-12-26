# Code signing with SignPath

Earshot's releases are meant to be signed through the [SignPath Foundation](https://signpath.org) (free for
open source; the README's "Code signing policy" is the public part). The first application was declined on
2026-12-05: the Foundation asks for more public visibility (stars, contributors, articles, discussions) and
invites projects to apply again. Until the steps below are done, the release workflow skips signing and
publishes unsigned files.

## Once the application is approved

1. In SignPath, create the project with the slug `earshot`, linked to this GitHub repository as its trusted
   build system (GitHub Actions).
2. Add two artifact configurations, pasting the files of this folder:
   - `executables`: [artifact-configurations/executables.xml](artifact-configurations/executables.xml)
   - `installer`: [artifact-configurations/installer.xml](artifact-configurations/installer.xml)

   The SignPath Foundation also asks for the product version to be enforced: set it in SignPath's file
   metadata restrictions if their editor offers it for these files (every file of a build reports the
   release's version, e.g. `0.1.30`).
3. Use the signing policy `release-signing` (or set the repository variable `SIGNPATH_POLICY_SLUG`), with
   manual approval: every release waits for an approver.
4. In GitHub, *Settings → Secrets and variables → Actions*:
   - secret `SIGNPATH_API_TOKEN`: an API token of a SignPath user allowed to submit signing requests;
   - variable `SIGNPATH_ORGANIZATION_ID`: the organization id shown in SignPath;
   - optional variables `SIGNPATH_PROJECT_SLUG` and `SIGNPATH_POLICY_SLUG` when the slugs differ.
5. Edit the README's "Code signing policy" (English and Portuguese) and remove the "not signed yet" note.

## How a release is signed

`.github/workflows/release.yml` publishes both executables, sends them to SignPath (`executables`), waits for
the approval and puts the signed files back. It then builds the installer from them and sends it too
(`installer`). The `.sha256` files are computed after signing, because `earshot update` checks the files it
downloads against them. The uninstaller that the installer writes (`uninstall.exe`) is not signed.

Check the inputs of [signpath/github-action-submit-signing-request](https://github.com/signpath/github-action-submit-signing-request)
against its current documentation when setting this up.
