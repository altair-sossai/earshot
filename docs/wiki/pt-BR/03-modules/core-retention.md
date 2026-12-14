# Core: retenção (`Retention`)

[← Core: plataforma](core-platform.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Core: atualizações →](core-updates.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/Retention/`](../../../../src/Earshot.Core/Retention/)

```
Retention/
└── RetentionService.cs   ← RetentionResult; apaga as transcrições antigas do Earshot (e o que pertence a elas), as gravações antigas já concluídas e as listas de tarefas antigas
```

Peças fora da pasta que participam do mesmo recurso:

| Peça | Papel aqui |
|---|---|
| [`Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) (`RetentionLoopAsync`) | Executa a retenção na inicialização e depois a cada hora enquanto o gravador está rodando. |
| [`Cli/Commands/CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs) | `earshot cleanup [--dry-run] [--days N]`: executa uma vez, manualmente. |
| [`Cli/Commands/RetryCommand.cs`](../../../../src/Earshot.Cli/Commands/RetryCommand.cs) | `earshot retry --discard`: a única forma de apagar gravações que falharam. |
| [`Core/Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) | `RetentionOptions`: `Days`, `DeleteTranscripts`, `DeleteTranscriptAudio`, `DeleteAudio`. |
| [`Core/Output/TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs), `TranscriptFiles.cs`, `TranscriptWriter.cs`, `MeetingSummary.cs`, `MeetingDetails.cs` | A regra do marcador, a listagem de arquivos, a pasta de capturas de tela, os arquivos complementares. Veja [Core: saída](core-output.md). |
| [`Core/TaskDetection/TaskFile.cs`](../../../../src/Earshot.Core/TaskDetection/TaskFile.cs) | `TaskStore.All` (todo `*.tasks.json` sob a pasta de transcrições), `TaskStore.Load`, `TaskStore.PathOf`; `TaskDetectionOptions.KeepDays`. Veja [Detecção de tarefas](core-task-detection.md). |
| [`Core/Audio/MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) | `FilesOf(transcript)`: o áudio salvo ao lado de uma transcrição. |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) | `SessionStore.All()` e `SessionStatus`. Veja [Core: pipeline](core-pipeline.md). |
| [`Core/SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs) | `SafeFile.Try`: uma exclusão que falha (arquivo bloqueado, protegido, já removido) retorna false em vez de lançar exceção. |
| [`Core/Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs) | `Log.Prune(days)`: os arquivos de log antigos vão embora no mesmo prazo. |
| Testes | [`tests/Earshot.Tests/Retention/RetentionTests.cs`](../../../../tests/Earshot.Tests/Retention/RetentionTests.cs), além de `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` e `TranscriptFilesTests.Only_the_retention_skips_hidden_files`. |

## Para que serve

> 📖 **Do zero:** [Markdown e front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md) (como o marcador é encontrado) e [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md) (por que uma exclusão pode falhar e não pode derrubar o programa).

O Earshot grava todas as reuniões, todos os dias. Sem limpeza, um ano de reuniões dá cerca de 230 MB de WAV por
hora de reunião (README, "Going back to the audio"), além de MP3s, capturas de tela e transcrições. Reuniões
também são sensíveis: guardá-las para sempre é um risco à privacidade. Por isso o Earshot apaga o que tem mais de
**30 dias**. Numa instalação nova isso é só o áudio (as gravações e os MP3s ao lado das transcrições): os textos são
pequenos, são o que as pessoas voltam a consultar e ficam até o usuário decidir outra coisa. Uma configuração salva
antes de `DeleteTranscriptAudio` existir continua significando o que significava: as transcrições também vão embora.

Apagar arquivos automaticamente numa pasta que o usuário também usa é perigoso. Todo o desenho deste módulo
gira em torno do **que ele nunca pode apagar**:

- um arquivo na pasta de transcrições que o Earshot não escreveu (as anotações do usuário, um resumo que ele editou);
- uma gravação que ainda não foi transcrita (`Pending`, `Recording`, `Transcribing`);
- uma gravação cuja transcrição **falhou** (o áudio é tudo o que existe dela: o commit `1faac82` mudou isso depois que
  o áudio de uma reunião que falhou foi apagado 30 dias depois sem nenhuma transcrição);
- uma pasta de capturas de tela que também contém um arquivo do usuário;
- a lista de tarefas de uma reunião que ainda não terminou (o `State` dela não é `Done`).

