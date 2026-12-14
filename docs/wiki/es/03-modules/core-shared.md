# Helpers compartidos

[← Actualizaciones](core-updates.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Programa y comandos →](cli-program-and-commands.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/`](../../../../src/Earshot.Core/) (archivos en la raíz del proyecto) y
[`src/Earshot.Core/Diagnostics/`](../../../../src/Earshot.Core/Diagnostics/)

```
src/Earshot.Core/
├── AppInfo.cs           ← el nombre y la versión del producto, y el parser de versiones que usan las actualizaciones
├── Durations.cs         ← "05:07" / "1:02:03": la duración de una reunión tal como la lee la gente
├── DownloadInterruptedException.cs ← una descarga que paró a medias: basta con volver a intentarlo
├── HashedDownload.cs    ← descarga a un archivo 1 MB cada vez mientras calcula el SHA-256 (documentado en Actualizaciones)
├── JsonCacheFile.cs     ← CacheKey (ajustes → clave corta), ICacheData, JsonCacheFile<T> (una caché JSON junto a una pista)
├── SafeFile.cs          ← borrar sin fallar; escribir a través de un archivo temporal (sustitución atómica); UTF-8 sin BOM
└── Diagnostics/
    └── Log.cs           ← LogLevel, LogEntry, Log: el archivo de log diario en %LOCALAPPDATA%\Earshot\logs
```

Piezas fuera de estos archivos que participan:

| Pieza | Dónde | Papel |
|---|---|---|
| `Directory.Build.props` | [raíz del repositorio](../../../../Directory.Build.props) | `<Version>0.1.0</Version>` para los builds locales, `IncludeSourceRevisionInInformationalVersion=false` |
| `release.yml` | [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Compila con `-p:Version=<tag sin v>`, que se convierte en `AppInfo.Version` |
| `ChunkCache`, `DiarizationCache` | [Transcripción](core-transcription.md), [Diarización](core-diarization.md) | Los dos usuarios de `JsonCacheFile<T>` |
| `WhisperTranscriber.CacheKey`, `SpeakerDiarizer.CacheKey` | ídem | Los dos usuarios de `CacheKey.For` |
| `RunCommand.OnLog` | [`src/Earshot.Cli/Commands/RunCommand.cs`](../../../../src/Earshot.Cli/Commands/RunCommand.cs) | Se suscribe a `Log.Written` para mostrar los últimos 8 eventos en el panel (dashboard) |
| `RetentionService` | [Retención](core-retention.md) | Llama a `Log.Prune(Retention.Days)` |
| `TestSetup` (los dos proyectos de pruebas) | `tests/Earshot.Tests/Support/TestSetup.cs`, `tests/Earshot.App.Tests/TestSetup.cs` | `[ModuleInitializer]` que apunta `Log` a una carpeta temporal |
| Pruebas | `tests/Earshot.Tests/` | `DurationsTests`, `SafeFileTests`, `LogMessageTests`, `HashedDownloadTests`, `ChunkCacheTests`, `UpdateServiceTests.Parses_versions` |

## Para qué sirve

> 📖 **Desde cero:** [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md),
> [Hash criptográfico](../08-concepts/cryptographic-hash.md),
> [Versionado semántico](../08-concepts/semantic-versioning.md) y
> [Variables de entorno](../08-concepts/environment-variables.md).

Son las piezas pequeñas que necesita cada módulo: "¿qué versión soy?", "escribe este archivo sin dejar nunca
la mitad", "registra esta línea en el log", "recuerda este resultado costoso junto al audio, pero solo mientras los ajustes
sean los mismos", "muestra 1 h 2 min 3 s como `1:02:03`". La mayoría se extrajeron en los commits de refactorización del
05/12/2026, y cada una sustituyó varias copias escritas a mano:

| Commit | Mensaje |
|---|---|
| `faf58ca` | Core: one SafeFile helper deletes files quietly and writes them through a temporary file |
| `bfa24af` | Core: one download loop with SHA-256 for the models, CUDA, llama.cpp and updates |
| `0077452` | Core: the transcription and diarization caches share one cache file class and one key |
| `6424b78` | Core: one way to write a meeting's length, for the app and the command line |

`SafeFile`, `HashedDownload`, `ICacheData` y `JsonCacheFile<T>` son `internal`: solo `Earshot.Core` (y su
proyecto de pruebas, mediante `InternalsVisibleTo`) puede usarlos.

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
    UI["panel de la CLI, icono junto al reloj, app"] --> DU
    DL["descargas de modelos, CUDA, llama.cpp"] --> HD
    ALL["todos los módulos"] --> LG
```

## AppInfo

Archivo: [`AppInfo.cs`](../../../../src/Earshot.Core/AppInfo.cs)

```csharp
public static class AppInfo
{
    public const string Name = "Earshot";

    public static string Version { get; } = ReadVersion();

    public static Version? ParsedVersion => TryParseVersion(Version, out var version) ? version : null;
    // ...
}
```

### De dónde viene la versión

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

El SDK de .NET escribe un atributo `[assembly: AssemblyInformationalVersion("...")]` en cada ensamblado, con el
valor de la propiedad `Version` de MSBuild. El workflow de release compila con `-p:Version=0.1.35` (el tag sin
`v`), así que un `earshot.exe` publicado dice `0.1.35`; un build local dice `0.1.0` (`Directory.Build.props`). El SDK
puede añadir `+<commit de git>` ("build metadata"); `Directory.Build.props` lo desactiva
(`IncludeSourceRevisionInInformationalVersion=false`), y `ReadVersion` lo quitaría de todos modos: "Semantic
version without build metadata, e.g. "1.2.3"". Se lee una sola vez (`{ get; } = ...`), del ensamblado de Core, así que
la CLI y la app (compiladas con la misma `Version`) informan del mismo número.

Usos: `Console.Title` ("Earshot 0.1.35"), `earshot --version` (`config.SetApplicationVersion`), el
`User-Agent` de cada petición HTTP, el archivo de estado que lee la app, y la comparación de actualizaciones.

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

| Entrada | Pasos | Resultado |
|---|---|---|
| `"v1.2.3"` | quita la `v` | `1.2.3` |
| `"1.2.3-beta.1"` | corta en `-` | `1.2.3` |
| `"1.2.3+abcdef"` | corta en `+` | `1.2.3` |
| `"garbage"` | `Version.TryParse` falla | `false` |
| `"1"` | `Version.TryParse` necesita al menos dos partes | `false` |

`System.Version` compara parte por parte como números, así que `0.1.10 > 0.1.9` (una comparación de cadenas diría lo
contrario). El sufijo de prerelease se **ignora**, lo que es más simple que el versionado semántico completo pero hace que
`1.2.3-beta.1` sea igual a `1.2.3`; consulta [Versionado semántico](../08-concepts/semantic-versioning.md) y
[Actualizaciones](core-updates.md#selectupdate--elegir-la-release).

> ⚠️ **Cuidado.** `new Version("1.2")` tiene `Build = -1`, y `-1 < 0`, así que `1.2 < 1.2.0`. Los tags de Earshot siempre
> tienen tres partes (`release.yml` rechaza todo lo que no sea `vMAJOR.MINOR.PATCH[-suffix]`), así que esto nunca aparece.

## Durations

Archivo: [`Durations.cs`](../../../../src/Earshot.Core/Durations.cs)

```csharp
public static string Short(TimeSpan time)
{
    time = time.Duration();
    return time.TotalHours >= 1
        ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
        : string.Create(CultureInfo.InvariantCulture, $"{time.Minutes:00}:{time.Seconds:00}");
}
```

- `time.Duration()` es el valor absoluto: una duración negativa ("un reloj que se atrasó") se lee como su magnitud.
- Por debajo de una hora: `mm:ss`. A partir de una hora: `h:mm:ss`, donde las horas son `(int)TotalHours`, no `Hours`, así que 25 h
  1 min 1 s es `25:01:01` en lugar de volver a empezar en `1:01:01`. El commit `6424b78` dice: "past a day the command
  line now keeps counting the hours instead of starting over".
- Las fracciones de segundo se descartan (`1.999 s` → `00:01`), no se redondean.
- `string.Create(CultureInfo.InvariantCulture, $"...")` formatea una cadena interpolada con una cultura dada
  (sin dígitos ni separadores propios de una cultura).

Quién la llama: el panel y el título de la consola (`● REC 12:34 - Earshot`), el tooltip del icono junto al reloj y su pregunta "Don't record
this meeting", `earshot status`, `retry`, `record` y `search`, y las páginas Inicio y Reuniones de la app.

## HashedDownload

Archivo: [`HashedDownload.cs`](../../../../src/Earshot.Core/HashedDownload.cs)

Una clase `internal static` con tres métodos: `ToFileAsync` (copia el cuerpo de una respuesta HTTP a un archivo, 1 MB cada
vez, calculando el SHA-256 sobre la marcha, con un límite de tamaño opcional que se comprueba *antes* de cada escritura), `ToStreamAsync`
(lo mismo a un archivo ya abierto, que es como continúa la descarga de un modelo) y `CreateClient` (un `HttpClient` sin timeout y con una cabecera `User-Agent: Earshot/<version>`, para descargas grandes). Se
explica línea por línea, con sus cuatro llamadores y lo que comprueba cada uno, en
[Actualizaciones → HashedDownload](core-updates.md#hasheddownload).

[`DownloadInterruptedException`](../../../../src/Earshot.Core/DownloadInterruptedException.cs) (pública, una
`IOException`) es lo que lanza cuando se corta la conexión o no llega nada en 60 segundos: el único fallo de descarga
en el que basta con volver a intentarlo, para que la app pueda decir exactamente eso.

## SafeFile

Archivo: [`SafeFile.cs`](../../../../src/Earshot.Core/SafeFile.cs)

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

| Miembro | Qué hace | Por qué |
|---|---|---|
| `Utf8NoBom` | UTF-8 **sin** la marca de orden de bytes (el prefijo `EF BB BF`) | Todo archivo de texto que escribe Earshot (configuración, transcripciones, JSON) debe poder leerse con herramientas que se atragantan con un BOM: shells, parsers de front matter YAML, `jq`, algunos editores. |
| `TryDelete(path)` | `File.Delete`; `false` cuando el sistema de archivos se negó | Un `.new` sobrante, un `.old` bloqueado: "intenta y sigue". `File.Delete` sobre un archivo que no existe no lanza excepción, así que "ya no está" es `true`; una *carpeta* que no existe lanza `DirectoryNotFoundException` (una `IOException`), así que `false`. |
| `TryDeleteDirectory(dir)` | Borrado recursivo cuando existe | Carpetas de preparación (staging), sesiones |
| `Try(action)` | Ejecuta cualquier operación de archivo y convierte `IOException`/`UnauthorizedAccessException` en `false` | Solo se tragan las negativas del sistema de archivos. Un bug (`InvalidOperationException`, `NullReferenceException`...) sigue lanzando: "a bug is not hidden" (prueba `Try_reports_whether_the_file_system_allowed_the_operation`). |
| `WriteAllTextAtomic(path, text)` | Escribe `path.tmp`, después `File.Move(tmp, path, overwrite: true)`, que se reintenta un momento cuando Windows se niega | Un lector ve el archivo viejo o el nuevo, nunca la mitad. |

### Por dentro de la escritura atómica

`File.Move(source, dest, overwrite: true)` en Windows llama a `MoveFileEx` con `MOVEFILE_REPLACE_EXISTING`. En
el mismo volumen (y `.tmp` está siempre en la misma carpeta), esto es un renombrado en los metadatos del sistema de archivos: la
entrada de directorio `config.json` pasa de los datos del archivo viejo a los datos del archivo nuevo en un solo paso. No hay ningún
momento en que `config.json` exista solo con una parte del contenido nuevo.

Windows rechaza ese renombrado mientras otro programa tiene abierto el archivo viejo (salvo que lo haya abierto
permitiendo el borrado, cosa que `File.ReadAllText` no hace): "Acceso denegado" o "en uso por otro proceso". Leer un
JSON pequeño es cosa de un instante, así que el renombrado se reintenta cada 10 ms, como mucho 20 veces (unos 0,2 s).
Antes de esto, de vez en cuando el guardado simplemente se perdía, cuando la app leía la lista de tareas justo en el
momento en que el grabador la escribía. Un archivo que sigue en uso sigue siendo un error que ve quien llama.

Lo que **no** promete: durabilidad tras un corte de luz. Los datos de `.tmp` pueden seguir en la caché del sistema
operativo cuando ocurre el renombrado; una pérdida repentina de energía puede, en casos raros, dejar un archivo vacío o viejo.
La durabilidad completa necesita un flush (`FileStream.Flush(flushToDisk: true)`) antes del renombrado. Earshot eligió la
forma más simple: el objetivo es "ninguna lectura a medias por parte de otros procesos" (el grabador consultando `config.json`, la app
leyendo una caché). Consulta [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md).

Usuarios de `WriteAllTextAtomic`: `ConfigStore.Save` (`config.json`), `JsonCacheFile.Save` (las cachés),
`VoiceLibrary` (voces conocidas), `MeetingDetails` (`.details.json`), `PauseState` (el archivo de pausa), el almacén de
sesiones (el `session.json` de cada grabación), `StatusFile` (el estado que leen la app y el panel) y la detección
de tareas: `TaskStore` (`tasks.json` y `<nombre>.tasks.json`, que escriben el grabador y la app, bajo un mutex con
nombre) y `TaskDetector` (el `live.md` que lee la herramienta MCP `live_transcript`); y también `AgentConnector`, para los
ajustes de Claude y Codex ([Skill para agentes](agent-skill.md#conectar-claude-y-codex-earshot-connect)). Consulta
[Detección de tareas](core-task-detection.md).

## JsonCacheFile, ICacheData y CacheKey

Archivo: [`JsonCacheFile.cs`](../../../../src/Earshot.Core/JsonCacheFile.cs) (tres tipos)

Transcribir y diarizar es lento. Earshot trabaja en una reunión *mientras* se graba y guarda resultados
parciales junto a cada pista (`me.wav.chunks.json` para la transcripción, una caché de diarización igual), para que al
final solo quede por calcular la última parte, y un fallo o un reinicio no rehaga el trabajo. Dos reglas hacen que
una caché así sea segura:

1. Un resultado se reutiliza **solo si se hizo con los mismos ajustes** (modelo, idioma, vocabulario...). Cambia
   el idioma y hay que tirar todos los fragmentos en caché.
2. Una caché es una **comodidad**: si no se puede leer ni escribir, el coste es tiempo, nunca un error.

### `CacheKey`

```csharp
public static class CacheKey
{
    public static string For(params IEnumerable<string?> settings) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\u001f", settings.Select(s => s ?? "")))))[..16];
}
```

Línea por línea, para `CacheKey.For("model", "pt", null)`:

1. `params IEnumerable<string?>`: una colección `params` de C# 13; quien llama escribe los ajustes como argumentos.
2. `null` → `""` (así `null` y `""` dan la misma clave: prueba
   `The_key_depends_on_every_setting_and_stays_the_same_across_versions`).
3. Une con `\u001f`, el **separador de unidad** ASCII, un carácter de control que nunca aparece en un ajuste. Con un
   separador visible como `,` o sin separador, `("ab", "c")` y `("a", "bc")` podrían producir el mismo texto
   (`"abc"`); con `\u001f` no pueden (la prueba comprueba exactamente ese par).
4. SHA-256 de los bytes UTF-8, codificación hexadecimal (en mayúsculas), se quedan los primeros 16 caracteres (64 bits).

La prueba fija un valor: `CacheKey.For("model", "pt", null) == "A58671AD14EE9862"`, con el comentario "caches
written by earlier versions stay valid". Si alguien cambiara el separador o el hash, las cachés existentes de todos los usuarios
se descartarían en silencio; la prueba convierte eso en una decisión visible. Consulta
[Hash criptográfico](../08-concepts/cryptographic-hash.md): aquí el hash se usa como **huella**, no
para seguridad, y 64 bits sobran para distinguir unas pocas combinaciones de ajustes.

### `ICacheData` y `JsonCacheFile<TData>`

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

- `TData` es el contenido de la caché (para `ChunkCache`, una clase con `Key`, `Windows` y `Chunks`). Las restricciones
  dicen: un tipo por referencia (`class`), con una `Key` (`ICacheData`), que se pueda crear vacío (`new()`).
- `WriteIndented = false`: estos archivos son para el programa, no para personas; compacto es más pequeño y más rápido.
- `_name` solo sirve para los mensajes de log ("transcription", "diarization").
- `_dirty` recuerda si algo cambió desde el último guardado.

| Método | Qué hace |
|---|---|
| `Load(path, key, name)` | Lee y deserializa el archivo cuando existe; solo lo usa si `data.Key == key`; si no, empieza vacío con esa clave |
| `InMemory(key, name)` | Una caché sin archivo (`_path = null`): se usa cuando los resultados no deben guardarse |
| `Changed()` | Marca los datos como cambiados |
| `Save()` | Escribe (de forma atómica) solo cuando hubo cambios y cuando hay una ruta |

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

Un archivo ilegible o corrupto se registra en el log y se trata como vacío. Un archivo hecho con otros ajustes (`Key`
distinta) también se trata como vacío, y se **sobrescribirá** en el siguiente guardado con la nueva clave. Al log solo va
el *nombre* del archivo, no su ruta ni su contenido.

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

`_dirty` solo se limpia después de una escritura correcta, así que un guardado fallido se reintenta en el siguiente `Save()`. La clase
no es thread-safe; cada caché la usa la única tarea que transcribe (o diariza) su pista.

## Log

Archivo: [`Diagnostics/Log.cs`](../../../../src/Earshot.Core/Diagnostics/Log.cs)

```csharp
public enum LogLevel { Debug, Info, Warning, Error }

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Message);
```

> "Minimal file logger. By design it only receives operational metadata: never write transcript text or audio
> content here."

Esa frase es una regla de privacidad, no técnica: los logs son lo que los usuarios adjuntan a los informes de error. Los mensajes
nombran sesiones, archivos, runtimes y recuentos ("Session 20261205-140211-ms-teams: transcript written (42
paragraphs, 3 screenshot(s))."), nunca lo que se dijo. Las claves de API tampoco se registran nunca (consulta
[`ApiKeyVault`](core-platform.md#apikeyvault)).

### Estado y configuración

```csharp
private static readonly Lock Gate = new();
private static string? _directory;

public static event Action<LogEntry>? Written;

public static LogLevel MinimumLevel { get; set; } =
    Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("EARSHOT_LOG_LEVEL"), ignoreCase: true, out var level) ? level : LogLevel.Info;

public static string Directory => _directory ??= EarshotPaths.LogsDir;

public static void Configure(string directory) => _directory = directory;
```

- `Lock` es el tipo de lock dedicado de .NET 9+; `lock (Gate)` sobre él se compila a su propio enter/exit rápido.
- `MinimumLevel` se lee de la variable de entorno `EARSHOT_LOG_LEVEL` una sola vez, cuando se usa la clase por primera vez:
  `Debug`, `Info`, `Warning` o `Error`, en mayúsculas o minúsculas; cualquier otra cosa (o sin definir) significa `Info`. La tabla de
  solución de problemas del README: "Set `EARSHOT_LOG_LEVEL=Debug` to log why a runtime was skipped." Consulta
  [Variables de entorno](../08-concepts/environment-variables.md).
- `Directory` toma por defecto `EarshotPaths.LogsDir` (`%LOCALAPPDATA%\Earshot\logs`, o `EARSHOT_HOME\logs`) la
  primera vez que se lee. `Configure` lo sustituye: los dos proyectos de pruebas lo llaman desde un `[ModuleInitializer]`
  ("Keeps test runs out of the real user's log folder"), que se ejecuta antes de cualquier prueba.
- `Written` es un evento dentro del proceso: `RunCommand` se suscribe para mostrar las últimas 8 entradas en el panel en vivo.

### Escritura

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

`Error` añade solo el **tipo y el mensaje** de la excepción (una línea, legible en el panel).
`Exception` escribe la excepción **completa** con el stack trace, en nivel `Debug` pero con `force: true`: siempre llega
al archivo sea cual sea `MinimumLevel`, y nunca se emite a través de `Written` (un stack trace inundaría el
panel). El manejador global de errores de la CLI llama a los dos: `Log.Error("Unhandled error.", ex)` y después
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

1. Filtra por nivel (orden del enum: `Debug < Info < Warning < Error`).
2. Un archivo por día local: `earshot-20261205.log`. Una línea tiene este aspecto:
   `2026-12-05 14:02:11.123 [INFO] Engine stopped.` (`[DEBUG]`, `[INFO]`, `[WARNING]`, `[ERROR]`).
3. `lock (Gate)`: los threads de un mismo proceso añaden de uno en uno, así que las líneas nunca se mezclan dentro del proceso.
   `File.AppendAllText` abre, añade y cierra cada vez: es simple, y el archivo nunca queda abierto (un usuario
   puede abrirlo o borrarlo en cualquier momento).
4. Cualquier fallo de E/S se traga: "Logging must never break recording."
5. Emite `Written` fuera del lock, para que un suscriptor lento no bloquee el logging de otros threads.

> ⚠️ **Cuidado.** El lock es por proceso. El grabador, la app y los comandos cortos de la CLI añaden todos al
> mismo archivo diario. `File.AppendAllText` abre el archivo sin compartir el acceso de escritura, así que si dos procesos añaden
> en el mismo instante, uno recibe una `IOException` y su línea se pierde en silencio. Es raro, inofensivo para el
> funcionamiento, pero a un log le puede faltar una línea. (En los hallazgos.)

Algunas líneas de log las vuelve a leer el código: `ModelLoadLog` escribe "Loaded model 'ggml-...' on runtime Cuda (GPU)." y
la vuelve a analizar (para el estado de la GPU), y el panel reconoce los mensajes de `EngineEvents` para colorearlos. Las
pruebas de `LogMessageTests` mantienen sincronizados al que escribe y al que lee.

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

Borra los archivos `earshot-*.log` que no se han escrito en más de `keepDays` días. Se llama en dos lugares:

- al inicio de **cada** ejecución de la CLI (`Log.Prune()` en `Program.cs`), con los 14 días por defecto;
- desde `RetentionService` (cada hora en el grabador, y `earshot cleanup`), con `Retention.Days`, cuando la retención
  está activada.

> ⚠️ **Cuidado.** Como la CLI poda a 14 días en cada arranque, los logs nunca viven más de unos 14 días,
> incluso con `Retention.Days = 30` (por defecto) o `0` ("conservar todo para siempre"). Solo una retención *más corta* tiene
> efecto sobre los logs. (En los hallazgos.)

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Se ejecuta un build local | `AppInfo.Version` es `0.1.0`; la autoactualización está desactivada de todos modos (no es un `earshot.exe` single-file). |
| La carpeta de logs es de solo lectura o el disco está lleno | Las líneas de log se descartan en silencio; la grabación continúa. |
| `EARSHOT_LOG_LEVEL=verbose` | No es un nombre de `LogLevel`: se usa `Info`. |
| Un archivo de caché está corrupto | Se registra como "Ignoring the transcription cache ...", se trata como vacío y se sobrescribe en el siguiente guardado. |
| Los ajustes cambiaron entre dos transcripciones de la misma pista | Nueva `CacheKey`, así que la caché vieja se ignora y se sustituye. |
| Hay un fallo durante `WriteAllTextAtomic` | O el archivo viejo está intacto con un `.tmp` suelto al lado, o el archivo nuevo está en su sitio. |
| Otro programa está leyendo el archivo en el momento de `WriteAllTextAtomic` | El renombrado se reintenta durante unos 0,2 s; si el archivo sigue en uso, la excepción llega a quien llama. |
| Una reunión dura 25 horas | `Durations.Short` muestra `25:00:00`, no `1:00:00`. |

## Ajustes que afectan a este módulo

| Ajuste / variable | Efecto |
|---|---|
| `EARSHOT_LOG_LEVEL` | Nivel mínimo que se escribe en el log (`Debug`, `Info`, `Warning`, `Error`) |
| `EARSHOT_HOME` | Mueve la carpeta de logs (`EarshotPaths.LogsDir`) |
| `Retention.Days` | El servicio de retención lo pasa a `Log.Prune` |
| `Version` de MSBuild (`-p:Version=`) | Se convierte en `AppInfo.Version` |

## Pruebas

| Clase de prueba (archivo) | Prueba | Qué demuestra |
|---|---|---|
| `DurationsTests` ([DurationsTests.cs](../../../../tests/Earshot.Tests/DurationsTests.cs)) | `A_length_reads_in_minutes_and_hours` | 0 → `00:00`, 3599 → `59:59`, 3600 → `1:00:00`, 25 h → `25:01:01`, −65 s → `01:05` |
| | `Fractions_of_a_second_are_dropped` | 1999 ms → `00:01` |
| `SafeFileTests` ([SafeFileTests.cs](../../../../tests/Earshot.Tests/Platform/SafeFileTests.cs)) | `Deleting_a_file_that_is_there_or_already_gone_works` | existente → `true`; ya no está → `true`; carpeta inexistente → `false`, sin excepción |
| | `A_file_in_use_is_left_alone_without_an_error` | un archivo abierto con `FileShare.None` no se borra, ni tampoco su carpeta |
| | `Deleting_a_folder_removes_everything_in_it` | borrado recursivo; borrar otra vez → `true` |
| | `Try_reports_whether_the_file_system_allowed_the_operation` | `IOException`/`UnauthorizedAccessException` → `false`; las demás excepciones se relanzan |
| | `An_atomic_write_replaces_the_file_in_utf8_without_a_bom_and_leaves_no_temporary_file` | sin BOM, `Ação` se conserva en el ida y vuelta, no queda ningún `.tmp` |
| | `Writes_a_file_that_somebody_is_reading_at_that_moment` | un lector que suelta el archivo un momento después no hace perder el guardado |
| | `A_file_that_stays_in_use_is_said` | un archivo que sigue abierto → se lanza la excepción |
| `LogMessageTests` ([LogMessageTests.cs](../../../../tests/Earshot.Tests/Diagnostics/LogMessageTests.cs)) | `A_model_load_is_read_back_from_its_log_line` | `ModelLoadLog.Message` y `Parse` coinciden |
| | `The_dashboard_recognizes_the_engine_messages_it_colors` | los mensajes de `EngineEvents` se reconocen con sus propios predicados |
| `ChunkCacheTests` ([ChunkCacheTests.cs](../../../../tests/Earshot.Tests/Transcription/ChunkCacheTests.cs)) | `The_key_depends_on_every_setting_and_stays_the_same_across_versions` | el valor fijado de la clave, `null == ""`, la seguridad del separador; las demás pruebas de la clase cubren `JsonCacheFile` a través de `ChunkCache` |
| `UpdateServiceTests` | `Parses_versions` | `AppInfo.TryParseVersion` con tags con prefijo `v`, de prerelease y con build metadata |
| `HashedDownloadTests` | (consulta [Actualizaciones](core-updates.md#pruebas)) | el bucle de descarga |

> ⚠️ **Cuidado.** `LogMessageTests` construye su línea de ejemplo con `[INF]`, mientras que `Log` escribe `[INFO]`. Los
> parsers solo miran la parte del mensaje, así que la prueba sigue demostrando lo que pretende; simplemente no muestra el
> formato real.

## Autoevaluación

1. ¿Por qué `CacheKey` une los ajustes con `\u001f` en lugar de simplemente concatenarlos?
   <details><summary>Respuesta</summary>La concatenación es ambigua: <code>("ab", "c")</code> y
   <code>("a", "bc")</code> dan los dos <code>"abc"</code> y por tanto el mismo hash. Un separador que nunca aparece en
   un ajuste mantiene separadas listas de ajustes diferentes.</details>
2. ¿Qué se traga `SafeFile.Try`, y qué deja pasar a propósito?
   <details><summary>Respuesta</summary>Convierte <code>IOException</code> y
   <code>UnauthorizedAccessException</code> (el sistema de archivos se negó: en uso, protegido, ya no está) en
   <code>false</code>. Cualquier otra excepción es un bug y se relanza.</details>
3. Un usuario define `EARSHOT_LOG_LEVEL=Warning`. ¿`Log.Exception(...)` sigue escribiendo en el archivo? ¿Aparece en
   el panel?
   <details><summary>Respuesta</summary>Se escribe en el archivo (<code>force: true</code> se salta el filtro de
   nivel) pero no se emite a través de <code>Written</code>, así que el panel no lo muestra.</details>
4. ¿Por qué `AppInfo.ReadVersion` corta la versión informativa en `+`?
   <details><summary>Respuesta</summary>La parte que va después de <code>+</code> es build metadata (como un commit de git) que
   el SDK puede añadir; no forma parte de la versión que se muestra o se compara.</details>
5. ¿Qué devuelve `Durations.Short(TimeSpan.FromHours(26))`, y por qué no `2:00:00`?
   <details><summary>Respuesta</summary><code>26:00:00</code>, porque usa <code>(int)TotalHours</code>, no
   <code>Hours</code> (que es la parte de horas dentro de un día, 2).</details>
6. ¿Cuál es la diferencia entre "atómico" y "durable" en `WriteAllTextAtomic`?
   <details><summary>Respuesta</summary>Atómico: los demás lectores ven el archivo viejo entero o el nuevo entero, nunca una
   mezcla (el renombrado es un solo paso). Durable: el contenido nuevo sobrevive a un corte de luz. El método da lo primero; lo
   segundo necesitaría un flush a disco antes del renombrado.</details>
