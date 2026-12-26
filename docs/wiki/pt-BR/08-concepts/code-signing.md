# Assinatura de código

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** a assinatura de código anexa a um executável uma assinatura digital, feita com um certificado
> que uma autoridade confiável emitiu para quem publica, para que o Windows saiba **quem** publicou o arquivo e que
> **nenhum byte mudou** desde então.

## O problema que resolve

Quando um usuário baixa o `earshot-setup.exe`, duas perguntas importam:

1. **Isso vem mesmo do projeto Earshot?** Qualquer pessoa pode dar a um arquivo o nome `earshot-setup.exe`.
2. **É exatamente o arquivo que o projeto gerou?** Ele pode ter sido modificado num espelho, por um proxy ou por um
   malware no caminho.

Um [hash](cryptographic-hash.md) (os arquivos `.sha256` de cada release) só responde à pergunta 2 se você confiar
na origem do hash. Uma **assinatura** responde às duas, porque está ligada a uma identidade verificada por um
terceiro. O Windows também a usa para a **reputação**: o SmartScreen mostra "O Windows protegeu o computador...
Editor desconhecido" para um download sem assinatura que ele não viu muitas vezes. O README do Earshot avisa
exatamente sobre isso: "o instalador ainda não tem uma assinatura digital paga".

## Analogia

> 💡 **Analogia.** Um executável assinado é uma carta fechada com um lacre de cera marcado por um anel de sinete. O
> anel (a **chave privada**) fica com o remetente; qualquer pessoa pode comparar o lacre com o desenho conhecido do
> remetente (o **certificado**, abonado por um cartório: a **autoridade certificadora**). Um lacre rompido significa
> que a carta foi aberta (bytes mudaram). A analogia falha na cópia: um lacre de cera pode ser falsificado com
> habilidade, mas uma assinatura digital não pode ser falsificada sem a chave privada, e é por isso que a chave
> fica guardada em hardware e nunca é entregue a ninguém.

## Como funciona

### As peças

| Peça | O que é |
|---|---|
| **Par de chaves** | Uma chave privada (secreta, assina) e uma chave pública (compartilhada, verifica) |
| **Certificado** | Um arquivo que liga a chave pública a um nome ("Earshot", ou o nome de editor do serviço de assinatura), assinado por uma autoridade certificadora (CA) |
| **Cadeia de certificados** | Certificado do editor → CA intermediária → CA raiz. O Windows vem com uma lista de raízes confiáveis |
| **Authenticode** | O formato da Microsoft para assinaturas embutidas em arquivos do Windows (`.exe`, `.dll`, `.msi`) |
| **Carimbo de tempo** (timestamp) | Um servidor de horário confiável contra-assina "esta assinatura existia no instante T", para que a assinatura continue válida depois que o certificado expirar |
| **HSM** | Hardware security module (módulo de segurança de hardware): um dispositivo que guarda a chave privada e assina sem nunca exportá-la. Hoje, certificados de assinatura de código precisam ficar guardados num deles |

### Assinando e verificando

```mermaid
sequenceDiagram
    participant B as Build (release.yml)
    participant S as Serviço de assinatura (SignPath, HSM)
    participant U as Windows do usuário
    B->>S: earshot.exe (sem assinatura)
    S->>S: calcula o hash do arquivo (SHA-256)
    S->>S: assina o hash com a chave privada (no HSM)
    S->>S: aplica o carimbo de tempo
    S-->>B: earshot.exe + assinatura embutida + cadeia de certificados
    B->>U: download
    U->>U: calcula o hash do arquivo de novo (mesmas regras)
    U->>U: confere a assinatura com a chave pública do certificado
    U->>U: confere a cadeia até uma raiz confiável, e o carimbo de tempo
    U-->>U: Válida → nome do editor exibido, senão, aviso
```

O Authenticode calcula o hash do arquivo **excluindo** a área onde fica a própria assinatura (a assinatura está
dentro do arquivo). Então assinar muda os bytes do arquivo e, portanto, o SHA-256 simples dele — e é por isso que
o Earshot calcula os arquivos `.sha256` **depois** de assinar.

### Quem pode assinar: SignPath Foundation

Um certificado de assinatura de código custa dinheiro todo ano e exige verificações de identidade e um HSM. A
**SignPath Foundation** o oferece de graça para projetos de código aberto: ela guarda o certificado e o HSM, e só
assina arquivos que foram gerados pelo **sistema de build confiável** do projeto a partir do repositório público
dele. A primeira resposta, em dezembro de 2026, foi que o Earshot precisa de mais visibilidade pública antes de
receber um certificado (README, *Política de assinatura de código*). O workflow de release está pronto para quando
isso acontecer:

```mermaid
flowchart LR
    P["dotnet publish<br/>earshot.exe, earshot-app.exe"] --> UA["upload-artifact<br/>unsigned-executables"]
    UA --> SR["action da signpath:<br/>pedido de assinatura (executables)"]
    SR --> AP{"uma pessoa aprova<br/>na SignPath"}
    AP --> DL["arquivos assinados baixados<br/>em signed/"]
    DL --> V["Get-AuthenticodeSignature = Valid?"]
    V --> I["gera o instalador com os exes assinados,<br/>assina-o do mesmo jeito"]
    I --> H["calcula o .sha256 por último"]
```