```mermaid
flowchart TD
    Run["RetentionService.Run(options, now, dryRun)"] --> K{"TaskDetection.KeepDays > 0?"}
    K -- sim --> TL["DeleteOldTaskLists: *.tasks.json, State == Done, início < now - KeepDays"]
    TL --> D{"Days > 0?"}
    K -- não --> D
    D -- não --> Nothing["retorna (só as listas de tarefas)"]
    D -- sim --> Cut["cutoff = now - Days"]
    Cut --> T{"DeleteTranscripts?"}
    T -- sim --> OT["OldTranscripts: .md/.txt, última gravação < cutoff, IsEarshotTranscript"]
    OT --> Each["apaga transcrição + capturas + áudio + resumo + detalhes + tarefas"]
    Each --> Empty["RemoveEmptyDirectories (não no dry run)"]
    T -- não --> TA{"DeleteTranscriptAudio?"}
    TA -- sim --> AF["DeleteOldTranscriptAudio: o áudio ao lado das transcrições antigas, e os links para ele"]
    AF --> Log
    Cut --> A{"DeleteAudio?"}
    A -- sim --> OS["SessionStore.All(): Status == Done e terminou < cutoff"]
    OS --> Dir["apaga a pasta da sessão"]
    Empty --> Log["Log.Prune(Days) + linha de resumo no log (não no dry run)"]
    Dir --> Log
```

## `RetentionResult` (record)

```csharp
public sealed record RetentionResult(IReadOnlyList<string> Transcripts, IReadOnlyList<string> Sessions, long Bytes, IReadOnlyList<string>? Tasks = null, IReadOnlyList<string>? Audio = null)
{
    public IReadOnlyList<string> TaskLists => Tasks ?? [];

    public IReadOnlyList<string> AudioFiles => Audio ?? [];

    public int Count => Transcripts.Count + Sessions.Count + TaskLists.Count + AudioFiles.Count;
}
```

As transcrições e pastas de sessão apagadas (ou que *seriam* apagadas, num dry run (simulação)), e os bytes liberados. `Bytes`
inclui os complementos (capturas de tela, áudio, resumo, detalhes, tarefas) de cada transcrição. `TaskLists` traz as
listas de tarefas apagadas **sozinhas** (mais antigas que `TaskDetection.KeepDays`); a lista de tarefas de uma
transcrição apagada vai junto com ela e não aparece ali. `AudioFiles` é a mesma coisa para o áudio apagado ao lado de
transcrições que foram **mantidas** (`DeleteTranscriptAudio`). `Tasks` e `Audio` são opcionais, então as formas antigas
continuam compilando.

## `RetentionService` (static partial class)

