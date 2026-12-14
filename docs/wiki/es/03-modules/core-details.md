# Detalles de las reuniones (`Earshot.Core.Details`)

[← Output](core-output.md) · [Módulos](README.md) · [Inicio](../README.md) · Siguiente: [Plataforma →](core-platform.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Carpeta: [`src/Earshot.Core/Details/`](../../../../src/Earshot.Core/Details/)

```
src/Earshot.Core/Details/
├── DetailsGenerator.cs   ← punto de entrada: describe un lote de reuniones con el modelo local o un proveedor de IA, guarda "<name>.details.json"
├── DetailsPrompt.cs      ← lo que se le dice al modelo (prompts de sistema y de usuario, JSON schema) y cómo se lee y se limpia su respuesta
├── LlamaServer.cs        ← inicia llama-server.exe en 127.0.0.1 con una clave de un solo uso, le pide conteos de tokens y respuestas JSON, lo mata
├── LocalModelTurn.cs     ← un solo modelo de lenguaje local a la vez en este equipo ("details.lock"): los detalles de la reunión y la lectura final de la detección de tareas se esperan
├── DetailsCatalog.cs     ← los tres modelos de lenguaje locales (GGUF) y el build de llama.cpp, fijados por URL, tamaño y SHA-256
├── DetailsSetup.cs       ← descarga el modelo y llama.cpp, comprueba su SHA-256, conserva solo los archivos del servidor
├── ApiCatalog.cs         ← los proveedores de IA (Anthropic, OpenAI, Google), sus modelos más conocidos y los precios por millón de tokens
├── ApiDetails.cs         ← describe una reunión mediante el SDK de un proveedor detrás de IChatClient (y hace cualquier pregunta JSON: detección de tareas); lista de hosts permitidos; ocultación de la clave
└── ApiConnection.cs      ← solo para pruebas: de qué almacén leer la clave y a qué servidor falso enviar las solicitudes
```

Piezas fuera de la carpeta que participan en la misma funcionalidad:

| Pieza | Papel |
|---|---|
| [`Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs) | `MeetingDetails` (el record), `DetailsSource`, `MeetingDetailsFile` (lee/escribe `.details.json`, lee el front matter de un agente, combina ambos). Pertenece a [Output](core-output.md); las partes que usa la generación se explican [más abajo](#meetingdetails-y-meetingdetailsfile-el-lado-de-la-generación). |
| [`Platform/ApiKeyVault.cs`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) | Guarda las claves de API de los proveedores en el Administrador de credenciales de Windows. Pertenece a [Plataforma](core-platform.md); cómo lo usa Details está [más abajo](#apikeyvault-tal-como-lo-usa-details). |
| [`Platform/ChildProcessJob.cs`](../../../../src/Earshot.Core/Platform/ChildProcessJob.cs) | Job object de Windows que mata `llama-server.exe` si Earshot muere ([Job objects](../08-concepts/job-objects.md)). |
| [`Configuration/EarshotOptions.cs`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs) `DetailsOptions` | Los ajustes `Details.*`. Validados en [`ConfigValidator.ValidateDetails`](../../../../src/Earshot.Core/Configuration/ConfigValidator.cs). |
| [`Pipeline/RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs) | El grabador: después de cada transcripción, si `Details.Generate` está activado, llama a `DetailsGenerator.DescribeAllAsync` para esa única reunión ([Pipeline](core-pipeline.md)). |
| [`Transcription/ModelRequirements.cs`](../../../../src/Earshot.Core/Transcription/ModelRequirements.cs) | Indica `RequiredModel.Details` como faltante cuando `Generate` está activado, el proveedor es local y el modelo no está descargado (el banner de la app ofrece la descarga). |
| [`Earshot.Cli/Commands/DetailsCommands.cs`](../../../../src/Earshot.Cli/Commands/DetailsCommands.cs) | `earshot details models | download | run | key` ([Comandos de la CLI](cli-program-and-commands.md)). |
| [`Earshot.App/Services/DetailsService.cs`](../../../../src/Earshot.App/Services/DetailsService.cs) | El ejecutor de lotes de la app (uno a la vez, con progreso y cancelación). |
| [`Earshot.App/ViewModels/AiViewModel.cs`](../../../../src/Earshot.App/ViewModels/AiViewModel.cs), [`AiSections.cs`](../../../../src/Earshot.App/ViewModels/AiSections.cs) | La página *Resúmenes con IA*: proveedor, clave, modelo, modelos locales, "describir todas" ([Páginas de la aplicación](app-pages.md)). |
| [`TaskDetection/TaskModel.cs`](../../../../src/Earshot.Core/TaskDetection/TaskModel.cs) | El modelo de la detección de tareas: con un proveedor, un `ApiDetails` creado para el modelo de la detección de tareas (`Create(options, providerId, model)`) al que se pregunta mediante `AskJsonAsync`; en local, un `LlamaServer` del modelo de los detalles, cuya lectura final toma el mismo `LocalModelTurn` que los detalles. Ver [Detección de tareas](core-task-detection.md). |
| [`Earshot.Cli/Earshot.Cli.csproj`](../../../../src/Earshot.Cli/Earshot.Cli.csproj) | Conserva enteros (root) los SDK de los proveedores en el trimming y los deja fuera de ReadyToRun ([Publicación .NET](../02-fundamentals/06-dotnet-publishing.md)). |
| Pruebas | [`tests/Earshot.Tests/Details/`](../../../../tests/Earshot.Tests/Details/) (`DetailsTests.cs`, `ApiDetailsTests.cs`, `ApiSettingsTests.cs`, `LlamaServerTests.cs`, `LocalModelTests.cs`) y [`tests/Earshot.App.Tests/DetailsTests.cs`](../../../../tests/Earshot.App.Tests/DetailsTests.cs). Ver [Pruebas](#pruebas). |

---

## Para qué sirve

> 📖 **Desde cero:** [Modelos de lenguaje grandes](../08-concepts/large-language-models.md),
> [HTTP y servidores loopback](../08-concepts/http-and-loopback-servers.md),
> [Administrador de credenciales](../08-concepts/credential-manager.md), [Job objects](../08-concepts/job-objects.md),
> [Hash criptográfico](../08-concepts/cryptographic-hash.md) y la página de fundamentos
> [Modelos de lenguaje, locales y por API](../02-fundamentals/05-language-models-local-and-api.md).

Una transcripción responde a "qué se dijo", pero una lista de cincuenta transcripciones llamadas
`0902-ms-teams.md` no te ayuda a encontrar "la reunión en la que decidimos guardar los datos offline". Este
módulo escribe, para cada reunión, cuatro pequeños **detalles**:

| Campo | Ejemplo (de las pruebas) | Límite |
|---|---|---|
| `subject` | `Progress Tracker offline` | 120 caracteres (`MeetingDetails.MaxSubject`) |
| `tags` | `["Progress Tracker", "IndexedDB"]` | 8 etiquetas de 40 caracteres |
| `people` | `["Eduardo"]` | 12 nombres de 40 caracteres |
| `summary` | `Decidiram guardar os dados no navegador.` | 600 caracteres |

Se guardan en `<name>.details.json` junto a la transcripción. La página Reuniones de la app los muestra (el
asunto como título, etiquetas en las que se puede hacer clic, personas, resumen), y la búsqueda,
`earshot search` y el servidor MCP los consultan ([Output](core-output.md)).

Hay **tres autores posibles** de los detalles, y el módulo se ocupa de dos de ellos:

1. **Un agente de IA** que ejecutó la skill `analyze-meeting` los escribe como front matter YAML al principio de
   `<name>.summary.md` ([Skill del agente](agent-skill.md)). No los escribe este módulo; solo los *lee*, y
   **ganan** a los demás (`Details.FromSummary`).
2. **Un modelo de lenguaje local** (por defecto `Details.Provider = "local"`): un modelo GGUF de 3–6 GB que
   ejecuta llama.cpp en este equipo. Nada sale del equipo.
3. **La API de un proveedor de IA** (`Details.Provider = "anthropic" | "openai" | "google"`): el texto compacto
   de la transcripción y el vocabulario se envían por HTTPS al proveedor con la clave de API del usuario; el
   proveedor cobra a la cuenta.

Las partes difíciles, que explica la mayor parte de esta página, son:

- **Decirle a un modelo pequeño exactamente qué hacer** y **no fiarse de su respuesta**: tiene que responder
  solo JSON con una forma fija, y aun así Earshot vuelve a comprobar el JSON, descarta a las personas cuyos
  nombres nunca se dijeron, descarta las etiquetas genéricas y limita todas las longitudes.
- **Hacer caber reuniones largas** en la ventana de contexto del modelo local (24.576 tokens): contar los tokens
  con el propio tokenizador del modelo, dividir en los saltos de línea, describir cada parte y luego unir las
  partes.
- **Ejecutar un servidor HTTP local de forma segura**: escuchar solo en `127.0.0.1`, exigir una clave aleatoria
  creada para esta ejecución, prohibir el acceso a internet, matarlo junto con Earshot y detenerlo en cuanto
  termina el lote para devolver la memoria y la tarjeta gráfica.
- **Proteger la clave de API**: guardada solo en el Administrador de credenciales de Windows, enviada solo a
  tres hosts HTTPS fijados en el código (una lista de permitidos que las variables de entorno no pueden
  cambiar), y eliminada de todos los mensajes de error.

```mermaid
flowchart TD
    A["Llamador: grabador tras una transcripción,<br/>'earshot details run', app"] --> B["DetailsGenerator.DescribeAllAsync"]
    B -->|"Details.UsesApi"| C["ApiDetails.Create<br/>(clave de ApiKeyVault)"]
    B -->|"local"| D["LocalModelTurn.TakeAsync<br/>(details.lock)"]
    D --> E["DetailsGenerator.StartAsync<br/>→ LlamaServer.StartAsync"]
    C --> F["DescribeEachAsync<br/>(una reunión a la vez)"]
    E --> F
    F --> G["DetailsPrompt.PrepareAsync<br/>(texto compacto, prompt de sistema)"]
    G --> H{"¿API o local?"}
    H -->|API| I["ApiDetails.AskAsync<br/>IChatClient → Guard → HTTPS"]
    H -->|local| J["cuenta tokens → ¿cabe?<br/>si no, divide, describe las partes, combina"]
    J --> K["LlamaServer.CompleteJsonAsync<br/>POST /v1/chat/completions"]
    I --> L["DetailsPrompt.Parse<br/>(personas mencionadas, etiquetas, límites)"]
    K --> L
    L --> M["MeetingDetailsFile.Write<br/>&lt;name&gt;.details.json"]
    F -->|"fin del lote"| N["Dispose: mata llama-server,<br/>libera el lock"]
```

Y lo mismo en el tiempo, para una reunión local:

```mermaid
sequenceDiagram
    participant R as RecordingEngine
    participant G as DetailsGenerator
    participant S as LlamaServer
    participant L as llama-server.exe
    R->>G: DescribeAllAsync(options, [path])
    G->>G: LocalModelTurn.TakeAsync (details.lock)
    G->>S: StartAsync(server, model, useGpu, 24576)
    S->>L: inicia el proceso (127.0.0.1, puerto libre, LLAMA_API_KEY, --offline)
    loop cada 250 ms, hasta 3 min
        S->>L: GET /health
    end
    G->>S: CountTokensAsync(system + user sin la transcripción)
    S->>L: POST /tokenize
    G->>S: CountTokensAsync(transcripción compacta)
    G->>S: CompleteJsonAsync(system, user, schema, 700)
    S->>L: POST /v1/chat/completions (json_schema, temperature 0.2)
    L-->>S: {"choices":[{"message":{"content":"{...}"}}]}
    G->>G: DetailsPrompt.Parse → MeetingDetailsFile.Write
    G->>S: DisposeAsync → Kill(entireProcessTree)
    G->>G: libera details.lock (DeleteOnClose)
```

---

## DescribedMeeting

```csharp
public sealed record DescribedMeeting(string TranscriptPath, MeetingDetails? Details, string? Error, TimeSpan Elapsed);
```

El resultado de una reunión dentro de un lote. Exactamente uno de `Details` / `Error` tiene valor. `Elapsed` se
mide con un `Stopwatch` por reunión. Se entrega al callback `onEach` del llamador en cuanto termina la reunión,
que es como `earshot details run` imprime `3/12 2026-12-04/0902-ms-teams.md (41s)` y como la app actualiza
"Escribiendo detalles: 3 de 18 reunión(es)…".

---

## DetailsGenerator

[`DetailsGenerator.cs`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs) es el punto de entrada del
módulo. Tiene dos caras:

- **Métodos estáticos** a los que llama todo el mundo: `Problem` (¿se pueden escribir detalles ahora?) y
  `DescribeAllAsync` (describe un lote con el proveedor que esté configurado).
- **Una instancia** que es dueña de un `LlamaServer` en ejecución y describe reuniones con él (`StartAsync`,
  `DescribeAsync`, `DisposeAsync`). Solo el camino local crea una.

### Constantes

```csharp
public const int ContextSize = 24_576;      // tokens the model reads at once; a one-hour meeting is about 12,000
private const int LocalAnswerTokens = 700;  // room for the local model's answer (details ≈ 300 tokens, no reasoning)
private const int PromptSafetyTokens = 256; // slack, because counting the prompt is not exact
private const int MaxParts = 40;            // past this many parts, give up making each part fit
```

`24_576` es 24 × 1024. Los números "reunión de una hora ≈ 12.000 tokens" y "detalles ≈ 300 tokens" son
comentarios del propio código. Por qué el conteo del prompt "no es exacto": Earshot cuenta el texto de los
mensajes de sistema y de usuario, pero el servidor los envuelve en la **plantilla de chat** (chat template) del
modelo (marcadores de rol y tokens especiales) antes de que el modelo los vea; esos tokens extra son para lo que
sirve el margen de 256 tokens. (Ver
[Por dentro: chat templates](../02-fundamentals/05-language-models-local-and-api.md#por-dentro-plantillas-de-chat).)

### Campos y construcción

```csharp
private readonly EarshotOptions _options;
private readonly LanguageModel _model;
private readonly LlamaServer _server;

public string ModelName => _model.Name;
public string? Device => _server.Device;
```

El constructor es privado: la única forma de obtener una instancia es `StartAsync`, que primero inicia el
servidor. `ModelName` y `Device` son públicos, pero hoy nada en la solución los lee (ver los hallazgos).

### `StartAsync` — iniciar el modelo local

```csharp
public static async Task<DetailsGenerator> StartAsync(EarshotOptions options, CancellationToken cancellationToken, int contextSize = ContextSize)
{
    var model = DetailsCatalog.Find(options.Details.Model) ?? throw new InvalidOperationException($"Unknown language model '{options.Details.Model}'.");
    var server = await LlamaServer.StartAsync(
        DetailsCatalog.ServerPath(options.Model),
        DetailsCatalog.ModelPath(options.Model, model),
        options.Details.UseGpu,
        contextSize,
        cancellationToken);
    return new DetailsGenerator(options, model, server);
}
```

1. Busca el modelo configurado (`qwen3.5-4b` por defecto) en el catálogo. El validador ya rechaza los nombres
   desconocidos, así que el `throw` es una red de seguridad.
2. Las dos rutas salen de la **carpeta de modelos** (`Model.Directory`, por defecto
   `%LOCALAPPDATA%\Earshot\models`), la misma carpeta que la de los modelos Whisper: llama.cpp vive en
   `models\llama.cpp-b13004\llama-server.exe`, y el archivo GGUF directamente en `models\`.
3. `contextSize` es un parámetro solo para que una prueba pueda forzar un contexto minúsculo (4.096) y recorrer
   el camino de "leer por partes" con un modelo real
   (`LocalModelTests.Reads_a_meeting_too_long_for_the_context_in_parts`).

### `Problem` — ¿podemos escribir detalles ahora?

```csharp
public static string? Problem(EarshotOptions options, ApiKeyVault? vault = null)
{
    if (options.Details.UsesApi)
    {
        return ApiDetails.Problem(options, vault);
    }

    return DetailsCatalog.Missing(options) is { Count: > 0 } missing
        ? $"{string.Join(" and ", missing.Select(m => m.Name))} is not downloaded (download it on the AI summaries page or with 'earshot details download')"
        : null;
}
```

Devuelve `null` cuando todo está listo, o una frase que encaja después de "Meeting details are on, but …"
(exactamente así lo registra el grabador en el log). Con un proveedor, el problema es "no hay clave de API";
en local, es "llama.cpp b13004 and qwen3.5-4b is not downloaded". `DetailsService.Ready` y `AiViewModel.Ready`
de la app son simplemente `Problem(...) is null`. El commit `3051cf6` cambió estos mensajes para que apunten a
la página **Resúmenes con IA** de la app, donde ahora están los ajustes (antes estaban en la página Modelos).

### `DescribeAllAsync` — describir un lote

```csharp
public static Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
    EarshotOptions options, IReadOnlyList<string> transcripts, Action<DescribedMeeting>? onEach, CancellationToken cancellationToken) =>
    DescribeAllAsync(options, transcripts, onEach, ApiConnection.Default, cancellationToken);

internal static async Task<IReadOnlyList<DescribedMeeting>> DescribeAllAsync(
    EarshotOptions options, IReadOnlyList<string> transcripts, Action<DescribedMeeting>? onEach,
    ApiConnection connection, CancellationToken cancellationToken)
{
    var results = new List<DescribedMeeting>();
    if (transcripts.Count == 0)
    {
        return results;
    }

    if (options.Details.UsesApi)
    {
        using var api = ApiDetails.Create(options, connection);
        Log.Info($"Writing the details of {transcripts.Count} meeting(s) with {api.ProviderId} ({api.Model}).");
        return await DescribeEachAsync(transcripts, api.DescribeAsync, results, onEach, cancellationToken);
    }

    // One language model at a time on this computer (the recorder and the app may both want one).
    await using var turn = await LocalModelTurn.TakeAsync(cancellationToken);
    await using var generator = await StartAsync(options, cancellationToken);
    return await DescribeEachAsync(transcripts, generator.DescribeAsync, results, onEach, cancellationToken);
}
```

Línea a línea:

- La sobrecarga pública pasa `ApiConnection.Default` (el almacén real, los hosts reales). Las pruebas llaman a
  la sobrecarga interna con un almacén de prueba y un servidor falso ([ApiConnection](#apiconnection)).
- Una lista vacía vuelve enseguida: **no se inicia ningún servidor** para nada.
- **Camino por API:** un solo `ApiDetails` (un `HttpClient`, un cliente del SDK) para todo el lote, liberado al
  final por `using`. `ApiDetails.Create` lanza `InvalidOperationException` si no hay clave.
- **Camino local:** dos recursos `await using`, liberados en orden inverso al final:
  1. `LocalModelTurn.TakeAsync` — un archivo de bloqueo para que **solo un proceso de Earshot ejecute un modelo de lenguaje
     a la vez** (el grabador y la app son procesos separados y los dos pueden querer uno; dos copias de un
     modelo de 3–6 GB no cabrían en la mayoría de las tarjetas gráficas). La lectura final de la detección de
     tareas toma el mismo turno ([más abajo](#localmodelturn--un-modelo-por-equipo)).
  2. `StartAsync` — el proceso llama-server, **iniciado una vez por lote**, no una vez por reunión (cargar el
     modelo tarda segundos), y matado cuando termina el lote.
- Los dos caminos comparten `DescribeEachAsync`; solo se diferencian en la función `describe` que se le pasa
  (`api.DescribeAsync` o `generator.DescribeAsync`). Es el patrón strategy con un delegado.
- **No hay fallback** de un proveedor al modelo local. Lo dice el comentario XML, lo repite el commit que agregó
  los proveedores (`2d3a5f9`) ("there is no fallback to the local model") y lo afirma la prueba
  `The_key_is_never_logged_or_saved_with_the_details`: una reunión que la API no pudo describir se queda sin
  detalles. El código no da el motivo; una lectura razonable es que el usuario eligió un motor a propósito, y
  el local puede que ni siquiera esté descargado (necesita gigabytes y, idealmente, una tarjeta gráfica).

### `DescribeEachAsync` — una reunión a la vez, fallos aislados

```csharp
foreach (var path in transcripts)
{
    var watch = Stopwatch.StartNew();
    DescribedMeeting result;
    try
    {
        var details = await describe(path, cancellationToken);
        MeetingDetailsFile.Write(path, details);
        result = new DescribedMeeting(path, details, null, watch.Elapsed);
        Log.Info($"Details of {Path.GetFileName(path)} written in {watch.Elapsed.TotalSeconds:0.0}s: {MeetingDetailsFile.Describe(details)}");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or HttpRequestException or TimeoutException)
    {
        result = new DescribedMeeting(path, null, ex.Message, watch.Elapsed);
        Log.Warning($"Could not write the details of {Path.GetFileName(path)}: {ex.Message}");
    }

    results.Add(result);
    onEach?.Invoke(result);
}
```

- **Secuencial**, no en paralelo: llama-server se inicia con `--parallel 1`, y con los proveedores mantiene
  previsibles el coste y los límites de tasa.
- El **filtro de excepciones** enumera los fallos que pertenecen a *una reunión* (archivo ilegible, no es una
  transcripción, JSON incorrecto, el proveedor se negó, error de red, timeout). Esos se convierten en un
  `DescribedMeeting` con `Error`, y el lote **sigue** con la siguiente reunión. Cualquier otra cosa (en
  particular `OperationCanceledException` cuando el usuario cancela) no se captura y termina todo el lote.
- La línea de log dice el asunto y las etiquetas (`MeetingDetailsFile.Describe`), **nunca la transcripción**.
  Los logs de Earshot nunca contienen lo que se dijo.
- La escritura usa `MeetingDetailsFile.Write`, que pasa por un archivo temporal
  ([Escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md)), así que la app que lee la lista nunca
  ve medio archivo JSON.

### `DescribeAsync` — una reunión con el modelo local

```csharp
public async Task<MeetingDetails> DescribeAsync(string transcriptPath, CancellationToken cancellationToken)
{
    var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);
    var overhead = await _server.CountTokensAsync(system + DetailsPrompt.User(meeting, _options, ""), cancellationToken);
    var budget = _server.ContextSize - LocalAnswerTokens - overhead - PromptSafetyTokens;
    var tokens = await _server.CountTokensAsync(compact, cancellationToken);
    if (tokens <= budget)
    {
        return await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), compact, cancellationToken);
    }

    // Too long for one read: describe each part, then join the parts' details.
    var parts = await SplitToFitAsync(compact, tokens, budget, cancellationToken);
    Log.Info($"{Path.GetFileName(transcriptPath)} has {tokens} tokens: reading it in {parts.Count} parts.");
    var described = new List<MeetingDetails>();
    for (var i = 0; i < parts.Count; i++)
    {
        described.Add(await AskAsync(system, DetailsPrompt.User(meeting, _options, parts[i], i, parts.Count), parts[i], cancellationToken));
    }

    return await AskAsync(system, DetailsPrompt.Combine(meeting, _options, described), compact, cancellationToken);
}
```

1. `PrepareAsync` lee y compacta la transcripción y construye el prompt de sistema en el idioma de la reunión
   (compartido con el camino por API desde el commit `f82b85b`, "a transcript is prepared for its details in
   one place": una transcripción se prepara para sus detalles en un solo lugar).
2. **Overhead (sobrecarga):** los tokens de todo *excepto* la transcripción — el prompt de sistema más el prompt
   de usuario con una transcripción vacía (contexto de la reunión, explicación de las etiquetas, vocabulario).
   Se cuenta con el **propio tokenizador del modelo** mediante el `/tokenize` de llama-server, porque los
   conteos de tokens varían entre modelos.
3. **Presupuesto** = contexto − respuesta − overhead − margen. *Ilustrativo:* 24.576 − 700 − 900 − 256 ≈ 22.700
   tokens para la transcripción.
4. **Cabe:** una sola solicitud. Fíjate en el tercer argumento de `AskAsync`, el texto que se usa para comprobar
   qué personas se mencionaron de verdad (aquí, la transcripción compacta entera).
5. **No cabe:** se divide en partes que quepan cada una (`SplitToFitAsync`), se describe cada parte con un
   encabezado "Transcript, part 2 of 3 (describe only this part):", y luego una última solicitud (`Combine`)
   que recibe solo los detalles de las partes (asunto, etiquetas, personas, resumen de cada parte) y escribe
   los detalles de la reunión entera. Es un pequeño **map-reduce**: map = describir cada parte, reduce =
   combinar los resúmenes.
6. Para cada parte, la comprobación de personas usa el texto de **esa parte**; para la combinación final, la
   transcripción **entera**. Así, un nombre que el modelo invente al combinar también se descarta.

### `SplitToFitAsync` — las menos partes que quepan

```csharp
var count = (int)Math.Ceiling(tokens / (double)budget);
while (true)
{
    var parts = DetailsPrompt.Split(compact, count);
    var largest = 0;
    foreach (var part in parts)
    {
        largest = Math.Max(largest, await _server.CountTokensAsync(part, cancellationToken));
    }

    if (largest <= budget || count > MaxParts)
    {
        return parts;
    }

    count++;
}
```

- Empieza por el mínimo teórico: *ilustrativo*, 50.000 tokens / 22.700 → 3 partes.
- `DetailsPrompt.Split` corta por **caracteres** y nunca dentro de una línea, así que las partes son desiguales
  y una parte todavía puede pasarse del presupuesto en **tokens** (algunos textos son más densos en tokens que
  otros, por ejemplo números o nombres). Por eso cuenta de verdad cada parte y, si la mayor no cabe, prueba con
  una parte más.
- `count > MaxParts` detiene el bucle: pasadas unas 40 partes devuelve lo que tiene, aunque la mayor siga sin
  caber (llama-server rechazará entonces esa parte y la reunión fallará con un error claro, en lugar de quedarse
  en un bucle infinito).

### `LocalModelTurn` — un modelo por equipo

Una clase estática pública propia ([`LocalModelTurn.cs`](../../../../src/Earshot.Core/Details/LocalModelTurn.cs)),
porque dos funciones la usan: `DescribeAllAsync` de arriba y la lectura final de la detección de tareas con el modelo
local.

```csharp
public static async Task<IAsyncDisposable> TakeAsync(CancellationToken cancellationToken)
{
    var path = Path.Combine(EarshotPaths.LocalDir, "details.lock");
    Directory.CreateDirectory(EarshotPaths.LocalDir);
    while (true)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // in use (or being deleted) by another process
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
```

- Devuelve un `IAsyncDisposable` (el `FileStream`), no el stream: quien llama solo puede devolver el turno
  (`await using`).
- Un **archivo abierto con `FileShare.None`** es un bloqueo entre procesos: mientras un proceso lo tiene
  abierto, cualquier otro `open` falla con una violación de uso compartido (`IOException`).
- ¿Por qué un archivo y no un mutex con nombre (que Earshot usa en otros lugares, ver
  [Objetos del kernel con nombre](../08-concepts/named-kernel-objects.md))? Un mutex pertenece a un *thread*, y
  un método `async` puede reanudarse en otro thread después de un `await`, así que liberarlo desde el thread
  correcto es incómodo. Un handle de archivo pertenece al *proceso*, funciona bien a través de los `await` y
  —como dice el comentario— **Windows lo cierra si el proceso muere**, así que un fallo nunca deja el bloqueo
  tomado.
- `DeleteOnClose` borra el archivo al liberarlo. Mientras se está borrando, otro proceso que intente abrirlo
  recibe `UnauthorizedAccessException` (un archivo "pendiente de borrado"), de ahí que ese tipo también esté en
  el filtro.
- Espera consultando cada 2 segundos, cancelable con el token.
- La ruta está bajo `EarshotPaths.LocalDir`, que sigue a `EARSHOT_HOME`
  ([Variables de entorno](../08-concepts/environment-variables.md)): una copia portable o de prueba tiene su
  propio bloqueo.
- El camino por API **no** toma este bloqueo: no se ejecuta nada pesado en el equipo.
- La **detección de tareas** ([`TaskDetector.OnTranscribedAsync`](core-task-detection.md)) lo toma cuando
  `TaskModels.IsLocal(options)`, solo para la lectura final: el grabador escribe los detalles de la reunión en ese
  mismo momento (los dos corren en paralelo, y un handle con `FileShare.None` también impide una segunda apertura en
  el mismo proceso). Devuelve el turno en el `finally`, cuando su llama-server se ha detenido. Las comprobaciones en
  vivo durante la reunión nunca lo toman: tenerlo durante toda la reunión haría esperar a los detalles de la reunión
  anterior, y a la cola de transcripción detrás de ellos. El parámetro opcional `localTurn` del constructor de
  `TaskDetector` permite a las pruebas pasar un turno falso.

### `AskAsync` — una solicitud, un análisis

```csharp
private async Task<MeetingDetails> AskAsync(string system, string user, string transcript, CancellationToken cancellationToken)
{
    var answer = await _server.CompleteJsonAsync(system, user, DetailsPrompt.Schema(), LocalAnswerTokens, cancellationToken);
    return DetailsPrompt.Parse(answer, _options, _model.Name, transcript);
}
```

`DetailsPrompt.Schema()` con su `limits: true` por defecto también limita la longitud de las listas
(`maxItems`), algo que llama.cpp hace cumplir. El nombre del modelo (`qwen3.5-4b`) se guarda en los detalles
como `Model`; la fuente es por defecto `DetailsSource.Local`.

### `DisposeAsync`

`public ValueTask DisposeAsync() => _server.DisposeAsync();` — detiene el servidor. Como `DescribeAllAsync` usa
`await using`, esto ocurre incluso cuando el lote lanza una excepción o se cancela.

---

## PreparedTranscript

```csharp
public sealed record PreparedTranscript(MeetingEntry Meeting, string Compact, string System);
```

Lo que devuelve `DetailsPrompt.PrepareAsync`, deconstruido por los dos caminos con
`var (meeting, compact, system) = ...`:

- `Meeting` — el `MeetingEntry` leído de la cabecera de la transcripción por `TranscriptLibrary.Describe`: app,
  inicio, duración, idioma, título de la ventana ([Output](core-output.md)).
- `Compact` — la transcripción en pocos tokens (ver [`Compact`](#compact--la-transcripción-en-pocos-tokens)).
- `System` — el prompt de sistema en el idioma de la reunión.

---

## DetailsPrompt

[`DetailsPrompt.cs`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs) es una `static partial class`
(parcial por las expresiones regulares `[GeneratedRegex]` generadas por código). Contiene **todo lo relativo a
la conversación con el modelo**: qué pedir, qué forma debe tener la respuesta y cómo leerla y limpiarla. La
usan tanto el camino local como el de la API, así que los dos reciben las mismas instrucciones y las mismas
comprobaciones de seguridad.

### `Schema` — la forma de la respuesta

```csharp
public static JsonObject Schema(bool limits = true) => new()
{
    ["type"] = "object",
    ["properties"] = new JsonObject
    {
        ["subject"] = new JsonObject { ["type"] = "string" },
        ["tags"] = List(limits ? 6 : null),
        ["people"] = List(limits ? MeetingDetails.MaxPeople : null),
        ["summary"] = new JsonObject { ["type"] = "string" },
    },
    ["required"] = new JsonArray("subject", "tags", "people", "summary"),
    ["additionalProperties"] = false,
};
```

Esto es un [JSON Schema](https://json-schema.org/). Una vez generado, queda así:

```json
{
  "type": "object",
  "properties": {
    "subject": { "type": "string" },
    "tags":    { "type": "array", "items": { "type": "string" }, "maxItems": 6 },
    "people":  { "type": "array", "items": { "type": "string" }, "maxItems": 12 },
    "summary": { "type": "string" }
  },
  "required": ["subject", "tags", "people", "summary"],
  "additionalProperties": false
}
```

- llama.cpp convierte un JSON schema en una **gramática** y, en cada paso, solo deja que el modelo elija tokens
  que mantengan la salida válida según ella. Así, el modelo local *solo puede* escribir JSON como este
  ([Salida estructurada](../02-fundamentals/05-language-models-local-and-api.md#salida-estructurada-modo-json-y-json-schema)).
- `limits: false` es para los **proveedores**: el comentario XML dice que sus API "accept only part of JSON
  Schema" (solo aceptan una parte de JSON Schema), así que reciben la forma simple sin `maxItems`. De todos
  modos, las listas se limitan al leerlas (`MeetingDetails.Clean`).
- Fíjate en la pequeña discrepancia: el prompt y el schema piden como mucho 6 etiquetas, mientras que
  `MeetingDetails.MaxTags` es 8 (ese límite también se aplica al front matter de los agentes).

### `System` — las instrucciones

El prompt de sistema es un literal de cadena raw interpolado (`$"""…"""`). Sus reglas, una por una, y por qué
está cada una:

| Regla del prompt | Por qué |
|---|---|
| "You read meeting transcripts made by speech recognition and write short details that help someone find the meeting later" | Fija el objetivo: que la reunión se pueda encontrar, no un acta. |
| "Answer with JSON only" + los cuatro campos | Incluso con un schema, decirlo ayuda al modelo a poner el contenido correcto en cada campo. |
| subject: "short specific title of at most 8 words. Name the project, client, system or feature… never just "Meeting", "Reunião", "Call" or "Daily"" | Los asuntos genéricos no sirven de nada en una lista. Aparecen palabras en portugués porque las reuniones del dueño del proyecto son en portugués. |
| tags: "3 to 6… projects, clients, systems… (not people)… No generic tags such as "meeting", "reunião"…" | Las etiquetas son para la búsqueda; las personas tienen su propio campo. |
| people: "Only names actually said in the transcript (the list of names and terms is only for spelling: it does not say who took part). Never generic labels such as "Me", "Eu", "Others", "Speaker 1" or "Pessoa 2"" | Los modelos pequeños tienden a copiar todos los nombres del vocabulario en "people" (lo dice el comentario del código en `Parse`). El código también lo hace cumplir. |
| summary: "one or two sentences, at most 60 words, with why… and what came out of it" | Lo bastante corto para mostrarse en una lista. |
| "Write "subject", "tags" and "summary" in {LanguageName(language)}" | Los detalles siguen el idioma de la reunión, no el inglés. |
| "Speech recognition gets names and technical terms wrong: fix them with the list of names and terms when one clearly matches. Never invent facts, names or decisions." | Whisper puede escribir, por ejemplo, "Brasquem" en lugar de "Braskem" (*ilustrativo*); el vocabulario permite que el modelo lo corrija. |
| "Speaker labels are anonymous and sometimes mix two people: … only say who did or said something when the transcript makes it clear" | Las etiquetas de la diarización (`Speaker 1`) pueden estar mal ([Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md)); el README admite que los modelos pequeños a veces atribuyen algo a la persona equivocada. |
| "When the transcript has almost no content… say so in the summary and leave "tags" and "people" empty" | Va en pareja con el `(no speech was detected)` de `PrepareAsync`. |

`LanguageName(code)` convierte `"pt"` en `"Portuguese"` con `CultureInfo.GetCultureInfo(code).EnglishName`, y
recurre a `"the language of the transcript"` para `null`, `"auto"`, y códigos desconocidos o no válidos (una
`CultureNotFoundException`, o una cultura cuyo nombre en inglés empieza por "Unknown").

### `PrepareAsync` — leer la transcripción una sola vez para los dos caminos

```csharp
var meeting = TranscriptLibrary.Describe(transcriptPath)
    ?? throw new InvalidDataException($"{Path.GetFileName(transcriptPath)} is not an Earshot transcript.");
var compact = Compact(await File.ReadAllTextAsync(transcriptPath, cancellationToken));
if (compact.Trim().Length == 0)
{
    compact = "(no speech was detected)";
}

return new PreparedTranscript(meeting, compact, System(meeting.Language ?? options.Transcription.Language));
```

- Un archivo que no es una transcripción de Earshot lanza `InvalidDataException` → el lote registra un error
  para él y sigue.
- Una reunión vacía igualmente recibe una solicitud con un `(no speech was detected)` explícito, para que el
  modelo siga la regla de "casi sin contenido" en lugar de inventar.
- **Idioma:** el idioma de la reunión (de su cabecera) gana al configurado
  (`A_transcript_is_prepared_once_for_the_local_model_and_the_providers` comprueba que una reunión `pt` recibe
  las instrucciones en portugués incluso con `Transcription.Language = "en"`).

### `User` — el contexto de la reunión y su transcripción

```csharp
public static string User(MeetingEntry meeting, EarshotOptions options, string transcript, int part = 0, int parts = 1) =>
    User(meeting, options, parts > 1 ? $"Transcript, part {part + 1} of {parts} (describe only this part):" : "Transcript:", transcript);
```

La sobrecarga privada construye:

```
Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.
Title shown by the app: "Daily".
"Me" is the person who recorded the meeting; "Others" and "Speaker N" are the other participants.
How to spell names and terms that may come up (only for spelling; not who took part): SEFIN, Braskem.

Transcript:
[00:02] Speaker 1: Bom dia. Vamos falar da SEFIN.
...
```

- La duración se redondea a minutos, como mínimo 1 (`Math.Max(1, …)`).
- La línea del título solo aparece cuando la app mostró un título de ventana.
- La frase de las etiquetas usa las etiquetas **configuradas** por el usuario (`Output.MeLabel`, `OthersLabel`,
  `SpeakerLabelTemplate` con `{n}` mostrado como `N`), así que una configuración en portugués dice `"Eu"`,
  `"Outros"`, `"Pessoa N"`.
- La línea del vocabulario solo aparece si hay vocabulario, y dice dos veces que es solo para la ortografía.
- `CultureInfo.InvariantCulture` mantiene estable el formato de la fecha sea cual sea el idioma de Windows.

### `Combine` — unir las partes de una reunión larga

```csharp
for (var i = 0; i < parts.Count; i++)
{
    var p = parts[i];
    notes.AppendLine(CultureInfo.InvariantCulture, $"Part {i + 1}: subject: {p.Subject}; tags: {string.Join(", ", p.Tags)}; people: {string.Join(", ", p.People)}; summary: {p.Summary}");
}

// The heading is chosen here, never replaced afterwards: the title, the vocabulary or a part's summary may say "Transcript:" too.
return User(meeting, options, "This meeting was long, so it was read in parts. Details of each part, in order (write the details of the whole meeting from them):", notes.ToString());
```

El comentario deja constancia de la corrección de un bug (commit `23efe30`): la primera versión construía el
prompt de usuario normal y luego hacía `.Replace("Transcript:", "This meeting was long…")`, lo que también
reescribía cualquier `Transcript:` dentro del título de la ventana, del vocabulario o del resumen de una parte.
Ahora el encabezado se pasa como parámetro, así que no se reemplaza nada. La prueba
`Combining_the_parts_keeps_a_title_or_summary_that_says_transcript` lo fija.

### `Compact` — la transcripción en pocos tokens

Una línea de transcripción en Markdown es así: `**[00:00:05] Pessoa 1:** Vamos falar da SEFIN.` Los marcadores
de negrita, la hora `00:`, las líneas en blanco entre líneas y la cabecera cuestan tokens y no le dicen nada al
modelo. `Compact`:

```csharp
foreach (var raw in Body(transcript))                     // skip the YAML front matter
{
    var line = raw.TrimEnd('\r').Trim();
    if (!TranscriptFormat.TryParseLine(line, out var time, out var who, out var text))
    {
        if (TranscriptFormat.MarkdownScreenshot().Match(line) is { Success: true } shot)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(shot.Groups[1].Value)}] (screenshot: {shot.Groups[2].Value.Trim()})");
            speaker = null;
        }

        continue;                                         // headings, blank lines, anything else
    }

    if (string.IsNullOrWhiteSpace(text)) continue;

    if (who == speaker)                                   // same speaker again: join to the previous line
    {
        builder.Length -= Environment.NewLine.Length;
        builder.Append(' ').Append(text.Trim()).AppendLine();
    }
    else
    {
        builder.AppendLine(CultureInfo.InvariantCulture, $"[{Short(time)}] {who}: {text.Trim()}");
        speaker = who;
    }
}
```

Entrada y salida reales de `DetailsPromptTests.Compacts_the_transcript_joining_a_speakers_lines`:

```markdown
---
app: ms-teams
start: 2026-12-03T09:02:52-03:00
---

