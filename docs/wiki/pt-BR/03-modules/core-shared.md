# Auxiliares compartilhados

[← Atualizações](core-updates.md) · [Módulos](README.md) · [Início](../README.md) · Próximo: [Programa e comandos →](cli-program-and-commands.md)

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Pasta: [`src/Earshot.Core/`](../../../../src/Earshot.Core/) (arquivos na raiz do projeto) e
[`src/Earshot.Core/Diagnostics/`](../../../../src/Earshot.Core/Diagnostics/)

```
src/Earshot.Core/
├── AppInfo.cs           ← o nome e a versão do produto, e o parser de versão usado pelas atualizações
├── Durations.cs         ← "05:07" / "1:02:03": a duração de uma reunião do jeito que as pessoas leem
├── DownloadInterruptedException.cs ← um download que parou no meio: basta tentar de novo
├── HashedDownload.cs    ← baixa para um arquivo 1 MB por vez enquanto calcula o SHA-256 (documentado em Atualizações)
├── JsonCacheFile.cs     ← CacheKey (configurações → chave curta), ICacheData, JsonCacheFile<T> (um cache JSON ao lado de uma faixa)
├── SafeFile.cs          ← apagar sem falhar; gravar por meio de um arquivo temporário (substituição atômica); UTF-8 sem BOM
└── Diagnostics/
    └── Log.cs           ← LogLevel, LogEntry, Log: o arquivo de log diário em %LOCALAPPDATA%\Earshot\logs
```

Peças fora desses arquivos que participam:

| Peça | Onde | Papel |
|---|---|---|
| `Directory.Build.props` | [raiz do repositório](../../../../Directory.Build.props) | `<Version>0.1.0</Version>` para builds locais, `IncludeSourceRevisionInInformationalVersion=false` |
| `release.yml` | [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Faz o build com `-p:Version=<tag sem v>`, que vira `AppInfo.Version` |
| `ChunkCache`, `DiarizationCache` | [Transcrição](core-transcription.md), [Diarização](core-diarization.md) | Os dois usuários de `JsonCacheFile<T>` |
| `WhisperTranscriber.CacheKey`, `SpeakerDiarizer.CacheKey` | idem | Os dois usuários de `CacheKey.For` |
| `RunCommand.OnLog` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Assina `Log.Written` para mostrar os últimos 8 eventos no painel (dashboard) |
| `RetentionService` | [Retenção](core-retention.md) | Chama `Log.Prune(Retention.Days)` |
| `TestSetup` (os dois projetos de teste) | `tests/Earshot.Tests/Support/TestSetup.cs`, `tests/Earshot.App.Tests/TestSetup.cs` | `[ModuleInitializer]` que aponta o `Log` para uma pasta temporária |
| Testes | `tests/Earshot.Tests/` | `DurationsTests`, `SafeFileTests`, `LogMessageTests`, `HashedDownloadTests`, `ChunkCacheTests`, `UpdateServiceTests.Parses_versions` |

## Para que serve

> 📖 **Do zero:** [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md),
> [Hash criptográfico](../08-concepts/cryptographic-hash.md),
> [Versionamento semântico](../08-concepts/semantic-versioning.md) e
> [Variáveis de ambiente](../08-concepts/environment-variables.md).

Estas são as pecinhas de que todo módulo precisa: "qual é a minha versão?", "grave este arquivo sem nunca deixar
metade dele", "registre esta linha no log", "lembre este resultado caro ao lado do áudio, mas só enquanto as configurações
forem as mesmas", "mostre 1 h 2 min 3 s como `1:02:03`". A maioria delas foi extraída nos commits de refatoração de
05/12/2026, cada uma substituindo várias cópias escritas à mão:

| Commit | Mensagem |
|---|---|
| `faf58ca` | Core: one SafeFile helper deletes files quietly and writes them through a temporary file |
| `bfa24af` | Core: one download loop with SHA-256 for the models, CUDA, llama.cpp and updates |
| `0077452` | Core: the transcription and diarization caches share one cache file class and one key |
| `6424b78` | Core: one way to write a meeting's length, for the app and the command line |

`SafeFile`, `HashedDownload`, `ICacheData` e `JsonCacheFile<T>` são `internal`: só o `Earshot.Core` (e o projeto de
teste dele, por meio de `InternalsVisibleTo`) pode usá-los.

```mermaid
flowchart LR
    subgraph Shared
        AI[AppInfo]
        DU[Durations]
        SF[SafeFile]
        JC[JsonCacheFile / CacheKey]
        HD[HashedDownload]
        LG[Log]
    end
    UPD[UpdateService] --> AI & HD & SF & LG
    CFG[ConfigStore] --> SF
    CC[ChunkCache / DiarizationCache] --> JC
    JC --> SF & LG
    UI["painel da CLI, ícone perto do relógio, app"] --> DU
    DL["downloads de modelos, CUDA, llama.cpp"] --> HD
    ALL["todo módulo"] --> LG
```

## AppInfo

Arquivo: [`AppInfo.cs`](../../../../src/Earshot.Core/AppInfo.cs)

```csharp
public static class AppInfo
{
    public const string Name = "Earshot";

    public static string Version { get; } = ReadVersion();

    public static Version? ParsedVersion => TryParseVersion(Version, out var version) ? version : null;
    // ...
}
```

### De onde vem a versão

```csharp
private static string ReadVersion()
{
    var informational = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    if (string.IsNullOrWhiteSpace(informational))
    {
        return "0.0.0";
    }

    var plus = informational.IndexOf('+');
    return plus >= 0 ? informational[..plus] : informational;
}
```

O SDK do .NET grava um atributo `[assembly: AssemblyInformationalVersion("...")]` em todo assembly, com o
valor da propriedade `Version` do MSBuild. O workflow de release faz o build com `-p:Version=0.1.35` (a tag sem o
`v`), então um `earshot.exe` publicado diz `0.1.35`; um build local diz `0.1.0` (`Directory.Build.props`). O SDK
pode acrescentar `+<commit do git>` ("build metadata"); o `Directory.Build.props` desliga isso
(`IncludeSourceRevisionInInformationalVersion=false`), e o `ReadVersion` removeria de qualquer forma: "Semantic
version without build metadata, e.g. "1.2.3"". Ela é lida uma vez só (`{ get; } = ...`), a partir do assembly do Core, então
a CLI e o app (compilados com a mesma `Version`) informam o mesmo número.

Usos: `Console.Title` ("Earshot 0.1.35"), `earshot --version` (`config.SetApplicationVersion`), o
`User-Agent` de toda requisição HTTP, o arquivo de status que o app lê e a comparação de atualizações.

### `TryParseVersion`

```csharp
public static bool TryParseVersion(string? value, out Version version)
{
    version = new Version(0, 0);
    if (string.IsNullOrWhiteSpace(value))
    {
        return false;
    }

    var text = value.Trim().TrimStart('v', 'V');
    var end = text.IndexOfAny(['+', '-']);
    if (end >= 0)
    {
        text = text[..end];
    }

    if (!System.Version.TryParse(text, out var parsed))
    {
        return false;
    }

    version = parsed;
    return true;
}
```

| Entrada | Passos | Resultado |
|---|---|---|
| `"v1.2.3"` | remove o `v` | `1.2.3` |
| `"1.2.3-beta.1"` | corta no `-` | `1.2.3` |
| `"1.2.3+abcdef"` | corta no `+` | `1.2.3` |
| `"garbage"` | `Version.TryParse` falha | `false` |
| `"1"` | `Version.TryParse` precisa de pelo menos duas partes | `false` |

`System.Version` compara parte por parte, como números, então `0.1.10 > 0.1.9` (uma comparação de strings diria o
contrário). O sufixo de pré-release é **ignorado**, o que é mais simples que o versionamento semântico completo, mas faz
`1.2.3-beta.1` ser igual a `1.2.3`; veja [Versionamento semântico](../08-concepts/semantic-versioning.md) e
[Atualizações](core-updates.md#selectupdate--escolhendo-a-release).

> ⚠️ **Atenção.** `new Version("1.2")` tem `Build = -1`, e `-1 < 0`, então `1.2 < 1.2.0`. As tags do Earshot sempre
> têm três partes (o `release.yml` recusa qualquer coisa que não seja `vMAJOR.MINOR.PATCH[-suffix]`), então isso nunca aparece.

## Durations

Arquivo: [`Durations.cs`](../../../../src/Earshot.Core/Durations.cs)

```csharp
public static string Short(TimeSpan time)
{
    time = time.Duration();
    return time.TotalHours >= 1
        ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
        : string.Create(CultureInfo.InvariantCulture, $"{time.Minutes:00}:{time.Seconds:00}");
}
```

- `time.Duration()` é o valor absoluto: uma duração negativa ("um relógio que voltou para trás") é lida pelo seu tamanho.
- Abaixo de uma hora: `mm:ss`. A partir de uma hora: `h:mm:ss`, em que as horas são `(int)TotalHours`, e não `Hours`, então 25 h
  1 min 1 s vira `25:01:01` em vez de dar a volta para `1:01:01`. O commit `6424b78` diz: "past a day the command
  line now keeps counting the hours instead of starting over".
- Frações de segundo são descartadas (`1.999 s` → `00:01`), e não arredondadas.
- `string.Create(CultureInfo.InvariantCulture, $"...")` formata uma string interpolada com uma cultura definida
  (sem dígitos ou separadores específicos de uma cultura).

Quem chama: o painel e o título do console (`● REC 12:34 - Earshot`), a dica (tooltip) do ícone perto do relógio e a pergunta "Don't record
this meeting" dele, `earshot status`, `retry`, `record` e `search`, e as páginas Início e Reuniões do app.

## HashedDownload

Arquivo: [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs)

Uma classe `internal static` com três métodos: `ToFileAsync` (copia o corpo de uma resposta HTTP para um arquivo, 1 MB por
vez, calculando o SHA-256 no caminho, com um limite de tamanho opcional verificado *antes* de cada gravação), `ToStreamAsync`
(o mesmo para um arquivo já aberto, que é como o download de um modelo continua) e `CreateClient` (um `HttpClient` sem timeout e com um cabeçalho `User-Agent: Earshot/<version>`, para downloads grandes). Ela é
explicada linha por linha, com seus quatro chamadores e o que cada um verifica, em
[Atualizações → HashedDownload](core-updates.md#hasheddownload).

[`DownloadInterruptedException`](../../../../src/Earshot.Core/DownloadInterruptedException.cs) (pública, uma
`IOException`) é o que ela lança quando a conexão cai ou nada chega por 60 segundos: a única falha de download em que
basta tentar de novo, para o app poder dizer exatamente isso.

## SafeFile

Arquivo: [`SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs)

> "File operations Earshot repeats everywhere: deleting what may already be gone or locked without failing,
> and writing a file through a temporary one so a reader never sees half of it."

```csharp
internal static class SafeFile
{
    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static bool TryDelete(string path) => Try(() => File.Delete(path));

    public static bool TryDeleteDirectory(string directory) => Try(() =>
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    });

    public static bool Try(Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void WriteAllTextAtomic(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, Utf8NoBom);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 20 && File.Exists(temp) && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(10);
            }
        }
    }
}
```

| Membro | O que faz | Por quê |
|---|---|---|
| `Utf8NoBom` | UTF-8 **sem** a marca de ordem de bytes (o prefixo `EF BB BF`) | Todo arquivo de texto que o Earshot grava (configuração, transcrições, JSON) precisa poder ser lido por ferramentas que engasgam com um BOM: shells, parsers de YAML front matter, `jq`, alguns editores. |
| `TryDelete(path)` | `File.Delete`; `false` quando o sistema de arquivos recusou | Um `.new` que sobrou, um `.old` bloqueado: "tente e siga em frente". `File.Delete` num arquivo que não existe não lança exceção, então "já foi embora" é `true`; uma *pasta* inexistente lança `DirectoryNotFoundException` (uma `IOException`), então `false`. |
| `TryDeleteDirectory(dir)` | Exclusão recursiva quando a pasta existe | Pastas de preparação (staging), sessões |
| `Try(action)` | Executa qualquer operação de arquivo e transforma `IOException`/`UnauthorizedAccessException` em `false` | Só as recusas do sistema de arquivos são engolidas. Um bug (`InvalidOperationException`, `NullReferenceException`...) continua lançando exceção: "a bug is not hidden" (teste `Try_reports_whether_the_file_system_allowed_the_operation`). |
| `WriteAllTextAtomic(path, text)` | Grava `path.tmp` e depois faz `File.Move(tmp, path, overwrite: true)`, tentado de novo por um instante quando o Windows recusa | Quem lê vê o arquivo antigo ou o novo, nunca metade dele. |

### Por dentro da gravação atômica

`File.Move(source, dest, overwrite: true)` no Windows chama `MoveFileEx` com `MOVEFILE_REPLACE_EXISTING`. No
mesmo volume (e o `.tmp` está sempre na mesma pasta), isso é uma renomeação nos metadados do sistema de arquivos: a
entrada de diretório `config.json` passa dos dados do arquivo antigo para os dados do arquivo novo num único passo. Não existe
momento em que `config.json` exista com só uma parte do conteúdo novo.

O Windows recusa essa renomeação enquanto outro programa está com o arquivo antigo aberto (a não ser que o tenha aberto
permitindo a exclusão, o que o `File.ReadAllText` não faz): "Acesso negado" ou "em uso por outro processo". Ler um JSON
pequeno leva um instante, então a renomeação é tentada de novo a cada 10 ms, no máximo 20 vezes (cerca de 0,2 s). Antes disso, de vez em quando o salvamento
simplesmente se perdia, quando o app lia a lista de tarefas no momento exato em que o gravador a escrevia. Um arquivo
que continua em uso ainda é um erro que quem chamou vê.

O que ela **não** promete: durabilidade depois de uma queda de energia. Os dados do `.tmp` ainda podem estar no cache do sistema
operacional quando a renomeação acontece; uma perda súbita de energia pode, em casos raros, deixar um arquivo vazio ou antigo.
Durabilidade completa exige um flush (`FileStream.Flush(flushToDisk: true)`) antes da renomeação. O Earshot escolheu a
forma mais simples: o objetivo é "nenhuma leitura pela metade por outros processos" (o gravador consultando o `config.json`, o app
lendo um cache). Veja [Escritas atômicas de arquivo](../08-concepts/atomic-file-writes.md).

Quem usa `WriteAllTextAtomic`: `ConfigStore.Save` (`config.json`), `JsonCacheFile.Save` (os caches),
`VoiceLibrary` (vozes conhecidas), `MeetingDetails` (`.details.json`), `PauseState` (o arquivo de pausa), o armazenamento
de sessões (o `session.json` de cada gravação), `StatusFile` (o status que o app e o painel leem) e a detecção de
tarefas: `TaskStore` (`tasks.json` e `<nome>.tasks.json`, escritos pelo gravador e pelo app, sob um mutex nomeado)
e `TaskDetector` (o `live.md` que a ferramenta MCP `live_transcript` lê); e também o `AgentConnector`, para as
configurações do Claude e do Codex ([Skill para agentes](agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect)). Veja
[Detecção de tarefas](core-task-detection.md).

## JsonCacheFile, ICacheData e CacheKey

Arquivo: [`JsonCacheFile.cs`](../../../../src/Earshot.Core/JsonCacheFile.cs) (três tipos)

Transcrever e diarizar é lento. O Earshot trabalha numa reunião *enquanto* ela é gravada e salva resultados
parciais ao lado de cada faixa (`me.wav.chunks.json` para a transcrição, e um cache de diarização da mesma forma), para que no
fim só sobre a última parte para calcular, e uma queda ou reinício não refaça o trabalho. Duas regras tornam
esse cache seguro:

1. Um resultado é reaproveitado **só se foi feito com as mesmas configurações** (modelo, idioma, vocabulário...). Mude
   o idioma e todo trecho em cache precisa ser jogado fora.
2. Um cache é uma **conveniência**: se não puder ser lido ou gravado, o custo é tempo, nunca um erro.

### `CacheKey`

```csharp
public static class CacheKey
{
    public static string For(params IEnumerable<string?> settings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", settings.Select(s => s ?? "")))))[..16];
}
```

Linha por linha, para `CacheKey.For("model", "pt", null)`:

1. `params IEnumerable<string?>`: uma coleção `params` do C# 13; quem chama escreve as configurações como argumentos.
2. `null` → `""` (então `null` e `""` dão a mesma chave: teste
   `The_key_depends_on_every_setting_and_stays_the_same_across_versions`).
3. Junta com `\u001f`, o **separador de unidade** do ASCII, um caractere de controle que nunca aparece numa configuração. Com um
   separador visível como `,` ou sem separador, `("ab", "c")` e `("a", "bc")` poderiam produzir o mesmo texto
   (`"abc"`); com `\u001f` não podem (o teste verifica exatamente esse par).
4. SHA-256 dos bytes UTF-8, codificação hexadecimal (maiúsculas), mantém os 16 primeiros caracteres (64 bits).

O teste fixa um valor: `CacheKey.For("model", "pt", null) == "A58671AD14EE9862"`, com o comentário "caches
written by earlier versions stay valid". Se alguém mudasse o separador ou o hash, os caches existentes de todos os usuários
seriam descartados silenciosamente; o teste transforma isso numa decisão visível. Veja
[Hash criptográfico](../08-concepts/cryptographic-hash.md): aqui o hash é usado como uma **impressão digital**, e não
para segurança, e 64 bits são mais que suficientes para distinguir um punhado de combinações de configurações.

### `ICacheData` e `JsonCacheFile<TData>`

```csharp
internal interface ICacheData
{
    string Key { get; set; }
}

internal sealed class JsonCacheFile<TData>
    where TData : class, ICacheData, new()
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly string? _path;
    private readonly string _name;
    private bool _dirty;

    private JsonCacheFile(string? path, string name, TData data)
    {
        _path = path;
        _name = name;
        Data = data;
    }

    public TData Data { get; }
    // ...
}
```

- `TData` é o conteúdo do cache (para o `ChunkCache`, uma classe com `Key`, `Windows` e `Chunks`). As restrições
  dizem: um tipo de referência (`class`), com uma `Key` (`ICacheData`), que pode ser criado vazio (`new()`).
- `WriteIndented = false`: esses arquivos são para o programa, não para pessoas; compacto é menor e mais rápido.
- `_name` serve só para mensagens de log ("transcription", "diarization").
- `_dirty` lembra se algo mudou desde o último salvamento.

| Método | O que faz |
|---|---|
| `Load(path, key, name)` | Lê e desserializa o arquivo quando ele existe; só o usa se `data.Key == key`; caso contrário começa vazio com essa chave |
| `InMemory(key, name)` | Um cache sem arquivo (`_path = null`): usado quando os resultados não devem ser salvos |
| `Changed()` | Marca os dados como alterados |
| `Save()` | Grava (de forma atômica) só quando algo mudou e quando há um caminho |

```csharp
public static JsonCacheFile<TData> Load(string path, string key, string name)
{
    TData? data = null;
    try
    {
        if (File.Exists(path))
        {
            data = JsonSerializer.Deserialize<TData>(File.ReadAllText(path), Json);
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
    {
        Log.Warning($"Ignoring the {name} cache '{Path.GetFileName(path)}': {ex.Message}");
    }

    return new JsonCacheFile<TData>(path, name, data is not null && data.Key == key ? data : new TData { Key = key });
}
```

Um arquivo ilegível ou corrompido é registrado no log e tratado como vazio. Um arquivo feito com outras configurações (`Key`
diferente) também é tratado como vazio, e será **sobrescrito** no próximo salvamento com a chave nova. Só o
*nome* do arquivo vai para o log, não o caminho nem o conteúdo.

```csharp
public void Save()
{
    if (!_dirty || _path is null)
    {
        return;
    }

    try
    {
        SafeFile.WriteAllTextAtomic(_path, JsonSerializer.Serialize(Data, Json));
        _dirty = false;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Log.Warning($"Could not save the {_name} cache '{Path.GetFileName(_path)}': {ex.Message}");
    }
}
```

`_dirty` só é limpo depois de uma gravação bem-sucedida, então um salvamento que falhou é tentado de novo no próximo `Save()`. A classe
não é thread-safe; cada cache é usado pela única tarefa que transcreve (ou diariza) a sua faixa.

## Log

Arquivo: [`Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs)

```csharp
public enum LogLevel { Debug, Info, Warning, Error }

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Message);
```

> "Minimal file logger. By design it only receives operational metadata: never write transcript text or audio
> content here."

Essa frase é uma regra de privacidade, não uma regra técnica: os logs são o que os usuários anexam a relatos de bug. As mensagens
citam sessões, arquivos, runtimes e contagens ("Session 20261205-140211-ms-teams: transcript written (42
paragraphs, 3 screenshot(s))."), nunca o que foi dito. Chaves de API também nunca vão para o log (veja
[`ApiKeyVault`](core-platform.md#apikeyvault)).

### Estado e configuração

```csharp
private static readonly Lock Gate = new();
private static string? _directory;

public static event Action<LogEntry>? Written;

public static LogLevel MinimumLevel { get; set; } =
    Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;

public static string Directory => _directory ??= EarshotPaths.LogsDir;

public static void Configure(string directory) => _directory = directory;
```

- `Lock` é o tipo de lock dedicado do .NET 9+; `lock (Gate)` sobre ele compila para o seu próprio enter/exit rápido.
- `MinimumLevel` é lido da variável de ambiente `EARSHOT_LOG_LEVEL` uma vez, quando a classe é usada pela primeira vez:
  `Debug`, `Info`, `Warning` ou `Error`, em maiúsculas ou minúsculas; qualquer outra coisa (ou ausente) significa `Info`. A tabela de
  solução de problemas do README: "Set `EARSHOT_LOG_LEVEL=Debug` to log why a runtime was skipped." Veja
  [Variáveis de ambiente](../08-concepts/environment-variables.md).
- `Directory` assume por padrão `EarshotPaths.LogsDir` (`%LOCALAPPDATA%\Earshot\logs`, ou `EARSHOT_HOME\logs`) na
  primeira vez em que é lido. `Configure` o substitui: os dois projetos de teste o chamam a partir de um `[ModuleInitializer]`
  ("Keeps test runs out of the real user's log folder"), que roda antes de qualquer teste.
- `Written` é um evento dentro do processo: o `RunCommand` o assina para mostrar as últimas 8 entradas no painel ao vivo.

### Escrevendo

```csharp
public static void Debug(string message) => Write(LogLevel.Debug, message);
public static void Info(string message) => Write(LogLevel.Info, message);
public static void Warning(string message) => Write(LogLevel.Warning, message);
public static void Error(string message, Exception? exception = null) =>
    Write(LogLevel.Error, exception is null ? message : $"{message} | {exception.GetType().Name}: {exception.Message}");
public static void Exception(string message, Exception exception) =>
    Write(LogLevel.Debug, $"{message}{Environment.NewLine}{exception}", force: true);
public static void Write(LogLevel level, string message) => Write(level, message, force: false);
```

`Error` acrescenta só o **tipo e a mensagem** da exceção (uma linha, legível no painel).
`Exception` grava a exceção **completa**, com stack trace, no nível `Debug`, mas com `force: true`: ela sempre chega
ao arquivo, seja qual for o `MinimumLevel`, e nunca é disparada por meio de `Written` (um stack trace inundaria o
painel). O tratador global de erros da CLI chama os dois: `Log.Error("Unhandled error.", ex)` e depois
`Log.Exception("Unhandled error details:", ex)`.

```csharp
private static void Write(LogLevel level, string message, bool force)
{
    if (level < MinimumLevel && !force)
    {
        return;
    }

    var entry = new LogEntry(DateTimeOffset.Now, level, message);
    try
    {
        lock (Gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var file = Path.Combine(Directory, $"earshot-{entry.Time:yyyyMMdd}.log");
            File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture,
                $"{entry.Time:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant()}] {message}{Environment.NewLine}"));
        }
    }
    catch (IOException)
    {
        // Logging must never break recording.
    }
    catch (UnauthorizedAccessException)
    {
    }

    if (!force)
    {
        Written?.Invoke(entry);
    }
}
```

1. Filtra pelo nível (ordem do enum: `Debug < Info < Warning < Error`).
2. Um arquivo por dia local: `earshot-20261205.log`. Uma linha tem esta cara:
   `2026-12-05 14:02:11.123 [INFO] Engine stopped.` (`[DEBUG]`, `[INFO]`, `[WARNING]`, `[ERROR]`).
3. `lock (Gate)`: as threads de um processo acrescentam uma de cada vez, então as linhas nunca se misturam dentro do processo.
   `File.AppendAllText` abre, acrescenta e fecha a cada vez: simples, e o arquivo nunca fica aberto (um usuário
   pode abri-lo ou apagá-lo a qualquer momento).
4. Qualquer falha de E/S é engolida: "Logging must never break recording."
5. Dispara `Written` fora do lock, para que um assinante lento não bloqueie o log das outras threads.

> ⚠️ **Atenção.** O lock é por processo. O gravador, o app e os comandos curtos da CLI acrescentam todos ao
> mesmo arquivo diário. `File.AppendAllText` abre o arquivo sem compartilhar o acesso de escrita, então, se dois processos acrescentarem
> exatamente no mesmo instante, um deles recebe uma `IOException` e a linha dele é descartada em silêncio. Raro, inofensivo para
> o funcionamento, mas um log pode perder uma linha. (Está nos achados.)

Algumas linhas de log são lidas de volta pelo código: `ModelLoadLog` escreve "Loaded model 'ggml-...' on runtime Cuda (GPU)." e
faz o parsing dela de volta (para o status da GPU), e o painel reconhece as mensagens de `EngineEvents` para colori-las. Os
testes em `LogMessageTests` mantêm quem escreve e quem lê em sincronia.

### `Prune`

```csharp
public static void Prune(int keepDays = 14)
{
    try
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return;
        }

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "earshot-*.log"))
        {
            if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-keepDays))
            {
                File.Delete(file);
            }
        }
    }
    catch (IOException)
    {
    }
    catch (UnauthorizedAccessException)
    {
    }
}
```

Apaga os arquivos `earshot-*.log` que não são gravados há mais de `keepDays` dias. É chamado em dois lugares:

- no início de **toda** execução da CLI (`Log.Prune()` no `Program.cs`), com o padrão de 14 dias;
- pelo `RetentionService` (de hora em hora no gravador, e no `earshot cleanup`), com `Retention.Days`, quando a retenção
  está ligada.

> ⚠️ **Atenção.** Como a CLI poda com 14 dias a cada início, os logs nunca vivem mais que uns 14 dias,
> mesmo com `Retention.Days = 30` (padrão) ou `0` ("manter tudo para sempre"). Só uma retenção *mais curta* tem
> efeito sobre os logs. (Está nos achados.)

## E se...?

| Situação | O que acontece |
|---|---|
| Um build local é executado | `AppInfo.Version` é `0.1.0`; a autoatualização fica desligada de qualquer forma (não é um `earshot.exe` single-file). |
| A pasta de logs é somente leitura ou o disco está cheio | As linhas de log são descartadas em silêncio; a gravação continua. |
| `EARSHOT_LOG_LEVEL=verbose` | Não é um nome de `LogLevel`: usa-se `Info`. |
| Um arquivo de cache está corrompido | Registrado como "Ignoring the transcription cache ...", tratado como vazio, sobrescrito no próximo salvamento. |
| As configurações mudaram entre duas transcrições da mesma faixa | Nova `CacheKey`, então o cache antigo é ignorado e substituído. |
| Uma queda acontece durante o `WriteAllTextAtomic` | Ou o arquivo antigo está intacto com um `.tmp` perdido ao lado, ou o arquivo novo está no lugar. |
| Outro programa está lendo o arquivo no momento do `WriteAllTextAtomic` | A renomeação é tentada de novo por cerca de 0,2 s; se o arquivo continua em uso, a exceção chega a quem chamou. |
| Uma reunião dura 25 horas | `Durations.Short` mostra `25:00:00`, e não `1:00:00`. |

## Configurações que afetam este módulo

| Configuração / variável | Efeito |
|---|---|
| `EARSHOT_LOG_LEVEL` | Nível mínimo gravado no log (`Debug`, `Info`, `Warning`, `Error`) |
| `EARSHOT_HOME` | Muda a pasta de logs de lugar (`EarshotPaths.LogsDir`) |
| `Retention.Days` | Passado para `Log.Prune` pelo serviço de retenção |
| `Version` do MSBuild (`-p:Version=`) | Vira `AppInfo.Version` |

## Testes

| Classe de teste (arquivo) | Teste | O que prova |
|---|---|---|
| `DurationsTests` ([DurationsTests.cs](../../../../tests/Earshot.Tests/DurationsTests.cs)) | `A_length_reads_in_minutes_and_hours` | 0 → `00:00`, 3599 → `59:59`, 3600 → `1:00:00`, 25 h → `25:01:01`, −65 s → `01:05` |
| | `Fractions_of_a_second_are_dropped` | 1999 ms → `00:01` |
| `SafeFileTests` ([SafeFileTests.cs](../../../../tests/Earshot.Tests/Platform/SafeFileTests.cs)) | `Deleting_a_file_that_is_there_or_already_gone_works` | existente → `true`; já removido → `true`; pasta inexistente → `false`, sem exceção |
| | `A_file_in_use_is_left_alone_without_an_error` | um arquivo aberto com `FileShare.None` não é apagado, nem a pasta dele |
| | `Deleting_a_folder_removes_everything_in_it` | exclusão recursiva; apagar de novo → `true` |
| | `Try_reports_whether_the_file_system_allowed_the_operation` | `IOException`/`UnauthorizedAccessException` → `false`; outras exceções são relançadas |
| | `An_atomic_write_replaces_the_file_in_utf8_without_a_bom_and_leaves_no_temporary_file` | sem BOM, `Ação` vai e volta intacto, nenhum `.tmp` sobra |
| | `Writes_a_file_that_somebody_is_reading_at_that_moment` | um leitor que solta o arquivo logo depois não faz o salvamento se perder |
| | `A_file_that_stays_in_use_is_said` | um arquivo que continua aberto → a exceção é lançada |
| `LogMessageTests` ([LogMessageTests.cs](../../../../tests/Earshot.Tests/Diagnostics/LogMessageTests.cs)) | `A_model_load_is_read_back_from_its_log_line` | `ModelLoadLog.Message` e `Parse` concordam |
| | `The_dashboard_recognizes_the_engine_messages_it_colors` | as mensagens de `EngineEvents` são reconhecidas pelos seus próprios predicados |
| `ChunkCacheTests` ([ChunkCacheTests.cs](../../../../tests/Earshot.Tests/Transcription/ChunkCacheTests.cs)) | `The_key_depends_on_every_setting_and_stays_the_same_across_versions` | o valor fixo da chave, `null == ""`, segurança do separador; outros testes da classe cobrem `JsonCacheFile` por meio do `ChunkCache` |
| `UpdateServiceTests` | `Parses_versions` | `AppInfo.TryParseVersion` em tags com prefixo `v`, de pré-release e com build metadata |
| `HashedDownloadTests` | (veja [Atualizações](core-updates.md#testes)) | o laço de download |

> ⚠️ **Atenção.** `LogMessageTests` monta a sua linha de exemplo com `[INF]`, enquanto o `Log` escreve `[INFO]`. Os
> parsers só olham a parte da mensagem, então o teste continua provando o que pretende; ele só não mostra o
> formato real.

## Autoavaliação

1. Por que o `CacheKey` junta as configurações com `\u001f` em vez de simplesmente concatená-las?
   <details><summary>Resposta</summary>A concatenação é ambígua: <code>("ab", "c")</code> e
   <code>("a", "bc")</code> dão ambos <code>"abc"</code> e, portanto, o mesmo hash. Um separador que nunca aparece numa
   configuração mantém listas de configurações diferentes separadas.</details>
2. O que o `SafeFile.Try` engole, e o que ele deixa passar de propósito?
   <details><summary>Resposta</summary>Ele transforma <code>IOException</code> e
   <code>UnauthorizedAccessException</code> (o sistema de arquivos recusou: em uso, protegido, já removido) em
   <code>false</code>. Qualquer outra exceção é um bug e é relançada.</details>
3. Um usuário define `EARSHOT_LOG_LEVEL=Warning`. O `Log.Exception(...)` ainda grava no arquivo? Ele aparece
   no painel?
   <details><summary>Resposta</summary>Ele é gravado no arquivo (<code>force: true</code> ignora o filtro de
   nível), mas não é disparado por meio de <code>Written</code>, então o painel não o mostra.</details>
4. Por que o `AppInfo.ReadVersion` corta a versão informativa no `+`?
   <details><summary>Resposta</summary>A parte depois do <code>+</code> é build metadata (como um commit do git) que
   o SDK pode acrescentar; ela não faz parte da versão a mostrar ou comparar.</details>
5. O que `Durations.Short(TimeSpan.FromHours(26))` retorna, e por que não `2:00:00`?
   <details><summary>Resposta</summary><code>26:00:00</code>, porque usa <code>(int)TotalHours</code>, e não
   <code>Hours</code> (que é a parte das horas dentro de um dia, 2).</details>
6. Qual é a diferença entre "atômico" e "durável" para o `WriteAllTextAtomic`?
   <details><summary>Resposta</summary>Atômico: outros leitores veem o arquivo antigo inteiro ou o arquivo novo inteiro, nunca uma
   mistura (a renomeação é um passo só). Durável: o conteúdo novo sobrevive a uma queda de energia. O método garante o primeiro; o
   segundo exigiria um flush para o disco antes da renomeação.</details>