[`RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs). Seu histórico: adicionado junto com a
diarização no commit `2f8c862` ("deletes old transcripts written by Earshot and old finished recordings,
hourly while running; never deletes other files or untranscribed sessions"), ensinado a apagar capturas de tela
(`6799fa8`), arquivos de áudio (`18d918e`), resumos (`37f142e`) e detalhes (`9def4d5`) junto com a transcrição,
a manter as reuniões que falharam (`1faac82`), reestruturado em torno de um único `Deleter` (`d3a1c32`) e passou a compartilhar a
regra do marcador da lista de reuniões (`4b647a6`).

### `Run`: linha por linha

```csharp
public static RetentionResult Run(EarshotOptions options, DateTimeOffset now, bool dryRun = false)
{
    var retention = options.Retention;
    var deleter = new Deleter(dryRun);
    var tasks = new List<string>();
    long bytes = 0;
    if (options.TaskDetection.KeepDays > 0)
    {
        try
        {
            bytes += DeleteOldTaskLists(options.Output.ExpandedTranscriptsDir, now - TimeSpan.FromDays(options.TaskDetection.KeepDays), deleter, tasks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The task lists are a side matter: the transcripts and recordings below are still cleaned up.
            Log.Warning($"Retention: could not go through the task lists: {ex.Message}");
        }
        if (!dryRun && tasks.Count > 0)
        {
            Log.Info($"Retention: deleted the tasks of {tasks.Count} meeting(s) older than {options.TaskDetection.KeepDays} day(s).");
        }
    }

    if (retention.Days <= 0)
    {
        return new RetentionResult([], [], bytes, tasks);
    }

    var cutoff = now - TimeSpan.FromDays(retention.Days);
    var transcripts = new List<string>();
    var sessions = new List<string>();
    var audio = new List<string>();
    if (retention.DeleteTranscripts)
    {
        bytes += DeleteOldTranscripts(options.Output.ExpandedTranscriptsDir, cutoff, deleter, transcripts);
    }
    else if (retention.DeleteTranscriptAudio)
    {
        bytes += DeleteOldTranscriptAudio(options.Output.ExpandedTranscriptsDir, cutoff, deleter, audio);
    }

    if (retention.DeleteAudio)
    {
        bytes += DeleteOldRecordings(options.Output.ExpandedAudioDir, cutoff, deleter, sessions);
    }

    if (!dryRun)
    {
        Log.Prune(retention.Days);
        if (transcripts.Count + sessions.Count + audio.Count > 0)
        {
            Log.Info($"Retention: deleted {transcripts.Count} transcript(s), {audio.Count} audio file(s) of kept transcripts and {sessions.Count} recording(s) older than {retention.Days} day(s).");
        }
    }

    return new RetentionResult(transcripts, sessions, bytes, tasks, audio);
}
```

0. **Primeiro as listas de tarefas**, com o seu próprio prazo (`TaskDetection.KeepDays`, 0 = desligado) e o seu
   próprio corte. O `try`/`catch` faz delas um assunto à parte: uma `IOException` ou `UnauthorizedAccessException`
   ao percorrê-las vira um aviso, e as transcrições e gravações continuam sendo limpas. A linha de log delas é separada.
1. `var retention = options.Retention` — a seção é lida **uma vez só**: se a configuração for recarregada
   durante a execução (`LiveConfig` troca seções), a execução continua consistente.
2. `Days <= 0` significa "manter para sempre" (a validação aceita de 0 a 3650): só as listas de tarefas (se houver) são devolvidas.
3. `cutoff = now - Days`. `now` é um parâmetro, e não `DateTimeOffset.Now` lá dentro, então os testes passam uma data fixa
   (`2026-12-20 12:00 UTC` em `RetentionTests`).
4. Um único `Deleter` para a execução inteira: ele é o único que sabe se isto é um dry run.
5. Transcrições, depois gravações, cada uma atrás da sua própria chave. Quando as transcrições são mantidas,
   `DeleteTranscriptAudio` ainda apaga o áudio ao lado das antigas; quando são apagadas, o áudio vai junto de qualquer jeito.
6. Só uma execução real poda os logs (`Log.Prune(Days)` apaga arquivos `earshot-*.log` mais antigos que o mesmo
   prazo) e escreve uma linha no log, e só quando algo foi apagado (assim a execução de hora em hora não enche o
   log de "deleted 0").

### `DeleteOldTranscripts`

```csharp
private static long DeleteOldTranscripts(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var file in OldTranscripts(root, cutoff))
    {
        var size = file.Length;
        if (deleter.Delete(file))
        {
            deleted.Add(file.FullName);
            bytes += size + DeleteScreenshots(file.FullName, deleter) + DeleteAudioFiles(file.FullName, deleter) + deleter.DeleteIfExists(MeetingSummary.PathOf(file.FullName)) + deleter.DeleteIfExists(MeetingDetailsFile.PathOf(file.FullName)) + deleter.DeleteIfExists(TaskDetection.TaskStore.PathOf(file.FullName));
        }
    }

    if (!deleter.DryRun)
    {
        RemoveEmptyDirectories(root);
    }

    return bytes;
}
```

- O tamanho é lido **antes** da exclusão (depois dela, `FileInfo.Length` lançaria exceção).
- Os complementos são apagados **só se a própria transcrição foi apagada**: uma transcrição bloqueada (aberta
  num editor) mantém suas capturas de tela, áudio, resumo, detalhes e tarefas, e é tentada de novo na próxima hora.
- O que pertence a `2026-12-05\1400-teams.md`:

| Complemento | Caminho | Regra |
|---|---|---|
| Capturas de tela | `1400-teams\*.png` | Só PNGs com nome de timestamp (`DeleteScreenshots`). |
| Áudio | `1400-teams.mp3`, `.me.mp3`, `.others.mp3` (ou `.wav`) | `MeetingAudioExporter.FilesOf`. |
| Resumo | `1400-teams.summary.md` | `MeetingSummary.PathOf`. |
| Detalhes | `1400-teams.details.json` | `MeetingDetailsFile.PathOf`. |
| Tarefas | `1400-teams.tasks.json` | `TaskStore.PathOf` ([detecção de tarefas](core-task-detection.md)). |

- Depois do laço, `RemoveEmptyDirectories` remove as pastas de data (e quaisquer outras pastas) que ficaram vazias,
  das mais profundas para as mais rasas (`OrderByDescending(d => d.Length)`: um caminho mais longo nunca é pai de um mais curto, então
  as filhas são visitadas antes das pais).

### `OldTranscripts` e a verificação do marcador

```csharp
private static IEnumerable<FileInfo> OldTranscripts(string root, DateTimeOffset cutoff)
{
    if (!Directory.Exists(root))
    {
        return [];
    }

    return TranscriptFiles.Enumerate(root, skipInaccessible: true)
        .Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime && IsEarshotTranscript(f.FullName))
        .ToList();
}

