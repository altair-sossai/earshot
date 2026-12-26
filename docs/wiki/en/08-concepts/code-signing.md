# Code signing

[← Concepts](README.md) · [Home](../README.md)

> Checked against the code on 2026-12-05 (commit `f83b4a4`, released as `v0.1.36`).

> **In one sentence:** code signing attaches to an executable a digital signature, made with a certificate a
> trusted authority issued to the publisher, so Windows can tell **who** published the file and that **no byte
> has changed** since.

## The problem it solves

When a user downloads `earshot-setup.exe`, two questions matter:

1. **Is this really from the Earshot project?** Anyone can name a file `earshot-setup.exe`.
2. **Is it exactly the file the project built?** It could have been modified on a mirror, by a proxy, or by
   malware on the way.

A [hash](cryptographic-hash.md) (the `.sha256` files of each release) answers question 2 only if you trust where
the hash came from. A **signature** answers both, because it is tied to an identity verified by a third party.
Windows also uses it for **reputation**: SmartScreen shows "Windows protected your PC... Unknown publisher" for
an unsigned download it has not seen often. Earshot's README warns about exactly this: "the installer has no paid
digital signature yet".

## Analogy

> 💡 **Analogy.** A signed executable is a sealed letter with a wax seal pressed by a signet ring. The ring (the
> **private key**) stays with the sender; anyone can compare the seal with the sender's known pattern (the
> **certificate**, vouched for by a notary: the **certificate authority**). A broken seal means the letter was
> opened (bytes changed). The analogy stops at copying: a wax seal can be forged with skill, a digital signature
> cannot be forged without the private key, which is why the key is kept in hardware and never handed out.

## How it works

### The pieces