# Transcript 2026-12-03 09:02 (ms-teams)

**[00:00:02] Pessoa 1:** Bom dia.

**[00:00:05] Pessoa 1:** Vamos falar da SEFIN.

![Screenshot 00:00:09 - Nota do Milhão - Edge](0902-ms-teams/00-00-09.png)

**[00:00:11] Eu:** Combinado, Túlio.

**[01:02:03] Pessoa 2:** Até amanhã.
```

se convierte en

```
[00:02] Pessoa 1: Bom dia. Vamos falar da SEFIN.
[00:09] (screenshot: Nota do Milhão - Edge)
[00:11] Eu: Combinado, Túlio.
[01:02:03] Pessoa 2: Até amanhã.
```

- `Body` se salta un bloque de front matter YAML (primera línea `---`, hasta el siguiente `---`), tolerando un
  BOM.
- `TranscriptFormat.TryParseLine` entiende tanto el formato Markdown como el de texto plano, así que las
  transcripciones `.txt` también se compactan (la segunda aserción de la prueba).
- Las líneas consecutivas de la misma persona se unen; una captura reinicia `speaker`, así que la siguiente
  línea repite la etiqueta.
- `Short` convierte `00:12:34` en `12:34` y deja `01:02:03` tal cual.
- Una captura se convierte en `(screenshot: título de la ventana)`: la imagen nunca se envía, pero el **título
  de la ventana sí** forma parte del texto — con un proveedor, ese título llega al proveedor (ver los hallazgos
  y el modelo de amenazas).

### `Split` — cortar en los saltos de línea

```csharp
var lines = compact.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
var size = compact.Length / parts + 1;
foreach (var line in lines)
{
    if (current.Length > 0 && current.Length + line.Length > size && result.Count < parts - 1)
    {
        result.Add(current.ToString());
        current.Clear();
    }

    current.AppendLine(line);
}
```

Voraz (greedy): llena una parte hasta que la siguiente línea pasaría del tamaño objetivo y entonces empieza una
nueva; nunca más de `parts` partes (`result.Count < parts - 1`, el resto va en la última). Concatenar las partes
devuelve el texto original (lo afirma `Splits_long_transcripts_at_line_breaks`).

### `Parse` — nunca fiarse de la respuesta del modelo

```csharp
public static MeetingDetails Parse(string answer, EarshotOptions options, string model, string? transcript = null, string source = DetailsSource.Local)
{
    var json = answer.Trim();
    var start = json.IndexOf('{');
    var end = json.LastIndexOf('}');
    if (start < 0 || end <= start)
    {
        throw new InvalidDataException("The language model did not answer with JSON.");
    }

    JsonNode node;
    try
    {
        node = JsonNode.Parse(json[start..(end + 1)]) ?? throw new InvalidDataException("The language model answered empty JSON.");
    }
    catch (JsonException ex)
    {
        throw new InvalidDataException("The language model answered invalid JSON.", ex);
    }
    // ...
```

1. **Encontrar el JSON** entre la primera `{` y la última `}`. La decodificación restringida debería dar JSON
   puro, pero un modelo de un proveedor todavía puede envolverlo ("Here it is: {…}", o un bloque de código
   Markdown). La prueba le pasa exactamente `Here it is: {"subject": …}`.
2. **Analizar** con `JsonNode` (un DOM, no un deserializador tipado): un campo ausente o con el tipo incorrecto
   se convierte en `null`, nunca en una excepción. Un JSON truncado (`{ "subject": `) lanza
   `InvalidDataException`, que el lote informa para esa reunión.

```csharp
    static string? Text(JsonNode? value) => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static IEnumerable<string?> List(JsonNode? value) => value is JsonArray array ? array.Select(Text) : [];

    var generic = GenericLabels(options);
    var said = transcript is null ? null : " " + WordsOnly().Replace(TranscriptLibrary.Normalize(transcript), " ") + " ";
    var people = List(node["people"])
        .Where(p => p is not null && !generic(p) && (said is null || Said(p, said)))
        .ToList();
```

3. **Filtro de personas.** `said` es la transcripción normalizada por `TranscriptLibrary.Normalize` (minúsculas,
   sin acentos, espacio en blanco reducido — [Normalización de texto](../08-concepts/text-normalization-and-search.md)),
   con cada secuencia de caracteres que no son letras/dígitos reemplazada por un espacio (`WordsOnly` =
   `[^\p{L}\p{N}]+`), y con un espacio agregado en los dos extremos. Una persona solo se conserva si:
   - no es una etiqueta genérica (`GenericLabels`, más abajo), y
   - `Said(name, said)`: **al menos una palabra del nombre con 3 letras o más** aparece como palabra completa
     (`" " + word + " "`) en la transcripción. Así, `"Carlos Rebolledo"` se conserva cuando solo se dice
     "Carlos"; `"Tulio"` se conserva cuando se dice "Túlio" (se ignoran los acentos); `"Bruna"`, que solo está
     en el vocabulario, se descarta.

```csharp
    var names = people.SelectMany(p => TranscriptLibrary.Normalize(p).Split(' ')).ToHashSet(StringComparer.Ordinal);
    var tags = List(node["tags"]).Where(t =>
    {
        var normalized = TranscriptLibrary.Normalize(t);
        return t is not null && !GenericTags.Contains(normalized) && !names.Contains(normalized);
    });
    return MeetingDetails.Clean(Text(node["subject"]), tags, people, Text(node["summary"]), source, model, DateTimeOffset.Now);
}
```

4. **Filtro de etiquetas.** Descarta las etiquetas genéricas (`meeting`, `reuniao`, `call`, `chamada`,
   `discussion`, `alinhamento`, `conversa`, `geral`… ya normalizadas, así que `reunião` coincide con `reuniao`)
   y cualquier etiqueta que sea exactamente una palabra del nombre de una persona conservada (al modelo le gusta
   poner la etiqueta "Túlio").
5. `MeetingDetails.Clean` recorta, quita las repeticiones, limita longitudes y cantidades, y asigna `Source`,
   `Model` y `CreatedAt`.

La prueba `Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags` lo muestra todo a la vez:

| El modelo respondió | Se conserva | Por qué |
|---|---|---|
| people `Tulio` | ✅ | se dice "Túlio" |
| people `Eu`, `Outros` | ❌ | etiquetas Me/Others configuradas |
| people `Pessoa 2`, `Speaker 3` | ❌ | etiqueta de hablante + número |
| people `Bruna` | ❌ | nunca se dice |
| tags `SEFIN`, `Nota do Milhão` | ✅ | |
| tag `reunião` | ❌ | genérica |
| tag `Túlio` | ❌ | una persona |

### `GenericLabels` — lo que no es una persona

```csharp
var labels = new HashSet<string>(StringComparer.Ordinal)
{
    "me", "eu", "yo", "others", "outros", "otros", "voce", "user", "usuario", "unknown", "desconhecido", "participante", "participant",
    TranscriptLibrary.Normalize(options.Output.MeLabel), TranscriptLibrary.Normalize(options.Output.OthersLabel),
};
var template = TranscriptLibrary.Normalize(options.Output.SpeakerLabelTemplate).Replace("{n}", "", StringComparison.Ordinal).Trim();
return name =>
{
    var normalized = TranscriptLibrary.Normalize(name);
    var withoutNumber = SpeakerNumber().Replace(normalized, "").Trim();
    return labels.Contains(normalized) || labels.Contains(withoutNumber) ||
           (withoutNumber != normalized && (withoutNumber is "speaker" or "pessoa" or "falante" or "orador" or "persona" || withoutNumber == template));
};
```

Devuelve una **closure** (un `Func<string?, bool>`) para que el conjunto se construya una sola vez por
respuesta. Palabras en inglés, portugués y español, más lo que haya configurado el usuario. Un nombre que
termina en un número (`SpeakerNumber` = `\s*\d+$`) cuya palabra restante es una palabra de hablante o la
plantilla configurada (`"Pessoa {n}"` → `pessoa`) es una etiqueta. La comprobación `withoutNumber != normalized`
significa que un "Speaker" a secas, sin número, no lo filtra esa rama.

---

## LlamaServer

[`LlamaServer.cs`](../../../../src/Earshot.Core/Details/LlamaServer.cs) envuelve un proceso `llama-server.exe`.
El comentario XML resume sus cuatro promesas: **escucha en 127.0.0.1 en un puerto libre**, **solo responde con
una clave aleatoria creada para esta ejecución**, **nunca sale a internet** (`--offline`) y **muere junto con
Earshot** (`ChildProcessJob`). Se inicia para un lote y se detiene justo después.

> 📖 **Desde cero:** [HTTP y servidores loopback](../08-concepts/http-and-loopback-servers.md),
> [Proceso y thread](../08-concepts/process-and-thread.md), [Job objects](../08-concepts/job-objects.md).

### Campos

| Campo / propiedad | Qué es |
|---|---|
| `_process` | El `Process` que ejecuta llama-server. |
| `_http` | Un `HttpClient` con `BaseAddress = http://127.0.0.1:{port}/`, `Timeout = 20 min`, y `Authorization: Bearer <key>` en cada solicitud. |
| `_log` | Un `StringBuilder` con la salida reciente del servidor (stdout + stderr), para los mensajes de error. |
| `ContextSize` | El contexto con el que se inició el servidor. |
| `Device` | El nombre de la tarjeta gráfica extraído del log (`null` cuando se desconoce o en el procesador). |

El timeout de 20 minutos es generoso porque una solicitud **solo en el procesador** con un modelo de 9B y un
contexto lleno puede tardar minutos.

### `StartAsync` — línea a línea

```csharp
if (!File.Exists(serverPath)) throw new FileNotFoundException("llama.cpp is not installed.", serverPath);
if (!File.Exists(modelPath))  throw new FileNotFoundException("The language model is not downloaded.", modelPath);

var port = FreePort();
var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
```

- Errores claros antes de intentar iniciar nada.
- `FreePort()` pide a Windows un puerto libre enlazando un `TcpListener` a `127.0.0.1:0` (puerto 0 = "cualquier
  puerto libre"), leyendo el puerto que obtuvo y cerrándolo.
- La **clave de un solo uso**: 24 bytes aleatorios del generador aleatorio criptográfico, como 48 caracteres
  hexadecimales en minúsculas. Una nueva en cada ejecución, nunca guardada.

```csharp
var start = new ProcessStartInfo(serverPath)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    WorkingDirectory = Path.GetDirectoryName(serverPath)!,
};
string[] arguments =
[
    "--model", modelPath,
    "--host", "127.0.0.1",
    "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
    "--ctx-size", contextSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
    "--parallel", "1",
    "--no-webui",
    "--offline",
    "--reasoning", "off",
    "--no-slots",
];
```

| Opción | Significado | Por qué la pasa Earshot |
|---|---|---|
| `UseShellExecute = false`, `CreateNoWindow = true` | Inicia el exe directamente, sin ventana de consola | Es un ayudante en segundo plano. |
| `Redirect…` | Captura stdout/stderr | Para `LogTail` en los errores y para detectar la GPU. |
| `WorkingDirectory` | La carpeta de llama.cpp | Para que el exe encuentre sus DLL (`llama.dll`, `ggml-vulkan.dll`…) a su lado. |
| `ArgumentList.Add` (no un único string) | .NET pone entre comillas cada argumento | Una ruta de modelo con espacios (`C:\Users\Ana Maria\…`) sigue siendo un solo argumento. |
| `--host 127.0.0.1` | Enlaza solo a la interfaz loopback | Otros equipos de la red no pueden conectarse. |
| `--port` | El puerto libre | Ningún puerto fijo que pueda chocar. |
| `--ctx-size` | Ventana de contexto, 24.576 | Suficiente para unas dos horas de reunión (según los 12.000 tokens/hora del código). |
| `--parallel 1` | Un único slot de solicitud | Una reunión a la vez; toda la memoria para un solo contexto. |
| `--no-webui` | No sirve la página web de chat de llama.cpp | No hay nada que mostrar; menos superficie. |
| `--offline` | Nunca descarga nada (llama-server puede bajar modelos de Hugging Face) | Promesa: el camino local nunca sale a internet. |
| `--reasoning off` | Desactiva la salida de "pensamiento" | Los detalles son cortos; pensar gastaría el presupuesto de 700 tokens de la respuesta. |
| `--no-slots` | Desactiva el endpoint de monitorización `/slots` | Menos superficie. |

```csharp
if (useGpu)
{
    start.ArgumentList.Add("--n-gpu-layers");
    start.ArgumentList.Add("all");
}
else
{
    start.ArgumentList.Add("--device");
    start.ArgumentList.Add("none");
    start.ArgumentList.Add("--n-gpu-layers");
    start.ArgumentList.Add("0");
}

start.Environment["LLAMA_API_KEY"] = key; // not on the command line, where other programs could read it
```

- **Descarga en la GPU** ([Modelos de lenguaje › GPU offload](../02-fundamentals/05-language-models-local-and-api.md#descarga-a-la-gpu)):
  `all` pone todas las capas de la red en la tarjeta gráfica (build Vulkan: NVIDIA, AMD, Intel). Con
  `Details.UseGpu = false` (o `earshot details run --cpu`), `--device none` oculta las GPU y se descargan 0
  capas: solo el procesador.
- La clave va en el **entorno** del proceso hijo, que llama-server lee como su clave de API. Otros programas del
  mismo usuario pueden listar las líneas de comandos de los procesos (el Administrador de tareas tiene una
  columna "Línea de comandos"), así que un secreto en la línea de comandos es fácil de ver. (Ver los hallazgos
  para un matiz: el bloque de entorno también lo pueden leer procesos del mismo usuario, solo que de forma menos
  casual.)

```csharp
var process = new Process { StartInfo = start, EnableRaisingEvents = true };
var server = new LlamaServer(process, port, key, contextSize);
process.OutputDataReceived += (_, e) => server.Remember(e.Data);
process.ErrorDataReceived += (_, e) => server.Remember(e.Data);
Log.Info($"Starting llama.cpp with {Path.GetFileName(modelPath)} ({(useGpu ? "graphics card" : "processor")}, context {contextSize}).");
try
{
    process.Start();
    ChildProcessJob.Add(process);
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    await server.WaitReadyAsync(cancellationToken);
    return server;
}
catch
{
    await server.DisposeAsync();
    throw;
}
```

- El objeto `LlamaServer` se construye **antes** de que arranque el proceso, para que los manejadores de la
  salida tengan dónde escribir y el `catch` pueda liberarlo.
- `ChildProcessJob.Add(process)` mete al hijo en un **job object** de Windows con "kill on job close": si
  Earshot falla o lo matan, Windows también mata llama-server, así que nunca se queda atrás ocupando gigabytes
  de memoria y la tarjeta gráfica ([Job objects](../08-concepts/job-objects.md)).
- `BeginOutputReadLine` / `BeginErrorReadLine` inician la lectura asíncrona. Sin leer, un hijo muy hablador
  podría llenar el buffer de la tubería y bloquearse.
- Todo lo que puede fallar está dentro del `try`: el commit `6660627` movió ahí `process.Start()` para que un
  servidor que **no puede arrancar** (por ejemplo, un exe que Windows se niega a ejecutar) libere su `HttpClient`
  y su `Process`, y el llamador reciba **el propio error de arranque** (una `Win32Exception`), no otro distinto
  surgido de la limpieza. `LlamaServerTests.A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error`
  escribe "not a program" en un `llama-server.exe` falso y afirma exactamente eso.

### `WaitReadyAsync` — consultar `/health`

```csharp
var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
while (true)
{
    cancellationToken.ThrowIfCancellationRequested();
    if (_process.HasExited)
    {
        throw new InvalidOperationException($"llama.cpp stopped while loading the model (exit code {_process.ExitCode}).\n{LogTail}");
    }

    try
    {
        using var response = await _http.GetAsync("health", cancellationToken);
        if (response.StatusCode == HttpStatusCode.OK) return;
    }
    catch (HttpRequestException)
    {
    }

    if (DateTime.UtcNow > deadline)
    {
        throw new TimeoutException($"llama.cpp did not load the model within 3 minutes.\n{LogTail}");
    }

    await Task.Delay(250, cancellationToken);
}
```

- llama-server abre su puerto enseguida pero responde a `/health` con "loading" (HTTP 503) hasta que el modelo
  está en memoria; 200 significa listo. Antes de que el puerto esté abierto, `GetAsync` lanza
  `HttpRequestException` (conexión rechazada) — se ignora y se vuelve a intentar en 250 ms.
- Si el proceso **termina** mientras carga (archivo de modelo dañado, falta de memoria, problema del driver), el
  error incluye su código de salida y las **últimas 12 líneas de su log**, que normalmente dicen por qué.
- Tres minutos es el límite para cargar un archivo de varios GB desde un disco lento.

### `CountTokensAsync` — el propio tokenizador del modelo

```csharp
using var response = await _http.PostAsync("tokenize", Json(new JsonObject { ["content"] = text }), cancellationToken);
var body = await Read(response, cancellationToken);
return body["tokens"]?.AsArray().Count ?? throw new InvalidDataException("llama.cpp did not return tokens.");
```

`POST /tokenize {"content": "..."}` devuelve `{"tokens":[…]}`; Earshot solo necesita la cantidad.

### `CompleteJsonAsync` — una respuesta restringida

```csharp
var request = new JsonObject
{
    ["messages"] = new JsonArray(
        new JsonObject { ["role"] = "system", ["content"] = system },
        new JsonObject { ["role"] = "user", ["content"] = user }),
    ["temperature"] = 0.2,
    ["top_p"] = 0.9,
    ["max_tokens"] = maxTokens,
    ["response_format"] = new JsonObject
    {
        ["type"] = "json_schema",
        ["json_schema"] = new JsonObject { ["name"] = "meeting_details", ["strict"] = true, ["schema"] = schema },
    },
    ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
};
using var response = await _http.PostAsync("v1/chat/completions", Json(request), cancellationToken);
var body = await Read(response, cancellationToken);
return body["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? throw new InvalidDataException("llama.cpp returned no answer.");
```

- Es el formato **OpenAI Chat Completions**, que llama-server implementa. No hace falta ningún SDK: Earshot
  construye el JSON a mano con `JsonObject`.
- `temperature 0.2` y `top_p 0.9`: poca aleatoriedad, para que los detalles sean estables y fieles a los hechos
  ([Muestreo](../02-fundamentals/05-language-models-local-and-api.md#muestreo-temperatura-y-top-p)).
- `max_tokens 700`: el presupuesto de respuesta reservado en `DescribeAsync`.
- `response_format: json_schema` con `strict: true`: el JSON restringido por la gramática de arriba.
- `chat_template_kwargs.enable_thinking = false`: una segunda forma (además de `--reasoning off`) de impedir que
  los modelos "que piensan", como Qwen 3.5, razonen antes de responder; se pasa a la chat template del modelo.
- La respuesta es el contenido del mensaje de la primera opción: un string que a su vez es JSON, leído por
  `DetailsPrompt.Parse`.

### `Read`, `Json`, `Truncate`

| Método | Qué hace |
|---|---|
| `Json(body)` | `StringContent` con UTF-8 y `application/json`. |
| `Read(response)` | Lee el cuerpo; un estado que no es 2xx lanza `InvalidOperationException("llama.cpp answered 400: …")`; algo que no es JSON lanza `InvalidDataException`. |
| `Truncate(text)` | Como mucho 400 caracteres más `…`, para que un error nunca vuelque un cuerpo enorme en el log. |

### `Remember` y `LogTail` — la salida del servidor

```csharp
lock (_log)
{
    if (_log.Length > 64_000)
    {
        _log.Remove(0, 32_000);
    }

    _log.AppendLine(line);
}

// e.g. "load_tensors: offloaded 37/37 layers to GPU" / "using device Vulkan0 (NVIDIA GeForce RTX 3070 Laptop GPU)"
if (line.Contains("using device", StringComparison.OrdinalIgnoreCase) && line.IndexOf('(') is > 0 and var open && line.LastIndexOf(')') is var close && close > open)
{
    Device = line[(open + 1)..close];
}
```

- Los manejadores de la salida se ejecutan en threads del thread pool, dos de ellos (stdout y stderr), de ahí el
  `lock`.
- Un **buffer acotado**: pasados 64.000 caracteres se van los 32.000 más antiguos. La memoria nunca crece sin
  límite durante un lote largo.
- `Device` toma lo que hay entre los paréntesis de la línea "using device".
- `LogTail` devuelve las últimas 12 líneas no vacías.

### `DisposeAsync` — detener y devolver la memoria

```csharp
_http.Dispose();
try
{
    if (!_process.HasExited)
    {
        _process.Kill(entireProcessTree: true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _process.WaitForExitAsync(timeout.Token);
    }
}
catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
{
    // Never started, already gone, or still stopping after 10 s.
}

_process.Dispose();
```

- No hay solicitud de cierre ordenado: el servidor no guarda datos que valga la pena conservar, así que
  **matarlo** está bien.
- Espera hasta 10 s a que termine, para que al acabar el lote la memoria gráfica quede libre de verdad.
- `HasExited` en un proceso que nunca arrancó lanza `InvalidOperationException` — ese es el caso "never started"
  del comentario. El commit `6660627` también libera el `CancellationTokenSource` del timeout (antes se perdía
  un temporizador).

---

## LanguageModel

```csharp
public sealed record LanguageModel(string Name, string FileName, Uri Uri, long Size, string Sha256, string Description)
{
    public string SizeText => Size >= 1_000_000_000 ? $"{Size / 1e9:0.0} GB" : $"{Size / 1e6:0} MB";
}
```

Un archivo descargable, fijado: nombre en el catálogo, nombre del archivo en disco, URL exacta, tamaño exacto en
bytes y SHA-256. Se usa tanto para los modelos como para el ZIP de llama.cpp (`DetailsCatalog.Runtime`).
`SizeText` usa unidades decimales (1 GB = 10⁹ bytes): `3.0 GB`, `39 MB`.

## DetailsCatalog

[`DetailsCatalog.cs`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs) enumera lo que Earshot puede
descargar para el camino local:

| Nombre | Archivo | Tamaño (bytes) | Descripción en el código |
|---|---|---|---|
| `qwen3.5-4b` (por defecto) | `Qwen3.5-4B-Q4_K_M.gguf` | 3,032,091,584 | Good details, fast; works without a graphics card too. |
| `gemma-4-e4b` | `gemma-4-E4B-it-Q4_0.gguf` | 4,590,807,392 | Similar quality, a bit bigger. |
| `qwen3.5-9b` | `Qwen3.5-9B-Q4_K_M.gguf` | 5,680,522,464 | Best details; needs a graphics card with 8 GB. |
| Runtime `llama.cpp b13004` | `llama-b13004-bin-win-vulkan-x64.zip` | 38,612,855 | The official Vulkan build from GitHub releases (MIT). |

`Q4_K_M` y `Q4_0` son **cuantizaciones de 4 bits** ([Cuantización de modelos](../08-concepts/model-quantization.md)):
los pesos se guardan en unos 4 bits en lugar de 16, y por eso un modelo de 4 mil millones de parámetros ocupa
3 GB.

| Miembro | Qué es |
|---|---|
| `RuntimeFolder = "llama.cpp-b13004"` | Una carpeta **por versión** dentro de la carpeta de modelos, "so an upgrade never mixes files" (para que una actualización nunca mezcle archivos). |
| `Find(name)` | Por nombre del catálogo **o** nombre de archivo, sin distinguir mayúsculas. |
| `ModelPath`, `RuntimeDirectory`, `ServerPath` | Rutas en `ModelCatalog.Directory(model)` (la carpeta de modelos). |
| `RuntimeInstalled` | Existen tanto `llama-server.exe` **como** `llama.dll` (una carpeta copiada a medias no cuenta). |
| `IsModelFile(fileName)` | Lo usa `ModelCatalog.IsModelFile` para que las herramientas de la carpeta de modelos (mover, limpiar) sepan que estos archivos son de Earshot. |
| `Missing(options)` | Lo que todavía hay que descargar: el runtime y/o el modelo configurado. Alimenta `Problem`, `earshot details download` y el banner de la app. |

Fijar las versiones importa por dos motivos: **seguridad** (un archivo que no coincide con el SHA-256 se
rechaza, así que un mirror manipulado no puede colar un binario distinto —
[Hash criptográfico](../08-concepts/cryptographic-hash.md)) y **reproducibilidad** (llama.cpp cambia rápido; el
código se probó con los flags de b13004, como `--reasoning off`).

## DetailsSetup

[`DetailsSetup.cs`](../../../../src/Earshot.Core/Details/DetailsSetup.cs) descarga los archivos. Su `HttpClient`
sale de `HashedDownload.CreateClient()` (timeout infinito, `User-Agent: Earshot/<version>`), compartido con las
demás descargas ([Utilidades compartidas](core-shared.md)); el commit `bfa24af` las unificó en "one download loop with SHA-256
for the models, CUDA, llama.cpp and updates" (un solo bucle de descarga con SHA-256 para los modelos, CUDA,
llama.cpp y las actualizaciones).

### `DownloadMissingAsync`

Para cada archivo de `DetailsCatalog.Missing(options)`: el runtime va a `InstallRuntimeAsync`, un modelo a
`DownloadModelAsync`. El callback de progreso recibe `(file, 0..1)` para que la CLI pueda dibujar una barra por
archivo.

### `DownloadModelAsync` — mediante un archivo `.partial`

```csharp
var report = Report(language, progress);
await ModelDownloader.DownloadAsync(language.Uri, DetailsCatalog.ModelPath(model, language), (received, _) => report(received), cancellationToken, language.Sha256);
```

Es la descarga de los modelos Whisper ([Transcripción](core-transcription.md)) con una regla más, el hash: una
descarga interrumpida queda en el `.partial` y continúa (estos archivos tienen 3 GB o más), un segundo Earshot
espera al primero, y el nombre final solo aparece **después** de comprobar el SHA-256 del archivo entero, incluido lo
que dejó un intento anterior. Si no coincide, el `.partial` se vacía y el siguiente intento empieza de cero.

### `InstallRuntimeAsync` — extraer solo lo que necesita el servidor

1. Descarga el ZIP en una carpeta de preparación `llama.cpp-b13004.partial`.
2. Extrae solo las entradas para las que `Needed(entry)` es true, **aplanadas** (`entry.Name`, no la ruta
   completa).
3. Borra el ZIP; comprueba que `llama-server.exe` esté ahí (si no, `InvalidDataException`).
4. Reemplaza la carpeta final por la de preparación (`Directory.Move`).
5. Borra las carpetas `llama.cpp-*` **más antiguas** (no la actual, ni una `.partial`).

```csharp
internal static bool Needed(string entryName)
{
    if (entryName.Contains('/') || entryName.Contains('\\')) return false;   // only top-level files

    return entryName.Equals("llama-server.exe", StringComparison.OrdinalIgnoreCase) ||
           (entryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
            (!entryName.EndsWith("-impl.dll", StringComparison.OrdinalIgnoreCase) || entryName.Equals("llama-server-impl.dll", StringComparison.OrdinalIgnoreCase))) ||
           entryName.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase);
}
```

El ZIP oficial trae muchas herramientas (`llama-cli.exe`, `llama-bench`…), cada una con un `-impl.dll`. Earshot
conserva el servidor, las bibliotecas compartidas (`ggml-vulkan.dll`, `llama.dll`…), el `llama-server-impl.dll`
propio del servidor y las licencias. Rechazar cualquier entrada con `/` o `\` también cierra la puerta al "zip
slip" (una entrada llamada `..\..\evil.dll` no puede escribirse fuera de la carpeta), aunque el motivo principal
es simplemente "solo el nivel superior".

### `DownloadAsync` — tamaño y hash

```csharp
using var response = await Http.GetAsync(file.Uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
response.EnsureSuccessStatusCode();
var (received, actual) = await HashedDownload.ToFileAsync(response, destination, FileMode.Create, bytes => { /* progress every 0.5% */ }, cancellationToken);
if (received != file.Size)  throw new DownloadInterruptedException($"{file.Name}: download incomplete ({received} of {file.Size} bytes).");
if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException($"{file.Name}: the download does not match the expected SHA-256 (got {actual}).");
```

`ResponseHeadersRead` transmite el cuerpo por streaming en lugar de cargar 5 GB en memoria; el hash se calcula
mientras se escribe. El progreso solo se informa cuando avanzó al menos un 0,5 % (`value - reported >= 0.005`),
para no inundar la interfaz.

### `RemoveModel`

Borra un archivo de modelo sin hacer ruido (`SafeFile.TryDelete`).

---

## ApiModelTier, ApiModel, ApiProvider

[`ApiCatalog.cs`](../../../../src/Earshot.Core/Details/ApiCatalog.cs):

```csharp
public enum ApiModelTier { Best, Balanced, Cheapest }

public sealed record ApiModel(string Id, string Name, ApiModelTier Tier, decimal InputPrice, decimal OutputPrice)
{
    public const int HourInputTokens = 15_000;
    public const int HourOutputTokens = 2_000;

    public decimal HourCost => (HourInputTokens * InputPrice + HourOutputTokens * OutputPrice) / 1_000_000m;

    public string HourCostText(CultureInfo culture) => "US$ " + HourCost.ToString(HourCost >= 0.01m ? "0.00" : "0.000", culture);
}

public sealed record ApiProvider(string Id, string Name, string KeysPage, string DefaultModel, IReadOnlyList<ApiModel> Models)
{
    public ApiModel? Find(string? model) => Models.FirstOrDefault(m => m.Id.Equals(model, StringComparison.OrdinalIgnoreCase));
}
```

- **Los precios están en US$ por millón de tokens**, por separado para la entrada (lo que envías) y la salida
  (lo que escribe el modelo, incluido su razonamiento). `decimal`, no `double`: es dinero.
- `HourCost` estima una hora de reunión como **15.000 tokens de entrada** (transcripción + instrucciones) y
  **2.000 tokens de salida** (respuesta + razonamiento). Ejemplo con Claude Opus 5.5 (4.00 / 20.00):
  (15.000 × 4 + 2.000 × 20) / 1.000.000 = (60.000 + 40.000) / 1.000.000 = **US$ 0.10**.
- `HourCostText` muestra 2 decimales, o 3 cuando es menos de un centavo (`US$ 0.003` para Haiku). La CLI pasa
  la cultura invariante; la app pasa `Loc.Culture`, así que en portugués se ve `US$ 0,10`.
- `Tier` determina las etiquetas "most capable" / "cheapest" en `earshot details models` y en la app ("El más
  capaz" / "El más barato").

## ApiCatalog

| Proveedor (`Id`) | Nombre | Página de claves | Por defecto | Modelos: entrada / salida en US$ por M tokens → por hora |
|---|---|---|---|---|
| `anthropic` | Anthropic (Claude) | console.anthropic.com/settings/keys | `claude-opus-5-5` | Opus 5.5 4/20 → 0.10 · Sonnet 5.5 2/10 → 0.05 · Haiku 5.5 0.10/0.50 → 0.003 |
| `openai` | OpenAI (GPT) | platform.openai.com/api-keys | `gpt-6.2-astra` | Astra 8/40 → 0.20 · Sol 2/10 → 0.05 · Terra 1/5 → 0.03 · Luna 0.10/0.50 → 0.003 |
| `google` | Google (Gemini) | aistudio.google.com/apikey | `gemini-3.8-flash` | Carbon 4/20 → 0.10 · Hydrogen 1.5/7.5 → 0.04 · 3.8 Flash 1.5/7.5 → 0.04 · 3.5 Flash-Lite 0.30/2.50 → 0.0095 |

El comentario XML dice que los precios son "from the providers' pages, December 2026" (de las páginas de los
proveedores, diciembre de 2026), y que la lista "only makes the common choice easy" (solo facilita la elección
habitual): se puede usar **cualquier otro ID de modelo** que ofrezca el proveedor.

| Miembro | Qué es |
|---|---|
| `Local = "local"` | El valor de `Details.Provider` para el modelo local. |
| `AnthropicId`, `OpenAIId`, `GoogleId` | Constantes usadas en todos los `switch` (el commit `d95ebdc` reemplazó con ellas los literales de cadena e hizo de Google un caso explícito). |
| `Providers` | `[Anthropic, OpenAI, Google]` en ese orden. |
| `Find(id)` | Sin distinguir mayúsculas; `null` para `local` o desconocido. |
| `IsProvider(value)` | `local` o un proveedor conocido (lo usan el validador y `--provider`). |
| `IsModelId(model)` | De 1 a 100 caracteres entre letras ASCII, dígitos y `. _ - : /`. Protege la casilla de texto libre "Otro modelo" y la configuración: ningún espacio, comilla o carácter de control puede llegar a la ruta de una solicitud HTTP (Google pone el ID del modelo en la URL). |

---

## ApiConnection

```csharp
internal sealed record ApiConnection(ApiKeyVault? Vault = null, Uri? TestServer = null)
{
    public static readonly ApiConnection Default = new();
}
```

Una **costura para pruebas** (test seam; el commit `e30c572` agrupó lo que antes eran dos parámetros
separados). `Vault` permite que una prueba use su propio prefijo en el Administrador de credenciales;
`TestServer` redirige las solicitudes —*después* de la comprobación del host— a un servidor falso local. Es
`internal`: el código del propio Earshot siempre usa `Default`, y solo el ensamblado de pruebas (mediante
`InternalsVisibleTo`) puede pasar otra cosa.

---

## ApiDetails

[`ApiDetails.cs`](../../../../src/Earshot.Core/Details/ApiDetails.cs) escribe los detalles mediante un
proveedor, con el **SDK oficial para .NET** del proveedor detrás del `IChatClient` de
**Microsoft.Extensions.AI**
([Modelos de lenguaje › IChatClient](../02-fundamentals/05-language-models-local-and-api.md#microsoftextensionsai-e-ichatclient)).
Paquetes (de `Directory.Packages.props`): `Anthropic` 13.17.0, `Microsoft.Extensions.AI.OpenAI` 10.11.1
(que trae `OpenAI`), `Google.GenAI` 2.3.0, `Microsoft.Extensions.AI.Abstractions` 10.11.1.

### Campos

```csharp
public const int AnswerTokens = 16_000;   // room for the answer and the model's reasoning

private readonly EarshotOptions _options;
private readonly ApiProvider _provider;
private readonly string _model;
private readonly string _key;     // kept only to remove it from error messages
private readonly Guard _guard;    // the HTTP handler that enforces the host allow-list
private readonly HttpClient _http;
private readonly IChatClient _client;
```

`AnswerTokens` es mucho mayor que los 700 locales porque los modelos de los proveedores pueden **razonar** antes
de responder, y los tokens de razonamiento cuentan para el límite de salida. (También se cobran como salida, y
por eso la estimación de coste supone 2.000 tokens de salida, no 300.)

### `Create` y `Problem`

```csharp
internal static ApiDetails Create(EarshotOptions options, ApiConnection connection) =>
    Create(options, options.Details.Provider, options.Details.ApiModel(options.Details.Provider), connection);

/// <summary>A client of providerId's model, with the key saved for it (task detection).</summary>
public static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiKeyVault? vault = null) =>
    Create(options, providerId, model, new ApiConnection(vault));

internal static ApiDetails Create(EarshotOptions options, string providerId, string model, ApiConnection connection)
{
    var provider = ApiCatalog.Find(providerId) ?? throw new InvalidOperationException($"Unknown provider '{providerId}'.");
    var key = (connection.Vault ?? new ApiKeyVault()).Read(provider.Id)
        ?? throw new InvalidOperationException($"There is no {provider.Name} API key: add it on the AI summaries page of the Earshot app.");
    return new ApiDetails(options, provider, model, key, connection.TestServer);
}
```

- La clave se lee del Administrador de credenciales **una vez por lote** (para la detección de tareas, una vez cada
  vez que se crea su modelo para una reunión), justo antes de enviar las solicitudes, y vive solo en este objeto.
- `options.Details.ApiModel(provider.Id)` elige el ajuste correcto: `AnthropicModel`, `OpenAIModel` o
  `GoogleModel`. Cada proveedor recuerda su propio modelo, así que cambiar de proveedor y volver conserva tu
  elección.
- La detección de tareas nombra su propio proveedor y modelo (`TaskDetection.Provider`, `"summaries"` por defecto =
  el proveedor de los detalles; `TaskDetection.ApiModel(provider)`: `claude-haiku-5-5`, `gpt-6-luna` o
  `gemini-3.5-flash-lite` por defecto, "uno rápido y barato, ya que se le pregunta cada pocos segundos"). Por eso
  existe la sobrecarga con `providerId` y `model`; la clave es la misma, guardada en la página Resúmenes con IA.
- `Problem(options)` comprueba el proveedor de los detalles; `Problem(providerId)`, cualquier proveedor (lo llama
  `TaskModels.Problem` de la detección de tareas). Los dos devuelven `null` cuando el proveedor tiene clave, una
  frase cuando no, y el mensaje de Windows cuando falla el propio Administrador de credenciales (`Win32Exception`),
  así que los llamadores nunca se caen solo por comprobar si todo está listo.

### `DescribeAsync`

```csharp
var (meeting, compact, system) = await DetailsPrompt.PrepareAsync(transcriptPath, _options, cancellationToken);

// The whole meeting at once: every provider's models read far more than the longest meeting.
var answer = await AskAsync(system, DetailsPrompt.User(meeting, _options, compact), cancellationToken);
return DetailsPrompt.Parse(answer, _options, _model, compact, _provider.Id);
```

La misma preparación y el mismo `Parse` que el camino local (filtro de personas incluido), pero **sin
división**, y la fuente es el ID del proveedor (`"openai"`), que `MeetingDetailsFile` guarda para que la app
pueda decir "Detalles escritos por OpenAI (GPT) (gpt-6.2-astra)".

Lo que se envía: el prompt de sistema, el prompt de usuario (app, fecha, duración, título de la ventana, nombres
de las etiquetas, vocabulario, transcripción compacta con los títulos de ventana de las capturas) y el JSON
schema. **No** se envía: audio, capturas (imágenes), rutas de archivos, ajustes. La prueba
`Writes_the_details_through_each_provider` afirma que el cuerpo contiene la transcripción y el vocabulario, y
que **no** contiene la clave, la ruta de la carpeta temporal ni un `temperature`.

### `AskAsync` — la solicitud mediante `IChatClient`

`AskAsync` (detalles) ahora es una llamada al `AskJsonAsync` general, que la detección de tareas también usa con su
propio schema (`"meeting_tasks"`) y `TaskPrompt.AnswerTokens` (4.000):

```csharp
internal Task<string> AskAsync(string system, string user, CancellationToken cancellationToken) =>
    AskJsonAsync(system, user, JsonSerializer.SerializeToElement(DetailsPrompt.Schema(limits: false)),
        "meeting_details", "Subject, tags, people and summary of a meeting.", AnswerTokens, cancellationToken);

public async Task<string> AskJsonAsync(string system, string user, JsonElement schema, string schemaName, string schemaDescription, int maxTokens, CancellationToken cancellationToken)
{
    var options = new ChatOptions
    {
        ModelId = _model,
        MaxOutputTokens = maxTokens,
        ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, schemaName, schemaDescription),
    };
    // ...
```

- `ChatOptions` es neutral respecto al proveedor. El adaptador de cada SDK lo traduce a su propia solicitud:
  para Anthropic `max_tokens` y `output_config.format` = `json_schema`; para OpenAI `response_format` =
  `json_schema`; para Google `generationConfig.responseMimeType` = `application/json` (todo afirmado por las
  pruebas sobre el cuerpo de la solicitud que recibió el servidor falso).
- **No se fija temperatura** (la prueba incluso afirma su ausencia). El código no dice por qué; un motivo
  plausible es que varios modelos de razonamiento actuales rechazan o ignoran los parámetros de muestreo, así
  que dejarla fuera es la opción portable.

```csharp
if (_provider.Id == ApiCatalog.AnthropicId && FallsBack(_model))
{
    // A request a safety classifier declines is answered by another model in the same call, instead of failing.
    options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
    {
        Model = _model,
        MaxTokens = maxTokens,
        Messages = [],
        Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
        Fallbacks = new AnthropicBeta.Messages.Default(),
    };
}
```

- **Fallback en el servidor** (beta de Anthropic `server-side-fallback-2026-07-01`): si un clasificador de
  seguridad rechaza la solicitud para el modelo elegido, Anthropic la responde con otro modelo en la misma
  llamada. Las transcripciones de reuniones pueden contener cualquier cosa que dijera la gente, así que un falso
  positivo ocasional dejaría, si no, una reunión sin detalles.
- `FallsBack(model)` es true para los ID que empiezan por `claude-opus-5`, `claude-sonnet-5-5` o
  `claude-fable-5`; Haiku no lo usa (la prueba comprueba que el campo `fallbacks` y el encabezado
  `anthropic-beta` están presentes para Opus y ausentes para Haiku).
- `RawRepresentationFactory` es la vía de escape de Microsoft.Extensions.AI: el adaptador parte de **este**
  objeto específico del proveedor y rellena lo que dice `ChatOptions` (mensajes, schema…), así que se pueden
  fijar igualmente funcionalidades que la abstracción no modela (`Betas`, `Fallbacks`). `Messages = []` es un
  marcador de posición que rellena el adaptador.

```csharp
ChatResponse response;
try
{
    response = await _client.GetResponseAsync([new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
}
catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
{
    // Not the SDK's exception as the inner one: its message may hold part of the key, and logs write inner exceptions.
    throw new InvalidOperationException(Explain(_provider, _model, _guard.LastStatus, ex, _key));
}
```

- `IsRequestFailure` = cualquier cosa excepto una cancelación **pedida por el llamador** y
  `OutOfMemoryException`. Así, un timeout de `HttpClient` (que aparece como `TaskCanceledException` sin que
  nuestro token se haya cancelado) cuenta como fallo de la solicitud.
- La nueva excepción **no tiene inner exception a propósito**: el comentario explica que el mensaje del SDK
  puede contener parte de la clave y que el log de Earshot escribe las inner exceptions. Solo sobrevive la
  explicación con la clave ocultada.

```csharp
if (response.FinishReason == ChatFinishReason.ContentFilter)
    throw new InvalidDataException($"{_provider.Name} declined to answer about this meeting.");

if (response.FinishReason == ChatFinishReason.Length && !response.Text.Contains('}', StringComparison.Ordinal))
    throw new InvalidDataException($"{_model}'s answer was cut off.");

return response.Text;
```

- `ContentFilter` (el `stop_reason: "refusal"` de Anthropic, mapeado por el adaptador) → "declined".
- `Length` (`max_tokens`) sin llave de cierre → "cut off". Si hay una `}`, el JSON aún podría estar completo (el
  modelo se quedó sin espacio después), así que `Parse` tiene su oportunidad.
- La prueba `A_declined_or_cut_answer_gives_no_details` recorre los dos casos con una respuesta falsa de
  Anthropic.

### `TestAsync` — "¿esta clave está bien?"

```csharp
var provider = ApiCatalog.Find(providerId) ?? throw new ArgumentException(...);
var (http, guard) = CreateHttp(connection.TestServer);
using var _ = http;
using var client = CreateChatClient(provider, model, key, http);
try
{
    await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Reply with the word OK.")], new ChatOptions { ModelId = model, MaxOutputTokens = 1024 }, cancellationToken);
    return null;
}
catch (Exception ex) when (IsRequestFailure(ex, cancellationToken))
{
    return Explain(provider, model, guard.LastStatus, ex, key);
}
```

Una solicitud minúscula (**no se envía ninguna reunión**) que comprueba la clave *y* el modelo a la vez: un 401
señala la clave, un 404 el modelo. La llaman la app justo después de guardar una clave y
`earshot details key --test`. Recibe la clave como parámetro y **no la guarda**. El límite de salida de 1.024
tokens es mucho más de lo que necesita un "OK"; presumiblemente deja margen a los modelos que razonan un poco
antes de responder.

### `ListModelsAsync` — "Cargar mis modelos"

Un método por proveedor (commit `2bea984`):

| Proveedor | Cómo | Filtro |
|---|---|---|
| Anthropic | `client.Models.List(...)`, luego `page.Next()` mientras `HasNext()` | — |
| OpenAI | `OpenAIModelClient.GetModelsAsync()` (una sola respuesta) | — |
| Google | `client.Models.ListAsync(PageSize = 100)`, `await foreach` | `SupportedActions` contiene `generateContent` (o se desconoce); quita `models/` |

Todos se detienen pasados `MaxListedModels = 500` (una página a la vez, así que pueden llegar algunos más).
Luego `IsTextModel` conserva solo los modelos de texto según su ID:

```csharp
internal static bool IsTextModel(string provider, string id) => ApiCatalog.IsModelId(id) && provider switch
{
    ApiCatalog.AnthropicId => id.StartsWith("claude-", StringComparison.OrdinalIgnoreCase),
    ApiCatalog.OpenAIId => id.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
    _ => id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase) && !NotText().IsMatch(id),
};
// NotText = "audio|realtime|image|tts|transcribe|search|embed|omni|live|video|robotics|computer"
```

Así se descartan `gpt-6-realtime`, `text-embedding-4`, `gemini-3.8-flash-image` y `dall-e-3`.

### Lista de hosts permitidos: `Hosts`, `CreateHttp`, `Guard`

```csharp
private const string AnthropicUrl = "https://api.anthropic.com";
private static readonly Uri OpenAIUrl = new("https://api.openai.com/v1");
private const string GoogleUrl = "https://generativelanguage.googleapis.com";

internal static readonly IReadOnlySet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "api.anthropic.com",
    "api.openai.com",
    "generativelanguage.googleapis.com",
};

private static (HttpClient Http, Guard Guard) CreateHttp(Uri? testServer)
{
    var guard = new Guard(testServer) { InnerHandler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) } };
    return (new HttpClient(guard) { Timeout = TimeSpan.FromMinutes(5) }, guard);
}
```

Cada SDK se crea **con el propio `HttpClient` de Earshot** y una **URL base explícita**:

```csharp
ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),   // Endpoint = OpenAIUrl, Transport = HttpClientPipelineTransport(http)
_ => CreateGoogle(key, http).AsIChatClient(model),   // BaseUrl = GoogleUrl, HttpClientFactory = () => http, vertexAI: false
```

Dos capas de protección:

1. **URL base y claves explícitas.** Los SDK normalmente leen variables de entorno como `ANTHROPIC_BASE_URL`,
   `OPENAI_BASE_URL` o `GEMINI_API_KEY`. Una variable maliciosa u olvidada podría, si no, enviar la clave y la
   transcripción a otro servidor. Fijar `BaseUrl`/`Endpoint` y `ApiKey` explícitamente las anula.
2. **El handler `Guard`**, un `DelegatingHandler` que ve **todas** las solicitudes que hace el SDK, decida lo
   que decida el SDK:

```csharp
private sealed class Guard(Uri? testServer) : DelegatingHandler
{
    public HttpStatusCode? LastStatus { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri is not { } uri || uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host) || !uri.IsDefaultPort)
        {
            throw new GuardException($"Earshot only sends API keys to {string.Join(", ", Hosts)} over HTTPS; a request to {request.RequestUri?.GetLeftPart(UriPartial.Authority)} was blocked.");
        }

        if (testServer is not null)
        {
            request.RequestUri = new UriBuilder(uri) { Scheme = testServer.Scheme, Host = testServer.Host, Port = testServer.Port }.Uri;
        }

        var response = await base.SendAsync(request, cancellationToken);
        LastStatus = response.IsSuccessStatusCode ? null : response.StatusCode;
        return response;
    }
}
```

- Se rechaza: sin URI, no HTTPS, un host fuera de los tres, o un puerto que no es el predeterminado
  (`https://api.openai.com:8443`). El error nombra solo el esquema/host/puerto
  (`GetLeftPart(UriPartial.Authority)`), nunca una query string que pudiera contener una clave.