public static bool IsEarshotTranscript(string path)
{
    if (MeetingSummary.IsSummary(path))
    {
        return false; // an agent may copy the transcript's front matter into it
    }

    try
    {
        return TranscriptLibrary.IsEarshotTranscript(new FileInfo(path));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
    {
        return false;
    }
}
```

- `skipInaccessible: true`: uma pasta que não pode ser lida é pulada, assim como **arquivos ocultos e de sistema**
  (o padrão do `EnumerationOptions` do .NET), que um usuário não esperaria ver apagados.
- A **idade** de uma transcrição é a **data da última gravação** do arquivo, e não a data da reunião no cabeçalho. Ler
  a data de um arquivo é barato; a verificação do marcador lê o arquivo, então ela vem em segundo lugar no `&&`.
- `.ToList()` materializa a lista **antes** de qualquer coisa ser apagada: apagar enquanto se enumera uma pasta
  pode fazer a enumeração pular ou repetir entradas.
- `IsEarshotTranscript` é a regra de segurança:
  1. Um `.summary.md` nunca é uma transcrição (um agente pode copiar o front matter da transcrição, marcador
     incluído, para o resumo: teste `The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself`).
  2. Caso contrário, **a mesma regra da lista de reuniões** (`TranscriptLibrary.IsEarshotTranscript`, commit
     `4b647a6`): Markdown com `generator: Earshot` dentro de um front matter que começa na linha 1, ou um arquivo de texto
     cuja primeira linha é o cabeçalho do Earshot e cujas últimas linhas trazem `Generated by Earshot`. Assim, "anotações que só
     mencionam o marcador não são transcrições" (teste com esse nome, com três anotações capciosas).
  3. Qualquer erro de leitura ou de parsing → "não é nosso" → mantido. **Na dúvida, mantenha.**

### `DeleteOldTranscriptAudio`

```csharp
long bytes = 0;
foreach (var transcript in TranscriptFiles.Enumerate(root, skipInaccessible: true).Where(f => f.LastWriteTimeUtc < cutoff.UtcDateTime).ToList())
{
    // The audio first: every transcript ever kept is looked at each time, and few of them still have any.
    var files = MeetingAudioExporter.FilesOf(transcript.FullName).Select(f => new FileInfo(f)).ToList();
    if (files.Count == 0 || !IsEarshotTranscript(transcript.FullName))
    {
        continue;
    }

    // The links first: a transcript that cannot be changed now (open in another program) keeps its audio until next time.
    if (!deleter.DryRun && !SafeFile.Try(() => TranscriptWriter.UnlinkAudioFiles(transcript.FullName)))
    {
        Log.Warning($"Retention: {transcript.Name} could not be changed; its audio stays for now.");
        continue;
    }

    foreach (var file in files) { /* deleter.Delete(file), add to deleted, sum the bytes */ }
}
```

Só roda quando as transcrições são mantidas. A idade e a regra do marcador são as de `OldTranscripts`; o que muda é o
que vai embora: os arquivos `.mp3`/`.wav`, e não a transcrição, as capturas de tela, o resumo ou os detalhes. Como
agora as transcrições se acumulam para sempre, a pergunta barata ("tem áudio?") vem antes de ler o arquivo atrás do
marcador. Os links para o áudio no topo da transcrição saem antes (`UnlinkAudioFiles`, que mantém a data do arquivo, para a
transcrição não parecer recente). Quando ela não pode ser mudada, porque outro programa a tem aberta, o áudio dela espera
a próxima execução.

### `DeleteOldTaskLists`

```csharp
private static long DeleteOldTaskLists(string root, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var path in TaskDetection.TaskStore.All(root))
    {
        var file = new FileInfo(path);
        if (!file.Exists || TaskDetection.TaskStore.Load(path) is not { } list || list.State != TaskDetection.TaskFileState.Done)
        {
            continue;
        }

        var started = list.StartedAt != default ? list.StartedAt : new DateTimeOffset(file.LastWriteTimeUtc);
        if (started >= cutoff)
        {
            continue;
        }

        var size = file.Length;
        if (deleter.Delete(file))
        {
            deleted.Add(path);
            bytes += size;
        }
    }

    return bytes;
}
```

- `TaskStore.All(root)` lista todo `*.tasks.json` sob a pasta de transcrições, os mais novos primeiro. Ele enumera
  com `IgnoreInaccessible = true`, então uma pasta que não pode ser lida (`System Volume Information` quando a pasta
  de transcrições é a raiz de um drive) é pulada em vez de lançar exceção. Uma pasta inexistente dá uma lista vazia.
- Só um arquivo que o `TaskStore.Load` consegue ler como lista de tarefas é tocado; qualquer outro com esse sufixo
  fica onde está.
- Só uma reunião que **terminou** (`State == Done`, o arquivo já movido para o lado da transcrição): uma reunião
  ainda sendo gravada ou transcrita mantém a sua lista.
- A idade é o **início** da reunião (`StartedAt`), ou a data de modificação do arquivo quando não há início.
- Só a lista de tarefas vai embora: a transcrição fica (teste
  `Task_lists_go_after_their_own_days_even_when_the_transcripts_stay`).

### `DeleteScreenshots`

```csharp
private static long DeleteScreenshots(string transcriptPath, Deleter deleter)
{
    var directory = TranscriptWriter.ImagesDirectory(transcriptPath);
    if (!Directory.Exists(directory))
    {
        return 0;
    }

    var bytes = deleter.DeleteAll(new DirectoryInfo(directory).EnumerateFiles("*.png").Where(f => ScreenshotName().IsMatch(f.Name)).ToList());
    if (!deleter.DryRun && !Directory.EnumerateFileSystemEntries(directory).Any())
    {
        SafeFile.Try(() => Directory.Delete(directory));
    }

    return bytes;
}

