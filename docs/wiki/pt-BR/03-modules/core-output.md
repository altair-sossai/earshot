# Core: transcrições, a biblioteca de reuniões e o servidor MCP (`Output`)

[← Core: pipeline](core-pipeline.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Core: detalhes →](core-details.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Output/`](../../../../src/Earshot.Core/Output/)

```
Output/
├── TranscriptWriter.cs     ← TranscriptMetadata, TranscriptImage; escreve a transcrição .md/.txt, suas capturas de tela e os links de áudio
├── TranscriptFormat.cs     ← os formatos de linha e as aspas do YAML, compartilhados pelo escritor e por todos os leitores
├── TranscriptFiles.cs      ← lista os arquivos .md/.txt de uma pasta de transcrições (recursivo)
├── RecentTranscripts.cs    ← as transcrições mais novas pela data do arquivo ("open last transcript" do menu perto do relógio, earshot status)
├── MeetingSummary.cs       ← "<name>.summary.md": o resumo que um agente de IA escreve ao lado de uma transcrição
├── MeetingDetails.cs       ← DetailsSource, MeetingDetails, MeetingDetailsFile: assunto/tags/pessoas/resumo de uma reunião
├── TranscriptLibrary.cs    ← lista, pesquisa (ignorando acentos e maiúsculas/minúsculas) e lê as transcrições do Earshot
└── McpServer.cs            ← um servidor Model Context Protocol (JSON-RPC via stdio) com quatro ferramentas somente leitura (sete com a detecção de tarefas ligada)
```

Peças fora da pasta que participam da mesma funcionalidade:

| Peça | Papel aqui |
|---|---|
| [`Core/Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Chama `TranscriptWriter.Write` depois de cada reunião. Veja [Core: pipeline](core-pipeline.md). |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) | `SessionStore.AddScreenshot` reserva o nome da transcrição com `ReserveBasePath`; `MoveAll` chama `RelinkAudio`. |
| [`Core/Configuration/FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs) | `Render`, `MakeUnique`, `SanitizeSegment`: o nome do arquivo da transcrição. Veja [Core: configuração](core-configuration.md). |
| [`Core/Audio/MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) | Escreve `<name>.mp3` / `.me.mp3` / `.others.mp3` ao lado da transcrição (`Export`) e os encontra (`FilesOf`). Veja [Core: áudio](core-audio.md). |
| [`Core/Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | Usa os marcadores, `TranscriptFiles`, `TranscriptLibrary.IsEarshotTranscript`, `MeetingSummary`, `MeetingDetailsFile`. Veja [Core: retenção](core-retention.md). |
| [`Core/Details/`](../../../../src/Earshot.Core/Details/) | Escreve `.details.json` por meio de `MeetingDetailsFile.Write`; lê as reuniões por meio de `TranscriptLibrary`. Veja [Core: detalhes](core-details.md). |
| [`Cli/Commands/SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) | `earshot search` (com destaque) e `earshot mcp` (hospeda o `McpServer` em stdin/stdout; diz a ele se `TaskDetection.Enabled`). |
| [`Core/TaskDetection/`](../../../../src/Earshot.Core/TaskDetection/) | `TaskStore` e `AgentHandoff.Describe` por trás das ferramentas de tarefas `list_tasks` e `get_task`; o `live.md`, lido por `live_transcript`. Veja [Detecção de tarefas](core-task-detection.md). |
| [`Cli/Commands/RecordingsCommands.cs`](../../../../src/Earshot.Cli/Commands/RecordingsCommands.cs) | `earshot recordings export` (depois `LinkAudioFiles`) e `recordings move`. |
| [`App/ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs), `HomeViewModel.cs`, `VoicesViewModel.cs` | A página Reuniões e a lista/pesquisa da página Início do app, por meio de `TranscriptLibrary`. Veja [App: páginas](app-pages.md). |
| [`skills/analyze-meeting/SKILL.md`](../../../../skills/analyze-meeting/SKILL.md) | A skill de agente que escreve `<name>.summary.md` com o front matter de detalhes. Veja [Skill de agente](agent-skill.md). |
| Testes | [`tests/Earshot.Tests/Output/`](../../../../tests/Earshot.Tests/Output/): `TranscriptWriterTests`, `TranscriptFormatTests`, `TranscriptLibraryTests` + `McpServerTests`, `TranscriptAudioTests`, `TranscriptFilesTests`; as ferramentas de tarefas em [`tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs`](../../../../tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs). |

## Para que serve

> 📖 **Do zero:** [Markdown e front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md), [Normalização de texto e busca](../08-concepts/text-normalization-and-search.md), [JSON-RPC e MCP](../08-concepts/json-rpc-and-mcp.md), [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md).

O produto do Earshot é um **arquivo**: uma transcrição por reunião, numa pasta que pertence ao usuário
(`Documents\Earshot\Transcripts` por padrão). Esse arquivo tem três públicos:

1. **Pessoas** o abrem num editor ou num visualizador de Markdown: ele precisa ser fácil de ler, apontar para
   suas capturas de tela e seu áudio, e ter um nome sensato (`2026-12-05/1400-ms-teams-sprint-review.md`).
2. **Agentes de IA** (a skill `analyze-meeting`, qualquer assistente) o leem: o cabeçalho precisa ser legível
   por máquina (front matter YAML) e toda linha falada precisa ter um horário e uma pessoa que fala.
3. **O próprio Earshot** o lê de volta depois: a lista de reuniões no app, `earshot search`, o servidor MCP,
   os detalhes da reunião e a retenção (que precisa saber quais arquivos o *Earshot* escreveu, para nunca
   apagar as anotações do próprio usuário).

Este módulo é dono desse formato de arquivo pelos dois lados: `TranscriptWriter` o escreve, e `TranscriptFormat`
guarda os padrões que todo leitor usa, "para que o que é escrito e o que é lido não possam se desencontrar"
(commit `715a315`). Em cima dos arquivos, `TranscriptLibrary` é um minúsculo mecanismo de busca (sem índice:
ele lê os arquivos a cada vez), e `McpServer` expõe essa biblioteca para agentes de IA.

```mermaid
flowchart LR
    ST["SessionTranscriber"] --> TW["TranscriptWriter.Write"]
    TW --> MD[("1400-ms-teams.md")]
    TW --> IMG[("1400-ms-teams/00-12-34.png")]
    TW --> MP3[("1400-ms-teams.mp3")]
    Agent["Agente de IA (skill)"] --> SUM[("1400-ms-teams.summary.md")]
    LLM["DetailsGenerator"] --> DJ[("1400-ms-teams.details.json")]
    MD --> Lib["TranscriptLibrary"]
    SUM --> Lib
    DJ --> Lib
    Lib --> Search["earshot search"]
    Lib --> App["App: Reuniões, Início"]
    Lib --> MCP["McpServer (earshot mcp)"]
    MCP <-->|"JSON-RPC via stdio"| Client["Claude Code, Cursor..."]
```

## Como é uma transcrição

Uma transcrição em Markdown, exatamente como `RenderMarkdown` a monta (valores *ilustrativos*):

```markdown
---
app: ms-teams
title: "Sprint Review"
start: 2026-12-05T14:00:00-03:00
end: 2026-12-05T14:42:10-03:00
duration: 00:42:10
language: pt
model: large-v3-q5_0
runtime: Cuda
audio: "C:\\Users\\you\\AppData\\Local\\Earshot\\recordings\\20261205-140000-ms-teams"
audio_files: ["1400-ms-teams-sprint-review.mp3"]
generator: Earshot 0.1.35
---

# Transcript 2026-12-05 14:00 (ms-teams): Sprint Review

Audio: [1400-ms-teams-sprint-review.mp3](1400-ms-teams-sprint-review.mp3)

**[00:00:05] Speaker 1:** Good morning. Can we start with the payments integration?

![Screenshot 00:00:09 - Sprint board | Microsoft Teams](1400-ms-teams-sprint-review/00-00-09.png)

**[00:00:11] Me:** Sure. The API needs to be ready by the end of January.
```

A mesma reunião em texto (`Output.Format = Text`):

```
Transcript 2026-12-05 14:00 - 14:42 (ms-teams, pt, large-v3-q5_0): Sprint Review
Audio: C:\Users\you\AppData\Local\Earshot\recordings\20261205-140000-ms-teams
Audio files: 1400-ms-teams-sprint-review.mp3

[00:00:05] Speaker 1: Good morning. Can we start with the payments integration?
[00:00:09] Screenshot: 1400-ms-teams-sprint-review/00-00-09.png (Sprint board | Microsoft Teams)
[00:00:11] Me: Sure. The API needs to be ready by the end of January.

-- Generated by Earshot 0.1.35
```

O que observar:

- O **marcador** (`generator: Earshot <version>` dentro do front matter, `-- Generated by Earshot <version>`
  como última linha de um arquivo de texto) é como todo leitor reconhece uma transcrição do Earshot.
- Os horários são **deslocamentos a partir do início da gravação** (`[00:12:34]` = 12 min 34 s dentro de
  `me.wav` e `others.wav`), não horas do relógio. É isso que permite à skill e a `earshot transcribe --from`
  voltar ao áudio.
- As linhas são escritas com `StringBuilder.AppendLine`, ou seja, `Environment.NewLine` = **CRLF no Windows**.
  Todo leitor divide em `\n` e remove o `\r`.
- Os arquivos são UTF-8 **sem BOM** (`SafeFile.Utf8NoBom`): um BOM colocaria três bytes invisíveis antes do
  `---` e quebraria a detecção do front matter em muitas ferramentas.

## `TranscriptMetadata` e `TranscriptImage` (records)

[`TranscriptWriter.cs`](../../../../src/Earshot.Core/Output/TranscriptWriter.cs).

```csharp
public sealed record TranscriptMetadata(
    string App,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Language,
    string Model,
    string? Runtime,
    string? Audio = null,
    IReadOnlyList<string>? AudioFiles = null,
    string? Title = null);

public sealed record TranscriptImage(TimeSpan Offset, string Source, string? Window);
```

`TranscriptMetadata` é tudo o que o cabeçalho diz. `Audio` é a pasta da sessão (só quando
`Audio.KeepAudio`); `AudioFiles`, os nomes dos arquivos salvos ao lado da transcrição, preenchidos pelo próprio
`Write` assim que ele os conhece. `TranscriptImage.Source` significa duas coisas conforme a etapa: o arquivo de
imagem a copiar (entrada do `Write`), depois o link relativo a renderizar (entrada do `RenderMarkdown`).
Records com `with` tornam essa troca barata: `image with { Source = ... }`.

## `TranscriptWriter` (classe estática)

Constantes: `MarkdownMarker = "generator: Earshot"`, `TextMarker = "Generated by Earshot"`. A retenção, a
biblioteca e os detalhes as leem.

### `Write`: de segmentos a um arquivo

```csharp
public static string Write(
    OutputOptions output,
    TranscriptMetadata metadata,
    IReadOnlyList<TranscriptSegment> segments,
    IReadOnlyList<TranscriptImage>? images = null,
    string? basePath = null,
    Func<string, IReadOnlyList<string>>? writeAudio = null)
{
    var extension = output.Format == OutputFormat.Markdown ? ".md" : ".txt";
    var path = basePath is null
        ? UniqueBase(BasePath(output, metadata.App, metadata.Start, metadata.Title)) + extension
        : FileNameTemplate.MakeUnique(basePath, extension);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var links = CopyImages(path, images ?? []);
    if (writeAudio is not null)
    {
        var audio = writeAudio(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path)));
        if (audio.Count > 0)
        {
            metadata = metadata with { AudioFiles = audio.Select(f => Path.GetFileName(f)).ToList() };
        }
    }

    var content = output.Format == OutputFormat.Markdown ? RenderMarkdown(metadata, segments, links) : RenderText(metadata, segments, links);
    File.WriteAllText(path, content, SafeFile.Utf8NoBom);
    return path;
}
```

Linha por linha:

1. A extensão segue `Output.Format`.
2. **O caminho.** Dois casos:
   - Sem `basePath` (nenhuma captura de tela foi feita): renderiza o template de nome de arquivo, e então
     `UniqueBase` acrescenta `-2`, `-3`... até que não exista nem `name.md`, nem `name.txt`, nem uma pasta
     `name`. A verificação da pasta importa: uma pasta com esse nome pode ser as capturas de tela de outra
     reunião.
   - Um `basePath` reservado durante a gravação (a primeira captura de tela chamou `ReserveBasePath`, que criou
     a pasta `name/` para as imagens): só o arquivo precisa ser único (`MakeUnique`); a pasta é nossa.
3. `CopyImages` coloca as capturas de tela na pasta com o nome da transcrição e devolve os links.
4. `writeAudio` (vindo do `SessionTranscriber`) exporta o áudio da reunião com o nome **final** (assim
   `1400-teams-2.md` ganha `1400-teams-2.mp3`), e os nomes dos arquivos vão para os metadados.
5. Renderiza e escreve. `Write` usa `File.WriteAllText` diretamente (não o esquema de arquivo temporário e
   mover usado para o `session.json`); a sessão só é marcada como `Done` depois que isso retorna, então uma
   queda aqui faz a reunião ser transcrita de novo na próxima inicialização.

### O nome do arquivo: `BasePath` e `FileNameTemplate`

```csharp
private static string BasePath(OutputOptions output, string app, DateTimeOffset start, string? title) =>
    Path.Combine(
        output.ExpandedTranscriptsDir,
        FileNameTemplate.Render(output.FileNameTemplate, start, FileNameTemplate.SanitizeSegment(app), title));