- Pruebas: la comprobación se ejecuta **primero**, sobre la URL real del proveedor; solo después se redirige la
  solicitud al servidor falso local. Así, una prueba que llega al servidor falso demuestra que la solicitud iba
  dirigida a un host permitido (`Environment_variables_cannot_send_the_key_elsewhere` fija todas esas variables
  en `https://elsewhere.example/v1` y comprueba que las solicitudes siguen llegando, con la clave del almacén y
  no la del entorno).
- `LastStatus` recuerda el estado HTTP de la última respuesta fallida, porque las excepciones de los SDK varían
  según el proveedor pero el código de estado es universal; `Explain` lo usa.
- `GuardException` deriva de `HttpRequestException`, así que se trata como cualquier fallo de red.
- `PooledConnectionLifetime = 5 min` hace que las conexiones de larga duración vuelvan a resolver el DNS de vez
  en cuando; el `Timeout` de 5 minutos del cliente acota cada solicitud.

### `Explain` — errores en palabras

```csharp
internal static string Explain(ApiProvider provider, string? model, HttpStatusCode? status, Exception ex, string key)
{
    var detail = Redact(ex.Message, key);
    detail = detail.Split('\n', 2)[0].Trim(); // the first line: some providers add JSON details below
    var badKey = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ||
                 (status == HttpStatusCode.BadRequest && ex.Message.Contains("API_KEY_INVALID", StringComparison.Ordinal)); // Google
    return status switch
    {
        { } code when badKey => $"{provider.Name} refused the API key ({(int)code}). Check it, or create a new one at {provider.KeysPage}.",
        HttpStatusCode.NotFound => $"{provider.Name} does not offer the model '{model}' to this key (404).",
        HttpStatusCode.TooManyRequests => $"{provider.Name} limited the requests or the account has no credit left (429). {detail}",
        HttpStatusCode.PaymentRequired => $"The {provider.Name} account has no credit left (402).",
        { } code when (int)code >= 500 => $"{provider.Name} is unavailable right now ({(int)code}); try again later.",
        { } code => $"{provider.Name} refused the request ({(int)code}): {detail}",
        null when ex is GuardException => detail,
        null => $"Could not reach {provider.Name}: {detail}",
    };
}
```