[GeneratedRegex(@"^\d{2,}-\d{2}-\d{2}(-\d+)?\.png$", RegexOptions.IgnoreCase)]
private static partial Regex ScreenshotName();
```

Só são apagados os arquivos com nome de captura de tela do Earshot: `00-12-34.png`, ou `00-12-34-2.png` quando duas foram
tiradas no mesmo segundo (`FileNameTemplate.MakeUnique`). Um `diagram.png` que o usuário colocou na pasta é
mantido, e aí a pasta também é mantida (ela não está vazia). Teste:
`What_belongs_to_an_old_transcript_goes_with_it_and_a_dry_run_counts_the_same`.

### `DeleteOldRecordings`

```csharp
private static long DeleteOldRecordings(string audioDir, DateTimeOffset cutoff, Deleter deleter, List<string> deleted)
{
    long bytes = 0;
    foreach (var session in new SessionStore(audioDir).All())
    {
        // Failed meetings have no transcript yet: their audio is all there is, so it waits for a retry
        // ("earshot retry") or an explicit discard ("earshot retry --discard").
        if (session.Status != SessionStatus.Done || (session.EndedAt ?? session.StartedAt) >= cutoff)
        {
            continue;
        }

        var size = DirectorySize(session.Directory);
        if (deleter.DeleteDirectory(session.Directory))
        {
            deleted.Add(session.Directory);
            bytes += size;
        }
    }

    return bytes;
}
```

- **Só** sessões `Done` são apagadas. `Recording`, `Pending`, `Transcribing` e `Failed` são sempre mantidas,
  seja qual for a idade (teste `Deletes_old_finished_recordings_but_never_pending_or_failed_ones`).
- A idade de uma gravação é o seu **fim** (`EndedAt`), ou o seu início quando o fim é desconhecido.
- `SessionStore.All()` só retorna pastas com um `session.json` válido: uma pasta que o Earshot não reconhece
  dentro da pasta de gravações nunca é tocada.
- A pasta da sessão vai inteira: `me.wav`, `others.wav`, `session.json`, os caches (`*.chunks.json`,
  `*.diarization.json`) e as impressões de voz.

### O `Deleter` (classe aninhada privada): um único lugar para o dry run

```csharp
private sealed class Deleter(bool dryRun)
{
    public bool DryRun { get; } = dryRun;

    public bool Delete(FileInfo file) => DryRun || SafeFile.Try(file.Delete);

    public bool DeleteDirectory(string directory) => DryRun || SafeFile.Try(() => Directory.Delete(directory, recursive: true));

    public long DeleteAll(IEnumerable<FileInfo> files) { /* sums the sizes of the files it deleted */ }