```

`FileNameTemplate.Render` (em [Core: configuração](core-configuration.md)) transforma
`{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` em `2026-12-05\1400-ms-teams-sprint-review`:

- `{title}` vira `MeetingTitle.Slug(title)` (ASCII minúsculo, acentos removidos, outros caracteres → `-`).
  Quando não há título, a regex `[-_ .]?\{title\}` remove o token **e o separador antes dele**, de modo que o
  nome fica `1400-ms-teams`, e não `1400-ms-teams-` (commit `1a876cd`).
- `{date}` / `{time}` aceitam qualquer formato .NET (`yyyy-MM-dd`, `HHmm` por padrão), com a cultura invariante.
- O resultado é dividido em `/` e `\`; cada segmento passa por `SanitizeSegment` (caracteres inválidos em nome
  de arquivo e caracteres de controle → `_`, pontos no final removidos, `.` e `..` → `_`), então **nenhum
  template consegue escapar da pasta de transcrições**.
- Um token desconhecido lança `FormatException`; o `ConfigValidator` renderiza o template uma vez na validação,
  então um template ruim é rejeitado antes de ser usado.

`FileNameTemplate.MakeUnique(basePath, extension)` tenta `base.ext`, `base-2.ext`, `base-3.ext`...: uma
transcrição **nunca é sobrescrita** (teste `TranscriptWriterTests.Write_uses_template_and_never_overwrites`).

### `ReserveBasePath` e `ImagesDirectory`

```csharp
public static string ReserveBasePath(OutputOptions output, string app, DateTimeOffset start, string? title = null)
{
    var basePath = UniqueBase(BasePath(output, app, start, title));
    Directory.CreateDirectory(basePath);
    return basePath;
}
```

Chamado por `SessionStore.AddScreenshot` na primeira captura de tela de uma reunião (commit `98a8412`: as
capturas de tela são salvas direto na pasta de transcrições em vez de serem copiadas no final). Criar a pasta
*é* a reserva: o próximo `UniqueBase` a vê e escolhe outro nome. Usa-se o título conhecido naquele momento; se o
nome da reunião for descoberto depois, a transcrição mantém o nome reservado.

`ImagesDirectory(transcriptPath)` é o caminho da transcrição sem a extensão: `1400-teams.md` →
`1400-teams/`.

### `CopyImages`

Para cada captura de tela que ainda existe, em ordem de tempo: se ela já está na pasta de imagens (salva lá
durante a gravação), só cria o link; caso contrário (sessões da 0.1.10), copia-a para lá com um nome único. Os
links são relativos e usam `/`: `1400-teams/00-12-34.png`, de modo que a pasta da transcrição pode ser movida
ou sincronizada inteira.

### `RenderMarkdown`

Monta o front matter linha por linha com `CultureInfo.InvariantCulture` (para que um Windows em português nunca
escreva `14,5` ou nomes de meses traduzidos):

| Linha | Escrita quando | Valor |
|---|---|---|
| `app:` | sempre | `YamlQuote(App)` |
| `title:` | título conhecido | `YamlQuote(Title)` |
| `start:`, `end:` | sempre | `yyyy-MM-ddTHH:mm:sszzz` (ISO 8601 com fuso) |
| `duration:` | sempre | `FormatTime(End - Start)` |
| `language:`, `model:` | sempre | entre aspas quando necessário |
| `runtime:` | conhecido | por exemplo `Cuda` |
| `audio:` | `KeepAudio` | a pasta da sessão |
| `audio_files:` | áudio salvo | uma lista YAML em estilo flow `["a.mp3", "a.me.mp3"]` |
| `generator: Earshot <version>` | sempre | o marcador |

Em seguida, o título `# Transcript <start> (<app>)[: <title>]`, a linha com o link do áudio,
`_No speech detected._` quando não há segmentos, e o corpo vindo de `Interleave`: cada linha de fala como
`**[hh:mm:ss] Speaker:** text`, cada captura de tela como `![Screenshot hh:mm:ss - Window](link)`, cada uma
seguida de uma linha vazia (uma quebra de parágrafo em Markdown).

### `Interleave`: onde as capturas de tela entram

```csharp
private static IEnumerable<(TranscriptSegment? Segment, TranscriptImage? Image)> Interleave(
    IReadOnlyList<TranscriptSegment> segments, IReadOnlyList<TranscriptImage>? images)
{
    var pending = new Queue<TranscriptImage>((images ?? []).OrderBy(i => i.Offset));
    for (var i = 0; i <= segments.Count; i++)
    {
        var before = i < segments.Count ? segments[i].Start : TimeSpan.MaxValue;
        while (pending.TryPeek(out var image) && image.Offset < before)
        {
            pending.Dequeue();
            yield return (null, image);
        }

        if (i < segments.Count)
        {
            yield return (segments[i], null);
        }
    }
}
```

Uma intercalação (merge) de duas listas ordenadas: uma captura de tela vem **antes do primeiro segmento que
começa depois dela**; uma feita exatamente quando um segmento começa vem depois desse segmento (`<`, não `<=`);
as que vêm depois do último segmento ficam no final (`i == segments.Count` usa `TimeSpan.MaxValue`). O commit
`88c79ec` fez os dois formatos usarem este único iterador. Teste:
`Screenshots_come_before_the_first_line_spoken_after_them_in_both_formats`.

### `RenderText`

Primeira linha `Transcript <start> - <end HH:mm> (<app>, <language>, <model>)[: <title>]`, linhas opcionais
`Audio:` e `Audio files:`, uma linha em branco, `(no speech detected)` quando vazia, uma linha por segmento
(`[hh:mm:ss] Speaker: text`) ou captura de tela (`[hh:mm:ss] Screenshot: link (Window)`), uma linha em branco e
`-- Generated by Earshot <version>`.

### Pequenos auxiliares

| Método | O que faz |
|---|---|
| `FormatTime(time)` | `hh:mm:ss` com horas além de 24 (`25:01:01`), negativo → `00:00:00`; `(int)TotalHours` + `\:mm\:ss`. |
| `TryParseTime(text, out time)` | `754`, `12:34` ou `1:02:34`; só a última parte pode ter casas decimais; minutos e segundos abaixo de 60. Usado por `earshot transcribe --from/--to`. |
| `RelinkAudio(transcript, old, new)` | Depois de `recordings move`: troca `audio: <old>` / `Audio: <old>` pela nova pasta (substituição exata de string). |
| `LinkAudioFiles(transcript, files)` | Depois de `recordings export`: insere `audio_files:` antes do marcador e o link `Audio:` depois do título (Markdown), ou `Audio files:` depois do cabeçalho (texto). Retorna false para um arquivo que não é do Earshot ou que já tem arquivos de áudio. Mantém as quebras de linha do arquivo. |
| `UnlinkAudioFiles(transcript)` | Antes de a retenção apagar o áudio de uma transcrição que fica: tira essas mesmas linhas, e mais nada. Mantém as quebras de linha e a data do arquivo. |
| `MarkdownAlt(image)` | `Screenshot hh:mm:ss - Window`, janela numa só linha, `\`, `[`, `]` escapados (eles encerrariam o texto alternativo). |
| `MarkdownLink(link)` | Link simples, ou `<link>` (sinais de menor/maior do CommonMark) quando tem espaços ou parênteses, com `<`/`>` codificados em porcentagem. |
| `OneLine(text)` | Reduz todo espaço em branco (incluindo quebras de linha em títulos de janela) a espaços simples. |

## `TranscriptFormat` (classe internal static partial)

[`TranscriptFormat.cs`](../../../../src/Earshot.Core/Output/TranscriptFormat.cs). Os padrões, num só
lugar:

```csharp
[GeneratedRegex(@"^\*\*\[(\d{2,}:\d{2}:\d{2})\] (.+?):\*\* (.*)$")]
internal static partial Regex MarkdownLine();

[GeneratedRegex(@"^\[(\d{2,}:\d{2}:\d{2})\] (?!Screenshot:)(.+?): (.*)$")]
internal static partial Regex TextLine();

[GeneratedRegex(@"^!\[Screenshot (\d{2,}:\d{2}:\d{2})(?: - (.*))?\]\(.*\)$")]
internal static partial Regex MarkdownScreenshot();

[GeneratedRegex(@"^Transcript (?<start>\d{4}-\d{2}-\d{2} \d{2}:\d{2}) - (?<end>\d{2}:\d{2}) \((?<app>.+?), (?<language>[^,]+), [^)]*\)(?:: (?<title>.+))?$")]
internal static partial Regex TextHeader();
```

- `[GeneratedRegex]` faz o compilador gerar o código de correspondência em tempo de build (rápido e seguro
  para trimming: o Earshot é publicado com trimming).
- `\d{2,}` para as horas: em teoria, uma reunião pode durar 100 horas.
- `(.+?):` é **preguiçoso** (lazy), então a pessoa que fala termina no primeiro `:` seguido do resto do padrão;
  um rótulo como `Me / Speaker 1` funciona, e um dois-pontos dentro do *texto* fica no texto.
- `(?!Screenshot:)` é um lookahead negativo: numa transcrição em texto, uma linha de captura de tela tem o
  mesmo formato de uma linha de fala com a pessoa "Screenshot", então ela é excluída explicitamente.

`TryParseLine(line, out time, out speaker, out text)` tenta Markdown e depois texto. `YamlQuote` escreve um
valor sem aspas quando ele tem só letras, dígitos, `-`, `_`, `.`; caso contrário, entre aspas duplas com `\` e
`"` escapados. `YamlUnquote` desfaz exatamente isso. (Não são uma implementação geral de YAML: veja
[Markdown e front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md) para o que isso significa.)

