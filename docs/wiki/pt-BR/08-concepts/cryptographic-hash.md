# Hash criptográfico

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** uma função de hash criptográfico como o SHA-256 transforma qualquer quantidade de dados numa
> impressão digital curta e de tamanho fixo (32 bytes) que muda por completo quando um único bit da entrada muda, e
> a partir da qual ninguém consegue construir uma entrada diferente com a mesma impressão digital.

## O problema que resolve

O Earshot baixa arquivos grandes da internet: uma atualização de si mesmo de 100 MB, 600 MB de bibliotecas CUDA, um
modelo de linguagem de 3 GB. Surgem três perguntas:

1. **O arquivo chegou inteiro?** Uma conexão que cai no meio, um proxy que corta o arquivo, um erro de disco.
2. **É o arquivo que quem publicou queria?** Alguém no caminho da rede, um espelho comprometido, um cache que
   serve outra coisa.
3. **É o *mesmo* arquivo da última vez?** Por exemplo, "este cache foi feito com as mesmas configurações de
   agora?"

Comparar o arquivo inteiro com uma cópia sabidamente boa responderia às três, mas você não tem uma cópia
sabidamente boa: é justamente por isso que está baixando. Um hash permite que quem publica envie uma string de 64
caracteres em vez do arquivo inteiro. Você calcula a mesma impressão digital sobre o que recebeu e compara.

O Earshot também usa hashes para um trabalho mais discreto: transformar um texto longo e incômodo (o caminho de uma
pasta, uma lista de configurações) num nome curto, seguro e estável.

## Analogia

> 💡 **Analogia.** Uma impressão digital. Toda pessoa tem uma; ela é minúscula comparada à pessoa; na prática, duas
> pessoas nunca têm a mesma; e a partir de uma impressão digital não dá para reconstruir a pessoa. Um policial que
> tem a sua impressão digital no arquivo consegue conferir que a pessoa na frente dele é você sem precisar de um
> segundo você para comparar.
>
> Onde a analogia falha: uma impressão digital de verdade não muda quando você corta o cabelo. Um hash muda por
> completo quando um bit da entrada muda (o "efeito avalanche"). E uma impressão digital no arquivo não diz nada
> sobre *quem a arquivou*: se um falsificador trocasse a ficha junto com a pessoa, a conferência passaria. Essa
> última parte é exatamente o limite de um checksum publicado (veja abaixo).

## Como funciona

Uma função de hash `H` recebe bytes de qualquer tamanho e devolve um número fixo de bytes. O SHA-256 (da família
SHA-2, padronizada pelo NIST na FIPS 180-4) devolve 256 bits = 32 bytes, normalmente escritos como 64 caracteres
hexadecimais.

Um hash **criptográfico** precisa ter três propriedades:

| Propriedade | Significado | O que ela dá ao Earshot |
|---|---|---|
| Resistência à pré-imagem | Dado um hash, você não consegue achar *nenhuma* entrada que o produza | Um hash publicado não revela o arquivo e não pode ser "revertido" |
| Resistência à segunda pré-imagem | Dada uma entrada, você não consegue achar uma entrada *diferente* com o mesmo hash | Um atacante não consegue fabricar um `earshot.exe` malicioso com o mesmo hash do verdadeiro |
| Resistência a colisões | Você não consegue achar *quaisquer duas* entradas com o mesmo hash | Ninguém consegue preparar um arquivo bom e um ruim que compartilhem um hash |

"Não consegue" significa "precisaria de muito mais poder de computação do que existe". Para o SHA-256, não se
conhece nenhum ataque prático contra nenhuma das três. (MD5 e SHA-1, funções mais antigas, estão quebradas quanto a
colisões e não devem ser usadas para isso.)

### Um exemplo prático com valores reais

O SHA-256 dos três bytes `abc` é o vetor de teste padrão:

```
SHA-256("abc") = ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad
SHA-256("abd") = a52d159f262b2c6ddb724a61840befc36eb30c88877a4030b65cbe86298449c9
```

Uma letra mudou em um bit (`c` = `0x63`, `d` = `0x64`), e as duas impressões digitais não têm nada visível em
comum: esse é o efeito avalanche.

### Por dentro: como o SHA-256 processa um stream

O SHA-256 lê a entrada em **blocos de 64 bytes**. Ele mantém um estado interno de 32 bytes e, para cada bloco,
mistura o bloco ao estado por meio de 64 rodadas de somas, rotações e operações bit a bit. Depois do último bloco
(completado com o tamanho da entrada), o estado *é* o hash. Duas consequências importam para quem programa:

- Você pode alimentar os dados **em pedaços** de qualquer tamanho e obter exatamente o mesmo hash que obteria
  alimentando tudo de uma vez. O .NET expõe isso como `IncrementalHash`: `AppendData(piece)` muitas vezes, depois
  `GetHashAndReset()`.
- Calcular o hash é rápido (centenas de MB por segundo numa CPU moderna, e ainda mais com instruções SHA em
  hardware), então pode rodar *durante* o download sem custo visível.

```mermaid
flowchart LR
    N["rede: pedaços de 1 MB"] --> B[buffer]
    B --> H["IncrementalHash.AppendData"]
    B --> F["FileStream.WriteAsync"]
    H --> R["GetHashAndReset → 32 bytes"]
    R --> C{"= .sha256 publicado ?"}
    C -- sim --> OK[instalar]
    C -- não --> X[apagar o arquivo, recusar]
```

### Checksum publicado vs. assinatura

Um arquivo de checksum publicado **ao lado** do download (`earshot-win-x64.exe.sha256` na mesma release do GitHub)
prova que os bytes que você recebeu são os bytes que foram enviados. Ele protege contra corrupção e contra quem
consegue adulterar o download *no caminho*, mas não a release em si. Com HTTPS, o caminho já está protegido, então
a principal contribuição do checksum é pegar downloads cortados ou corrompidos, e pegar uma divergência entre o que
a página da release diz e o que um redirecionamento entregou.

Ele **não** prova quem gerou o arquivo: quem consegue enviar arquivos para a release consegue enviar um checksum
correspondente. Esse é o trabalho de uma assinatura digital, que usa uma chave privada que o atacante não tem. Veja
[Assinatura de código](code-signing.md).

Um hash **fixado no código** (pinned) é mais forte: o hash esperado está escrito no próprio código-fonte do Earshot
(para CUDA, llama.cpp e os modelos de linguagem). Um atacante teria de mudar tanto o arquivo remoto quanto o binário
do Earshot em que você já confia.

### Hashes truncados como nomes

Às vezes os 32 bytes completos são mais do que o necessário. Pegar os primeiros 8 bytes (16 caracteres hex, 64 bits)
ainda dá um nome que duas entradas *diferentes* compartilham com probabilidade desprezível quando há poucas
entradas: pelo "limite do aniversário" (birthday bound), as colisões só ficam prováveis por volta de 2^32 (cerca de
4 bilhões) de entradas diferentes. O Earshot tem, no máximo, um punhado de pastas de dados ou combinações de
configurações por máquina. Truncar serve bem para dar nomes; não serviria para segurança.

## Onde aparece no Earshot