    public long DeleteIfExists(string path) { /* "1400-teams.summary.md", "1400-teams.details.json" */ }
}
```

`DryRun || ...` faz curto-circuito: num dry run nada é chamado e toda exclusão "dá certo". Assim, **o mesmo
caminho de código** conta arquivos e bytes nos dois modos, e o teste verifica que um dry run informa exatamente o que a
execução real apaga em seguida (`Assert.Equal(... dry ..., ... real ...)`). Antes do commit `d3a1c32`, cada auxiliar
(`DeleteScreenshots`, `DeleteAudioFiles`, `DeleteSummary`, `DeleteDetails`...) recebia um `bool dryRun` e
repetia o seu próprio `dryRun || SafeFile.Try(...)`; o `Deleter` mantém essa decisão num só lugar, então um novo tipo
de arquivo complementar não tem como esquecê-la.

`SafeFile.Try` transforma `IOException` e `UnauthorizedAccessException` em `false`: um arquivo em uso (um MP3
tocando, uma transcrição aberta num editor que a bloqueia) é pulado nesta hora e tentado de novo na seguinte.

### `RemoveEmptyDirectories` e `DirectorySize`

`RemoveEmptyDirectories(root)` percorre todas as subpastas da pasta de transcrições, das mais profundas para as mais rasas, e apaga
as que não têm nenhuma entrada. `DirectorySize` soma todos os arquivos de uma pasta de sessão.

## Quando roda (agenda)

```csharp
private static async Task RetentionLoopAsync(EarshotOptions options, CancellationToken cancellationToken)
{
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                if (options.Retention.Days > 0 || options.TaskDetection.KeepDays > 0)
                {
                    await Task.Run(() => RetentionService.Run(options, DateTimeOffset.Now), cancellationToken);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning($"Retention cleanup failed: {ex.Message}");
            }

            await Task.Delay(TimeSpan.FromHours(1), cancellationToken);
        }
    }
    catch (OperationCanceledException)
    {
    }
}
```

Em [`RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs): **na inicialização e depois a cada hora**,
numa thread do thread pool (`Task.Run`, para que uma pasta grande nunca atrase os outros laços do gravador). `options` é
o objeto vivo, recarregável, então um novo `Retention.Days` ou `TaskDetection.KeepDays` vale a partir da próxima execução de hora em hora. Uma falha de E/S é um
aviso, e o laço continua. O app e o `earshot cleanup` não precisam que o gravador esteja rodando.

`earshot cleanup` ([`CleanupCommand.cs`](../../../../src/Earshot.Cli/Commands/CleanupCommand.cs)):

| Opção | Efeito |
|---|---|
| `--dry-run` | Lista linhas "would delete" e o total, não apaga nada. |
| `--days N` | Substitui `Retention.Days` só nesta execução (precisa ser pelo menos 1; o arquivo não é alterado). `TaskDetection.KeepDays` não é substituído. |

Ele imprime cada caminho (transcrições, áudio das transcrições mantidas, gravações, depois listas de tarefas) e um resumo em MB
(`Bytes / (1024 × 1024)`); o resumo cita só os tipos que estão ligados. Com `Days = 0` (e sem `--days`) **e**
`TaskDetection.KeepDays = 0` ele avisa que a retenção está desativada e sai.

> 🧪 **Experimente.** Veja o que a retenção apagaria, sem apagar nada:
> ```powershell
> earshot cleanup --dry-run
> earshot cleanup --dry-run --days 7
> ```
> Os dois só leem. (Sem `--dry-run` ele apaga de verdade, então mantenha a flag.)

## O que nunca é apagado (resumo)

| Mantido | Por quê |
|---|---|
| Arquivos na pasta de transcrições sem o marcador do Earshot | Não são do Earshot. |
| Arquivos `.summary.md` sozinhos (a transcrição deles é recente, ou foi apagada à mão) | Nunca são transcrição; só são apagados junto com uma. |
| Arquivos ocultos e de sistema, pastas ilegíveis | Pulados pela enumeração. |
| PNGs sem nome de timestamp, e a pasta deles | Arquivos do próprio usuário. |
| Gravações `Recording`, `Pending`, `Transcribing` | Ainda não transcritas. |
| Gravações `Failed` | O áudio é tudo o que existe delas: tentar de novo ou `earshot retry --discard`. |
| Qualquer coisa bloqueada ou protegida | `SafeFile.Try`: tentada de novo na próxima hora. |
| A lista de tarefas de uma reunião que ainda não terminou (`State` diferente de `Done`) | O gravador e o app ainda escrevem nela. |
| As transcrições, quando `DeleteTranscripts = false` (uma instalação nova) | Só o áudio delas vai embora, com `DeleteTranscriptAudio`, e os links para ele. |
| Tudo, quando `Days = 0` e `TaskDetection.KeepDays = 0` | "Manter para sempre". |