| Piece | What it is |
|---|---|
| **Key pair** | A private key (secret, signs) and a public key (shared, verifies) |
| **Certificate** | A file binding the public key to a name ("Earshot", or the signing service's publisher name), signed by a certificate authority (CA) |
| **Certificate chain** | Publisher certificate → intermediate CA → root CA. Windows ships a list of trusted roots |
| **Authenticode** | Microsoft's format for signatures embedded in Windows files (`.exe`, `.dll`, `.msi`) |
| **Timestamp** | A trusted time server countersigns "this signature existed at time T", so the signature stays valid after the certificate expires |
| **HSM** | Hardware security module: a device that holds the private key and signs without ever exporting it. Code-signing certificates today must be kept in one |

### Signing and verifying

```mermaid
sequenceDiagram
    participant B as Build (release.yml)
    participant S as Signing service (SignPath, HSM)
    participant U as User's Windows
    B->>S: earshot.exe (unsigned)
    S->>S: hash the file (SHA-256)
    S->>S: sign the hash with the private key (in the HSM)
    S->>S: timestamp it
    S-->>B: earshot.exe + embedded signature + certificate chain
    B->>U: download
    U->>U: hash the file again (same rules)
    U->>U: check the signature with the certificate's public key
    U->>U: check the chain up to a trusted root, and the timestamp
    U-->>U: Valid → publisher name shown, else warning
```

Authenticode hashes the file **excluding** the area where the signature itself goes (the signature is inside the
file). So signing changes the file's bytes, and therefore its plain SHA-256 — which is why Earshot computes its
`.sha256` files **after** signing.

### Who can sign: SignPath Foundation

A code-signing certificate costs money every year and needs identity checks and an HSM. The **SignPath
Foundation** offers it free to open-source projects: it holds the certificate and the HSM, and signs only files
that were built by the project's **trusted build system** from its public repository. Its first
answer, in December 2026, was that Earshot needs more public visibility before it can get a certificate (README,
*Code signing policy*). The release workflow is ready for when it does:

```mermaid
flowchart LR
    P["dotnet publish<br/>earshot.exe, earshot-app.exe"] --> UA["upload-artifact<br/>unsigned-executables"]
    UA --> SR["signpath action:<br/>signing request (executables)"]
    SR --> AP{"a person approves<br/>in SignPath"}
    AP --> DL["signed files downloaded<br/>into signed/"]
    DL --> V["Get-AuthenticodeSignature = Valid?"]
    V --> I["build installer from signed exes,<br/>sign it the same way"]
    I --> H["compute .sha256 last"]
```

- The **artifact configuration** (`.signpath/artifact-configurations/*.xml`) describes what is inside the
  uploaded zip and what to do with each file:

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

- The **signing policy** `release-signing` requires **manual approval**: every release waits for a person.
- The whole thing is gated: `SIGN: ${{ vars.SIGNPATH_ORGANIZATION_ID != '' }}`. Until the repository variable
  exists, releases are published unsigned, as today (commit `022c4a9`).

Details in [CI and release](../05-operations/02-ci-and-release.md).

### What signing does and does not prove

| Proves | Does not prove |
|---|---|
| The file was signed by the holder of that certificate | That the code is safe or bug-free |
| No byte changed since signing | That the signer's build was not compromised |
| (With SignPath) it came from the project's CI, from its repository | That the user's machine verifies it at update time: Earshot's updater checks the SHA-256, not the signature |

Without a certificate, each release still has an **artifact attestation**: GitHub's signed record of the workflow and
commit that built each file (see [CI and release](../05-operations/02-ci-and-release.md)). SmartScreen ignores it, but
anyone can check it with `gh attestation verify`.

## Where it appears in Earshot

| Place | What it does with signing |
|---|---|
| [`release.yml`](../../../../.github/workflows/release.yml) | Gated SignPath steps for the executables and the installer; `Get-AuthenticodeSignature` must be `Valid` |
| [`.signpath/README.md`](../../../../.signpath/README.md) | One-time setup: project `earshot`, configurations `executables` and `installer`, policy `release-signing`, secret and variable |
| [`.signpath/artifact-configurations/`](../../../../.signpath/artifact-configurations) | What to sign in each artifact |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `<Product>Earshot</Product>`: the product name the configurations require |
| [`installer/earshot.nsi`](../../../../installer/earshot.nsi) | `VIAddVersionKey "ProductName"`: the installer's product name. The generated `uninstall.exe` is not signed |
| README *Code signing policy* | Public statement: what is signed, roles, approval, privacy |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Verifies SHA-256 only (no signature check) — see the [threat model](../06-security-and-privacy/01-threat-model.md) |

## 🧪 Try it

Read-only, in PowerShell, on any Windows file:

```powershell
# A Microsoft-signed file
Get-AuthenticodeSignature "$env:SystemRoot\System32\notepad.exe" |
  Format-List Status, StatusMessage, SignatureType, @{n='Signer';e={$_.SignerCertificate.Subject}}, @{n='Timestamp';e={$_.TimeStamperCertificate.Subject}}

# Your installed Earshot (today: Status = NotSigned)
$exe = (Get-Command earshot -ErrorAction SilentlyContinue).Source
if ($exe) { Get-AuthenticodeSignature $exe | Format-List Status, StatusMessage }

# The plain hash, as in the .sha256 files
if ($exe) { (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant() }
```

Explorer shows the same in *Properties → Digital Signatures* (the tab is missing on unsigned files).

## Going deeper

- 📚 [Introduction to code signing (Microsoft Learn)](https://learn.microsoft.com/windows/win32/seccrypto/cryptography-tools)
- 📚 [`Get-AuthenticodeSignature`](https://learn.microsoft.com/powershell/module/microsoft.powershell.security/get-authenticodesignature)
- 📚 [SmartScreen and reputation](https://learn.microsoft.com/windows/security/operating-system-security/virus-and-threat-protection/microsoft-defender-smartscreen/)
- 📚 [SignPath Foundation](https://signpath.org) · [SignPath GitHub action](https://github.com/signpath/github-action-submit-signing-request)
- In this wiki: [Cryptographic hash](cryptographic-hash.md), [GitHub Actions](github-actions.md),
  [CI and release](../05-operations/02-ci-and-release.md).

## Self-check

1. What does a signature give that a published SHA-256 alone does not?
   <details><summary>Answer</summary>An identity checked by a third party. A hash only proves the file matches the hash, and an attacker who can change the file on the release can usually change the hash next to it too.</details>
2. Why must the `.sha256` files be computed after signing?
   <details><summary>Answer</summary>The signature is embedded in the file, so signing changes its bytes and its SHA-256. The updater compares the downloaded (signed) file with the published hash.</details>
3. Why is a timestamp part of a good signature?
   <details><summary>Answer</summary>It proves the signature was made while the certificate was valid, so the file stays valid after the certificate expires.</details>
4. What turns signing on in Earshot's release workflow?
   <details><summary>Answer</summary>The repository variable <code>SIGNPATH_ORGANIZATION_ID</code> (plus the secret <code>SIGNPATH_API_TOKEN</code>); every signing step has <code>if: env.SIGN == 'true'</code>.</details>
5. Why does the release sign the executables before building the installer?
   <details><summary>Answer</summary>So the installer contains the signed executables; signing only the installer would leave the installed files unsigned.</details>
6. After signing is active, which file of an installation is still unsigned?
   <details><summary>Answer</summary><code>uninstall.exe</code>, which NSIS writes at install time on the user's machine.</details>
