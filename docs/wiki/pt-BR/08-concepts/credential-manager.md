# Gerenciador de Credenciais

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o Gerenciador de Credenciais do Windows (Credential Manager) é um cofre por usuário, embutido
> no Windows, onde um programa pode guardar um segredo (uma senha, um token, uma chave de API) sob um nome,
> criptografado pelo Windows com o logon do usuário, e lê-lo de volta depois — para que o programa nunca precise
> manter o segredo nos próprios arquivos.

## O problema que resolve

O Earshot pode enviar reuniões para um provedor de IA (Anthropic, OpenAI, Google). Para isso, ele precisa da
**chave de API** do usuário: uma string como `sk-…` que permite a qualquer pessoa que a tenha gastar o dinheiro do
usuário naquele provedor. O Earshot precisa guardá-la de uma execução para outra. Onde?

| Opção | Problema |
|---|---|
| No `config.json` | Texto puro. Copiado junto com backups, sincronizado com pastas na nuvem, colado em relatos de bug, legível por qualquer coisa que leia o arquivo. |
| Numa variável de ambiente | Herdada por todo processo filho; visível em muitas ferramentas; fácil de vazar para os logs. |
| Criptografada pelo Earshot com uma chave própria | Onde o Earshot guarda *essa* chave? O mesmo problema, um nível abaixo. |
| **Gerenciador de Credenciais do Windows** | Criptografada pelo Windows com uma chave derivada do logon do usuário; guardada fora dos arquivos do app; não vai para outros computadores se for pedido assim; o usuário pode ver e apagar as entradas no Painel de Controle. |

O comentário da classe `ApiKeyVault` o chama de "what Windows recommends for desktop apps" (o que o Windows
recomenda para apps de desktop).

## Analogia

> 💡 **Analogia.** Os cofres da recepção de um hotel. Você entrega ao recepcionista um envelope com uma etiqueta
> ("Earshot/openai"); o recepcionista o tranca num cofre que só abre com a chave do seu quarto (o seu logon no
> Windows). Mais tarde você pede "Earshot/openai" e o recebe de volta. Outros hóspedes (outros usuários do Windows)
> não conseguem abrir o seu cofre, e o cofre não viaja com você para outro hotel (outro computador).
>
> Onde a analogia falha: qualquer um que já esteja **no seu quarto com a sua chave** — um programa rodando como
> você — também pode pedir o seu envelope ao recepcionista. O cofre protege contra outras pessoas e outros
> computadores, não contra um malware rodando como você.

## Como funciona

### Credenciais, targets e blobs

Uma **credencial** é um registro com, entre outros, estes campos:

| Campo | Significado | Valor no Earshot |
|---|---|---|
| `Type` | `CRED_TYPE_GENERIC` (1) para segredos de apps; os outros tipos são para logons do Windows em servidores/domínios | `1` |
| `TargetName` | O nome único pelo qual você a procura | `Earshot/openai` |
| `CredentialBlob`, `CredentialBlobSize` | O segredo em si, como bytes (até 2.560 bytes para credenciais genéricas) | Os bytes UTF-8 da chave (no máximo 512 caracteres) |
| `Persist` | Quanto tempo ela vive e onde: só na sessão, na máquina local ou corporativa (acompanha um perfil móvel) | `CRED_PERSIST_LOCAL_MACHINE` (2): "this computer only: never roams" (só este computador: nunca acompanha o perfil) |
| `UserName` | Texto livre para credenciais genéricas | o ID do provedor |
| `Comment` | Texto livre | `Earshot: API key used to write meeting details` |

O Windows guarda o blob **criptografado com a DPAPI** (a Data Protection API), cuja chave é derivada do segredo de
logon do usuário. Outro usuário do Windows no mesmo computador não consegue descriptografá-lo; copiar os arquivos
para outro computador também não ajuda.

### As quatro funções Win32

Todas na `advapi32.dll`, chamadas do C# com [P/Invoke](p-invoke.md):

| Função | O que faz |
|---|---|
| `CredWriteW(ref CREDENTIALW, flags)` | Cria ou **substitui** a credencial com aquele target e tipo. |
| `CredReadW(target, type, flags, out PCREDENTIALW)` | Devolve um ponteiro para uma credencial alocada pelo Windows. Falha com `ERROR_NOT_FOUND` (1168) se não houver nenhuma. |
| `CredDeleteW(target, type, flags)` | Apaga a credencial; `ERROR_NOT_FOUND` se não havia nenhuma. |
| `CredFree(pointer)` | Libera a memória que o `CredReadW` alocou. **Precisa** ser chamada. |

O `W` indica as versões Unicode (UTF-16); o Earshot declara `CharSet = CharSet.Unicode`.

### Exemplo prático: salvando e lendo a chave da OpenAI do Earshot

De [`ApiKeyVault.Save`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs):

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

Passo a passo:

1. **Validar** a chave primeiro (`Problem`): não vazia, com no máximo 512 caracteres, sem espaços em branco,
   caracteres de controle ou não ASCII, com pelo menos 16 caracteres. Chaves reais têm de 40 a 200 caracteres ASCII
   (segundo o comentário do código).
2. **Codificar** em bytes UTF-8. O blob é só bytes; o Windows não se importa com o que eles significam.
3. **Fixar** o array (`GCHandle.Alloc(…, Pinned)`) para que o garbage collector não possa movê-lo enquanto o
   Windows lê a partir do endereço dele.
4. Chamar `CredWriteW`. Em caso de falha, `Marshal.GetLastWin32Error()` (habilitado por `SetLastError = true`) dá
   o código de erro do Windows.
5. **Zerar** o array de bytes em seguida, para que essa cópia da chave não fique na memória até o GC reaproveitá-la.

A leitura ([`ApiKeyVault.Read`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs)) é o espelho disso:
`CredReadW` → `Marshal.PtrToStructure<Credential>` → copiar `CredentialBlobSize` bytes de `CredentialBlob` →
decodificar o UTF-8 → zerar a cópia → **sempre** `CredFree` num `finally`. `ERROR_NOT_FOUND` (1168) significa "sem
chave" e devolve `null`; qualquer outro erro lança `Win32Exception`.

```mermaid
sequenceDiagram
    participant A as App Earshot
    participant V as ApiKeyVault
    participant W as advapi32 (CredWriteW / CredReadW)
    participant D as Armazenamento DPAPI (por usuário)
    A->>V: Save("openai", "sk-…")
    V->>V: Problem(key)? fixa os bytes
    V->>W: CredWriteW("Earshot/openai", blob, LOCAL_MACHINE)
    W->>D: criptografa com a chave de logon do usuário
    V->>V: zera os bytes
    Note over A,D: depois, no processo do gravador (mesmo usuário)
    V->>W: CredReadW("Earshot/openai")
    W->>D: descriptografa
    W-->>V: ponteiro para CREDENTIALW
    V->>V: copia blob → string, zera a cópia, CredFree
```

### Uma entrada por provedor, por cópia do Earshot

O nome do target é `{prefix}/{provider}`. O prefixo é `EarshotPaths.InstanceName("Earshot")`:

- normalmente, só `Earshot` → `Earshot/anthropic`, `Earshot/openai`, `Earshot/google`;
- com `EARSHOT_HOME` definido (uma cópia portátil ou de teste), `Earshot.` mais 16 caracteres hexadecimais do
  SHA-256 do caminho completo da pasta home → por exemplo, `Earshot.3F2A9C0D1B7E4A55/openai` (hash *ilustrativo*).

Assim, uma cópia de teste nunca vê, sobrescreve ou apaga as chaves reais
([Variáveis de ambiente](environment-variables.md), [Hash criptográfico](cryptographic-hash.md)). Os testes de
unidade usam um prefixo próprio, `EarshotTests.<12 hex>`, e removem as suas entradas depois.

### Mostrando uma chave sem mostrá-la

A interface e a CLI nunca mostram uma chave guardada por inteiro. `Hint` devolve `…` e os **últimos 4 caracteres**
(`…x9F2`), o suficiente para reconhecer qual chave é:

```csharp
public string? Hint(string provider) => Read(provider) is { Length: > 4 } key ? "…" + key[^4..] : null;
```

`TryHint` faz o mesmo, mas devolve `null` se o Gerenciador de Credenciais não puder ser lido, para os lugares que só
mostram um estado.

### Contra o que ele não protege

A própria observação da classe: "Like any desktop secret store, it does not protect a key from a malicious program
already running as the same user." (Como qualquer cofre de segredos de desktop, ele não protege uma chave de um
programa malicioso que já esteja rodando como o mesmo usuário.) Qualquer processo rodando como você pode chamar
`CredReadW` com o mesmo target. É por isso que o Earshot acrescenta outras camadas: a chave só é enviada para o host
HTTPS do próprio provedor, nunca vai para o log e é removida das mensagens de erro — e o README recomenda um
**limite de gastos** no site do provedor.