## E se...?

| Situação | O que acontece |
|---|---|
| O usuário edita uma transcrição antiga | A data da última gravação agora é recente: ela é mantida por mais `Days` dias (a gravação, cuja idade conta a partir do fim, ainda pode ir embora). |
| Uma transcrição está aberta e bloqueada | Ela é pulada, com todos os complementos, e tentada de novo na próxima hora. |
| `recordings export` adiciona links de áudio a uma transcrição antiga | Igual a uma edição: a idade da transcrição recomeça. |
| `Audio.KeepAudio = false` | As pastas de sessão são apagadas logo depois da transcrição; sobra pouco para a retenção fazer ali. |
| Uma reunião falhou 40 dias atrás | A gravação dela ainda está lá; o ícone perto do relógio continua oferecendo uma nova tentativa. |
| A configuração muda `Days` para 0 com o gravador rodando | A próxima execução de hora em hora apaga só listas de tarefas antigas, ou nada quando `TaskDetection.KeepDays` também é 0 (o laço confere os dois a cada vez). |
| `DeleteTranscripts = false` e `DeleteTranscriptAudio = false` | As transcrições e os MP3s ao lado delas ficam; só as gravações antigas vão embora. |
| `Days = 0` e `TaskDetection.KeepDays = 30` | As transcrições ficam para sempre; os `.tasks.json` delas vão embora depois de 30 dias. |
| A pasta de transcrições é a raiz de um drive (`System Volume Information` não pode ser lida) | `TaskStore.All` pula a pasta (`IgnoreInaccessible`); qualquer outra `IOException` ou `UnauthorizedAccessException` ao percorrer as listas de tarefas vira um aviso, e o resto da limpeza roda mesmo assim. |
| A pasta de transcrições não existe | Nada a fazer (verificação `Directory.Exists`). |
| Um dry run | As mesmas listas e a mesma contagem de bytes da execução real; nenhuma pasta removida, logs não podados. |

## Configurações que afetam este módulo

| Chave | Padrão | Validação | Recarga |
|---|---|---|---|
| `Retention.Days` | `30` | 0 (manter para sempre) a 3650 | Ao vivo (próxima execução de hora em hora). |
| `Retention.DeleteTranscripts` | `true` | — | Ao vivo. |
| `Retention.DeleteTranscriptAudio` | `false` | — | Ao vivo. Só faz diferença com `DeleteTranscripts` desligado. |
| `Retention.DeleteAudio` | `true` | — | Ao vivo. |
| `TaskDetection.KeepDays` | `30` | 0 (enquanto a transcrição existir) a 3650 | Ao vivo (próxima execução de hora em hora). |
| `Output.TranscriptsDir`, `Output.AudioDir` | veja [Core: configuração](core-configuration.md) | — | Pastas pesquisadas (mudanças em `AudioDir` exigem reiniciar o gravador de qualquer forma). |