## `TranscriptFiles` e `RecentTranscripts`

[`TranscriptFiles.cs`](../../../../src/Earshot.Core/Output/TranscriptFiles.cs) (internal) lista os arquivos
`.md` e `.txt` em todas as subpastas. O commit `62ef4aa` fez dele o único listador, "cada chamador mantendo o
seu próprio tratamento de erros":

- `Enumerate(root, skipInaccessible: false)`: enumeração recursiva simples; uma pasta ilegível lança exceção
  (a biblioteca a captura e não mostra nada, em vez de uma lista parcial).
- `Enumerate(root, skipInaccessible: true)`: `EnumerationOptions { RecurseSubdirectories = true,
  IgnoreInaccessible = true }`; o `EnumerationOptions` do .NET também pula arquivos ocultos e de sistema por
  padrão. A retenção usa este (teste `Only_the_retention_skips_hidden_files`).
- `Meetings(root)`: sem os arquivos `.summary.md`.

Os arquivos são enumerados **sob demanda** (lazy), então a exceção (se houver) surge durante a iteração,
dentro do `try` do chamador.

[`RecentTranscripts.cs`](../../../../src/Earshot.Core/Output/RecentTranscripts.cs): `List(dir, count)` ordena por
`LastWriteTimeUtc`, do mais novo para o mais antigo; `Latest(dir)` dá um caminho. Ele não verifica o marcador
(serve para "abrir a última transcrição", uma operação barata).

