# Escritas atômicas de arquivo

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** uma escrita atômica substitui um arquivo de modo que qualquer leitor, ou uma queda do
> processo, veja ou todo o conteúdo antigo ou todo o conteúdo novo, nunca uma mistura escrita pela metade.

## O problema que resolve

Escrever um arquivo não é um passo só. `File.WriteAllText(path, text)` abre o arquivo, **reduz o tamanho dele a zero
bytes** (trunca), depois escreve os bytes novos em pedaços e então o fecha. Entre esses passos o arquivo fica
temporariamente vazio ou incompleto. Duas coisas podem dar errado:

1. **Um leitor em outro processo o lê no meio do caminho.** O gravador do Earshot reescreve o `status.json` a
   cada segundo; o ícone perto do relógio, a janela do painel, o `earshot status` e o servidor MCP o leem o tempo
   todo. Uma leitura que cai entre o "truncar" e o "escrever" vê um JSON vazio ou cortado e não consegue
   interpretá-lo.
2. **O processo morre no meio do caminho** (falha, queda de energia, o Windows o encerrando no logoff). O arquivo
   fica escrito pela metade. Para o `session.json` isso significaria uma reunião cujo status não pode mais ser
   lido, então ela nunca poderia ser recuperada.

## Analogia

> 💡 **Analogia.** Trocar o quadro de preços de uma loja. Se você apaga os preços antigos e escreve os novos no
> mesmo quadro, um cliente que chega no meio vê um quadro meio vazio. Em vez disso, você prepara um quadro novo
> nos fundos e, quando ele está completo, troca os quadros num movimento só. Os clientes sempre veem um quadro
> completo: o antigo ou o novo.
>
> Onde a analogia falha: trocar um quadro físico leva um instante, durante o qual não há quadro nenhum. Num sistema
> de arquivos, a troca (um rename, a renomeação) é feita pelo sistema de arquivos como uma única operação; não
> existe um momento sem arquivo.

## Como funciona

### O padrão: escrever um arquivo temporário e depois renomeá-lo por cima do destino

```mermaid
sequenceDiagram
    participant W as Escritor
    participant FS as Sistema de arquivos (mesma pasta)
    participant R as Leitor
    W->>FS: escreve status.json.tmp (todos os bytes)
    R->>FS: lê status.json (antigo, completo)
    W->>FS: move status.json.tmp por cima de status.json (substitui)
    R->>FS: lê status.json (novo, completo)
```