| Estado | Mensaje | Nota |
|---|---|---|
| 401 / 403, o el 400 de Google con `API_KEY_INVALID` | "refused the API key… create a new one at <keys page>" | Google responde a una clave incorrecta con 400, no con 401. |
| 404 | "does not offer the model 'x' to this key" | Una errata en "Otro modelo", o un modelo que la cuenta no puede usar. |
| 429 | "limited the requests or the account has no credit left" + detalle | Algunos proveedores usan 429 para las dos cosas. |
| 402 | "no credit left" | |
| 5xx | "unavailable right now; try again later" | |
| otro | "refused the request (400): <first line>" | |
| sin estado, `GuardException` | el propio mensaje del guard | |
| sin estado | "Could not reach X: …" | DNS, sin conexión, TLS, timeout. |

### `Redact` — ninguna clave en ningún mensaje

```csharp
internal static string Redact(string message, string key)
{
    if (key.Length > 0) message = message.Replace(key, "[key]", StringComparison.Ordinal);
    message = KeyLike().Replace(message, "[key]");
    return message.Length > 400 ? message[..400] + "…" : message;
}

[GeneratedRegex(@"(sk-[A-Za-z0-9_\-\*]{6,}|AIza[0-9A-Za-z_\-]{10,}|x-api-key[^,;\n]*)")]
private static partial Regex KeyLike();
```