## `MeetingSummary`

[`MeetingSummary.cs`](../../../../src/Earshot.Core/Output/MeetingSummary.cs). `1400-teams.md` →
`1400-teams.summary.md` (`PathOf`), e `IsSummary(path)`. O Earshot nunca escreve um resumo; quem escreve é a
skill `analyze-meeting`. O Earshot o trata como parte da reunião: ele não é listado como transcrição, é
pesquisado junto com ela, lido por `read_meeting` e apagado junto com ela pela retenção.

## `DetailsSource`, `MeetingDetails`, `MeetingDetailsFile`

[`MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs). Commit `9def4d5`: "Cada reunião
pode ter detalhes que facilitam encontrá-la semanas depois".

`DetailsSource`: `"agent"` (front matter do resumo do agente), `"local"` (um modelo neste computador) ou o id
de um provedor (`anthropic`, `openai`, `google`); `IsApi(source)`.

`MeetingDetails(Subject, Tags, People, Summary, Source, Model, CreatedAt)`:

| Membro | O que faz |
|---|---|
| `IsEmpty` | Sem assunto, tags, pessoas nem resumo. |
| `Text` | Todos os valores unidos por quebras de linha, para o texto pesquisado. |
| `Fill(other)` | Mantém os valores deste e pega os de `other` para o que estiver faltando. |
| `Clean(...)` | Reduz espaços em branco, descarta valores vazios e repetidos (comparados com `TranscriptLibrary.Normalize`, então `Ana` e `ána` são um só), remove `#` e aspas das pontas, e limita os tamanhos: assunto 120, resumo 600, 8 tags, 12 pessoas, 40 caracteres cada. Um valor longo demais é cortado no último espaço e ganha `…` ("modelos podem divagar"). |

`MeetingDetailsFile`:

- `PathOf(transcript)` → `<name>.details.json`; `IsDetails(path)`.
- `Load(transcript, summary, fromSummary, local)`: os detalhes do agente completados pelos do arquivo local.
  **O agente vence** (ele leu a reunião inteira com o contexto do usuário).
- `Read(transcript)`: desserializa o JSON em snake_case e o limpa. O `source` gravado só é aceito se tiver de 1
  a 40 letras/dígitos ASCII e não for `agent` (um arquivo editado à mão não pode se passar pelo do agente);
  caso contrário, vira `local`.
- `Write(transcript, details)`: por meio de `SafeFile.WriteAllTextAtomic`; `source` é omitido para detalhes
  locais.
- `FromSummary(summaryPath)`: lê as primeiras 60 linhas e interpreta o front matter; `CreatedAt` = a data de
  escrita do resumo.
- `ParseFrontMatter(lines)`: um pequeno leitor de YAML baseado em linhas. Ele aceita `key: value`, listas flow
  `[a, "b, c", 'd']` (vírgulas dentro de aspas mantidas, por `SplitFlow`), listas em bloco (`key:` seguido de
  linhas `- item`), escalares entre aspas duplas com os escapes `\"`, `\\`, `\n`, entre aspas simples com
  `''`, e escalares simples com um ` # comment` no final removido. Sinônimos: `subject`/`title`,
  `tags`/`keywords`, `people`/`participants`, `summary`/`abstract`. Um front matter que nunca fecha não é
  front matter (null).
- `Describe(details)`: `Subject · tag, tag` para a CLI.

A geração desses detalhes (modelo local ou API) está em [Core: detalhes](core-details.md).

## `TranscriptLibrary` (classe static partial)

[`TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs). "Lista, pesquisa e lê as
transcrições que o Earshot escreveu (arquivos sem o cabeçalho do Earshot ficam de fora), para `earshot search`
e o servidor MCP. A correspondência ignora maiúsculas/minúsculas e acentos."

### Records

| Record | Campos |
|---|---|
| `MeetingEntry` | `Path, App, Title, Start, Duration, Language, SummaryPath, Details` |
| `MatchedLine` | `Time, Speaker, Text, FromSummary` (horário e pessoa nulos para linhas do resumo) |
| `SearchHit` | `Meeting, Lines` (as melhores), `TotalMatches` (todas as linhas que correspondem) |
| `MeetingFilter` | `Since, Until, App, Limit = 20, AgentDetails = true, LocalDetails = true` |
| `TranscriptHeader` (`readonly record struct` privado) | `App, Title, Start, Duration, Language` |

### Lendo um arquivo: `Entry`, `TryParseMarkdownHeader`, `TryParseTextHeader`

`Entry(file, filter)` lê **só as primeiras 30 linhas** (`File.ReadLines(...).Take(30)`, que para de ler o
arquivo ali), encontra o resumo ao lado dele e então:

```csharp
var parsed = head.Length > 0 && head[0] == "---"
    ? TryParseMarkdownHeader(file, head, out var header)
    : TryParseTextHeader(file, head, out header);
```

`TryParseMarkdownHeader` encontra o `---` de fechamento, exige uma linha começando com `generator: Earshot`
**dentro** do front matter, divide cada linha no primeiro `:`, tira as aspas dos valores e lê `start` (usando
a data do arquivo como alternativa), `duration` (senão, desconhecida), `app`, `title`, `language`.
`GroupBy(...).First()` mantém a primeira de chaves duplicadas em vez de lançar exceção.

`TryParseTextHeader` compara a primeira linha com `TextHeader()` **e** exige `Generated by Earshot` numa das
últimas 3 linhas. O horário de término tem só `HH:mm`; uma reunião que passou da meia-noite (término antes do
início) recebe o dia seguinte.

`IsEarshotTranscript(file)` aplica as mesmas duas regras. O commit `4b647a6` fez a retenção usá-lo, de modo que
uma anotação que apenas *menciona* `generator: Earshot` no texto nunca é confundida com uma transcrição (teste
`RetentionTests.Notes_that_only_mention_the_marker_are_not_transcripts`).

### `Meetings`, `List`, `WithoutDetails`, `Describe`, `Read`

`Meetings(dir, filter)` enumera `TranscriptFiles.Meetings`, monta as entradas, filtra por `Since` / `Until`
(sobre o início da reunião) e por `App` (substring normalizada do app **ou** do título), e ordena da mais nova
para a mais antiga. É lazy: `List` pega `Math.Max(1, filter.Limit)`.

`WithoutDetails(dir, agentDetails, since, again)`: transcrições sem detalhes, **das mais antigas para as mais
novas** (na ordem em que foram gravadas), para `earshot details run` e o botão "Reuniões anteriores" do app.

`Describe(path)`: a entrada de uma reunião sem detalhes (usada pelo prompt dos detalhes).

`Read(dir, path)` é o relevante para a segurança, porque o servidor MCP lhe passa um caminho escolhido por um
agente:

```csharp
public static (MeetingEntry Meeting, string Transcript, string? Summary)? Read(string transcriptsDir, string path)
{
    var root = System.IO.Path.GetFullPath(transcriptsDir);
    var full = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(path) ? path : System.IO.Path.Combine(root, path));
    var inside = full.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    if (!inside || MeetingSummary.IsSummary(full) || Entry(new FileInfo(full), new MeetingFilter()) is not { } meeting)
    {
        return null;
    }

    var text = ReadAll(full);
    return text is null ? null : (meeting, text, meeting.SummaryPath is null ? null : ReadAll(meeting.SummaryPath));
}
```

- `GetFullPath` resolve `..` e `.` **antes** da verificação, então `transcripts\..\..\Windows\win.ini` vira
  `C:\Windows\win.ini` e é reprovado.
- A raiz ganha um separador no final antes do `StartsWith`, então `C:\T\transcripts-old\x.md` não está
  "dentro" de `C:\T\transcripts`.
- Mesmo dentro da pasta, o arquivo precisa ser uma **transcrição do Earshot** (caso contrário `Entry` retorna
  null), então as anotações privadas do usuário na mesma pasta nunca são servidas.
- Teste: `TranscriptLibraryTests.Reads_only_transcripts_inside_the_folder` e
  `McpServerTests.Reports_errors_without_stopping` (pede `C:\Windows\win.ini`).

### `Search`

```csharp
public static IReadOnlyList<SearchHit> Search(string transcriptsDir, string query, MeetingFilter filter, int linesPerMeeting = 5)
{
    var terms = Terms(query);
    if (terms.Count == 0)
    {
        return [];
    }

    var hits = new List<SearchHit>();
    foreach (var meeting in Meetings(transcriptsDir, filter))
    {
        var text = ReadAll(meeting.Path);
        var summary = meeting.SummaryPath is null ? null : ReadAll(meeting.SummaryPath);
        if (text is null)
        {
            continue;
        }

        var haystack = Normalize(string.Join('\n', meeting.App, meeting.Title, meeting.Details?.Text, text, summary));
        if (!terms.All(t => haystack.Contains(t, StringComparison.Ordinal)))
        {
            continue;
        }

        var lines = Lines(text, fromSummary: false).Concat(summary is null ? [] : Lines(WithoutFrontMatter(summary), fromSummary: true))
            .Select((line, order) => (line, order, score: terms.Count(t => Normalize(line.Text).Contains(t, StringComparison.Ordinal))))
            .Where(x => x.score > 0)
            .ToList();
        var best = lines
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.order)
            .Take(Math.Max(0, linesPerMeeting))
            .OrderBy(x => x.order)
            .Select(x => x.line)
            .ToList();
        hits.Add(new SearchHit(meeting, best, lines.Count));
        if (hits.Count >= Math.Max(1, filter.Limit))
        {
            break;
        }
    }

    return hits;
}
```

1. `Terms(query)`: a regex `"([^"]+)"|\S+` pega `"frases entre aspas"` inteiras e as outras palavras uma a uma;
   cada termo é normalizado; vazios e duplicados são descartados. `deploy "Nota Fiscal"` →
   `["deploy", "nota fiscal"]`.