- A **configuração de artefato** (`.signpath/artifact-configurations/*.xml`) descreve o que há dentro do zip
  enviado e o que fazer com cada arquivo:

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

- A **política de assinatura** `release-signing` exige **aprovação manual**: toda release espera por uma pessoa.
- Tudo isso fica condicionado: `SIGN: ${{ vars.SIGNPATH_ORGANIZATION_ID != '' }}`. Enquanto a variável do
  repositório não existir, as releases são publicadas sem assinatura, como hoje (commit `022c4a9`).

Detalhes em [CI e release](../05-operations/02-ci-and-release.md).

### O que a assinatura prova e o que não prova

| Prova | Não prova |
|---|---|
| O arquivo foi assinado por quem detém aquele certificado | Que o código é seguro ou sem bugs |
| Nenhum byte mudou desde a assinatura | Que o build de quem assinou não foi comprometido |
| (Com a SignPath) ele veio do CI do projeto, a partir do repositório dele | Que a máquina do usuário a verifica na hora de atualizar: o atualizador do Earshot confere o SHA-256, não a assinatura |

Mesmo sem certificado, cada release tem um **atestado de artefato**: o registro, assinado pelo GitHub, do workflow e do
commit que geraram cada arquivo (veja [CI e release](../05-operations/02-ci-and-release.md)). O SmartScreen o ignora,
mas qualquer pessoa pode conferi-lo com `gh attestation verify`.

## Onde aparece no Earshot

| Lugar | O que faz com a assinatura |
|---|---|
| [`release.yml`](../../../../.github/workflows/release.yml) | Passos condicionados da SignPath para os executáveis e o instalador; `Get-AuthenticodeSignature` precisa ser `Valid` |
| [`.signpath/README.md`](../../../../.signpath/README.md) | Configuração feita uma única vez: projeto `earshot`, configurações `executables` e `installer`, política `release-signing`, secret e variável |
| [`.signpath/artifact-configurations/`](../../../../.signpath/artifact-configurations) | O que assinar em cada artefato |
| [`Directory.Build.props`](../../../../Directory.Build.props) | `<Product>Earshot</Product>`: o nome de produto que as configurações exigem |
| [`installer/earshot.nsi`](../../../../installer/earshot.nsi) | `VIAddVersionKey "ProductName"`: o nome de produto do instalador. O `uninstall.exe` gerado não é assinado |
| README, *Política de assinatura de código* | Declaração pública: o que é assinado, papéis, aprovação, privacidade |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Verifica só o SHA-256 (sem conferir assinatura) — veja o [modelo de ameaças](../06-security-and-privacy/01-threat-model.md) |

## 🧪 Experimente

Só leitura, no PowerShell, em qualquer arquivo do Windows:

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

O Explorador de Arquivos mostra o mesmo em *Propriedades → Assinaturas Digitais* (a aba não aparece em arquivos
sem assinatura).

## Para ir mais fundo

- 📚 [Introdução à assinatura de código (Microsoft Learn)](https://learn.microsoft.com/windows/win32/seccrypto/cryptography-tools)
- 📚 [`Get-AuthenticodeSignature`](https://learn.microsoft.com/powershell/module/microsoft.powershell.security/get-authenticodesignature)
- 📚 [SmartScreen e reputação](https://learn.microsoft.com/windows/security/operating-system-security/virus-and-threat-protection/microsoft-defender-smartscreen/)
- 📚 [SignPath Foundation](https://signpath.org) · [Action da SignPath para GitHub](https://github.com/signpath/github-action-submit-signing-request)
- Nesta wiki: [Hash criptográfico](cryptographic-hash.md), [GitHub Actions](github-actions.md),
  [CI e release](../05-operations/02-ci-and-release.md).

## Autoavaliação

1. O que uma assinatura oferece que um SHA-256 publicado sozinho não oferece?
   <details><summary>Resposta</summary>Uma identidade conferida por um terceiro. Um hash só prova que o arquivo corresponde ao hash, e um atacante que consegue mudar o arquivo na release geralmente também consegue mudar o hash ao lado dele.</details>
2. Por que os arquivos `.sha256` precisam ser calculados depois da assinatura?
   <details><summary>Resposta</summary>A assinatura fica embutida no arquivo, então assinar muda os bytes dele e o seu SHA-256. O atualizador compara o arquivo baixado (assinado) com o hash publicado.</details>
3. Por que um carimbo de tempo faz parte de uma boa assinatura?
   <details><summary>Resposta</summary>Ele prova que a assinatura foi feita enquanto o certificado era válido, para que o arquivo continue válido depois que o certificado expirar.</details>
4. O que liga a assinatura no workflow de release do Earshot?
   <details><summary>Resposta</summary>A variável de repositório <code>SIGNPATH_ORGANIZATION_ID</code> (mais o secret <code>SIGNPATH_API_TOKEN</code>); todo passo de assinatura tem <code>if: env.SIGN == 'true'</code>.</details>
5. Por que a release assina os executáveis antes de gerar o instalador?
   <details><summary>Resposta</summary>Para que o instalador contenha os executáveis assinados; assinar só o instalador deixaria os arquivos instalados sem assinatura.</details>
6. Com a assinatura ativa, qual arquivo de uma instalação continua sem assinatura?
   <details><summary>Resposta</summary>O <code>uninstall.exe</code>, que o NSIS escreve na hora da instalação, na máquina do usuário.</details>
