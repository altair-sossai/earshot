# Security policy

## Supported versions

Only the [latest release](https://github.com/altair-sossai/earshot/releases/latest) receives fixes. To
update, click *Check for updates* in the app or run `earshot update`; with `Updates.AutoInstall` on (it is off by
default), Earshot updates itself.

## Reporting a vulnerability

Please **do not open a public issue**. Report it privately through GitHub:
[Security → Report a vulnerability](https://github.com/altair-sossai/earshot/security/advisories/new).

Include the affected version, the steps to reproduce and the impact you expect. You will get an answer as
soon as possible; once a fix is released, the advisory is published with credit to you (unless you prefer
otherwise).

## Scope

Earshot records and transcribes conversations, so issues like these are especially relevant:

- recordings, transcripts or screenshots being written somewhere unexpected, readable by other users, or
  not deleted by retention;
- any network access other than model downloads (Hugging Face, GitHub) and update checks (GitHub);
- the self-update accepting a file that does not match the release's SHA-256;
- transcript text or other meeting content appearing in logs or in the status file.