2. Para cada reunião, da mais nova para a mais antiga: lê a transcrição e o resumo dela.
3. **Correspondência da reunião = E (AND)**: o texto normalizado pesquisado (app, título, detalhes,
   transcrição, resumo) precisa conter todos os termos. `Contains` com `StringComparison.Ordinal` basta porque
   os dois lados já foram normalizados.
4. **Ranking das linhas**: toda linha de fala da transcrição e toda linha não vazia do resumo (sem o front
   matter) recebe uma pontuação = quantos termos ela contém. As `linesPerMeeting` melhores linhas são escolhidas
   pela pontuação (empates: a mais cedo primeiro) e depois recolocadas na ordem de leitura.
5. `TotalMatches` conta toda linha com pelo menos um termo.
6. Para depois de `Limit` reuniões.

**Não há índice**: cada pesquisa lê os arquivos. São algumas dezenas de arquivos quando as transcrições
são apagadas depois de 30 dias, e mais a cada mês numa instalação nova, que as guarda para sempre; o `break` antecipado
mantém rápidas as consultas comuns.

### `Normalize`: ignorando acentos e maiúsculas/minúsculas

```csharp
public static string Normalize(string? text)
{
    if (string.IsNullOrEmpty(text))
    {
        return "";
    }

    var builder = new StringBuilder(text.Length);
    var space = false;
    foreach (var c in text.Normalize(NormalizationForm.FormD))
    {
        if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
        {
            continue;
        }

        if (char.IsWhiteSpace(c))
        {
            space = true;
            continue;
        }

        if (space && builder.Length > 0)
        {
            builder.Append(' ');
        }

        space = false;
        builder.Append(char.ToLowerInvariant(c));
    }

    return builder.ToString().Normalize(NormalizationForm.FormC);
}
```

`FormD` decompõe `ã` em `a` + um til combinante; as marcas combinantes (`NonSpacingMark`) são descartadas; as
letras viram minúsculas com a cultura invariante; qualquer sequência de espaço em branco (espaços, tabs, quebras
de linha) vira um espaço, e o espaço em branco no início e no fim desaparece. `"Reunião  de\nAlinhamento"` →
`"reuniao de alinhamento"`. Explicação completa e armadilhas:
[Normalização de texto e busca](../08-concepts/text-normalization-and-search.md).

### `ParseWhen`

Datas digitadas por uma pessoa ou por um agente: `today` / `hoje`, `yesterday` / `ontem`, `12h`, `7d`, `2w`,
`3m` (**meses**), `1y`, `2026-12-01` (início daquele dia, ou o seu último tick com `endOfDay`),
`2026-12-01 14:00`, ou qualquer coisa que `DateTimeOffset.TryParse` entenda com a cultura invariante. Null
quando não entende. `until` usa `endOfDay: true`, então `until: 2026-12-01` inclui aquele dia inteiro. Testes:
`Understands_dates_and_periods` (theory) e `Rejects_what_is_not_a_date` (`"last tuesday"`).

### `Lines`, `WithoutFrontMatter`, `ReadAll`

`Lines(text, fromSummary)` produz as linhas da transcrição interpretadas por `TranscriptFormat.TryParseLine`;
num resumo, toda outra linha não vazia (exceto `---`) também é uma linha. `WithoutFrontMatter` descarta o
cabeçalho de detalhes do agente (assim, uma pesquisa por uma tag mostra linhas reais do resumo, e não o YAML).
`ReadAll` retorna null em erros de E/S ou de acesso.

## `McpServer`

