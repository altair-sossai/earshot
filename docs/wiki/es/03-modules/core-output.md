# Core: transcripciones, la biblioteca de reuniones y el servidor MCP (`Output`)

[← Core: pipeline](core-pipeline.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Core: detalles →](core-details.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Output/`](../../../../src/Earshot.Core/Output/)

```
Output/
├── TranscriptWriter.cs     ← TranscriptMetadata, TranscriptImage; escribe la transcripción .md/.txt, sus capturas y los enlaces al audio
├── TranscriptFormat.cs     ← los formatos de línea y el entrecomillado YAML, compartidos por el escritor y todos los lectores
├── TranscriptFiles.cs      ← lista los archivos .md/.txt de una carpeta de transcripciones (recursivo)
├── RecentTranscripts.cs    ← las transcripciones más nuevas por fecha del archivo ("open last transcript" de la bandeja, earshot status)
├── MeetingSummary.cs       ← "<name>.summary.md": el resumen que un agente de IA escribe junto a una transcripción
├── MeetingDetails.cs       ← DetailsSource, MeetingDetails, MeetingDetailsFile: asunto/etiquetas/personas/resumen de una reunión
├── TranscriptLibrary.cs    ← lista, busca (sin distinguir acentos ni mayúsculas) y lee las transcripciones de Earshot
└── McpServer.cs            ← un servidor Model Context Protocol (JSON-RPC sobre stdio) con cuatro herramientas de solo lectura (siete con la detección de tareas activada)
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Papel aquí |
|---|---|
| [`Core/Pipeline/SessionTranscriber.cs`](../../../../src/Earshot.Core/Pipeline/SessionTranscriber.cs) | Llama a `TranscriptWriter.Write` después de cada reunión. Ver [Core: pipeline](core-pipeline.md). |
| [`Core/Pipeline/SessionInfo.cs`](../../../../src/Earshot.Core/Pipeline/SessionInfo.cs) | `SessionStore.AddScreenshot` reserva el nombre de la transcripción con `ReserveBasePath`; `MoveAll` llama a `RelinkAudio`. |
| [`Core/Configuration/FileNameTemplate.cs`](../../../../src/Earshot.Core/Configuration/FileNameTemplate.cs) | `Render`, `MakeUnique`, `SanitizeSegment`: el nombre de archivo de la transcripción. Ver [Core: configuración](core-configuration.md). |
| [`Core/Audio/MeetingAudioExporter.cs`](../../../../src/Earshot.Core/Audio/MeetingAudioExporter.cs) | Escribe `<name>.mp3` / `.me.mp3` / `.others.mp3` junto a la transcripción (`Export`) y los encuentra (`FilesOf`). Ver [Core: audio](core-audio.md). |
| [`Core/Retention/RetentionService.cs`](../../../../src/Earshot.Core/Retention/RetentionService.cs) | Usa los marcadores, `TranscriptFiles`, `TranscriptLibrary.IsEarshotTranscript`, `MeetingSummary`, `MeetingDetailsFile`. Ver [Core: retención](core-retention.md). |
| [`Core/Details/`](../../../../src/Earshot.Core/Details/) | Escribe `.details.json` mediante `MeetingDetailsFile.Write`; lee las reuniones mediante `TranscriptLibrary`. Ver [Core: detalles](core-details.md). |
| [`Cli/Commands/SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs) | `earshot search` (resaltado) y `earshot mcp` (aloja `McpServer` en stdin/stdout; le dice si `TaskDetection.Enabled`). |
| [`Core/TaskDetection/`](../../../../src/Earshot.Core/TaskDetection/) | `TaskStore` y `AgentHandoff.Describe` detrás de las herramientas de tareas `list_tasks` y `get_task`; `live.md`, que lee `live_transcript`. Consulta [Detección de tareas](core-task-detection.md). |
| [`Cli/Commands/RecordingsCommands.cs`](../../../../src/Earshot.Cli/Commands/RecordingsCommands.cs) | `earshot recordings export` (luego `LinkAudioFiles`) y `recordings move`. |
| [`App/ViewModels/MeetingsViewModel.cs`](../../../../src/Earshot.App/ViewModels/MeetingsViewModel.cs), `HomeViewModel.cs`, `VoicesViewModel.cs` | La página Reuniones de la app y la página Inicio listan/buscan mediante `TranscriptLibrary`. Ver [App: páginas](app-pages.md). |
| [`skills/analyze-meeting/SKILL.md`](../../../../skills/analyze-meeting/SKILL.md) | La skill del agente que escribe `<name>.summary.md` con el front matter de detalles. Ver [Skill del agente](agent-skill.md). |
| Pruebas | [`tests/Earshot.Tests/Output/`](../../../../tests/Earshot.Tests/Output/): `TranscriptWriterTests`, `TranscriptFormatTests`, `TranscriptLibraryTests` + `McpServerTests`, `TranscriptAudioTests`, `TranscriptFilesTests`; las herramientas de tareas en [`tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs`](../../../../tests/Earshot.Tests/TaskDetection/TaskMcpTests.cs). |

## Para qué sirve

> 📖 **Desde cero:** [Markdown y front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md), [Normalización de texto y búsqueda](../08-concepts/text-normalization-and-search.md), [JSON-RPC y MCP](../08-concepts/json-rpc-and-mcp.md), [Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md).

El producto de Earshot es un **archivo**: una transcripción por reunión, en una carpeta que pertenece al usuario
(`Documents\Earshot\Transcripts` por defecto). Ese archivo tiene tres públicos:

1. **Personas**: lo abren en un editor o en un visor de Markdown; tiene que leerse bien, enlazar sus capturas y
   su audio, y tener un nombre razonable (`2026-12-05/1400-ms-teams-sprint-review.md`).
2. **Agentes de IA** (la skill `analyze-meeting`, cualquier asistente): lo leen; la cabecera tiene que ser
   legible por una máquina (front matter YAML) y cada línea hablada tiene que tener una hora y una persona que habla.
3. **El propio Earshot**: lo vuelve a leer más tarde; la lista de reuniones de la app, `earshot search`, el
   servidor MCP, los detalles de las reuniones y la retención (que tiene que saber qué archivos escribió
   *Earshot*, para no borrar nunca las notas propias del usuario).

Este módulo es dueño de ese formato de archivo por los dos lados: `TranscriptWriter` lo escribe, y
`TranscriptFormat` guarda los patrones que usan todos los lectores, "so that what is written and what is read
cannot drift apart" (para que lo que se escribe y lo que se lee no puedan desalinearse; commit `715a315`).
Encima de los archivos, `TranscriptLibrary` es un minúsculo motor de búsqueda (sin índice, lee los archivos
cada vez), y `McpServer` expone esa biblioteca a los agentes de IA.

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
    Lib --> App["App: Reuniones, Inicio"]
    Lib --> MCP["McpServer (earshot mcp)"]
    MCP <-->|"JSON-RPC sobre stdio"| Client["Claude Code, Cursor..."]
```

## Cómo es una transcripción

Una transcripción en Markdown, exactamente como la construye `RenderMarkdown` (valores *ilustrativos*):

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

La misma reunión como texto (`Output.Format = Text`):

```
Transcript 2026-12-05 14:00 - 14:42 (ms-teams, pt, large-v3-q5_0): Sprint Review
Audio: C:\Users\you\AppData\Local\Earshot\recordings\20261205-140000-ms-teams
Audio files: 1400-ms-teams-sprint-review.mp3

[00:00:05] Speaker 1: Good morning. Can we start with the payments integration?
[00:00:09] Screenshot: 1400-ms-teams-sprint-review/00-00-09.png (Sprint board | Microsoft Teams)
[00:00:11] Me: Sure. The API needs to be ready by the end of January.

-- Generated by Earshot 0.1.35
```

Cosas en las que fijarse:

- El **marcador** (`generator: Earshot <version>` dentro del front matter, `-- Generated by Earshot <version>`
  como última línea de un archivo de texto) es la forma en que todos los lectores reconocen una transcripción
  de Earshot.
- Las horas son **desplazamientos desde el inicio de la grabación** (`[00:12:34]` = 12 min 34 s dentro de
  `me.wav` y `others.wav`), no horas de reloj. Eso es lo que permite que la skill y `earshot transcribe --from`
  vuelvan al audio.
- Las líneas se escriben con `StringBuilder.AppendLine`, es decir `Environment.NewLine` = **CRLF en Windows**.
  Todos los lectores separan por `\n` y quitan el `\r`.
- Los archivos son UTF-8 **sin BOM** (`SafeFile.Utf8NoBom`): un BOM pondría tres bytes invisibles antes de
  `---` y rompería la detección del front matter en muchas herramientas.

## `TranscriptMetadata` y `TranscriptImage` (records)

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

`TranscriptMetadata` es todo lo que dice la cabecera. `Audio` es la carpeta de la sesión (solo con
`Audio.KeepAudio`); `AudioFiles`, los nombres de los archivos guardados junto a la transcripción, que rellena el
propio `Write` en cuanto los conoce. `TranscriptImage.Source` significa dos cosas según la etapa: el archivo de
imagen que hay que copiar (entrada de `Write`) y luego el enlace relativo que hay que dibujar (entrada de
`RenderMarkdown`). Los records con `with` hacen ese cambio barato: `image with { Source = ... }`.

## `TranscriptWriter` (clase estática)

Constantes: `MarkdownMarker = "generator: Earshot"`, `TextMarker = "Generated by Earshot"`. La retención, la
biblioteca y los detalles las leen.

### `Write`: de los segmentos a un archivo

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

Línea a línea:

1. La extensión sigue a `Output.Format`.
2. **La ruta.** Dos casos:
   - Sin `basePath` (no se tomó ninguna captura): se aplica la plantilla del nombre de archivo y luego
     `UniqueBase` agrega `-2`, `-3`... hasta que no exista ni `name.md`, ni `name.txt`, ni una carpeta `name`.
     La comprobación de la carpeta importa: una carpeta con ese nombre puede contener las capturas de otra
     reunión.
   - Un `basePath` reservado durante la grabación (la primera captura llamó a `ReserveBasePath`, que creó la
     carpeta `name/` para las imágenes): solo el archivo tiene que ser único (`MakeUnique`); la carpeta es
     nuestra.
3. `CopyImages` pone las capturas en la carpeta con el nombre de la transcripción y devuelve los enlaces.
4. `writeAudio` (que viene de `SessionTranscriber`) exporta el audio de la reunión con el nombre **final** (así
   `1400-teams-2.md` recibe `1400-teams-2.mp3`), y los nombres de los archivos entran en los metadatos.
5. Generar y escribir. `Write` usa `File.WriteAllText` directamente (no el archivo temporal más movimiento que
   se usa para `session.json`); la sesión solo se marca como `Done` después de que esto vuelve, así que un
   fallo aquí hace que la reunión se vuelva a transcribir en el siguiente arranque.

### El nombre del archivo: `BasePath` y `FileNameTemplate`

```csharp
private static string BasePath(OutputOptions output, string app, DateTimeOffset start, string? title) =>
    Path.Combine(
        output.ExpandedTranscriptsDir,
        FileNameTemplate.Render(output.FileNameTemplate, start, FileNameTemplate.SanitizeSegment(app), title));
```

`FileNameTemplate.Render` (en [Core: configuración](core-configuration.md)) convierte
`{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` en `2026-12-05\1400-ms-teams-sprint-review`:

- `{title}` se convierte en `MeetingTitle.Slug(title)` (ASCII en minúsculas, sin acentos, los demás caracteres
  → `-`). Cuando no hay título, la regex `[-_ .]?\{title\}` quita el token **y el separador que lo precede**,
  así que el nombre es `1400-ms-teams` y no `1400-ms-teams-` (commit `1a876cd`).
- `{date}` / `{time}` aceptan cualquier formato de .NET (`yyyy-MM-dd`, `HHmm` por defecto), con la cultura
  invariante.
- El resultado se divide por `/` y `\`; cada segmento pasa por `SanitizeSegment` (caracteres no válidos en
  nombres de archivo y caracteres de control → `_`, puntos finales recortados, `.` y `..` → `_`), así que
  **ninguna plantilla puede escapar de la carpeta de transcripciones**.
- Un token desconocido lanza `FormatException`; `ConfigValidator` aplica la plantilla una vez durante la
  validación, así que una plantilla incorrecta se rechaza antes de usarse.

`FileNameTemplate.MakeUnique(basePath, extension)` prueba `base.ext`, `base-2.ext`, `base-3.ext`...: una
transcripción **nunca se sobrescribe** (prueba `TranscriptWriterTests.Write_uses_template_and_never_overwrites`).

### `ReserveBasePath` y `ImagesDirectory`

```csharp
public static string ReserveBasePath(OutputOptions output, string app, DateTimeOffset start, string? title = null)
{
    var basePath = UniqueBase(BasePath(output, app, start, title));
    Directory.CreateDirectory(basePath);
    return basePath;
}
```

La llama `SessionStore.AddScreenshot` en la primera captura de una reunión (commit `98a8412`: las capturas se
guardan directamente en la carpeta de transcripciones en lugar de copiarse al final). Crear la carpeta *es* la
reserva: el siguiente `UniqueBase` la ve y elige otro nombre. Se usa el título conocido en ese momento; si el
nombre de la reunión se conoce más tarde, la transcripción conserva el nombre reservado.

`ImagesDirectory(transcriptPath)` es la ruta de la transcripción sin su extensión: `1400-teams.md` →
`1400-teams/`.

### `CopyImages`

Para cada captura que todavía existe, ordenada por tiempo: si ya está en la carpeta de imágenes (se guardó ahí
durante la grabación), solo la enlaza; si no (sesiones de la 0.1.10), la copia ahí con un nombre único. Los
enlaces son relativos y usan `/`: `1400-teams/00-12-34.png`, así que la carpeta de transcripciones se puede
mover o sincronizar entera.

### `RenderMarkdown`

Construye el front matter línea a línea con `CultureInfo.InvariantCulture` (así un Windows en portugués nunca
escribe `14,5` ni nombres de mes localizados):

| Línea | Se escribe cuando | Valor |
|---|---|---|
| `app:` | siempre | `YamlQuote(App)` |
| `title:` | se conoce el título | `YamlQuote(Title)` |
| `start:`, `end:` | siempre | `yyyy-MM-ddTHH:mm:sszzz` (ISO 8601 con desplazamiento) |
| `duration:` | siempre | `FormatTime(End - Start)` |
| `language:`, `model:` | siempre | entre comillas cuando hace falta |
| `runtime:` | se conoce | p. ej. `Cuda` |
| `audio:` | `KeepAudio` | la carpeta de la sesión |
| `audio_files:` | se guardó audio | una lista YAML en flujo `["a.mp3", "a.me.mp3"]` |
| `generator: Earshot <version>` | siempre | el marcador |

Luego el título `# Transcript <start> (<app>)[: <title>]`, la línea con el enlace al audio, `_No speech detected._`
cuando no hay segmentos, y el cuerpo que sale de `Interleave`: cada línea hablada como
`**[hh:mm:ss] Speaker:** text`, cada captura como `![Screenshot hh:mm:ss - Window](link)`, cada una seguida de
una línea vacía (un salto de párrafo en Markdown).

### `Interleave`: dónde van las capturas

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

Una mezcla de dos listas ordenadas: una captura va **antes del primer segmento que empieza después de ella**;
una tomada exactamente cuando empieza un segmento va después de ese segmento (`<`, no `<=`); las posteriores al
último segmento van al final (`i == segments.Count` usa `TimeSpan.MaxValue`). El commit `88c79ec` hizo que los
dos formatos usaran este único iterador. Prueba:
`Screenshots_come_before_the_first_line_spoken_after_them_in_both_formats`.

### `RenderText`

Primera línea `Transcript <start> - <end HH:mm> (<app>, <language>, <model>)[: <title>]`, líneas opcionales
`Audio:` y `Audio files:`, una línea en blanco, `(no speech detected)` cuando está vacía, una línea por segmento
(`[hh:mm:ss] Speaker: text`) o por captura (`[hh:mm:ss] Screenshot: link (Window)`), una línea en blanco y
`-- Generated by Earshot <version>`.

### Pequeños métodos auxiliares

| Método | Qué hace |
|---|---|
| `FormatTime(time)` | `hh:mm:ss` con horas por encima de 24 (`25:01:01`), negativo → `00:00:00`; `(int)TotalHours` + `\:mm\:ss`. |
| `TryParseTime(text, out time)` | `754`, `12:34` o `1:02:34`; solo la última parte puede tener decimales; minutos y segundos por debajo de 60. Lo usa `earshot transcribe --from/--to`. |
| `RelinkAudio(transcript, old, new)` | Después de `recordings move`: reemplaza `audio: <old>` / `Audio: <old>` por la carpeta nueva (reemplazo exacto de texto). |
| `LinkAudioFiles(transcript, files)` | Después de `recordings export`: inserta `audio_files:` antes del marcador y el enlace `Audio:` después del título (Markdown), o `Audio files:` después de la cabecera (texto). Devuelve false para un archivo que no es de Earshot o que ya tiene archivos de audio. Conserva los finales de línea del archivo. |
| `UnlinkAudioFiles(transcript)` | Antes de que la retención borre el audio de una transcripción que se queda: quita esas mismas líneas, y nada más. Conserva los finales de línea y la fecha del archivo. |
| `MarkdownAlt(image)` | `Screenshot hh:mm:ss - Window`, la ventana en una sola línea, `\`, `[`, `]` escapados (cerrarían el texto alternativo). |
| `MarkdownLink(link)` | Enlace simple, o `<link>` (corchetes angulares de CommonMark) cuando tiene espacios o paréntesis, con `<`/`>` codificados con porcentaje. |
| `OneLine(text)` | Reduce todo el espacio en blanco (incluidos los saltos de línea en los títulos de ventana) a espacios simples. |

## `TranscriptFormat` (clase estática parcial interna)

[`TranscriptFormat.cs`](../../../../src/Earshot.Core/Output/TranscriptFormat.cs). Los patrones, en un solo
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

- `[GeneratedRegex]` hace que el compilador genere el código de comparación en tiempo de build (rápido y
  seguro con trimming: Earshot se publica con trimming).
- `\d{2,}` para las horas: en teoría, una reunión puede durar 100 horas.
- `(.+?):` es **perezoso** (lazy), así que la persona que habla termina en el primer `:` seguido del resto del
  patrón; una etiqueta como `Me / Speaker 1` funciona, y unos dos puntos dentro del *texto* se quedan en el
  texto.
- `(?!Screenshot:)` es un look-ahead negativo: en una transcripción de texto, una línea de captura tiene la
  misma forma que una línea hablada por la persona "Screenshot", así que se excluye explícitamente.

`TryParseLine(line, out time, out speaker, out text)` prueba Markdown y luego texto. `YamlQuote` escribe un
valor tal cual cuando solo tiene letras, dígitos, `-`, `_`, `.`; si no, entre comillas dobles con `\` y `"`
escapados. `YamlUnquote` deshace exactamente eso. (No son una implementación general de YAML: ver
[Markdown y front matter YAML](../08-concepts/markdown-and-yaml-front-matter.md) para lo que eso significa.)

## `TranscriptFiles` y `RecentTranscripts`

[`TranscriptFiles.cs`](../../../../src/Earshot.Core/Output/TranscriptFiles.cs) (interna) lista los archivos
`.md` y `.txt` en todas las subcarpetas. El commit `62ef4aa` la convirtió en el único listador, "each caller
keeping its own error handling" (cada llamador conserva su propio manejo de errores):

- `Enumerate(root, skipInaccessible: false)`: enumeración recursiva simple; una carpeta ilegible lanza una
  excepción (la biblioteca la captura y no muestra nada, en lugar de una lista parcial).
- `Enumerate(root, skipInaccessible: true)`: `EnumerationOptions { RecurseSubdirectories = true,
  IgnoreInaccessible = true }`; el `EnumerationOptions` de .NET también omite por defecto los archivos ocultos y
  de sistema. La retención usa esta (prueba `Only_the_retention_skips_hidden_files`).
- `Meetings(root)`: sin los archivos `.summary.md`.

Los archivos se enumeran de forma **perezosa** (lazy), así que la excepción (si la hay) aparece durante la
iteración, dentro del `try` del llamador.

[`RecentTranscripts.cs`](../../../../src/Earshot.Core/Output/RecentTranscripts.cs): `List(dir, count)` ordena
por `LastWriteTimeUtc`, de la más nueva a la más antigua; `Latest(dir)` da una ruta. No comprueba el marcador
(es para "abrir la última transcripción", una operación barata).

## `MeetingSummary`

[`MeetingSummary.cs`](../../../../src/Earshot.Core/Output/MeetingSummary.cs). `1400-teams.md` →
`1400-teams.summary.md` (`PathOf`), e `IsSummary(path)`. Earshot nunca escribe un resumen; lo hace la skill
`analyze-meeting`. Earshot lo trata como parte de la reunión: no aparece como transcripción, se busca junto con
ella, lo lee `read_meeting` y la retención lo borra junto con ella.

## `DetailsSource`, `MeetingDetails`, `MeetingDetailsFile`

[`MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs). Commit `9def4d5`: "Each meeting
can have details that make it easy to find weeks later" (cada reunión puede tener detalles que la hacen fácil
de encontrar semanas después).

`DetailsSource`: `"agent"` (front matter del resumen del agente), `"local"` (un modelo en este equipo), o un id
de proveedor (`anthropic`, `openai`, `google`); `IsApi(source)`.

`MeetingDetails(Subject, Tags, People, Summary, Source, Model, CreatedAt)`:

| Miembro | Qué hace |
|---|---|
| `IsEmpty` | Sin asunto, etiquetas, personas ni resumen. |
| `Text` | Todos los valores unidos por saltos de línea, para el texto donde se busca. |
| `Fill(other)` | Conserva los valores de este y toma los de `other` para lo que falta. |
| `Clean(...)` | Reduce el espacio en blanco, descarta valores vacíos y repetidos (comparados con `TranscriptLibrary.Normalize`, así que `Ana` y `ána` son uno solo), quita `#` y comillas, y limita longitudes: asunto 120, resumen 600, 8 etiquetas, 12 personas, 40 caracteres cada una. Un valor demasiado largo se corta en el último espacio y recibe `…` ("models can ramble": los modelos pueden divagar). |

`MeetingDetailsFile`:

- `PathOf(transcript)` → `<name>.details.json`; `IsDetails(path)`.
- `Load(transcript, summary, fromSummary, local)`: los detalles del agente completados con los del archivo
  local. **Gana el agente** (leyó la reunión entera con el contexto del usuario).
- `Read(transcript)`: deserializa el JSON en snake_case y lo limpia. El `source` guardado solo se acepta si son
  de 1 a 40 letras/dígitos ASCII y no es `agent` (un archivo editado a mano no puede hacerse pasar por el del
  agente); si no, es `local`.
- `Write(transcript, details)`: mediante `SafeFile.WriteAllTextAtomic`; `source` se omite para los detalles
  locales.
- `FromSummary(summaryPath)`: lee las primeras 60 líneas y analiza el front matter; `CreatedAt` = la fecha de
  escritura del resumen.
- `ParseFrontMatter(lines)`: un pequeño lector de YAML por líneas. Acepta `key: value`, listas en flujo
  `[a, "b, c", 'd']` (las comas dentro de comillas se conservan, gracias a `SplitFlow`), listas en bloque
  (`key:` y luego líneas `- item`), escalares entre comillas dobles con los escapes `\"`, `\\`, `\n`, entre
  comillas simples con `''`, y escalares simples con un ` # comment` final eliminado. Sinónimos:
  `subject`/`title`, `tags`/`keywords`, `people`/`participants`, `summary`/`abstract`. Un front matter que nunca
  se cierra no es front matter (null).
- `Describe(details)`: `Subject · tag, tag` para la CLI.

La generación de estos detalles (modelo local o API) está en [Core: detalles](core-details.md).

## `TranscriptLibrary` (clase estática parcial)

[`TranscriptLibrary.cs`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs). "Lists, searches and reads
the transcripts Earshot wrote (files without Earshot's header are left out), for `earshot search` and the MCP
server. Matching ignores case and accents." (Lista, busca y lee las transcripciones que escribió Earshot —los
archivos sin la cabecera de Earshot quedan fuera—, para `earshot search` y el servidor MCP. La comparación
ignora mayúsculas y acentos.)

### Records

| Record | Campos |
|---|---|
| `MeetingEntry` | `Path, App, Title, Start, Duration, Language, SummaryPath, Details` |
| `MatchedLine` | `Time, Speaker, Text, FromSummary` (hora y persona null para las líneas del resumen) |
| `SearchHit` | `Meeting, Lines` (las mejores), `TotalMatches` (todas las líneas que coinciden) |
| `MeetingFilter` | `Since, Until, App, Limit = 20, AgentDetails = true, LocalDetails = true` |
| `TranscriptHeader` (`readonly record struct` privado) | `App, Title, Start, Duration, Language` |

### Leer un archivo: `Entry`, `TryParseMarkdownHeader`, `TryParseTextHeader`

`Entry(file, filter)` lee **solo las primeras 30 líneas** (`File.ReadLines(...).Take(30)`, que deja de leer el
archivo ahí), busca el resumen que está a su lado y luego:

```csharp
var parsed = head.Length > 0 && head[0] == "---"
    ? TryParseMarkdownHeader(file, head, out var header)
    : TryParseTextHeader(file, head, out header);
```

`TryParseMarkdownHeader` busca el `---` de cierre, exige una línea que empiece por `generator: Earshot`
**dentro** del front matter, divide cada línea en el primer `:`, quita las comillas de los valores y lee
`start` (si no, usa la fecha del archivo), `duration` (si no, desconocida), `app`, `title`, `language`.
`GroupBy(...).First()` conserva la primera de las claves duplicadas en lugar de lanzar una excepción.

`TryParseTextHeader` compara la primera línea con `TextHeader()` **y** exige `Generated by Earshot` en una de las
últimas 3 líneas. La hora de fin solo tiene `HH:mm`; una reunión que cruzó la medianoche (fin anterior al
inicio) recibe el día siguiente.

`IsEarshotTranscript(file)` aplica las mismas dos reglas. El commit `4b647a6` hizo que la retención la usara,
así que una nota que simplemente *menciona* `generator: Earshot` en su texto nunca se toma por una
transcripción (prueba `RetentionTests.Notes_that_only_mention_the_marker_are_not_transcripts`).

### `Meetings`, `List`, `WithoutDetails`, `Describe`, `Read`

`Meetings(dir, filter)` enumera `TranscriptFiles.Meetings`, construye las entradas, filtra por `Since` / `Until`
(sobre el inicio de la reunión) y por `App` (subcadena normalizada de la app **o** del título), y ordena de la
más nueva a la más antigua. Es perezoso: `List` toma `Math.Max(1, filter.Limit)`.

`WithoutDetails(dir, agentDetails, since, again)`: transcripciones sin detalles, **de la más antigua a la más
nueva** (en el orden en que se grabaron), para `earshot details run` y el botón "Reuniones anteriores" de la
app.

`Describe(path)`: la entrada de una reunión sin detalles (la usa el prompt de los detalles).

`Read(dir, path)` es el importante para la seguridad, porque el servidor MCP le pasa una ruta elegida por un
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

- `GetFullPath` resuelve `..` y `.` **antes** de la comprobación, así que `transcripts\..\..\Windows\win.ini`
  se convierte en `C:\Windows\win.ini` y no la pasa.
- La raíz recibe un separador final antes de `StartsWith`, así que `C:\T\transcripts-old\x.md` no está
  "dentro" de `C:\T\transcripts`.
- Incluso dentro de la carpeta, el archivo tiene que ser una **transcripción de Earshot** (si no, `Entry`
  devuelve null), así que las notas privadas del usuario en la misma carpeta nunca se sirven.
- Pruebas: `TranscriptLibraryTests.Reads_only_transcripts_inside_the_folder` y
  `McpServerTests.Reports_errors_without_stopping` (pide `C:\Windows\win.ini`).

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

1. `Terms(query)`: la regex `"([^"]+)"|\S+` toma las `"frases entre comillas"` enteras y las demás palabras una
   por una; cada una se normaliza; se descartan las vacías y las duplicadas. `deploy "Nota Fiscal"` →
   `["deploy", "nota fiscal"]`.
2. Para cada reunión, de la más nueva a la más antigua: lee la transcripción y su resumen.
3. **Coincidencia de la reunión = AND**: el texto normalizado donde se busca (app, título, detalles,
   transcripción, resumen) tiene que contener todos los términos. `Contains` con `StringComparison.Ordinal`
   basta porque los dos lados ya están normalizados.
4. **Clasificación de líneas**: cada línea hablada de la transcripción y cada línea no vacía del resumen (sin
   el front matter) recibe una puntuación = cuántos términos contiene. Las mejores `linesPerMeeting` líneas se
   toman por puntuación (empates: primero la anterior) y luego se vuelven a poner en orden de lectura.
5. `TotalMatches` cuenta todas las líneas con al menos un término.
6. Se detiene después de `Limit` reuniones.

**No hay índice**: cada búsqueda lee los archivos. Son unas pocas decenas de archivos cuando las
transcripciones se borran a los 30 días, y más cada mes en una instalación nueva, que las guarda para siempre; el `break`
temprano mantiene rápidas las búsquedas comunes.

### `Normalize`: plegado de acentos y mayúsculas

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

`FormD` descompone `ã` en `a` + una tilde combinante; las marcas combinantes (`NonSpacingMark`) se descartan;
las letras pasan a minúsculas con la cultura invariante; cualquier secuencia de espacio en blanco (espacios,
tabulaciones, saltos de línea) se convierte en un solo espacio, y el espacio inicial y final desaparece.
`"Reunião  de\nAlinhamento"` → `"reuniao de alinhamento"`. Explicación completa y trampas:
[Normalización de texto y búsqueda](../08-concepts/text-normalization-and-search.md).

### `ParseWhen`

Fechas escritas por una persona o un agente: `today` / `hoje`, `yesterday` / `ontem`, `12h`, `7d`, `2w`, `3m`
(**meses**), `1y`, `2026-12-01` (inicio de ese día, o su último tick con `endOfDay`), `2026-12-01 14:00`, o
cualquier cosa que `DateTimeOffset.TryParse` entienda con la cultura invariante. Null cuando no se entiende.
`until` usa `endOfDay: true`, así que `until: 2026-12-01` incluye ese día entero. Pruebas:
`Understands_dates_and_periods` (theory) y `Rejects_what_is_not_a_date` (`"last tuesday"`).

### `Lines`, `WithoutFrontMatter`, `ReadAll`

`Lines(text, fromSummary)` produce las líneas de la transcripción analizadas por `TranscriptFormat.TryParseLine`;
en un resumen, cualquier otra línea no vacía (excepto `---`) también es una línea. `WithoutFrontMatter` quita la
cabecera de detalles del agente (así una búsqueda por una etiqueta muestra líneas reales del resumen, no el
YAML). `ReadAll` devuelve null ante errores de E/S o de acceso.

## `McpServer`

[`McpServer.cs`](../../../../src/Earshot.Core/Output/McpServer.cs). "A Model Context Protocol server
(JSON-RPC over stdio, one message per line) that lets AI agents list, search and read the user's meeting
transcripts and see whether Earshot is recording. Read-only, local, and limited to the transcripts folder. With
task detection on, also the live transcript of the meeting being recorded and the tasks found in meetings."
(Un servidor Model Context Protocol —JSON-RPC sobre stdio, un mensaje por línea— que permite a los agentes de IA
listar, buscar y leer las transcripciones de reuniones del usuario y ver si Earshot está grabando. Solo
lectura, local y limitado a la carpeta de transcripciones. Con la detección de tareas activada, también la
transcripción en vivo de la reunión que se está grabando y las tareas encontradas en las reuniones.) Lo agregó el commit `3b30f8a`. Lee primero
[JSON-RPC y MCP](../08-concepts/json-rpc-and-mcp.md).

### Quién lo ejecuta

`earshot mcp` (`McpCommand` en [`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs)).
El agente (Claude Code, Cursor...) inicia `earshot.exe mcp` como proceso hijo y habla con él a través de su
entrada y su salida estándar:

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

- La carpeta de transcripciones es una **función**, llamada en cada solicitud, así que un cambio de
  configuración se aplica sin reiniciar el servidor del agente.
- El estado viene de `status.json` (lo escribe el grabador, otro proceso).
- UTF-8 sin BOM en ambas direcciones; `NewLine = "\n"` porque el protocolo es un mensaje JSON por línea.
- Cuando stdin **no** está redirigida (una persona escribió `earshot mcp` en una terminal), imprime cómo
  conectarlo: `earshot connect claude` o `codex` y, para otras herramientas, la entrada JSON de MCP con la ruta real del
  ejecutable. Después termina.

El constructor recibe `transcriptsDir`, una función `status` opcional, una función `now` opcional (las pruebas
fijan la hora) y una función `tasksEnabled` opcional (`null` = apagada). Como la carpeta, `TaskDetection.Enabled`
se lee del archivo en cada solicitud.

### `RunAsync`: el transporte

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

Lee una línea, la responde y hace **flush** (el cliente está esperando en la tubería; sin un flush, la respuesta
se quedaría en el buffer). El bucle termina cuando stdin se cierra (`ReadLineAsync` devuelve null): el agente
cerró el servidor. Las solicitudes se atienden de una en una, en orden.

### `Handle`: un mensaje JSON-RPC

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

| Paso | Regla de JSON-RPC |
|---|---|
| No es JSON | `-32700 Parse error`, `id: null`. |
| No es un objeto (p. ej. un array, un lote) | `-32600 Invalid request`. Los lotes no se admiten (la revisión 2025-06-18 de MCP los eliminó). |
| Sin `method` de tipo string | `-32600`, devolviendo el id. |
| Sin `id` | Una **notificación**: ninguna respuesta (`notifications/initialized`, `notifications/cancelled`). |
| Método conocido | `Result(id, ...)` con el id copiado (`DeepClone`: un `JsonNode` solo puede tener un padre). |
| Método desconocido | `-32601 Method not found`. |
| `ArgumentException` (nombre de herramienta ausente o desconocido) | `-32602 Invalid params`. |

Se usa `JsonNode` (el DOM de System.Text.Json) en lugar de clases tipadas porque los mensajes son pequeños y su
forma varía según el método.

### `Initialize`

Responde con la versión del protocolo (la del cliente, si es una de `2024-11-05`, `2025-03-26`, `2025-06-18`;
si no, la más reciente), `capabilities.tools.listChanged = false` (el servidor nunca anuncia un cambio, aunque las herramientas de tareas
aparecen y desaparecen con `TaskDetection.Enabled`),
`serverInfo` (`earshot`, versión) y **`instructions`**: un texto corto que el cliente le pasa al modelo,
explicando las tres herramientas, las etiquetas (`Me`, `Others`, `Speaker N`, nombres conocidos) y que "names
and numbers can be misheard" (los nombres y los números pueden oírse mal).

### `Tools`: las cuatro herramientas, y tres para la detección de tareas

| Herramienta | Argumentos | Resultado (`structuredContent`) |
|---|---|---|
| `search_meetings` | `query` (obligatorio), `since`, `until`, `app`, `limit` (por defecto 10), `lines` (por defecto 5) | `{ query, results: [ meeting + total_matching_lines + lines: [{ time, speaker, text, source }] ] }` |
| `list_meetings` | `since`, `until`, `app`, `limit` (por defecto 20) | `{ meetings: [ meeting ] }` |
| `read_meeting` | `path` (obligatorio) | Dos contenidos de texto: la transcripción entera y luego `Summary (<file>):` + el resumen. |
| `recording_status` | — | `{ running, state, recording_app, recording_minutes, paused_until, waiting_for_transcription, transcribing, failed_transcriptions, last_transcript }` |
| `live_transcript` | `minutes` (por defecto: toda la reunión hasta ahora) | Solo texto: las líneas con hora de `live.md`. |
| `list_tasks` | `meeting` (`current`, o la ruta de una transcripción; por defecto: las reuniones más recientes), `limit` (por defecto 5) | `{ meetings: [ { meeting, start, transcript, live, tasks: [ { id, title, time, requested_by, project, state } ] } ] }` |
| `get_task` | `id` (obligatorio) | Solo texto: la tarea (`AgentHandoff.Describe`) y las líneas de la reunión a su alrededor. |

Las tres últimas se listan, y se responden, **solo mientras `tasksEnabled()` es verdadero** (detección de tareas
activada). Si no, `tools/list` da las cuatro primeras y llamar a una herramienta de tareas es llamar a una
herramienta desconocida (`-32602`; prueba `Lists_the_task_tools_only_while_detection_is_on`). Consulta
[Las herramientas de tareas](#las-herramientas-de-tareas) más abajo.

Un objeto "meeting" (`Meeting(m)`) tiene `path`, `start`, `app`, `title`, `duration_minutes`, `language`,
`summary_path`, `subject`, `tags`, `people`, `about`. El `inputSchema` de cada herramienta es un JSON Schema con
`additionalProperties: false` y enteros con `minimum: 1`; cada una tiene `annotations: { readOnlyHint: true,
openWorldHint: false }` para que los clientes sepan que no cambia nada ni toca nada fuera.

### `CallTool` y los dos tipos de errores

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

MCP distingue los **errores de protocolo** (la propia solicitud está mal: herramienta desconocida → error
JSON-RPC `-32602`) de los **errores de herramienta** (la herramienta se ejecutó pero falló: fecha incorrecta,
ruta no encontrada → un resultado normal con `isError: true` y un mensaje que el *modelo* puede leer y sobre el
que puede actuar, p. ej. "Use list_meetings or search_meetings for paths"). La `ToolException` privada marca el
segundo tipo.

`Content(data)` devuelve tanto un bloque de texto (el JSON como string, para los clientes que solo leen texto)
como `structuredContent` (el mismo objeto, para los clientes de la revisión 2025-06-18).

### Argumentos y límites

| Auxiliar | Regla |
|---|---|
| `String(args, name)` | Un string JSON, recortado; vacío → null. |
| `Integer(args, name)` | Un entero, o un número con valor entero (`5.0`); cualquier otra cosa → null (se usa el valor por defecto). |
| `Filter(args, default)` | `since` (inicio del día), `until` (fin del día) mediante `ParseWhen` (un formato desconocido es un error de herramienta), `app`, `limit` acotado a **1–200**. |
| `lines` | `?? 5`; los valores negativos no dan ninguna línea. |

### `Status`

Lee la instantánea; si no hay ninguna o está desactualizada (más de 5 s), `{ "running": false }`. Si no, el
estado, la app y los minutos solo mientras está en `Recording`, el fin de la pausa, la longitud de la cola, si
se está transcribiendo algo, el número de reuniones que fallaron y la ruta de la última transcripción. Nada del
texto de las transcripciones, igual que el propio archivo de estado.

### Las herramientas de tareas

Leen lo que escribe la [detección de tareas](core-task-detection.md). `Running()` es la instantánea de estado
cuando no está desactualizada; la reunión que se está grabando es `Running()` con `State == Recording`, cuyo
`Tasks` (un `TaskDetectionStatus`) da las rutas de su `tasks.json` y de su `live.md`.

| Herramienta | Cómo responde |
|---|---|
| `live_transcript` | Lee `Tasks.LiveTranscript` (el `live.md` en la carpeta de la grabación). Con `minutes`, conserva la línea de título y las líneas de como mucho esos minutos antes de la última (horas leídas por `TranscriptFormat.TryParseLine` y `TranscriptWriter.TryParseTime`). Nada grabándose, o sin archivo: error de herramienta "No meeting is being recorded and transcribed live right now." |
| `list_tasks` | Sin `meeting`: `TaskStore.All(transcriptsDir, current)`, primero la reunión actual, luego los `*.tasks.json` del más nuevo al más antiguo, `limit` acotado a **1–50**. `current`: la reunión que se está grabando, o un error de herramienta. Una ruta: el `TaskStore.PathOf` de una transcripción que `TranscriptLibrary.Read` acepta (dentro de la carpeta, con el marcador), o un error de herramienta. `live` es `true` hasta que el `State` del archivo es `Done`; `state` es `new`, `sent` o `dismissed`. |
| `get_task` | `TaskStore.FindTask` busca en los mismos archivos, del más nuevo al más antiguo; un id desconocido es un error de herramienta ("Use list_tasks for ids."). El texto es `AgentHandoff.Describe` (título, reunión, hora, quién lo pidió, proyecto, carpeta, estado, descripción, cita, preguntas abiertas), luego "The meeting around it:" y las líneas desde 2 minutos antes de la tarea hasta 1 minuto después. Esas líneas salen de la transcripción cuando está dentro de la carpeta de transcripciones; si no, de `live.md`, y **solo** para una tarea de la reunión que sigue en curso (`State` distinto de `Done`), nunca para una anterior. |

Las herramientas de tareas van un paso más allá de "limitado a la carpeta de transcripciones": `live.md` y el
`tasks.json` actual están en la carpeta de la grabación. Sus rutas vienen de `status.json`, que escribe el grabador,
nunca del agente.

> 🧪 **Pruébalo.** Habla con el servidor a mano, sobre una carpeta de datos vacía (no se lee nada tuyo):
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
> Vuelven tres respuestas (la notificación no recibe ninguna). La lista está vacía: la carpeta no tiene
> transcripciones.

## CLI: `earshot search` (`SearchCommand`)

[`SearchCommands.cs`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs). Construye la consulta (un
argumento con un espacio se vuelve a poner entre comillas, así `earshot search "nota fiscal"` sigue siendo una
frase), valida `--since` / `--until` con `ParseWhen`, llama a `TranscriptLibrary.Search` con `--limit` (10) y
`--lines` (3), e imprime cada resultado: inicio, app, título, duración, número de líneas que coinciden, ruta,
detalles y las mejores líneas.

- `Excerpt(text, terms, 160)`: para las líneas largas, unos 160 caracteres alrededor de la primera coincidencia,
  con `…`.
- `Highlight(text, terms)`: marca los términos en amarillo **en el texto original**, con acentos y todo. Pliega
  el texto carácter a carácter (`Normalize(c.ToString())` da 0 o 1 carácter), así que las posiciones en el
  texto plegado son posiciones en el original, y luego escapa el markup de Spectre (`[` → `[[`) alrededor de
  los tramos marcados.

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Dos reuniones empiezan en el mismo minuto en la misma app | La segunda transcripción es `...-2.md`; no se sobrescribe nada. |
| La plantilla no tiene `{title}` y la reunión tiene nombre | El nombre sigue estando en el front matter (`title:`) y en el título. |
| El título de una ventana contiene un salto de línea o corchetes | `OneLine` y el escape del texto alternativo mantienen válido el Markdown. |
| Una captura se borró antes del final de la reunión | Se omite (`File.Exists`). |
| La carpeta de transcripciones contiene notas `.md` propias del usuario | Nunca se listan, buscan, sirven por MCP ni borran (no tienen marcador). |
| Una nota *menciona* `generator: Earshot` en su texto | Sigue sin ser una transcripción: el marcador tiene que estar dentro de un front matter que empiece en la línea 1. |
| Se borró a mano el `start:` de una transcripción | Se usa la fecha de última escritura del archivo. |
| Una transcripción de texto cruza la medianoche | Su fin recibe el día siguiente, así que la duración sigue siendo positiva. |
| Un agente pide a `read_meeting` `C:\Windows\win.ini` o `..\..\x` | Error de herramienta ("No Earshot transcript at ..."); el servidor sigue funcionando. |
| Un agente envía una fecha como "last tuesday" | Error de herramienta que explica los formatos aceptados. |
| Un agente pide `limit: 10000` | Se acota a 200. |
| Un agente envía un método desconocido | `-32601`; herramienta desconocida `-32602`. |
| Earshot no se está ejecutando cuando se llama a `recording_status` | `running: false` (no hay archivo de estado, o está desactualizado). |
| Un agente llama a `get_task` con la detección de tareas apagada | `-32602 Unknown tool: get_task`; la herramienta tampoco está en `tools/list`. |
| Un agente llama a `live_transcript` entre dos reuniones | Error de herramienta: ninguna reunión se está grabando y transcribiendo en vivo. |
| Se activa `TaskDetection.Enabled` con un agente conectado | El siguiente `tools/list` trae siete herramientas; el servidor no envía notificación (`listChanged: false`). |
| Se edita el archivo de configuración mientras hay un agente conectado | La siguiente solicitud usa la nueva carpeta de transcripciones. |

## Ajustes que afectan a este módulo

| Clave | Por defecto | Validación | Efecto |
|---|---|---|---|
| `Output.TranscriptsDir` | `Documents\Earshot\Transcripts` | no vacío | Dónde se escriben y se buscan las transcripciones (con las variables de entorno expandidas). |
| `Output.FileNameTemplate` | `{date:yyyy-MM-dd}/{time:HHmm}-{app}-{title}` | tiene que poder aplicarse (`ConfigValidator`) | Nombre del archivo y subcarpetas. Una configuración que todavía tiene el valor por defecto antiguo (sin `{title}`) se actualiza al cargarse. |
| `Output.Format` | `Markdown` | enum | `.md` con front matter, o `.txt`. |
| `Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate` | `Me`, `Others`, `Speaker {n}` | `{n}` obligatorio | Los nombres de quien habla escritos en cada línea. |
| `Output.TranscriptAudio`, `TranscriptAudioFormat` | `["Meeting"]`, `Mp3` | tipos conocidos | Los archivos de audio enlazados desde la transcripción. |
| `Audio.KeepAudio` | `true` | — | Si la línea `audio:` apunta a la carpeta de la sesión. |
| `Details.FromSummary` | `true` | — | `earshot search` lee los detalles del agente (`MeetingFilter.AgentDetails`). |
| `TaskDetection.Enabled` | `false` | — | `earshot mcp` ofrece `live_transcript`, `list_tasks` y `get_task`. |

Todos se leen en cada escritura o búsqueda, así que se aplican sin reiniciar.

## Pruebas

| Clase de prueba | Qué demuestra |
|---|---|
| `TranscriptWriterTests` | Front matter y líneas de quien habla (horas por encima de 1 h con formato `01:02:05`, comillas en el texto conservadas); capturas intercaladas de forma idéntica en los dos formatos, títulos de ventana en una sola línea; las transcripciones vacías lo dicen; casos límite de `FormatTime`; se usa la plantilla y los archivos nunca se sobrescriben. |
| `TranscriptFormatTests` | Cada línea hablada en Markdown y en texto se vuelve a leer; las capturas en texto no son habla; una captura en Markdown da la hora y la ventana; la cabecera de texto da la reunión; valores YAML entre comillas solo cuando hace falta y leídos de vuelta (theory); las demás líneas no son habla. |
| `TranscriptLibraryTests` | Las cabeceras parciales se siguen listando y los archivos sin marcador quedan fuera; de la más nueva a la más antigua con los datos de la cabecera; la búsqueda exige todos los términos, ignora los acentos y lee los resúmenes; solo lee transcripciones dentro de la carpeta; fechas y periodos (theory); las reuniones sin detalles salen de la más antigua a la más nueva. |
| `McpServerTests` | `initialize` negocia la versión, la notificación no recibe respuesta, cuatro herramientas de solo lectura; resultados de search/list/read; errores de herramienta frente a errores de protocolo (`-32601`, `-32602`, `-32700`); `recording_status` (12,6 minutos a partir de 754 s); una respuesta por línea, líneas en blanco y notificaciones omitidas. |
| `TaskMcpTests` | Las herramientas de tareas aparecen (y responden) solo con la detección activada, después de las otras cuatro; `get_task` da la tarea y solo las líneas a su alrededor; `list_tasks` lista su id; `live_transcript` con y sin `minutes`; un id desconocido es un error de herramienta. |
| `TranscriptAudioTests` | Audio junto a la transcripción por defecto; análisis de los tipos; mezcla; MP3 más pequeño que WAV; pistas ausentes omitidas; el escritor enlaza el audio con el nombre final; `LinkAudioFiles` enlaza una sola vez y conserva los finales de línea; la retención borra el audio solo con transcripciones antiguas; `TryParseTime` (theories); las transcripciones de texto también enlazan el audio. |
| `TranscriptFilesTests` | Lista `.md`/`.txt` de forma recursiva, los resúmenes quedan a cargo del llamador; solo la variante de la retención omite los archivos ocultos. |

## Autoevaluación

1. ¿Cómo distingue Earshot sus propias transcripciones de las notas del usuario en la misma carpeta?
   <details><summary>Respuesta</summary>Markdown: la línea 1 es <code>---</code> y dentro de ese front matter hay
   una línea que empieza por <code>generator: Earshot</code>. Texto: la primera línea coincide con el patrón
   <code>TextHeader</code> y una de las tres últimas líneas contiene <code>Generated by Earshot</code>.</details>

2. ¿Por qué `UniqueBase` también comprueba si existe una *carpeta* con el nombre candidato?
   <details><summary>Respuesta</summary>Una carpeta con el mismo nombre que la transcripción guarda sus capturas;
   puede pertenecer a otra reunión (o haber sido reservada por una que se está grabando). Reutilizar el nombre
   mezclaría las imágenes de dos reuniones.</details>

3. Se toma una captura exactamente a las 00:00:20 y una línea empieza a las 00:00:20. ¿Cuál va primero?
   <details><summary>Respuesta</summary>La línea. <code>Interleave</code> emite una imagen solo cuando su
   desplazamiento es estrictamente menor que el inicio del siguiente segmento.</details>

4. ¿Cuál es la diferencia entre un error JSON-RPC y un resultado con `isError: true` en `McpServer`?
   <details><summary>Respuesta</summary>El error JSON-RPC significa que la solicitud estaba mal a nivel de
   protocolo (error de análisis, método desconocido, herramienta desconocida). <code>isError: true</code> es un
   resultado normal que dice que la herramienta se ejecutó y falló (fecha incorrecta, ruta no encontrada), con
   un mensaje pensado para el modelo.</details>

5. ¿Por qué `Read` llama a `GetFullPath` antes de `StartsWith`, y por qué agrega un separador a la raíz?
   <details><summary>Respuesta</summary><code>GetFullPath</code> resuelve <code>..</code>, así que una escapada
   relativa no puede pasar la comprobación; el separador impide que una carpeta hermana cuyo nombre empieza con
   el mismo texto (<code>transcripts-old</code>) cuente como dentro.</details>

6. ¿Por qué `earshot search "reuniao"` encuentra "Reunião"?
   <details><summary>Respuesta</summary>Tanto los términos de la consulta como el texto donde se busca pasan por
   <code>Normalize</code>: descomposición FormD, marcas combinantes eliminadas, minúsculas invariantes, espacio
   en blanco reducido.</details>

7. ¿Por qué la carpeta de transcripciones se pasa a `McpServer` como un `Func<string>` en lugar de un string?
   <details><summary>Respuesta</summary>Se lee en cada solicitud (<code>store.Load()</code>), así que un cambio
   de configuración tiene efecto mientras el agente mantiene en marcha el mismo proceso del servidor.</details>