1. Reemplaza la clave exacta.
2. Reemplaza todo lo que **tenga forma de** clave, porque los proveedores devuelven un fragmento *enmascarado*
   (`Incorrect API key provided: sk-proj-****abcd`), que no es la clave exacta pero aun así revela su final —
   el mismo final que Earshot muestra como pista. `sk-…` (estilo OpenAI y Anthropic, con `*` incluido por las
   máscaras), `AIza…` (Google) y todo lo que va después de `x-api-key`.
3. Limita a 400 caracteres.

La prueba `Explains_a_refused_request_without_the_key` hace que el servidor falso devuelva
`Incorrect API key provided: sk-test-****XYZ9` para cada proveedor y estado, y afirma que en el mensaje no
aparecen ni los primeros 8 ni los últimos 4 caracteres de la clave.
`The_key_is_never_logged_or_saved_with_the_details` captura todas las líneas de log y lee todos los archivos
bajo la carpeta temporal para comprobar que el final de la clave no aparece en ningún sitio.

---

## MeetingDetails y MeetingDetailsFile (el lado de la generación)

Definidos en [`Output/MeetingDetails.cs`](../../../../src/Earshot.Core/Output/MeetingDetails.cs); documentados
por completo en [Output](core-output.md). Lo que importa para la generación:

**`DetailsSource`** — quién escribió los detalles: `"agent"`, `"local"`, o un ID de proveedor. `IsApi(source)`
es true para todo lo que no es ni agente ni local.

**`MeetingDetails.Clean`** — todos los caminos (local, API, front matter del agente, releer el JSON) construyen
los detalles a través de él:

```csharp
public static MeetingDetails Clean(string? subject, IEnumerable<string?>? tags, IEnumerable<string?>? people, string? summary, string source, string? model = null, DateTimeOffset? createdAt = null) =>
    new(Trim(subject, MaxSubject), List(tags, MaxTags, MaxTag), List(people, MaxPeople, MaxTag), Trim(summary, MaxSummary), source, model, createdAt);
```

- `Trim` reduce todo el espacio en blanco a espacios simples; vacío → `null`; demasiado largo → se corta en el
  último espacio antes del límite, se quitan `, ;` finales y se agrega `…`.
- `List` recorta cada elemento, quita `#`, comillas y apóstrofos de los extremos (los modelos escriben
  `#NFS-e`), descarta los vacíos, elimina las repeticiones **ignorando mayúsculas y acentos**
  (`DistinctBy(TranscriptLibrary.Normalize)`: `Ana` y `ána` son uno solo) y luego conserva los primeros `count`.