[`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs). "Um servidor Model Context Protocol
(JSON-RPC via stdio, uma mensagem por linha) que permite a agentes de IA listar, pesquisar e ler as
transcrições de reuniões do usuário e ver se o Earshot está gravando. Somente leitura, local e limitado à pasta
de transcrições. Com a detecção de tarefas ligada, também a transcrição ao vivo da reunião sendo gravada e as
tarefas encontradas nas reuniões." Adicionado pelo commit `3b30f8a`. Leia [JSON-RPC e MCP](../08-concepts/json-rpc-and-mcp.md)
antes.

### Quem o executa

`earshot mcp` (`McpCommand` em [`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs)).
O agente (Claude Code, Cursor...) inicia `earshot.exe mcp` como processo filho e conversa com ele pela entrada e
saída padrão:

```csharp
// stdout carries the protocol only: nothing else may be written to it.
var store = new ConfigStore();
var server = new McpServer(
    () => store.Load().Output.ExpandedTranscriptsDir,
    () => StatusFile.Read(),
    tasksEnabled: () => store.Load().TaskDetection.Enabled);
using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
await server.RunAsync(input, output, cancellationToken);
```

- A pasta de transcrições é uma **função**, chamada a cada requisição, então uma mudança de configuração vale
  sem reiniciar o servidor do agente.
- O status vem do `status.json` (escrito pelo gravador, outro processo).
- UTF-8 sem BOM nas duas direções; `NewLine = "\n"` porque o protocolo é uma mensagem JSON por linha.
- Quando o stdin **não** está redirecionado (uma pessoa digitou `earshot mcp` num terminal), ele mostra como
  conectá-lo: `earshot connect claude` ou `codex` e, para outras ferramentas, a entrada JSON de MCP com o caminho real do
  executável. Depois sai.

O construtor recebe `transcriptsDir`, uma função `status` opcional, uma função `now` opcional (os testes fixam
o horário) e uma função `tasksEnabled` opcional (`null` = desligada). Como a pasta, `TaskDetection.Enabled` é lido
do arquivo a cada pedido.

### `RunAsync`: o transporte

```csharp
public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
{
    while (!cancellationToken.IsCancellationRequested && await input.ReadLineAsync(cancellationToken) is { } line)
    {
        if (line.Trim().Length == 0)
        {
            continue;
        }

        if (Handle(line) is { } response)
        {
            await output.WriteLineAsync(response.AsMemory(), cancellationToken);
            await output.FlushAsync(cancellationToken);
        }
    }
}
```

Lê uma linha, responde, faz **flush** (o cliente está esperando no pipe; sem o flush, a resposta ficaria parada
no buffer). O loop termina quando o stdin fecha (`ReadLineAsync` retorna null): o agente fechou o servidor. As
requisições são tratadas uma de cada vez, em ordem.

### `Handle`: uma mensagem JSON-RPC

```csharp
public string? Handle(string message)
{
    JsonNode? request;
    try
    {
        request = JsonNode.Parse(message);
    }
    catch (JsonException)
    {
        return Error(null, -32700, "Parse error");
    }

    if (request is not JsonObject call)
    {
        return Error(null, -32600, "Invalid request");
    }

    if (call["method"] is not JsonValue methodValue || !methodValue.TryGetValue<string>(out var method))
    {
        return Error(call["id"], -32600, "Invalid request");
    }

    var id = call["id"];
    var parameters = call["params"] as JsonObject;
    if (id is null)
    {
        return null; // notifications/initialized, notifications/cancelled...
    }

    try
    {
        return method switch
        {
            "initialize" => Result(id, Initialize(parameters)),
            "ping" => Result(id, new JsonObject()),
            "tools/list" => Result(id, new JsonObject { ["tools"] = Tools(TasksEnabled) }),
            "tools/call" => Result(id, CallTool(parameters)),
            _ => Error(id, -32601, $"Method not found: {method}"),
        };
    }
    catch (ArgumentException ex)
    {
        return Error(id, -32602, ex.Message);
    }
}
```

| Etapa | Regra do JSON-RPC |
|---|---|
| Não é JSON | `-32700 Parse error`, `id: null`. |
| Não é um objeto (por exemplo, um array, um lote) | `-32600 Invalid request`. Lotes (batches) não são suportados (a revisão 2025-06-18 do MCP os removeu). |
| Sem `method` do tipo string | `-32600`, repetindo o id. |
| Sem `id` | Uma **notificação**: nenhuma resposta (`notifications/initialized`, `notifications/cancelled`). |
| Método conhecido | `Result(id, ...)` com o id copiado (`DeepClone`: um `JsonNode` só pode ter um pai). |
| Método desconhecido | `-32601 Method not found`. |
| `ArgumentException` (nome de ferramenta ausente ou desconhecido) | `-32602 Invalid params`. |

Usa-se `JsonNode` (o DOM do System.Text.Json) em vez de classes tipadas porque as mensagens são pequenas e o
formato delas varia conforme o método.

### `Initialize`

Responde com a versão do protocolo (a do cliente, se for uma de `2024-11-05`, `2025-03-26`, `2025-06-18`;
caso contrário, a mais recente), `capabilities.tools.listChanged = false` (o servidor nunca anuncia uma mudança, embora as ferramentas de
tarefas apareçam e sumam com `TaskDetection.Enabled`),
`serverInfo` (`earshot`, versão) e **`instructions`**: um texto curto que o cliente entrega ao modelo,
explicando as três ferramentas, os rótulos (`Me`, `Others`, `Speaker N`, nomes conhecidos) e que "nomes e
números podem ter sido mal ouvidos".

### `Tools`: as quatro ferramentas, e três para a detecção de tarefas

| Ferramenta | Argumentos | Resultado (`structuredContent`) |
|---|---|---|
| `search_meetings` | `query` (obrigatório), `since`, `until`, `app`, `limit` (padrão 10), `lines` (padrão 5) | `{ query, results: [ meeting + total_matching_lines + lines: [{ time, speaker, text, source }] ] }` |
| `list_meetings` | `since`, `until`, `app`, `limit` (padrão 20) | `{ meetings: [ meeting ] }` |
| `read_meeting` | `path` (obrigatório) | Dois conteúdos de texto: a transcrição inteira, depois `Summary (<file>):` + o resumo. |
| `recording_status` | — | `{ running, state, recording_app, recording_minutes, paused_until, waiting_for_transcription, transcribing, failed_transcriptions, last_transcript }` |
| `live_transcript` | `minutes` (padrão: a reunião inteira até agora) | Só texto: as linhas com horário do `live.md`. |
| `list_tasks` | `meeting` (`current`, ou o caminho de uma transcrição; padrão: as reuniões mais recentes), `limit` (padrão 5) | `{ meetings: [ { meeting, start, transcript, live, tasks: [ { id, title, time, requested_by, project, state } ] } ] }` |
| `get_task` | `id` (obrigatório) | Só texto: a tarefa (`AgentHandoff.Describe`) e as linhas da reunião em volta dela. |