Estes são os padrões de um arquivo que não tem as chaves. Uma instalação nova é salva com
`DeleteTranscripts = false` e `DeleteTranscriptAudio = true`
([`EarshotOptions.ForNewInstall`](core-configuration.md#earshotoptions-e-as-classes-de-opções)).

Padrão de 30 dias desde o commit `8c72795` (antes era 7): "the transcripts, screenshots and recordings stay 30
days". Teste: `Audio_and_transcripts_are_kept_for_30_days_by_default`.

## Testes

[`RetentionTests.cs`](../../../../tests/Earshot.Tests/Retention/RetentionTests.cs) (`Now` fixo, pastas temporárias,
`File.SetLastWriteTimeUtc` para envelhecer arquivos):

| Teste | O que prova |
|---|---|
| `Deletes_old_transcripts_and_keeps_recent_ones` | Transcrições antigas em Markdown e em texto vão embora, uma recente fica, a pasta de data vazia é removida. |
| `Never_touches_files_that_earshot_did_not_write` | Um `my-notes.md` de um ano atrás fica. |
| `Notes_that_only_mention_the_marker_are_not_transcripts` | O marcador no corpo do texto, abaixo de um front matter do próprio usuário, ou no fim de um arquivo de texto que não começa como uma transcrição: tudo mantido. |
| `Deletes_old_finished_recordings_but_never_pending_or_failed_ones` | Só a sessão `Done` antiga vai embora; `Failed` e `Pending` (de 30 dias atrás) e uma `Done` recente ficam. |
| `What_belongs_to_an_old_transcript_goes_with_it_and_a_dry_run_counts_the_same` | Capturas de tela (inclusive `-2`), MP3, `.me.wav`, resumo, detalhes e a sessão vão embora; `diagram.png` e a pasta dele ficam; dry run igual à execução real, bytes incluídos. |
| `Dry_run_reports_without_deleting` | O arquivo é listado e continua lá. |
| `Zero_days_keeps_everything_and_switches_can_disable_each_kind` | `Days = 0`, e `DeleteTranscripts = false`. |
| `The_summary_an_agent_wrote_goes_with_its_transcript_and_is_never_one_itself` | Um resumo com um marcador copiado não é transcrição; vai embora junto com a transcrição antiga; um recente fica. |
| `Task_lists_go_after_their_own_days_even_when_the_transcripts_stay` | Com `Days = 0` e `KeepDays = 30`: a lista de 40 dias vai embora (o dry run lista a mesma), a transcrição dela fica; uma lista recente e uma `Live` de 60 dias ficam; `KeepDays = 0` não apaga nada; o padrão é 30. |
| `A_new_install_keeps_the_texts_and_deletes_only_old_audio` | Com `ForNewInstall()`: o MP3 antigo vai embora, a transcrição dele fica, assim como um MP3 recente e um MP3 ao lado de uma anotação que não é do Earshot; dry run igual à execução real. |
| `A_kept_transcript_no_longer_links_the_audio_that_was_deleted` | Em Markdown e em texto: apagado o MP3, a transcrição é exatamente a de uma reunião que nunca teve um, com a data que tinha; a que está aberta em outro programa mantém o MP3. |
| `A_configuration_of_an_older_version_keeps_meaning_what_it_meant` | Um arquivo sem `DeleteTranscriptAudio`: se mantém as transcrições, os MP3s delas não são apagados; se está vazio (`{}`), as transcrições continuam sendo apagadas. |
| `Audio_and_transcripts_are_kept_for_30_days_by_default` | Os padrões da classe de opções. |

Também: `TranscriptAudioTests.Retention_deletes_the_audio_next_to_old_transcripts_only` e
`TranscriptFilesTests.Only_the_retention_skips_hidden_files`.

## Autoavaliação

1. Uma sessão `Failed` de 60 dias está na pasta de gravações com `Retention.Days = 30`. Ela é apagada?
   <details><summary>Resposta</summary>Não. Só sessões <code>Done</code> são apagadas. Uma que falhou espera por
   <code>earshot retry</code> ou <code>earshot retry --discard</code>.</details>

2. Por que a retenção não procura simplesmente o texto `generator: Earshot` em qualquer lugar de um arquivo `.md`?
   <details><summary>Resposta</summary>Uma anotação do usuário pode mencioná-lo (documentação, um cabeçalho copiado). A retenção
   usa a regra da lista de reuniões: o marcador precisa estar dentro de um front matter que começa na linha 1 (ou no cabeçalho e no rodapé
   da transcrição em texto), e os resumos ficam de fora.</details>

3. Como o dry run garante que informa exatamente o que uma execução real apagaria?
   <details><summary>Resposta</summary>Os dois executam o mesmo código; só o <code>Deleter</code> muda:
   <code>DryRun || SafeFile.Try(...)</code> retorna true sem apagar. Os tamanhos são lidos do mesmo jeito nos
   dois.</details>

4. Uma transcrição está bloqueada por um editor. O que acontece com o MP3 e o resumo dela?
   <details><summary>Resposta</summary>Eles são mantidos: os complementos só são apagados quando a própria transcrição foi
   apagada. Tudo é tentado de novo uma hora depois.</details>

5. Que data decide a idade de uma transcrição, e qual decide a de uma gravação?
   <details><summary>Resposta</summary>Uma transcrição: a data da última gravação do arquivo. Uma gravação: o
   <code>EndedAt</code> da sessão (ou o <code>StartedAt</code>).</details>

6. Quando o gravador executa a retenção?
   <details><summary>Resposta</summary>Na inicialização e depois a cada hora, numa thread do thread pool, enquanto
   <code>Retention.Days &gt; 0</code> ou <code>TaskDetection.KeepDays &gt; 0</code>.</details>