A implementação do Earshot, sem a nova tentativa (veja
[a outra metade](#a-outra-metade-como-o-leitor-abre-o-arquivo)), está em [`SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs):

```csharp
public static void WriteAllTextAtomic(string path, string text)
{
    var temp = path + ".tmp";
    File.WriteAllText(temp, text, Utf8NoBom);
    File.Move(temp, path, overwrite: true);
}
```

1. O arquivo temporário fica **na mesma pasta** (`status.json.tmp` ao lado de `status.json`). Isso importa: mover
   dentro de um mesmo volume é **renomear** uma entrada de diretório (os dados não são copiados), o que o sistema
   de arquivos faz num passo só. Mover para outro drive seria uma cópia mais uma exclusão, o que não é atômico.
2. `File.WriteAllText(temp, ...)` pode demorar o quanto quiser e até falhar: ninguém lê o `.tmp`.
3. `File.Move(temp, path, overwrite: true)` substitui o destino. No Windows, o .NET implementa isso com a função
   Win32 `MoveFileEx` e a flag dela de "substituir o existente".

Uma falha em qualquer ponto deixa ou o `status.json` antigo (e talvez um `.tmp` perdido, que é ignorado), ou o
novo.

### Por dentro: o que "atômico" promete e o que não promete

- **Atômico em relação a outros processos**: sim. Um leitor que abre o `status.json` recebe uma versão ou a
  outra.
- **Durável contra queda de energia**: não é garantido. `WriteAllText` retorna quando os bytes estão no cache do
  sistema operacional, não necessariamente no disco. O NTFS registra em journal os seus *metadados* (o rename),
  mas não o *conteúdo* dos arquivos por padrão, então, depois de uma queda de energia repentina, é possível, embora
  raro, encontrar o rename feito e o conteúdo do arquivo novo não totalmente no disco. Programas que precisam dessa
  garantia descarregam o arquivo no disco antes do rename (`FileStream.Flush(flushToDisk: true)`). O Earshot não
  faz isso: os arquivos dele são pequenos, reescritos com frequência e reconstruídos ou derivados de novo depois de
  um reinício.
- **Escritores concorrentes**: o padrão protege os leitores, não os escritores. Dois escritores usando o mesmo
  nome `.tmp` ao mesmo tempo entrariam em conflito. No Earshot, a maioria desses arquivos tem um único escritor (o
  publicador de status escreve o `status.json`, o motor escreve o `session.json` sob o seu lock); arquivos que uma
  pessoa altera, como o `config.json` pelo app ou por `earshot config set`, são escritos tão raramente que não se
  espera que duas escritas aconteçam no mesmo instante.

### A outra metade: como o leitor abre o arquivo

No Windows, um arquivo que algum processo tem aberto só pode ser excluído ou substituído se esse processo
permitiu, com a flag de compartilhamento `FILE_SHARE_DELETE`. Se o ícone perto do relógio abrisse o `status.json`
sem essa flag bem no momento em que o gravador renomeia por cima dele, o move do **escritor** falharia. Por isso o
leitor do Earshot pede essa flag:

```csharp
using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
return JsonSerializer.Deserialize<StatusSnapshot>(stream, Json);
```

Com `FileShare.Delete`, o rename dá certo e o leitor continua lendo a versão antiga que abriu (os dados antigos
continuam existindo até o leitor fechá-los). Outros leitores, como um antivírus ou o `File.ReadAllText` de outro processo
do Earshot, não pedem essa flag, então o `WriteAllTextAtomic` tenta o move de novo por um instante (a cada 10 ms, até 20
vezes) antes de desistir. E, de todo modo, o escritor do status é defensivo:

```csharp
try
{
    StatusFile.Write(snapshot());
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    // Transient (e.g. a reader has the file open); try again next second.
}
```

### As outras operações "seguras" de `SafeFile`

A mesma classe guarda as exclusões silenciosas usadas em todo lugar (`Try`, `TryDelete`, `TryDeleteDirectory`):
elas devolvem `false` quando o sistema de arquivos recusa (arquivo em uso, protegido, já removido) em vez de lançar
exceção. A retenção as usa para que um MP3 travado simplesmente seja tentado de novo uma hora depois.

## Onde aparece no Earshot

| Classe | Arquivo escrito de forma atômica | Por que importa |
|---|---|---|
| [`SessionStore.Save`](../03-modules/core-pipeline.md#sessionstore) | `session.json` em cada pasta de gravação | É a fila durável: um arquivo cortado tornaria uma reunião irrecuperável. |
| [`StatusFile.Write`](../03-modules/core-pipeline.md#statusevent-statussnapshot-statusfile) | `status.json`, a cada segundo | Lido o tempo todo por outros processos. |
| [`PauseState.Write`](../03-modules/core-pipeline.md#pausestate) | `pause.json` | Lido pelo gravador quando outro processo sinaliza. |
| [`ConfigStore.Save`](../03-modules/core-configuration.md) | `config.json` | O gravador em execução o recarrega quando a data de modificação muda. |
| [`VoiceLibrary`](../03-modules/core-diarization.md) | o arquivo de vozes conhecidas | Compartilhado pelo app, pela CLI e pelo gravador. |
| [`JsonCacheFile<T>.Save`](../03-modules/core-shared.md) | `*.chunks.json`, `*.diarization.json` ao lado de uma faixa | Um cache cortado seria ignorado (trabalho desperdiçado), nunca errado. |
| [`MeetingDetailsFile.Write`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | `<name>.details.json` | A lista de reuniões do app pode lê-lo a qualquer momento. |

Não são escritos de forma atômica: a própria transcrição (`TranscriptWriter.Write` usa `File.WriteAllText` num
nome de arquivo novo e único, que ninguém lê antes de ele aparecer na listagem) e as edições no próprio arquivo de
`RelinkAudio` / `LinkAudioFiles`.

## 🧪 Experimente

Salve como `atomic.cs` numa pasta vazia e rode `dotnet run atomic.cs`. Uma thread leitora interpreta um arquivo
JSON enquanto um escritor o reescreve o mais rápido que consegue, primeiro no próprio arquivo e depois de forma
atômica:

```csharp
using System.Text.Json;

var path = Path.Combine(Path.GetTempPath(), "atomic-demo.json");
File.WriteAllText(path, "{\"s\":\"\"}");

foreach (var atomic in new[] { false, true })
{
    var stop = false;
    var broken = 0;
    var reader = Task.Run(() =>
    {
        while (!Volatile.Read(ref stop))
        {
            try
            {
                using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                JsonDocument.Parse(s);
            }
            catch (JsonException) { broken++; }   // empty or cut file
            catch (IOException) { }               // the writer held it exclusively: not a torn read
        }
    });

    var text = "{\"s\":\"" + new string('x', 50_000) + "\"}";
    for (var i = 0; i < 2000; i++)
    {
        try
        {
            if (atomic) { File.WriteAllText(path + ".tmp", text); File.Move(path + ".tmp", path, overwrite: true); }
            else { File.WriteAllText(path, text); }
        }
        catch (IOException) { }                   // the reader held it at that instant
    }

    Volatile.Write(ref stop, true);
    await reader;
    Console.WriteLine($"{(atomic ? "atomic " : "in place")}: {broken} torn reads");
}
```

Na maioria das máquinas, a execução no próprio arquivo (`in place`) mostra muitas leituras cortadas e a execução
atômica mostra **0** (os números exatos variam: dependem do tempo de cada operação).

## Para ir mais fundo

- 📚 [File.Move(String, String, Boolean)](https://learn.microsoft.com/dotnet/api/system.io.file.move#system-io-file-move(system-string-system-string-system-boolean))
- 📚 [MoveFileExW (Win32)](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-movefileexw)
- 📚 [Enumeração FileShare](https://learn.microsoft.com/dotnet/api/system.io.fileshare)
- 📚 [File.Replace](https://learn.microsoft.com/dotnet/api/system.io.file.replace) (uma alternativa que pode guardar um backup)
- 📚 [FileStream.Flush(Boolean)](https://learn.microsoft.com/dotnet/api/system.io.filestream.flush#system-io-filestream-flush(system-boolean)) (forçar os dados para o disco)

## Autoavaliação

1. Por que o arquivo temporário precisa ficar na mesma pasta que o destino?
   <details><summary>Resposta</summary>Para que o move final seja um rename no mesmo volume, feito pelo sistema de
   arquivos como uma única operação. Entre drives diferentes, um move é uma cópia seguida de uma exclusão, o que não
   é atômico.</details>

2. O que o `FileShare.Delete` do lado do leitor garante?
   <details><summary>Resposta</summary>Ele permite que outro processo exclua ou substitua o arquivo enquanto ele
   está aberto, para que o rename do escritor não falhe só porque um leitor estava lendo naquele momento.</details>

3. O padrão protege contra dois escritores ao mesmo tempo?
   <details><summary>Resposta</summary>Não. Os dois usariam o mesmo nome <code>.tmp</code>. Ele protege os leitores
   (e a consistência em caso de falha); o Earshot mantém um escritor por arquivo.</details>

4. Depois de uma queda de energia, o `session.json` pode estar vazio mesmo com o Earshot usando esse padrão?
   <details><summary>Resposta</summary>É improvável, mas possível, porque o conteúdo não é descarregado no disco
   antes do rename. O padrão garante atomicidade entre processos, não durabilidade total.</details>