**`MeetingDetailsFile.Write`** — escribe `<name>.details.json` de forma atómica, en snake_case, indentado, con
`UnsafeRelaxedJsonEscaping` para que `Túlio` siga siendo legible en lugar de `ú`. El campo `source` se
**omite para los detalles locales** (los archivos antiguos no lo tenían) y se escribe para los proveedores.
Ejemplo (valores *ilustrativos*):

```json
{
  "subject": "Progress Tracker offline",
  "tags": [
    "Progress Tracker",
    "IndexedDB"
  ],
  "people": [
    "Eduardo"
  ],
  "summary": "Decidiram guardar os dados no navegador.",
  "model": "gpt-6.2-astra",
  "created_at": "2026-12-05T10:15:00-03:00",
  "source": "openai"
}
```

**Releer la fuente** — `Source(stored)` solo acepta de 1 a 40 letras/dígitos ASCII que no sean `"agent"`;
cualquier otra cosa se trata como local. Un archivo editado a mano no puede hacerse pasar por el del agente (lo
que le haría ganar al resumen real del agente), ni inyectar `../../x` (lo prueba
`Details_remember_which_provider_wrote_them`).

**Precedencia: `Load(transcriptPath, summaryPath, fromSummary, local)`**

```csharp
var agent = fromSummary && summaryPath is not null ? FromSummary(summaryPath) : null;
var own = local ? Read(transcriptPath) : null;
var details = agent?.Fill(own) ?? own;
return details is { IsEmpty: false } ? details : null;
```

Los detalles **del agente** ganan campo a campo; los generados solo **rellenan huecos** (`Fill`: cada campo
null o vacío del agente toma el valor local). El resultado conserva `Source = "agent"`. `fromSummary` viene de
`Details.FromSummary`, `local` de `Details.ShowInList`. La prueba
`The_agents_details_win_and_the_local_ones_fill_the_gaps` construye los dos archivos y comprueba cada
combinación.

Esta precedencia también decide **qué reuniones necesitan detalles**: `TranscriptLibrary.WithoutDetails(dir,
agentDetails, since, again)`. El "describir todas" de la app pasa `agentDetails: Details.FromSummary` (una
reunión que un agente ya resumió cuenta como que tiene detalles), mientras que `earshot details run` pasa
`agentDetails: false`, así que selecciona todas las reuniones sin un `.details.json` **local**, incluidas las
que describió un agente. El código no dice por qué difieren; el efecto es que la CLI también rellena los huecos
de los resúmenes de los agentes.

---

## ApiKeyVault tal como lo usa Details

[`ApiKeyVault`](../../../../src/Earshot.Core/Platform/ApiKeyVault.cs) está documentado en [Plataforma](core-platform.md)
y explicado desde cero en [Administrador de credenciales](../08-concepts/credential-manager.md). Cómo lo usa este
módulo:

| Quién | Llamada | Cuándo |
|---|---|---|
| `ApiDetails.Create` | `Read(provider.Id)` | Inicio de un lote, o modelo de la detección de tareas creado para una reunión; `null` → "There is no … API key". |
| `ApiDetails.Problem` | `Has(provider.Id)` | Comprobaciones de si está listo (grabador, app, CLI, detección de tareas). `Win32Exception` → su mensaje. |
| App `ApiKeySection.SaveKeyAsync` | `Problem(key)`, luego `Save(provider, key)`, luego `TryHint` | El usuario pegó una clave en la casilla de contraseña. |
| App `CheckKey`, `RefreshModels` | `Read` | Probar la clave / listar los modelos. |
| App `RemoveKey` | `Remove` | Después de un diálogo de confirmación. |
| CLI `details key` | `Hint`, `Remove`, `Read` (para `--test`) | Nunca `Save`: las claves **nunca se escriben en la línea de comandos**, así que se quedan fuera del historial de la shell. |
| CLI `details models` | `TryHint` | Muestra `key …x9F2` o `no key`. |