> ⚠️ **Atenção.** Uma `string` do .NET não pode ser zerada. O `ApiKeyVault` zera os seus buffers de bytes, mas a
> chave devolvida por `Read` é uma `string` que vive até o garbage collector recuperá-la, e os clientes dos SDKs
> guardam a sua própria cópia. Zerar reduz as cópias; não as elimina.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) ([Platform](../03-modules/core-platform.md)) | O único código que chama `CredWriteW`, `CredReadW`, `CredDeleteW`, `CredFree`. `Save`, `Read`, `Has`, `Hint`, `TryHint`, `Remove`, `Problem`, `TargetOf`. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) | Lê a chave do provedor no início de um lote; `Problem` usa `Has` para dizer "there is no … API key". |
| [`ApiKeySection`](../../../../src/Earshot.App/ViewModels/AiSections.cs) ([Páginas do app](../03-modules/app-pages.md)) | O único lugar onde uma chave é **salva**: a partir da caixa de senha da página Resumos com IA; depois a testa; remove-a após confirmação. |
| [`DetailsKeyCommand`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | `earshot details key`: lista as dicas e os nomes de target, testa (`--test`), remove (`--remove`). **Nunca adiciona**: chaves digitadas numa linha de comando acabam no histórico do shell. |
| [`DetailsModelsCommand`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | Mostra `key …x9F2` ou `no key` por provedor. |
| [`EarshotPaths.InstanceName`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Dá a uma cópia com o seu próprio `EARSHOT_HOME` um prefixo próprio. |
| [`TestVault`](../../../../tests/Earshot.Tests/Support/TestVault.cs) | O cofre dos testes, com um prefixo aleatório, limpo no `Dispose`. |

## 🧪 Experimente

> 🧪 **Liste as credenciais genéricas** (as suas, incluindo as do Earshot se você salvou uma chave) no PowerShell:
>
> ```powershell
> cmdkey /list | Select-String -Context 0,3 "Earshot"
> ```
>
> Ou abra **Painel de Controle → Gerenciador de Credenciais → Credenciais do Windows → Credenciais Genéricas**.

> 🧪 **Escreva, leia e apague uma credencial de demonstração** com a mesma API que o Earshot usa. Ela usa um nome de
> target próprio, `EarshotWikiDemo/test`, então nunca toca nas entradas do Earshot. Salve como `cred.cs` e rode
> `dotnet run cred.cs`:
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
> A struct é a mesma do Earshot: `LastWritten` é um `FILETIME` do Windows (duas metades de 32 bits), declarado como
> um único `long`.

## Para ir mais fundo

- 📚 [CredWriteW](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credwritew),
  [CredReadW](https://learn.microsoft.com/windows/win32/api/wincred/nf-wincred-credreadw),
  [CREDENTIALW](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw) (tipos, valores de
  persistência, limite de tamanho do blob) no Microsoft Learn.
- 📚 [Data Protection API (DPAPI)](https://learn.microsoft.com/dotnet/standard/security/how-to-use-data-protection).
- 📚 [`cmdkey`](https://learn.microsoft.com/windows-server/administration/windows-commands/cmdkey).
- Relacionados: [P/Invoke](p-invoke.md), [Variáveis de ambiente](environment-variables.md),
  [Modelo de ameaças](../06-security-and-privacy/01-threat-model.md).

## Autoavaliação

1. Por que o Earshot guarda as chaves de API no Gerenciador de Credenciais e não no `config.json`?
   <details><summary>Resposta</summary>O `config.json` é texto puro, que é copiado, sincronizado e compartilhado. O
   Gerenciador de Credenciais guarda a chave criptografada pelo Windows (DPAPI) para este usuário, fora dos arquivos
   do Earshot, só neste computador, e permite ao usuário vê-la e apagá-la.</details>

2. O que significa `CRED_PERSIST_LOCAL_MACHINE`, e por que o Earshot a escolheu?
   <details><summary>Resposta</summary>A credencial persiste entre logons neste computador, mas não acompanha um
   perfil móvel para outros computadores. O comentário do Earshot: "this computer only: never roams to other
   computers with the profile" (só este computador: nunca vai para outros computadores com o perfil).</details>

3. Por que o `Save` fixa o array de bytes antes de chamar `CredWriteW`, e o zera depois?
   <details><summary>Resposta</summary>Fixar impede que o garbage collector mova o array enquanto o Windows lê a
   partir do endereço dele. Zerar tira essa cópia da chave da memória, em vez de deixá-la ali até o GC reaproveitar
   o espaço.</details>

4. Uma cópia de teste do Earshot roda com `EARSHOT_HOME=C:\Temp\earshot-dev`. Ela consegue ler a chave da OpenAI do
   Earshot instalado?
   <details><summary>Resposta</summary>Não pelo Earshot: o prefixo dela vira `Earshot.<16 hex do SHA-256 do
   caminho>`, então ela procura `Earshot.XXXX…/openai`, e não `Earshot/openai`. (Qualquer programa rodando como o
   mesmo usuário ainda poderia ler qualquer uma das entradas chamando `CredReadW` diretamente.)</details>

5. Contra o que o Gerenciador de Credenciais *não* protege?
   <details><summary>Resposta</summary>Um programa malicioso que já esteja rodando como o mesmo usuário: ele pode
   chamar `CredReadW` para o mesmo target. É por isso que o Earshot também restringe para onde a chave é enviada,
   nunca a registra no log, e o README recomenda um limite de gastos.</details>

6. Por que o `earshot details key` consegue remover e testar chaves, mas não adicioná-las?
   <details><summary>Resposta</summary>Uma chave digitada como argumento de linha de comando fica no histórico do
   shell e visível na lista de processos; a caixa de senha do app evita as duas coisas (o comentário de
   `DetailsKeyCommand`: "so they stay out of the shell's history and of other programs' sight", para que fiquem fora
   do histórico do shell e da vista de outros programas).</details>