As três últimas são listadas, e respondidas, **só enquanto `tasksEnabled()` é verdadeiro** (detecção de tarefas
ligada). Fora isso, `tools/list` dá as quatro primeiras e chamar uma ferramenta de tarefas é chamar uma ferramenta
desconhecida (`-32602`; teste `Lists_the_task_tools_only_while_detection_is_on`). Veja
[As ferramentas de tarefas](#as-ferramentas-de-tarefas) abaixo.

Um objeto "meeting" (`Meeting(m)`) tem `path`, `start`, `app`, `title`, `duration_minutes`, `language`,
`summary_path`, `subject`, `tags`, `people`, `about`. O `inputSchema` de cada ferramenta é um JSON Schema com
`additionalProperties: false` e inteiros com `minimum: 1`; cada uma tem `annotations: { readOnlyHint: true,
openWorldHint: false }`, para que os clientes saibam que ela não altera nada e não toca em nada fora dali.

### `CallTool` e os dois tipos de erro

```csharp
private JsonObject CallTool(JsonObject? parameters)
{
    var name = parameters?["name"]?.GetValue<string>() ?? throw new ArgumentException("Missing tool name.");
    var args = parameters["arguments"] as JsonObject ?? [];
    try
    {
        return name switch
        {
            "search_meetings" => Content(Search(args)),
            "list_meetings" => Content(List(args)),
            "read_meeting" => ReadMeeting(args),
            "recording_status" => Content(Status()),
            "live_transcript" when TasksEnabled => LiveTranscript(args),
            "list_tasks" when TasksEnabled => Content(ListTasks(args)),
            "get_task" when TasksEnabled => GetTask(args),
            _ => throw new ArgumentException($"Unknown tool: {name}"),
        };
    }
    catch (ToolException ex)
    {
        return new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ex.Message }),
            ["isError"] = true,
        };
    }
}
```

O MCP distingue **erros de protocolo** (a própria requisição está errada: ferramenta desconhecida → erro
JSON-RPC `-32602`) de **erros de ferramenta** (a ferramenta rodou mas falhou: data ruim, caminho não
encontrado → um resultado normal com `isError: true` e uma mensagem que o *modelo* pode ler e usar para agir,
por exemplo "Use list_meetings or search_meetings for paths"). A `ToolException` privada marca o segundo tipo.

`Content(data)` devolve tanto um bloco de texto (o JSON como string, para clientes que só leem texto) quanto
`structuredContent` (o mesmo objeto, para clientes da revisão 2025-06-18).

### Argumentos e limites

| Auxiliar | Regra |
|---|---|
| `String(args, name)` | Uma string JSON, sem espaços nas pontas; vazia → null. |
| `Integer(args, name)` | Um inteiro, ou um número de valor inteiro (`5.0`); qualquer outra coisa → null (usa-se o padrão). |
| `Filter(args, default)` | `since` (início do dia), `until` (fim do dia) por meio de `ParseWhen` (um formato desconhecido é um erro de ferramenta), `app`, `limit` limitado a **1–200**. |
| `lines` | `?? 5`; valores negativos não dão nenhuma linha. |

### `Status`

Lê o retrato do estado; se não houver nenhum ou se ele estiver velho (mais de 5 s), `{ "running": false }`. Caso
contrário, o estado, o app e os minutos só durante `Recording`, o fim da pausa, o tamanho da fila, se algo está
sendo transcrito, o número de reuniões que falharam e o caminho da última transcrição. Nenhum texto de
transcrição, assim como o próprio arquivo de status.

### As ferramentas de tarefas

Elas leem o que a [detecção de tarefas](core-task-detection.md) escreve. `Running()` é o snapshot de status quando
ele não está velho; a reunião sendo gravada é `Running()` com `State == Recording`, cujo `Tasks` (um
`TaskDetectionStatus`) traz os caminhos do `tasks.json` e do `live.md` dela.

| Ferramenta | Como responde |
|---|---|
| `live_transcript` | Lê `Tasks.LiveTranscript` (o `live.md` na pasta da gravação). Com `minutes`, mantém a linha de título e as linhas de no máximo esse tanto de minutos antes da última (horários lidos por `TranscriptFormat.TryParseLine` e `TranscriptWriter.TryParseTime`). Nada sendo gravado, ou sem arquivo: erro de ferramenta "No meeting is being recorded and transcribed live right now." |
| `list_tasks` | Sem `meeting`: `TaskStore.All(transcriptsDir, current)`, a reunião atual primeiro, depois os `*.tasks.json` dos mais novos aos mais antigos, `limit` limitado a **1–50**. `current`: a reunião sendo gravada, ou um erro de ferramenta. Um caminho: o `TaskStore.PathOf` de uma transcrição que o `TranscriptLibrary.Read` aceita (dentro da pasta, com o marcador), ou um erro de ferramenta. `live` é `true` até o `State` do arquivo ser `Done`; `state` é `new`, `sent` ou `dismissed`. |
| `get_task` | `TaskStore.FindTask` procura nos mesmos arquivos, dos mais novos aos mais antigos; um id desconhecido é um erro de ferramenta ("Use list_tasks for ids."). O texto é o `AgentHandoff.Describe` (título, reunião, horário, quem pediu, projeto, pasta, estado, descrição, citação, perguntas em aberto), depois "The meeting around it:" e as linhas de 2 minutos antes da tarefa até 1 minuto depois. Essas linhas vêm da transcrição quando ela está dentro da pasta de transcrições; senão, do `live.md`, e **só** para uma tarefa da reunião ainda em andamento (`State` diferente de `Done`), nunca para uma mais antiga. |

As ferramentas de tarefas vão um passo além de "limitado à pasta de transcrições": o `live.md` e o `tasks.json`
atual ficam na pasta da gravação. Os caminhos deles vêm do `status.json`, escrito pelo gravador, nunca do agente.

> 🧪 **Experimente.** Converse com o servidor à mão, numa pasta de dados vazia (nada seu é lido):
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-mcp-try"
> $exe = "$env:LOCALAPPDATA\Programs\Earshot\earshot.exe"   # adjust if installed elsewhere
> @(
>   '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}'
>   '{"jsonrpc":"2.0","method":"notifications/initialized"}'
>   '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
>   '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list_meetings","arguments":{}}}'
> ) | & $exe mcp
> Remove-Item Env:EARSHOT_HOME
> ```
> Voltam três respostas (a notificação não recebe nenhuma). A lista vem vazia: a pasta não tem transcrições.

## CLI: `earshot search` (`SearchCommand`)

[`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs). Monta a consulta (um argumento
com espaço é colocado de novo entre aspas, então `earshot search "nota fiscal"` continua sendo uma frase),
valida `--since` / `--until` com `ParseWhen`, chama `TranscriptLibrary.Search` com `--limit` (10) e `--lines`
(3), e imprime cada resultado: início, app, título, duração, número de linhas que correspondem, caminho,
detalhes e as melhores linhas.

- `Excerpt(text, terms, 160)`: para linhas longas, cerca de 160 caracteres em volta da primeira correspondência,
  com `…`.
- `Highlight(text, terms)`: marca os termos em amarelo **no texto original**, com acentos e tudo. Ele normaliza o
  texto caractere por caractere (`Normalize(c.ToString())` dá 0 ou 1 caractere), então as posições na string
  normalizada são as posições no original; depois escapa a marcação do Spectre (`[` → `[[`) em volta dos
  trechos marcados.

## E se...?