| Classe | O que faz com um hash | Link |
|---|---|---|
| `HashedDownload` | Calcula o SHA-256 de todo download enquanto o grava, com `IncrementalHash`; devolve hex em minúsculas | [Atualizações](../03-modules/core-updates.md#hasheddownload) |
| `UpdateService.DownloadFileAsync` | Busca primeiro o `<asset>.sha256` por HTTPS; recusa um checksum ilegível; compara; apaga se não bater | [Atualizações](../03-modules/core-updates.md) |
| `UpdateService.ParseChecksum` | Aceita o formato do `sha256sum`: primeira palavra, exatamente 64 dígitos hex | [Atualizações](../03-modules/core-updates.md) |
| `release.yml` (passo Package) | `Get-FileHash -Algorithm SHA256`, grava `"<hash>  <file>"` para os dois executáveis e o instalador | [CI e release](../05-operations/02-ci-and-release.md) |
| `CudaRuntime`, `DetailsSetup` | Comparam os downloads com hashes **fixados** no código-fonte | [Transcrição](../03-modules/core-transcription.md), [Detalhes das reuniões](../03-modules/core-details.md) |
| `ModelDownloader` | Não tem um hash com que comparar: confere só se o arquivo chegou inteiro (modelos Whisper e de pessoas) | [Transcrição](../03-modules/core-transcription.md) |
| `EarshotPaths.InstanceName` | SHA-256 do caminho completo de `EARSHOT_HOME` em maiúsculas, primeiros 8 bytes → sufixo dos nomes de objetos do kernel, do prefixo do cofre e da entrada de inicialização | [Configuração](../03-modules/core-configuration.md#earshot_home-e-os-nomes-por-cópia) |
| `CacheKey.For` | SHA-256 das configurações unidas com `\u001f`, primeiros 16 caracteres hex → chave dos caches de transcrição e diarização | [Auxiliares compartilhados](../03-modules/core-shared.md#jsoncachefile-icachedata-e-cachekey) |

Dois valores reais do Earshot:

```
EarshotPaths.KernelObjectName("Run", @"C:\EarshotA")
  normalized: "C:\EARSHOTA"
  SHA-256:    9800038960192DE4FEAF242C6D412DA0AE586CF08BF224DCE1E493DB207061E0
  name:       Local\Earshot.Run.9800038960192DE4

CacheKey.For("model", "pt", null)
  input:      "model" + U+001F + "pt" + U+001F + ""
  result:     A58671AD14EE9862          (pinned by a test: old caches stay valid)
```

## 🧪 Experimente

Calcule o hash de um arquivo com o PowerShell (qualquer arquivo; este é inofensivo):

```powershell
Get-FileHash -Algorithm SHA256 $env:WINDIR\notepad.exe
```

Confira uma release baixada do Earshot do jeito que o `UpdateService` faz (antes, baixe os dois arquivos da página da
release para uma pasta):

```powershell
$expected = (Get-Content .\earshot-win-x64.exe.sha256 -Raw).Split(' ', [StringSplitOptions]::RemoveEmptyEntries)[0]
$actual = (Get-FileHash .\earshot-win-x64.exe -Algorithm SHA256).Hash
if ($actual -ieq $expected) { 'OK: the file matches its published checksum' } else { 'MISMATCH: do not run it' }
```

Veja o efeito avalanche e os nomes por pasta do Earshot com um programinha em C#. Salve como `hash.cs` e rode
`dotnet run hash.cs` (.NET 10 ou posterior):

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

A primeira e a última linhas são iguais; a segunda não tem nada em comum com elas.

## Para ir mais fundo

- 📚 [NIST FIPS 180-4, Secure Hash Standard](https://csrc.nist.gov/pubs/fips/180-4/upd1/final) — a definição do
  SHA-256.
- 📚 [Classe `SHA256` (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.security.cryptography.sha256)
  e [`IncrementalHash`](https://learn.microsoft.com/dotnet/api/system.security.cryptography.incrementalhash).
- 📚 [`Get-FileHash` (Microsoft Learn)](https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/get-filehash).
- 📚 [RFC 6234](https://www.rfc-editor.org/rfc/rfc6234) — US Secure Hash Algorithms, com código de exemplo e vetores
  de teste.
- 📚 [GitHub: verificando os artefatos de uma release](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)
  — o que são uma release e os seus assets.

## Autoavaliação

1. Por que o Earshot consegue calcular o hash de um download de 3 GB sem ler o arquivo uma segunda vez?
   <details><summary>Resposta</summary>O SHA-256 processa os dados bloco a bloco com um estado interno, então
   <code>IncrementalHash.AppendData</code> pode receber cada pedaço de 1 MB conforme ele chega; o hash final é igual
   ao hash do arquivo inteiro.</details>
2. O arquivo `.sha256` e o `.exe` vêm da mesma release do GitHub. Contra o que compará-los protege, e contra o que
   não?
   <details><summary>Resposta</summary>Pega downloads cortados ou corrompidos e qualquer coisa alterada no caminho.
   Não protege contra alguém que consegue publicar na própria release, já que essa pessoa pode publicar um checksum
   correspondente; para isso é preciso uma assinatura.</details>
3. Por que o commit `babb5a0` fez um checksum ilegível interromper a atualização em vez de pular a verificação?
   <details><summary>Resposta</summary>Se uma página de erro (por exemplo, uma página de limite de requisições) no
   lugar do checksum significasse "pular", um atacante ou uma falha poderia desligar a verificação só tornando o
   checksum ilegível. Uma verificação que não pode ser feita precisa contar como falha.</details>
4. `EarshotPaths.InstanceName` guarda só 8 dos 32 bytes. Por que isso é aceitável ali, mas não seria para verificar
   downloads?
   <details><summary>Resposta</summary>Para dar nome a um punhado de pastas de dados, 64 bits tornam uma colisão
   acidental praticamente impossível. Em segurança, um atacante procura de propósito, e 64 bits estão ao alcance de
   grandes computações; são necessários os 256 bits completos.</details>
5. Qual a diferença entre um checksum publicado e um fixado no código, no Earshot?
   <details><summary>Resposta</summary>Um checksum publicado é baixado da mesma release que o arquivo
   (atualizações). Um checksum fixado está escrito no código-fonte do Earshot (CUDA, llama.cpp, modelos de
   linguagem), então um atacante também teria de mudar o binário do Earshot já instalado.</details>