Cada proveedor tiene una **credencial genérica** llamada `Earshot/<provider>` —o
`Earshot.<16 hex>/<provider>` para una copia con su propio `EARSHOT_HOME` (`EarshotPaths.InstanceName`), así
una copia de prueba nunca ve ni sobrescribe las claves reales. Se guarda con `CRED_PERSIST_LOCAL_MACHINE` ("this
computer only: never roams": solo este equipo, nunca se sincroniza). `Hint` devuelve `…` más los últimos 4
caracteres (el commit `c110417` hizo que la CLI y la app lo compartieran). `Problem(key)` rechaza una clave
vacía, de más de 512 caracteres, con espacios/caracteres de control/caracteres no ASCII, o de menos de 16
caracteres.

```mermaid
sequenceDiagram
    participant U as Usuario (app)
    participant V as ApiKeyVault
    participant W as Administrador de credenciales de Windows
    participant A as ApiDetails
    participant G as Guard
    participant P as api.openai.com
    U->>V: Save("openai", key)
    V->>W: CredWriteW("Earshot/openai", LOCAL_MACHINE)
    Note over W: cifrado con DPAPI
    A->>V: Read("openai")
    V->>W: CredReadW
    W-->>V: blob → string (buffer puesto a cero)
    A->>G: solicitud del SDK (Bearer key)
    G->>G: ¿https? ¿host en la lista permitida? ¿puerto 443?
    G->>P: reenvía
    P-->>G: 401 "Incorrect API key provided: sk-...****abcd"
    G-->>A: LastStatus = 401
    A->>A: Explain + Redact → "OpenAI (GPT) refused the API key (401)…"
```

---

## Quién llama a este módulo

| Llamador | Llamada | Notas |
|---|---|---|
| Grabador ([`RecordingEngine.Queue.cs`](../../../../src/Earshot.Core/Pipeline/RecordingEngine.Queue.cs)) | `WorkerLoopAsync` → `WriteDetailsAsync` → `DescribeAsync` → `Problem`, luego `DescribeAllAsync(options, [path], null, token)` | Solo cuando se escribió una transcripción y `Details.Generate` está activado, en la misma cola que la transcripción, así que las reuniones se atienden de una en una. Un fallo se registra en el log y la cola sigue. |
| `earshot details run` | `ApplyOverrides` (`--provider`, `--model`, `--cpu`, solo para esta ejecución), comprobaciones, `SelectTranscripts`, `DescribeAllAsync` con un callback que imprime | Código de salida 1 si falló alguna reunión. |
| `earshot details download [model]` | `DetailsCatalog.Missing`, `DetailsSetup.DownloadMissingAsync` con una barra de progreso de Spectre por archivo | Un nombre de modelo también pasa a ser `Details.Model`. |
| `earshot details models` | Catálogos, `TryHint`, `HourCostText(InvariantCulture)` | Tablas de modelos locales y de modelos de los proveedores. |
| `earshot details key [provider] [--test|--remove]` | `Hint`, `Remove`, `ApiDetails.TestAsync` | `--test` y `--remove` juntos son un error de validación. |
| App `DetailsService.RunAsync` | `DescribeAllAsync` con un callback que cuenta y lanza `Described` | Un lote a la vez (`IsRunning`), cancelable. Lo usan la página Reuniones (una reunión) y la página Resúmenes con IA ("describir todas"). |
| App `AiViewModel` / `AiSections` | `DetailsService.Ready`, `ApiDetails.TestAsync`, `ListModelsAsync`, `DetailsSetup`, `ApiKeyVault` | `TestKey` y `ListModels` son delegados intercambiables para que las pruebas de la app no envíen nada. |

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| `Details.Generate` está activado pero no hay nada descargado | El grabador registra "Meeting details are on, but llama.cpp b13004 and qwen3.5-4b is not downloaded (…)" y lo omite. La app muestra un banner que ofrece la descarga (`ModelRequirements`). |
| Se eligió un proveedor pero no hay clave | `Problem` lo dice; el grabador lo registra y lo omite; `details run` termina con 1 antes de enviar nada. **Ningún fallback al modelo local.** |
| El proveedor rechaza la clave / no tiene crédito / está caído | `Explain` convierte el estado en una frase; esa reunión se queda sin detalles, el lote continúa; el mensaje nunca contiene la clave. |
| Una variable de entorno apunta un SDK a otro sitio | Las URL base explícitas ganan; y el `Guard` rechaza cualquier solicitud que no vaya a los tres hosts por HTTPS:443. |
| Un filtro de seguridad rechaza una reunión | Opus/Sonnet 5.5 (y `claude-fable-5*`): otro modelo responde mediante el fallback en el servidor. Si no, `ContentFilter` → "declined to answer about this meeting". |
| La respuesta se corta en el límite de salida | Sin `}`: "answer was cut off". Con una `}`: se analiza normalmente si el JSON está completo. |
| El modelo envuelve el JSON en prosa | `Parse` toma el texto entre la primera `{` y la última `}`. |
| El modelo pone todo el vocabulario como personas | Solo sobreviven los nombres que se dijeron en la transcripción. |
| La reunión es muy larga (local) | Se lee por partes (map-reduce), hasta unas 40 partes. Con un proveedor, se envía entera. |
| La transcripción está vacía | El modelo recibe `(no speech was detected)` y se le pide que lo diga. |
| El archivo no es una transcripción de Earshot | `InvalidDataException` → error para esa reunión. |
| El grabador y la app quieren los dos el modelo local | El segundo espera en `details.lock` (consultando cada 2 s). |
| Los detalles de una reunión y la lectura final de su detección de tareas, ambos locales, a la vez | Uno espera al otro en `details.lock`; la lectura final solo devuelve el turno cuando su servidor se ha detenido. |
| Earshot falla mientras llama-server está en marcha | El job object mata llama-server; Windows cierra el handle del archivo de bloqueo (y lo borra). |
| llama-server no puede arrancar o muere mientras carga | `Win32Exception` (no puede arrancar) o "stopped while loading (exit code N)" con las últimas 12 líneas del log; "did not load within 3 minutes" pasados 3 minutos. |
| La descarga está corrupta o manipulada | El SHA-256 no coincide → excepción; el `.partial` se vacía (el de llama.cpp se borra); no se instala nada. |
| Se publica una nueva versión de llama.cpp | Una nueva carpeta `llama.cpp-bNNNNN`; las antiguas se borran después de una instalación correcta. |
| El Administrador de credenciales no está disponible | `Win32Exception` → `Problem` devuelve su mensaje; la app muestra un aviso de error. |
| El usuario cancela (`Ctrl+C`, el botón Detener de la app) | `OperationCanceledException` termina el lote; `await using` mata el servidor y libera el bloqueo. |

---

## Ajustes que afectan a este módulo

Todos bajo `Details` en la configuración ([`DetailsOptions`](../../../../src/Earshot.Core/Configuration/EarshotOptions.cs)).
`LiveConfig` aplica toda la sección `Details` **en caliente** (`current.Details = fresh.Details`), así que el
grabador recoge los cambios sin reiniciar (lo afirma `Rejects_an_unknown_model_and_applies_changes_live`).

| Clave | Por defecto | Efecto | Validación |
|---|---|---|---|
| `Details.Generate` | `false` | Escribe los detalles después de cada transcripción nueva (el grabador). | — |
| `Details.Provider` | `"local"` | `local`, `anthropic`, `openai` o `google`. `UsesApi` (no se serializa) = no es `local`. | Tiene que ser `local` o un proveedor conocido (sin distinguir mayúsculas). |
| `Details.Model` | `"qwen3.5-4b"` | Modelo local (nombre del catálogo). | Tiene que estar en `DetailsCatalog`. |
| `Details.UseGpu` | `true` | `--n-gpu-layers all` frente a `--device none --n-gpu-layers 0`. | — |
| `Details.AnthropicModel` | `"claude-opus-5-5"` | Modelo cuando el proveedor es Anthropic. | `ApiCatalog.IsModelId`. |
| `Details.OpenAIModel` | `"gpt-6.2-astra"` | … OpenAI. | ídem |
| `Details.GoogleModel` | `"gemini-3.8-flash"` | … Google. | ídem |
| `Details.FromSummary` | `true` | Lee el front matter de un agente; gana a los detalles generados. | — |
| `Details.ShowInList` | `true` | Muestra los detalles en la lista de la app (también condiciona la lectura del archivo local). | — |
| `Model.Directory` | carpeta de modelos | Dónde viven llama.cpp y los archivos GGUF. | (Módulo de configuración) |
| `Transcription.Vocabulary` | `[]` | Se envía en el prompt "only for spelling" (solo para la ortografía). | (Módulo de configuración) |
| `Transcription.Language` | | Idioma de reserva de las instrucciones cuando la transcripción no tiene ninguno. | |
| `Output.MeLabel`, `OthersLabel`, `SpeakerLabelTemplate` | | Se nombran en el prompt; se filtran de `people`. | |

**La clave de API no es un ajuste**: nunca aparece en `config.json` (`The_config_file_has_the_provider_and_models_but_never_a_key`).

---

## Pruebas

| Prueba (clase › método) | Qué demuestra |
|---|---|
| `MeetingDetailsTests › Reads_the_details_an_agent_wrote_at_the_top_of_a_summary` | Análisis del front matter: comillas, escapes, listas en flujo y en bloque, comentarios. |
| `MeetingDetailsTests › Cleans_values_drops_repeats_and_caps_lengths` | `Clean`: espacio en blanco, `#`, repeticiones sin distinguir acentos, límite con `…`. |
| `MeetingDetailsTests › The_agents_details_win_and_the_local_ones_fill_the_gaps` | La precedencia de `Load` en todas las combinaciones; un JSON roto se lee como null. |
| `MeetingDetailsTests › The_library_lists_and_searches_meetings_by_their_details` | La búsqueda encuentra una reunión por una etiqueta que la transcripción nunca dice. |
| `MeetingDetailsTests › Retention_deletes_the_details_with_their_transcript` | La retención borra `.details.json` junto con su transcripción. |
| `DetailsPromptTests › Compacts_the_transcript_joining_a_speakers_lines` | `Compact` sobre transcripciones Markdown y de texto. |
| `DetailsPromptTests › Splits_long_transcripts_at_line_breaks` | `Split`: 3 partes, nada de texto perdido, tamaños entre ¼ y ½. |
| `DetailsPromptTests › Reads_the_answer_without_generic_labels_people_not_said_or_people_as_tags` | Los filtros de `Parse` (tabla de arriba) y los errores por JSON no válido. |
| `DetailsPromptTests › Prompts_name_the_language_vocabulary_and_part` | Nombre del idioma, vocabulario, título, duración, "part 2 of 3". |
| `DetailsPromptTests › A_local_model_not_downloaded_points_to_the_ai_summaries_page` | La redacción de `Problem`. |
| `DetailsPromptTests › Combining_the_parts_keeps_a_title_or_summary_that_says_transcript` | Regresión del commit `23efe30`. |
| `DetailsPromptTests › A_transcript_is_prepared_once_for_the_local_model_and_the_providers` | Gana el idioma de la reunión; vacía → `(no speech was detected)`; no es una transcripción → error. |
| `DetailsSettingsTests › Defaults_…`, `Rejects_an_unknown_model_and_applies_changes_live` | Valores por defecto, validación, aplicación en caliente. |
| `DetailsSettingsTests › Every_download_is_pinned_and_llama_cpp_keeps_only_the_server` | Cada archivo tiene URL HTTPS, tamaño y SHA-256 de 64 caracteres hex; `Needed` conserva las entradas correctas del ZIP. |
| `LlamaServerTests › A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error` | Un `llama-server.exe` no ejecutable → `Win32Exception`, no un error de limpieza. |
| `LocalModelTests › Describes_a_meeting_with_the_real_model`, `Reads_a_meeting_too_long_for_the_context_in_parts` | llama.cpp + modelo **reales**, solo cuando `EARSHOT_TEST_LLM_DIR` apunta a una carpeta de modelos (`[LocalModelFact]` las omite en caso contrario). Comprueba que los nombres que solo están en el vocabulario no son personas, y el camino por partes con un contexto de 4.096. |
| `ApiDetailsTests › Writes_the_details_through_each_provider` (4 casos) | SDK reales contra un servidor falso local: ruta del endpoint, encabezado de autenticación, schema, beta de fallback solo para Opus, sin clave/rutas/temperatura en el cuerpo. |
| `ApiDetailsTests › Explains_a_refused_request_without_the_key` (401/404/429/503 × 3 proveedores) | `Explain` + `Redact`. |
| `ApiDetailsTests › A_declined_or_cut_answer_gives_no_details` | Los stop reasons `refusal` y `max_tokens`. |
| `ApiDetailsTests › Without_a_key_nothing_is_sent_and_the_meeting_is_not_described_by_the_local_model` | Sin clave → `Problem` y `Create` remiten a la página Resúmenes con IA. |
| `ApiDetailsTests › Tests_a_key_and_lists_the_text_models` | `TestAsync`, `ListModelsAsync` con el filtrado de `IsTextModel`. |
| `ApiDetailsTests › Listings_follow_the_pages_and_stop_past_500_models` | La paginación y el límite de 500. |
| `ApiDetailsTests › Environment_variables_cannot_send_the_key_elsewhere` | Se ignoran las variables de URL base y de clave. |
| `ApiDetailsTests › The_key_is_never_logged_or_saved_with_the_details` | Los logs y los archivos nunca contienen la clave; API fallida → sin detalles, sin fallback; un éxito guarda `source: openai`. |
| `ApiDetailsTests › Explains_googles_invalid_key_answer_in_one_line`, `Redacts_keys_from_messages`, `Only_the_providers_hosts_are_allowed`, `Recognizes_text_models_by_id` | Comprobaciones unitarias de los métodos auxiliares. |
| `ApiSettingsTests › The_vault_keeps_keys_…`, `The_vault_refuses_what_is_not_a_key`, `A_copy_with_its_own_home_has_its_own_vault`, `Removing_a_missing_key_…` | `ApiKeyVault` contra el Administrador de credenciales **real** con un prefijo de prueba único (`TestVault` borra las entradas en `Dispose`). |
| `ApiSettingsTests › Every_provider_has_a_default_model_…`, `The_options_keep_a_model_per_provider_…`, `The_config_file_has_the_provider_and_models_but_never_a_key`, `Details_remember_which_provider_wrote_them` | Coherencia del catálogo (coste por hora entre US$ 0.001 y 1), opciones, ninguna clave en la configuración, ida y vuelta de `source` y suplantación. |
| App `DetailsTests › AnAiProviderNeedsItsKeyWhichStaysInTheVaultOnly` | Todo el flujo de la página Resúmenes con IA: proveedor, validación de la clave, guardar + prueba automática, pista `…Q7rT`, lista de modelos, "Otro modelo", "Cargar mis modelos", quitar; la clave nunca llega a `config.json`. |
| App `DetailsTests › TheDetailsSwitchesAreSaved…`, `AMeetingSaysWhichProviderWroteItsDetails`, y las pruebas de la lista | Ajustes guardados, si está listo, "Detalles escritos por OpenAI (GPT) (gpt-6.2-astra)". |

El proveedor falso es [`FakeHttpServer`](../../../../tests/Earshot.Tests/Support/FakeHttpServer.cs), un
`HttpListener` en `http://localhost:<free port>/` que registra la ruta, los encabezados y el cuerpo JSON de cada
solicitud y responde en el formato propio de cada proveedor. Ver [Pruebas](../04-tests/01-tests.md) y
[Pruebas automatizadas](../08-concepts/automated-tests.md).

---

## Autoevaluación

1. ¿Por qué el camino local cuenta los tokens con el `/tokenize` de llama-server en lugar de estimar "4
   caracteres por token"?
   <details><summary>Respuesta</summary>Los conteos de tokens dependen del tokenizador del modelo (Qwen y Gemma
   difieren), y la ventana de contexto es un límite estricto: desbordarla hace fallar la solicitud. Contar con el
   propio tokenizador del modelo da el número exacto para el texto; solo quedan sin conocer los tokens extra de
   la chat template, que es lo que cubre el margen de 256 tokens.</details>

2. Un modelo local responde `"people": ["Bruna", "Eu", "Speaker 2", "Carlos Rebolledo"]` para una reunión en la
   que solo se dice "Carlos" y el vocabulario contiene "Bruna". ¿Qué se conserva, y qué código lo decide?
   <details><summary>Respuesta</summary>Solo "Carlos Rebolledo". `GenericLabels` descarta "Eu" (etiqueta Me) y
   "Speaker 2" (palabra de hablante + número); `Said` descarta "Bruna" (nunca se dijo) y conserva "Carlos
   Rebolledo" porque una de sus palabras de 3 letras o más, "carlos", aparece como palabra completa en la
   transcripción normalizada.</details>

3. Enumera cuatro cosas que hace `LlamaServer` para que nadie más pueda usar el servidor HTTP local.
   <details><summary>Respuesta</summary>Enlaza solo a `127.0.0.1` (ningún otro equipo puede conectarse); exige
   una clave aleatoria de 24 bytes creada para esta ejecución (`LLAMA_API_KEY`, pasada en el entorno, no en la
   línea de comandos); se ejecuta con `--offline`, `--no-webui` y `--no-slots`; y solo vive durante el lote,
   atado a Earshot por un job object para que muera con él.</details>

4. ¿Por qué `ApiDetails.AskAsync` lanza una nueva `InvalidOperationException` sin la excepción del SDK como
   `InnerException`?
   <details><summary>Respuesta</summary>El mensaje del SDK puede contener parte de la clave (los proveedores
   devuelven claves enmascaradas), y el log de Earshot escribe las inner exceptions. Solo se conserva la
   explicación de una línea, con la clave ocultada, que da `Explain`.</details>

5. Alguien fija `OPENAI_BASE_URL=https://evil.example/v1` en el entorno del usuario. Sigue lo que ocurre cuando
   Earshot envía una reunión a OpenAI.
   <details><summary>Respuesta</summary>Earshot construye el cliente de OpenAI con un
   `Endpoint = https://api.openai.com/v1` explícito y su propia clave, así que la variable no se usa. Incluso si
   un SDK construyera otra URL, el handler `Guard` ve todas las solicitudes y lanza `GuardException` para
   cualquier host fuera de los tres permitidos, cualquier esquema que no sea HTTPS o cualquier puerto que no sea
   el predeterminado. Lo cubre la prueba `Environment_variables_cannot_send_the_key_elsewhere`.</details>

6. Un agente escribió `subject` y `tags` en el front matter del resumen; el modelo local escribió los cuatro
   campos. ¿Qué muestra la app, y cuál es el `Source`?
   <details><summary>Respuesta</summary>El asunto y las etiquetas del agente, y las personas y el resumen
   locales (`Fill` toma los valores locales solo para los campos vacíos del agente). `Source` sigue siendo
   `"agent"`. Si `Details.FromSummary` está desactivado, solo se muestran los detalles locales.</details>

7. ¿Qué supone el "US$ 0.10 por hora" de Claude Opus 5.5?
   <details><summary>Respuesta</summary>15.000 tokens de entrada (transcripción e instrucciones de una reunión
   de una hora) a US$ 4 por millón y 2.000 tokens de salida (respuesta y razonamiento) a US$ 20 por millón:
   (60.000 + 40.000) / 1.000.000 = 0.10.</details>

8. ¿Por qué `details.lock` es un archivo abierto con `FileShare.None` y `DeleteOnClose`, y no un mutex?
   <details><summary>Respuesta</summary>El bloqueo tiene que mantenerse a través de `await`s, que pueden
   reanudarse en otros threads, mientras que un mutex pertenece al thread que lo tomó. Un handle de archivo
   pertenece al proceso, y Windows lo cierra si el proceso muere, así que un fallo nunca deja el bloqueo tomado;
   `DeleteOnClose` borra el archivo cuando se libera.</details>

9. La detección de tareas con el modelo local toma `details.lock` para la lectura final. ¿Por qué no también para las
   comprobaciones en vivo?
   <details><summary>Respuesta</summary>La lectura final ocurre justo cuando se escriben los detalles de la reunión,
   así que los dos modelos compartirían la tarjeta gráfica; tiene el turno solo hasta que su servidor se detiene. Las
   comprobaciones en vivo corren durante toda la reunión: tener el turno tanto tiempo haría esperar a los detalles de
   la reunión anterior, y a la cola de transcripción (que los espera) detrás de ellos.</details>