| Situação | O que acontece |
|---|---|
| Duas reuniões começam no mesmo minuto no mesmo app | A segunda transcrição é `...-2.md`; nada é sobrescrito. |
| O template não tem `{title}` e a reunião tem um nome | O nome continua no front matter (`title:`) e no título. |
| O título de uma janela contém uma quebra de linha ou colchetes | `OneLine` e o escape do texto alternativo mantêm o Markdown válido. |
| Uma captura de tela foi apagada antes do fim da reunião | Ela é pulada (`File.Exists`). |
| A pasta de transcrições guarda anotações `.md` do próprio usuário | Elas nunca são listadas, pesquisadas, servidas pelo MCP nem apagadas (sem marcador). |
| Uma anotação *menciona* `generator: Earshot` no texto | Continua não sendo uma transcrição: o marcador precisa estar dentro de um front matter que começa na linha 1. |
| O `start:` de uma transcrição foi apagado na edição | Usa-se a data da última escrita do arquivo. |
| Uma transcrição em texto passa da meia-noite | O término recebe o dia seguinte, então a duração continua positiva. |
| Um agente pede a `read_meeting` o arquivo `C:\Windows\win.ini` ou `..\..\x` | Erro de ferramenta ("No Earshot transcript at ..."), e o servidor continua rodando. |
| Um agente envia uma data como "last tuesday" | Erro de ferramenta explicando os formatos aceitos. |
| Um agente pede `limit: 10000` | Limitado a 200. |
| Um agente envia um método desconhecido | `-32601`; ferramenta desconhecida, `-32602`. |
| O Earshot não está rodando quando `recording_status` é chamado | `running: false` (sem arquivo de status, ou velho). |
| Um agente chama `get_task` com a detecção de tarefas desligada | `-32602 Unknown tool: get_task`; a ferramenta também não aparece em `tools/list`. |
| Um agente chama `live_transcript` entre duas reuniões | Erro de ferramenta: nenhuma reunião está sendo gravada e transcrita ao vivo. |
| `TaskDetection.Enabled` é ligado com um agente conectado | O próximo `tools/list` traz sete ferramentas; o servidor não manda notificação (`listChanged: false`). |
| O arquivo de configuração é editado enquanto um agente está conectado | A próxima requisição usa a nova pasta de transcrições. |

## Configurações que afetam este módulo

| Chave | Padrão | Validação | Efeito |
|---|---|---|---|
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | não vazia | Onde as transcrições são escritas e pesquisadas (variáveis de ambiente expandidas). |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | precisa renderizar (`ConfigValidator`) | Nome do arquivo e subpastas. Uma configuração que ainda tem o padrão antigo (sem `{title}`) é atualizada ao ser carregada. |
| `Output.Format` | `Markdown` | enum | `.md` com front matter, ou `.txt`. |
| `Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate` | `Me`, `Others`, `Speaker {n}` | `{n}` obrigatório | Os nomes das pessoas que falam escritos em cada linha. |
| `Output.TranscriptAudio`, `TranscriptAudioFormat` | `["Meeting"]`, `Mp3` | tipos conhecidos | Os arquivos de áudio apontados pela transcrição. |
| `Audio.KeepAudio` | `true` | — | Se a linha `audio:` aponta para a pasta da sessão. |
| `Details.FromSummary` | `true` | — | `earshot search` lê os detalhes do agente (`MeetingFilter.AgentDetails`). |
| `TaskDetection.Enabled` | `false` | — | O `earshot mcp` oferece `live_transcript`, `list_tasks` e `get_task`. |

Todas são lidas a cada escrita ou pesquisa, então valem sem reiniciar.

## Testes

| Classe de teste | O que ela prova |
|---|---|
| `TranscriptWriterTests` | Front matter e linhas das pessoas que falam (horas além de 1 h formatadas como `01:02:05`, aspas no texto mantidas); capturas de tela intercaladas de forma idêntica nos dois formatos, títulos de janela numa só linha; transcrições vazias dizem isso; casos-limite de `FormatTime`; o template é usado e os arquivos nunca são sobrescritos. |
| `TranscriptFormatTests` | Toda linha de fala em Markdown e em texto é lida de volta; capturas de tela em texto não são fala; uma captura de tela em Markdown dá horário e janela; o cabeçalho de texto dá a reunião; valores YAML entre aspas só quando necessário e lidos de volta (theory); outras linhas não são fala. |
| `TranscriptLibraryTests` | Cabeçalhos parciais ainda entram na lista e arquivos sem o marcador ficam de fora; mais novas primeiro, com os dados do cabeçalho; a pesquisa exige todos os termos, ignora acentos e lê os resumos; lê só transcrições dentro da pasta; datas e períodos (theory); reuniões sem detalhes vêm das mais antigas para as mais novas. |
| `McpServerTests` | `initialize` negocia a versão, a notificação não recebe resposta, quatro ferramentas somente leitura; resultados de search/list/read; erros de ferramenta vs. erros de protocolo (`-32601`, `-32602`, `-32700`); `recording_status` (12,6 minutos a partir de 754 s); uma resposta por linha, linhas em branco e notificações ignoradas. |
| `TaskMcpTests` | As ferramentas de tarefas aparecem (e respondem) só com a detecção ligada, depois das outras quatro; `get_task` dá a tarefa e só as linhas em volta dela; `list_tasks` lista o id dela; `live_transcript` com e sem `minutes`; um id desconhecido é um erro de ferramenta. |
| `TranscriptAudioTests` | Áudio ao lado da transcrição por padrão; interpretação dos tipos; mixagem; MP3 menor que WAV; faixas ausentes puladas; o escritor aponta para o áudio com o nome final; `LinkAudioFiles` cria o link uma vez e mantém as quebras de linha; a retenção apaga o áudio só junto com transcrições antigas; `TryParseTime` (theories); transcrições em texto também apontam para o áudio. |
| `TranscriptFilesTests` | Lista `.md`/`.txt` recursivamente, deixando os resumos para o chamador; só a variante da retenção pula arquivos ocultos. |

## Autoavaliação

1. Como o Earshot distingue as suas próprias transcrições das anotações do usuário na mesma pasta?
   <details><summary>Resposta</summary>Markdown: a linha 1 é <code>---</code> e uma linha começando com
   <code>generator: Earshot</code> está dentro desse front matter. Texto: a primeira linha corresponde ao padrão
   <code>TextHeader</code> e uma das três últimas linhas contém <code>Generated by Earshot</code>.</details>

2. Por que `UniqueBase` também verifica se existe uma *pasta* com o nome candidato?
   <details><summary>Resposta</summary>Uma pasta com o nome da transcrição guarda as capturas de tela dela; ela
   pode pertencer a outra reunião (ou ter sido reservada por uma que está sendo gravada). Reaproveitar o nome
   misturaria as imagens de duas reuniões.</details>

3. Uma captura de tela é feita exatamente em 00:00:20 e uma linha começa em 00:00:20. Qual vem primeiro?
   <details><summary>Resposta</summary>A linha. <code>Interleave</code> só emite uma imagem quando o deslocamento
   dela é estritamente menor que o início do próximo segmento.</details>

4. Qual é a diferença entre um erro JSON-RPC e um resultado com `isError: true` no `McpServer`?
   <details><summary>Resposta</summary>O erro JSON-RPC significa que a requisição estava errada no nível do
   protocolo (erro de parse, método desconhecido, ferramenta desconhecida). <code>isError: true</code> é um
   resultado normal dizendo que a ferramenta rodou e falhou (data ruim, caminho não encontrado), com uma mensagem
   destinada ao modelo.</details>

5. Por que `Read` chama `GetFullPath` antes de `StartsWith`, e por que acrescentar um separador à raiz?
   <details><summary>Resposta</summary><code>GetFullPath</code> resolve <code>..</code>, então uma fuga por
   caminho relativo não passa na verificação; o separador impede que uma pasta irmã cujo nome começa com o mesmo
   texto (<code>transcripts-old</code>) conte como estando dentro.</details>

6. Por que `earshot search "reuniao"` encontra "Reunião"?
   <details><summary>Resposta</summary>Tanto os termos da consulta quanto o texto pesquisado passam por
   <code>Normalize</code>: decomposição FormD, marcas combinantes removidas, minúsculas com a cultura invariante,
   espaços em branco reduzidos.</details>

7. Por que a pasta de transcrições é passada ao `McpServer` como um `Func<string>` em vez de uma string?
   <details><summary>Resposta</summary>Ela é lida a cada requisição (<code>store.Load()</code>), então uma mudança
   de configuração tem efeito enquanto o agente mantém o mesmo processo do servidor rodando.</details>
