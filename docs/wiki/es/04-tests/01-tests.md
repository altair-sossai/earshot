# Pruebas

[← Skill del agente](../03-modules/agent-skill.md) · [Inicio](../README.md) · Siguiente: [Compilar y publicar →](../05-operations/01-build-and-publish.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Desde cero:** [Pruebas automatizadas](../08-concepts/automated-tests.md) (unitarias, de integración, fakes,
> facts y theories de xUnit) y, para la parte de WPF, [Bucle de mensajes y STA](../08-concepts/message-loop-and-sta.md).

Carpetas: [`tests/Earshot.Tests`](../../../../tests/Earshot.Tests) y
[`tests/Earshot.App.Tests`](../../../../tests/Earshot.App.Tests)

```
tests/
├── Earshot.Tests/                       ← Core y línea de comandos: 475 [Fact]/[Theory] + 2 [LocalModelFact]
│   ├── Earshot.Tests.csproj             ← referencia Earshot.Core y Earshot.Cli (para que earshot.exe se compile junto a las pruebas)
│   ├── Support/
│   │   ├── AudioFactory.cs              ← audio sintético: tonos senoidales, "palabras", silencio, como archivos WAV de 16 kHz
│   │   ├── CliRunner.cs                 ← ejecuta el earshot.exe real en un EARSHOT_HOME privado y lee su salida como texto
│   │   ├── EngineHarness.cs             ← arranca un RecordingEngine para una prueba, espera sondeos y transcripciones, lo detiene
│   │   ├── FakeFileServer.cs            ← un archivo en localhost, servido como la descarga de un modelo: partes, cortes, pausas
│   │   ├── FakeHttpServer.cs            ← un HttpListener en localhost que registra las peticiones (proveedor de IA falso)
│   │   ├── Fakes.cs                     ← fuente de micrófono, grabador, transcriptores, diarizador, títulos de ventana y reloj falsos
│   │   ├── TempDirectory.cs             ← una carpeta temporal única, borrada al final (compartida con las pruebas de la app)
│   │   ├── TestSessions.cs              ← TestOptions (ajustes en una carpeta temporal) y sesiones grabadas en silencio
│   │   ├── TestSetup.cs                 ← inicializador de módulo: los logs van a %TEMP%\earshot-tests\logs
│   │   └── TestVault.cs                 ← un almacén del Administrador de credenciales con un prefijo aleatorio, vaciado al final
│   ├── Audio/ Cli/ Configuration/ Details/ Detection/ Diagnostics/ Diarization/
│   ├── Output/ Pipeline/ Platform/ Retention/ Screenshots/ TaskDetection/ Transcription/ Updates/
│   └── DurationsTests.cs
└── Earshot.App.Tests/                   ← la app WPF: 92 [Fact]/[Theory]
    ├── Earshot.App.Tests.csproj         ← UseWPF, referencia Earshot.Core y Earshot.App, enlaza TempDirectory.cs
    ├── Support/
    │   ├── Fakes.cs                     ← StoppedEngine, StartingEngine, RecordingCli (nunca arranca un grabador de verdad), NoDialogs (todos los diálogos dicen "no")
    │   └── WpfApp.cs                    ← una única Application de WPF en un thread STA propio, con los estilos reales de la app
    ├── TestSetup.cs                     ← inicializador de módulo: los logs van a %TEMP%\earshot-app-tests\logs
    └── *Tests.cs                        ← conexión de los agentes, detalles, modelos, cliente del motor, ejecutables, ventana frontal, localización,
                                           ajustes, configuración inicial, estado, tareas, tema, vistas
```

| Fuera de las carpetas de pruebas | Papel en las pruebas |
|---|---|
| [`Directory.Packages.props`](../../../../Directory.Packages.props) | Paquetes de pruebas: `xunit` 2.9.3, `xunit.runner.visualstudio` 4.0.1, `Microsoft.NET.Test.Sdk` 18.12.0, `coverlet.collector` 10.1.1, `Spectre.Console.Testing` 0.57.2 |
| [`.github/workflows/ci.yml`](../../../../.github/workflows/ci.yml) | Ejecuta `dotnet test Earshot.slnx -c Release` en cada push y pull request ([CI y release](../05-operations/02-ci-and-release.md)) |
| [`.github/workflows/release.yml`](../../../../.github/workflows/release.yml) | Vuelve a ejecutar las pruebas antes de publicar una release |
| [`CONTRIBUTING.md`](../../../../CONTRIBUTING.md) | La regla: "Tests must not need a microphone, a GPU, the network or real meetings" (las pruebas no deben necesitar micrófono, GPU, red ni reuniones reales) |
| [`config.example.json`](../../../../config.example.json), [`skills/analyze-meeting/SKILL.md`](../../../../skills/analyze-meeting/SKILL.md) | Archivos del repositorio que las pruebas leen y comparan con el código |

---

## Para qué sirve

Earshot es un programa difícil de probar de la forma obvia. Sus entradas reales son un **micrófono**, una
**aplicación de reuniones que lo está usando**, la **tarjeta de sonido**, una **GPU** ejecutando Whisper,
**internet** (modelos, actualizaciones, proveedores de IA) y las **reuniones de una persona real**, que son
privadas. Nada de eso puede estar en una prueba que se ejecuta en un runner de GitHub en pocos minutos, ni en el
portátil de alguien que contribuye mientras su propio Earshot está grabando.

Así que el conjunto de pruebas sigue cuatro reglas:

1. **Sin micrófono, GPU, red ni reuniones reales.** El audio es sintético (tonos senoidales en archivos WAV),
   Whisper se sustituye por fakes con guion, el micrófono por una lista que define la prueba, los proveedores de IA
   por un servidor HTTP local, GitHub por `HttpMessageHandler`s falsos.
2. **No tocar nunca el Earshot real del usuario.** Toda prueba que llega a algo compartido en la máquina usa su
   propio nombre para ello: una carpeta temporal como `EARSHOT_HOME`, sus propios nombres de objetos de kernel, su
   propio prefijo en el Administrador de credenciales, su propio nombre de entrada de inicio con Windows, su propia
   carpeta de logs.
3. **Probar lo real donde sale barato.** Las pruebas de la línea de comandos ejecutan el `earshot.exe` real; las
   pruebas de la API pasan por los SDKs reales de los proveedores; las pruebas de WPF construyen cada página real
   con los estilos reales.
4. **Esperar condiciones, nunca tiempo.** Las pruebas del motor esperan hasta que el motor haya *sondeado* N veces,
   o hasta que aparezca una transcripción, nunca `Task.Delay(2000)`. Commit `7ab7612` (05/12/2026): "engine tests
   wait for polls instead of fixed delays".

```mermaid
flowchart LR
    subgraph Real["Lo que usa Earshot en producción"]
        M[Micrófono / WASAPI]
        R[Uso del micrófono en el registro]
        W[Whisper en la GPU]
        S[Diarizador sherpa-onnx]
        H[api.anthropic.com ...]
        G[GitHub Releases]
        V[Administrador de credenciales: Earshot/...]
        LM[Modelo de lenguaje que encuentra tareas]
        SH[Shell: enlaces codex:// claude://]
    end
    subgraph Test["Lo que usan las pruebas en su lugar"]
        FR[FakeRecorder: escribe 1 s de silencio]
        FM[FakeMicSource: Active = la lista de la prueba]
        ST[ScriptedTranscriber / LiveFakeTranscriber]
        SD[StubDiarizer]
        FH[FakeHttpServer en localhost]
        RH[StubHandler / RoutingHandler]
        TV[TestVault: EarshotTests.random/...]
        FMOD[FakeModel: respuestas JSON guionizadas]
        OL[OpenLink / CopyText: listas]
    end
    M -.-> FR
    R -.-> FM
    W -.-> ST
    S -.-> SD
    H -.-> FH
    G -.-> RH
    V -.-> TV
    LM -.-> FMOD
    SH -.-> OL
```

Esto funciona porque el código de producción se escribió con **costuras** (seams): `RecordingEngine` recibe un
`IMicUsageSource`, un `Func<IAudioRecorder>` y un `Func<ITranscriber>`; `UpdateService` recibe un `HttpClient`;
`ApiDetails` recibe una `ApiConnection` (un almacén y la URL de un servidor de pruebas); `FrontWindow.Name` y
`DashboardWindow.Name` se pueden cambiar; `RecordingEngine.Companion` acepta cualquier `IMeetingCompanion`;
`TaskDetector` recibe la factoría del modelo (`ITaskModel`), la comprobación de "por qué no puede ejecutarse" y un
`TimeProvider`; el `TasksViewModel` de la app recibe `OpenLink`, `CopyText` e `IsInstalled`, así que ninguna prueba
abre una app real ni toca el portapapeles. Consulta la página de cada módulo para ver las interfaces.

---

## Los dos proyectos de pruebas

### `Earshot.Tests`

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\..\src\Earshot.Core\Earshot.Core.csproj" />
  <ProjectReference Include="..\..\src\Earshot.Cli\Earshot.Cli.csproj" />
</ItemGroup>
<ItemGroup>
  <PackageReference Include="coverlet.collector" />
  <PackageReference Include="Microsoft.NET.Test.Sdk" />
  <PackageReference Include="Spectre.Console.Testing" />
  <PackageReference Include="xunit" />
  <PackageReference Include="xunit.runner.visualstudio" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
</ItemGroup>
```

- Referencia **`Earshot.Cli`**, un proyecto ejecutable. Eso da a las pruebas acceso a las clases `internal` de la
  CLI (`InternalsVisibleTo Earshot.Tests` en el proyecto de la CLI) **y** copia `earshot.exe` en la salida de las
  pruebas, donde `CliRunner` lo inicia como un proceso real.
- `Spectre.Console.Testing` proporciona `TestConsole`, una terminal falsa que registra la salida y acepta teclas
  con guion (la usa `ConfigWizardTests`).
- `coverlet.collector` permite que `dotnet test --collect:"XPlat Code Coverage"` genere un informe de cobertura.
  La cobertura no se exige en CI.
- `<Using Include="Xunit" />`: un using global, para que los archivos de pruebas no repitan `using Xunit;`.
- Hereda todo de [`Directory.Build.props`](../../../../Directory.Build.props): `net11.0-windows`, `win-x64`,
  nullable, **advertencias como errores** (una prueba con una advertencia hace fallar el build).

### `Earshot.App.Tests`

```xml
<PropertyGroup>
  <IsPackable>false</IsPackable>
  <UseWPF>true</UseWPF>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\..\src\Earshot.Core\Earshot.Core.csproj" />
  <ProjectReference Include="..\..\src\Earshot.App\Earshot.App.csproj" />
</ItemGroup>
<!-- ... same test packages, minus Spectre.Console.Testing ... -->
<ItemGroup>
  <!-- The temporary folder class of the core tests, shared rather than copied. -->
  <Compile Include="..\Earshot.Tests\Support\TempDirectory.cs" Link="Support\TempDirectory.cs" />
</ItemGroup>
<ItemGroup>
  <Using Include="Xunit" />
  <Using Include="System.IO" />
</ItemGroup>
```

- `UseWPF` porque las pruebas crean ventanas, pinceles y automation peers de WPF.
- `System.IO` se vuelve a añadir como using global (el SDK de WPF lo quita; consulta
  [Publicación en .NET](../02-fundamentals/06-dotnet-publishing.md#8-la-app-earshotappcsproj)).
- `TempDirectory.cs` se **compila desde la carpeta del otro proyecto** (`Link`), así que la clase existe una sola
  vez.

---

## El código de soporte

### `TempDirectory`

```csharp
public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "earshot-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
```

Toda prueba que escribe archivos hace `using var temp = new TempDirectory();`. Un GUID nuevo por prueba significa
que las pruebas pueden ejecutarse en paralelo sin compartir carpetas. Los errores al borrar se tragan: un archivo
que todavía tiene abierto un thread en segundo plano no debe convertir una prueba que pasa en un fallo (la carpeta
se queda en `%TEMP%\earshot-tests`).

### `TestSetup` (uno por proyecto): mantener los logs fuera de la carpeta del usuario

```csharp
internal static class TestSetup
{
    /// <summary>Keeps test runs out of the real user's log folder.</summary>
    [ModuleInitializer]
    internal static void Initialize() =>
        Log.Configure(Path.Combine(Path.GetTempPath(), "earshot-tests", "logs"));
}
```

`[ModuleInitializer]` hace que el runtime llame a este método **una vez, antes de que se ejecute cualquier otro
código del ensamblado de pruebas**. Sin él, cada `Log.Info` del código bajo prueba se añadiría a
`%LOCALAPPDATA%\Earshot\logs\earshot-<date>.log`, el log del usuario real. Las pruebas de la app tienen su propia
copia (`earshot-app-tests\logs`), añadida por el commit `e900061` porque las pruebas del almacén de claves estaban
escribiendo "Saved the ... API key" en el log real.

### `AudioFactory`: solo audio sintético

| Método | Qué produce |
|---|---|
| `Sine(sampleRate, duration, amplitude = 0.5, frequency = 440)` | Una onda senoidal `float[]` |
| `ToFloatStereoBytes(mono)` | Las mismas muestras como bytes estéreo float de 32 bits entrelazados (lo que entrega WASAPI), para probar la conversión |
| `WriteSpeechLikeWav(path, leadingSilence, tone, trailingSilence)` | Un WAV de 16 kHz mono de 16 bits: silencio, un tono, silencio (para los detectores de habla) |
| `WriteWordsWav(path, duration, from, to, amplitude = 0.1)` | Silencio salvo entre `from` y `to`: "palabras" de 0.35 s a 220 Hz cada 0.5 s, como habla con pausas |
| `WriteSilentWav(path, duration)` | Silencio puro |

El comentario de la clase lo dice todo: "Synthetic audio only: tests never use real recordings." (Solo audio
sintético: las pruebas nunca usan grabaciones reales.)

### `Fakes.cs`: las interfaces de producción, con guion

| Fake | Reemplaza | Comportamiento |
|---|---|---|
| `FakeMicSource : IMicUsageSource` | Detección por el registro / las sesiones de audio | `Active` es la lista de aplicaciones "que usan el micrófono", definida por la prueba. Cuenta los `Polls` (cada llamada a `GetActive`), que usa `EngineHarness.WaitForPolls` |
| `FakeRecorder : IAudioRecorder` | `DualTrackRecorder` (WASAPI) | `Start` devuelve dos pistas, `me.wav` y `others.wav`; `Stop` escribe un segundo de silencio en cada una. `fail: true` lanza "no microphone"; `elapsed:` simula una grabación que ya está en marcha. Registra los dispositivos con los que se arrancó (`LastMicDeviceId`, `LastOutputDeviceId`) y las llamadas a `SwitchMicrophone` / `SwitchOutput` (`Switches`, `OutputSwitches`) |
| `ScriptedTranscriber : ITranscriber` | `WhisperTranscriber` | Responde a cada pista según un guion `(fileName, speaker) → segments`. Informa de un progreso del 50 % y luego del 100 %; puede esperar a una task `Gate` para que una prueba mantenga una transcripción "en curso". `Meeting()` da a "Me" una línea en 1 s y a "Others" una en 2 s |
| `LiveFakeTranscriber : ITranscriber` | `WhisperTranscriber` durante la transcripción en vivo | Escribe cada pasada en vivo, la pasada final y el dispose en una lista de eventos compartida, marcados con un número de instancia, para que una prueba pueda comprobar el orden |
| `StubDiarizer : ISpeakerDiarizer` | La diarización de sherpa-onnx | Devuelve los mismos turnos para cada pista (o lanza "model broken") y anota cada pista que recibió |
| `FakeTitles : IMeetingTitleSource` | La lectura de títulos de ventana | Devuelve `Titles`, definidos por la prueba |
| `JumpingTime : TimeProvider` | El reloj del sistema | El reloj real más `Offset`: simula un portátil que se suspendió o una pausa que se agotó |

`TestApps` (en `EngineHarness.cs`) construye los valores `MicUsage` que produciría el detector para Teams, Zoom y
Chrome a partir de claves de registro realistas (`MSTeams_8wekyb3d8bbwe`, `C:#x#zoom.exe`...).

### `EngineHarness`: un motor de grabación por prueba

Las pruebas del pipeline manejan un [`RecordingEngine`](../03-modules/core-pipeline.md) real rodeado de fakes. Antes
del commit `e459852`, cada una de las 23 pruebas arrancaba, esperaba y detenía el motor a mano; ahora lo hace el
harness:

```csharp
internal sealed class EngineHarness : IAsyncDisposable
{
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));
    private readonly Channel<string> _transcripts = Channel.CreateUnbounded<string>();
    private readonly ConcurrentQueue<string> _written = new();
    private readonly Task _run;
    private bool _stopped;

    private EngineHarness(RecordingEngine engine, FakeMicSource mic)
    {
        Engine = engine;
        Mic = mic;
        engine.TranscriptWritten += path =>
        {
            _written.Enqueue(path);
            _transcripts.Writer.TryWrite(path);
        };
        _run = engine.RunAsync(_cts.Token);
    }
    // ...
}
```

Línea a línea:

- `new CancellationTokenSource(TimeSpan.FromSeconds(30))`: **cada prueba del motor tiene un presupuesto de 30
  segundos**. Si el motor se cuelga, el token se cancela, `RunAsync` termina y `WaitUntil` convierte la cancelación
  en una `TimeoutException` que nombra la condición que nunca se cumplió.
- El evento `TranscriptWritten` alimenta un `Channel<string>`, para que `NextTranscriptAsync()` pueda hacer `await`
  de la siguiente transcripción en lugar de sondear la carpeta.
- `RunAsync` arranca en el constructor: el motor funciona por su cuenta mientras la prueba actúa.

Los ayudantes:

```csharp
public static async Task WaitUntil(
    Func<bool> condition, CancellationToken cancellationToken, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    try
    {
        while (!condition())
        {
            await Task.Delay(50, cancellationToken);
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw new TimeoutException($"Gave up waiting for: {expression}");
    }
}
```

`[CallerArgumentExpression]` hace que el compilador pase el **texto fuente** de la lambda (por ejemplo
`"Engine.Status.State == EngineState.Recording"`), así que un mensaje de timeout dice exactamente qué nunca llegó a
ser cierto.

```csharp
public Task WaitForPolls(int count)
{
    var target = Mic.Polls + count + 1;
    return WaitUntil(() => Mic.Polls >= target, $"{count} poll(s) of the engine");
}
```

Por qué `+ 1`: el motor lee el micrófono **al principio** de cada sondeo y luego actúa según lo que leyó. Ver
empezar el sondeo N+1 demuestra que el sondeo N terminó de actuar. Esperar `count + 1` lecturas significa, por
tanto, "el motor ha completado `count` sondeos enteros a partir de ahora". Así es como una prueba afirma que algo
*no* ocurrió ("no empezó ninguna grabación") sin dormir.

| Ayudante | Hace |
|---|---|
| `Options(temp, mode, minSession)` | Ajustes en la carpeta temporal, un sondeo de 1 segundo, sin periodo de gracia, fragmentos de 1 minuto, nombres de archivo `{app}-{time:HHmmss}` |
| `StartMeeting(app)` | Pone `Mic.Active = [app]` y espera hasta que el estado del motor sea `Recording` |
| `EndMeeting()` | Vacía `Mic.Active` |
| `NextTranscriptAsync()` | Espera el siguiente `TranscriptWritten` |
| `StopAsync()` | Cancela, espera a `RunAsync` y **vuelve a lanzar** lo que haya lanzado |
| `DisposeAsync()` | Si la prueba falló antes de detenerlo: detiene el motor y se traga su error, para que el fallo que se informe sea el de la propia prueba |

### `CliRunner`: la línea de comandos real en un sandbox

```csharp
public CliResult Run(params string[] args)
{
    var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "earshot.exe"))
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        RedirectStandardInput = true,
        StandardOutputEncoding = System.Text.Encoding.UTF8, // what the command line writes, not the console code page
        StandardErrorEncoding = System.Text.Encoding.UTF8,
        UseShellExecute = false,
        CreateNoWindow = true,
    };
    foreach (var arg in args)
    {
        start.ArgumentList.Add(arg);
    }

    start.Environment[EarshotPaths.HomeVariable] = Home;
    start.Environment.Remove(EarshotPaths.ConfigVariable);
    start.Environment["EARSHOT_STARTUP_NAME"] = StartupName;
    start.Environment["EARSHOT_LANG"] = "en";
    start.Environment["NO_COLOR"] = "1";
    start.Environment["COLUMNS"] = "240";

    using var process = Process.Start(start)!;
    process.StandardInput.Close();
    // ... read both streams, wait at most 2 minutes, kill the tree on timeout ...
    // Spectre writes bold as ANSI codes where it detects a CI (NO_COLOR only turns colors off): the tests read text.
    return new CliResult(process.ExitCode, Regex.Replace(output.Result + error.Result, @"\u001b\[[0-9;]*[A-Za-z]", ""));
}
```

Qué garantiza cada variable de entorno:

| Variable | Efecto |
|---|---|
| `EARSHOT_HOME = <temp>` | Los ajustes, las grabaciones, las transcripciones, los logs, el archivo de estado **y** los nombres de los objetos de kernel y el prefijo del almacén de claves se derivan todos de esta carpeta ([`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)), así que la copia de prueba nunca ve el Earshot instalado, su lock ni su `earshot stop` |
| `EARSHOT_CONFIG` eliminada | El `EARSHOT_CONFIG` propio de un desarrollador no puede colarse en la prueba |
| `EARSHOT_STARTUP_NAME = EarshotTests.<guid>` | El valor del registro de inicio con Windows recibe un nombre único ([`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs)) |
| `EARSHOT_LANG = en` | Idioma fijo para los textos |
| `NO_COLOR = 1`, `COLUMNS = 240` | Sin colores, tablas anchas: una salida en la que las pruebas pueden buscar |

Hay dos correcciones registradas en el historial: el commit `7a1f5b2` (leer la salida como UTF-8, leer una celda
de tabla a través de líneas partidas) y el commit `f4e2434` (quitar los códigos ANSI, porque Spectre escribe la
negrita como códigos de escape cuando detecta una CI: "This is what broke the models list test on GitHub Actions;
reproduced locally with `GITHUB_ACTIONS=true`").

`Configure(edit)` escribe un `config.json` partiendo de los valores por defecto, con las carpetas dentro del sandbox
y `Updates.AutoCheck = false` (sin red).

### `FakeHttpServer`: un proveedor de IA falso en localhost

Un `HttpListener` en `http://localhost:<free port>/` que registra cada petición (ruta, encabezados, cuerpo JSON) y
responde con lo que devuelva la función de la prueba. El constructor lo intenta hasta 10 veces: busca un puerto
libre con un `TcpListener` en el puerto 0, lo cierra y luego arranca un `HttpListener` allí; si otro proceso tomó el
puerto entretanto, crea un listener **nuevo** y vuelve a intentarlo (commit `1cfdddf`: reutilizar un listener que
había fallado lanzaba `ObjectDisposedException` "and failed the release run"). Con `EARSHOT_TEST_DUMP` definida,
añade cada petición a ese archivo, para inspeccionar lo que un SDK envía de verdad.

Cómo le llega una petición: `ApiDetails` recibe una `ApiConnection(vault, testServer)`. Su handler `Guard` sigue
comprobando que el SDK se dirigió a un host de proveedor por HTTPS, y solo entonces reescribe la URI hacia el
servidor falso. Así que una prueba demuestra a la vez "la petición fue a `api.anthropic.com`" y "esto es lo que
contenía". Consulta [Detalles de la reunión](../03-modules/core-details.md).

`FakeFileServer` (en su propio archivo, con la misma forma de encontrar un puerto) sirve un archivo como lo hace Hugging
Face, por partes (ranges). Puede cortar la conexión a la mitad, retener la respuesta o ignorar las partes, así que
`ModelDownloaderTests` cubre una descarga reanudada, una compartida y una que vuelve a empezar, sin usar la red.

### `TestVault`

```csharp
internal sealed class TestVault : IDisposable
{
    public ApiKeyVault Vault { get; } = new("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);

    public void Dispose()
    {
        foreach (var provider in ApiCatalog.Providers)
        {
            Vault.Remove(provider.Id);
        }
    }
}
```

Estas pruebas usan el **Administrador de credenciales de Windows real** (para demostrar que las claves de verdad van
allí), bajo un prefijo aleatorio (`EarshotTests.1a2b3c4d5e6f/anthropic`, *ilustrativo*), y eliminan sus entradas al
final.

### `TestOptions` y `TestSessions`

`TestOptions.In(temp)` devuelve los ajustes por defecto con `AudioDir = temp\audio` y `TranscriptsDir =
temp\transcripts`. `TestSessions.Create(store, app, startedAt, length, tracks...)` crea una sesión guardada con un
segundo de silencio por pista, para las pruebas de retención, reintento y estado.

### Pruebas de la app: `StoppedEngine` y `NoDialogs`

```csharp
/// <summary>An engine that is not running and never starts: nothing reaches a real Earshot.</summary>
internal sealed class StoppedEngine : EngineClient
{
    public override string? CliPath => null;
    public override bool IsRunning => false;
    public override bool Start() => false;
}

/// <summary>Dialogs a test never sees: every question is answered "no", every picker cancelled.</summary>
internal sealed class NoDialogs : IDialogs { /* ... */ }
```

Los view-models de la app hablan con el grabador a través de `EngineClient` y con el usuario a través de
`IDialogs`. Estos dos hacen que sea seguro construir cualquier página en una prueba: no se inicia ningún proceso,
ninguna ventana modal bloquea la ejecución. `StartingEngine` (dice que arrancó) y `RecordingCli` (anota los comandos que
le pidieron y responde lo que diga la prueba) sirven a la primera ejecución y a los botones *Conectar*.

### `WpfApp`: WPF en un thread STA

WPF tiene dos requisitos estrictos: sus objetos deben crearse y usarse en un **thread STA** (single-threaded
apartment, un modelo de threads de COM), y ese thread debe ejecutar un **dispatcher** (el bucle de mensajes de WPF).
xUnit ejecuta las pruebas en threads del thread pool, que son MTA y no tienen dispatcher. Y un proceso solo puede
tener **una** `System.Windows.Application`. `WpfApp` resuelve las tres cosas:

```csharp
public WpfApp()
{
    using var ready = new ManualResetEventSlim();
    _thread = new Thread(() =>
    {
        try
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
            _application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var dictionary in Dictionaries)
            {
                _application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(dictionary) });
            }
        }
        catch (Exception ex)
        {
            _startError = ex;
        }
        finally
        {
            ready.Set();
        }

        Dispatcher.Run();
    })
    {
        IsBackground = true,
        Name = "WPF views tests",
    };
    _thread.SetApartmentState(ApartmentState.STA);
    _thread.Start();
    ready.Wait();
}
```

1. Un thread dedicado, configurado como **STA** antes de arrancar (`SetApartmentState` solo funciona antes de
   `Start`).
2. En ese thread: obtener su dispatcher, instalar un `DispatcherSynchronizationContext` (para que un `await` dentro
   de una prueba continúe en el thread de la interfaz), crear la única `Application` con `OnExplicitShutdown` (cerrar
   una ventana de prueba no debe terminar la aplicación).
3. Fusionar los diccionarios de recursos **reales** de la app: `Themes/Dark.xaml` de Earshot, los controles, las
   fuentes y el tema `Dark.Blue` de MahApps, y `Themes/Styles.xaml` de Earshot, mediante URI `pack://`.
4. Activar `ready` y luego `Dispatcher.Run()`: el thread bombea mensajes desde ese momento hasta el cierre.
5. Cualquier error de arranque se guarda y el primer `Run` lo vuelve a lanzar.

```csharp
public void Run(Action<Application> action)
{
    Exception? error = _startError;
    if (error is null)
    {
        _dispatcher!.Invoke(() =>
        {
            try { action(_application!); }
            catch (Exception ex) { error = ex; }
        });
    }

    if (error is not null)
    {
        throw new Xunit.Sdk.XunitException(Describe(error));
    }
}
```

`Dispatcher.Invoke` ejecuta el cuerpo de la prueba **en el thread de la interfaz** y bloquea el thread de xUnit
hasta que termina. La excepción se captura allí y se vuelve a lanzar en el thread de xUnit, con `Describe` añadiendo
el número de línea y el archivo XAML de cualquier `XamlParseException` de la cadena. `Dispose` llama a
`InvokeShutdown` y espera al thread (join).

`ViewsTests` lo recibe como **class fixture** (`IClassFixture<WpfApp>`): xUnit crea un único `WpfApp` para toda la
clase y se lo pasa al constructor (`ViewsTests(WpfApp app)`), así que todas las pruebas de vistas comparten la única
`Application`, una a una.

> ⚠️ **Cuidado.** Solo `ViewsTests` usa `WpfApp`. Las demás pruebas de la app (ajustes, detalles, tema...) prueban
> view-models y servicios, que no necesitan el thread de la interfaz. Si añades una prueba que crea una `Window` o un
> control, ponla en `ViewsTests` o dale el fixture; crear objetos de WPF en un thread de xUnit lanza
> "The calling thread must be STA".

---

## Paralelismo y colecciones

xUnit 2 ejecuta **las clases de prueba en paralelo** (cada clase es su propia *colección*) y las pruebas de una
misma clase una detrás de otra. Las pruebas que comparten estado global deben ir en la misma colección, o en una que
se ejecute sola:

| Colección | Clases | Por qué |
|---|---|---|
| `"Static console"` (`StaticConsoleCollection`, `DisableParallelization = true`) | `ConfigWizardTests` | Reemplazan `AnsiConsole.Console`, en el que escriben todos los comandos; deben ejecutarse solas, sin nada más en paralelo |
| `"Language"` | `LocalizationTests`, `StateTests`, `SetupDownloadTests`, `AgentLinkTests`, `DetailsTests`, `DownloadableModelTests`, `ViewsTests` | Cambian o dependen del idioma actual de la app (`Loc`), un estático: no deben ejecutarse a la vez |
| `nameof(FrontWindowTests)` | `FrontWindowTests` | Cambia el estático `FrontWindow.Name`; cada prueba usa su propio nombre `Local\Earshot.Test.<guid>` |
| class fixture `WpfApp` | `ViewsTests` | Una sola `Application` de WPF por proceso |

---

## Catálogo de clases de prueba

Los recuentos son atributos `[Fact]`/`[Theory]` por clase (una `[Theory]` con varias filas `[InlineData]` cuenta una
vez aquí, pero se ejecuta una vez por fila). Total: **567** (475 en `Earshot.Tests`, 92 en `Earshot.App.Tests`), más
2 `[LocalModelFact]` que se saltan salvo que se configuren.

### Audio ([módulo](../03-modules/core-audio.md))

| Clase (archivo) | Pruebas | Qué demuestra |
|---|---|---|
| `SampleConverterTests` (`Audio/AudioTests.cs`) | 3 | El estéreo float se mezcla a mono; PCM16 y PCM24 se convierten; se reconoce el float `WAVE_FORMAT_EXTENSIBLE` |
| `TrackWriterTests` (`Audio/AudioTests.cs`) | 3 | 48 kHz estéreo se convierte en 16 kHz mono; los huecos se rellenan con silencio para seguir alineados con el reloj; se acepta un nuevo formato de entrada a mitad de pista |
| `WavFileTests` (`Audio/AudioTests.cs`) | 11 | Truncar conserva el principio; se repara un encabezado que un fallo dejó sin terminar (saltando otros chunks y su relleno, contando solo muestras enteras); los archivos ilegibles se dejan tal cual; leer por tiempo limita y redondea hacia abajo a muestras enteras; las pistas de Whisper deben ser de 16 kHz; cualquier WAV se convierte a 16 kHz mono; se escribe un clip de una grabación |
| `RestartBudgetTests` (`Audio/RestartBudgetTests.cs`) | 3 | Se abandona una captura que se cae una y otra vez enseguida; una reunión larga sobrevive a caídas muy separadas; un reinicio fallido cuenta como uno seguido (commit `6809ce5`) |
| `AudioDevicesTests` (`Audio/AudioDevicesTests.cs`) | 1 (theory ×2) | Con dispositivos **reales**: un dispositivo encontrado sigue siendo utilizable después de la búsqueda (su enumerador se libera, commit `0ef35d3`). Vuelve enseguida donde no hay dispositivos (CI) |

### Detección ([módulo](../03-modules/core-detection.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `MicUsageTests` (`Detection/DetectionTests.cs`) | 3 | Nombres legibles a partir de las claves del registro (apps empaquetadas y rutas `C:#...#exe`); en uso solo cuando se inició y no se detuvo |
| `MicUsageSourceTests` | 10 | La fuente compuesta fusiona sin duplicados; un proceso en ejecución se describe por su ejecutable; los PID desconocidos se saltan; búsqueda del proceso padre; se reconocen los hosts genéricos de WebView; un proceso hijo lleva de vuelta a su padre; resolución de rutas con acceso limitado; la enumeración de sesiones de audio no lanza excepciones (sistema real); las salidas se asignan a la app que captura por su ejecutable (cuenta otro proceso de la misma app), y aquellas en las que suena |
| `MicActivityTrackerTests` | 24 | La sesión empieza y termina después del periodo de gracia; las caídas cortas no la dividen; las apps ignoradas y el propio Earshot nunca la disparan; `OnlyApps`; sigue el dispositivo y la salida de la app que la disparó (la salida se recuerda y se mantiene durante un tono de llamada en dos salidas y un momento sin sonar en ninguna; sonando en dos salidas se elige la que tiene sonido; un sonido corto en otra salida no la mueve, `OutputSettle` de sonido solo ahí sí; dejar la salida grabada la mueve de inmediato); retardo de inicio; `steam` no oculta `MSTeams`; los patrones coinciden al principio de una palabra; cambiar de reunión inicia una sesión nueva |
| `MeetingTitleTests` | 5 | Nombres de reuniones leídos de los títulos de las ventanas de Teams, Meet (Chrome/Edge) y Zoom (y se rechazan las ventanas genéricas); slugs seguros; los títulos largos se cortan en una palabra; gana el nombre más visto; las ventanas pertenecen a la app por su ejecutable |

### Configuración ([módulo](../03-modules/core-configuration.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `ConfigPathTests` (`Configuration/ConfigurationTests.cs`) | 4 | `config set` analiza cada tipo, vacía los strings opcionales, rechaza claves desconocidas y valores incorrectos; `config list` expone todas las secciones |
| `ConfigValidatorTests` | 7 | Los valores por defecto son válidos; las actualizaciones se buscan pero no se instalan por defecto; los detalles usan por defecto el modelo local y cada proveedor empieza con su mejor modelo; se rechazan idiomas, runtimes, tokens de plantilla y repositorio incorrectos; los problemas se listan en el orden de los ajustes; cada rango numérico se comprueba en sus dos extremos |
| `ConfigStoreTests` | 3 | Archivo ausente → valores por defecto; ida y vuelta con comentarios; un JSON no válido da un error legible |
| `FileNameTemplateTests` | 5 | Plantilla por defecto; tokens sin formato; se sanean los caracteres no válidos y `..`; un token desconocido lanza una excepción; `MakeUnique` añade un contador |
| `KernelObjectNameTests` | 2 | La copia instalada conserva `Local\Earshot.Run`; cada `EARSHOT_HOME` recibe sus propios nombres |
| `TitleTemplateTests` | 2 | `{title}` añade el nombre de la reunión o desaparece; la antigua plantilla por defecto sigue a la nueva |
| `LiveConfigTests` (`Configuration/LiveConfigTests.cs`) | 5 | Qué ajustes cambiaron; cuáles necesitan reiniciar; las secciones en vivo se intercambian mientras los valores que solo se aplican al reiniciar conservan su valor en uso |
| `ConfigReloaderTests` | 3 | Un cambio válido se aplica una vez; un archivo no válido conserva la configuración actual; un cambio que necesita reiniciar se informa una vez |
| `OutputFoldersTests` | 2 | Las carpetas expanden `%VARIABLES%`; las carpetas expandidas no son ajustes |
| `ConfigExampleTests` | 2 | `config.example.json` es válido, **lista todas las claves**, y sus valores son iguales a los valores por defecto del código (la regla de CONTRIBUTING, aplicada) |

### Transcripción ([módulo](../03-modules/core-transcription.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `SpeechRegionsTests` (`Transcription/TranscriptionTests.cs`) | 5 | Los rangos cercanos se fusionan, los lejanos se quedan separados; se respeta la longitud máxima y los rangos largos se dividen; los rangos vacíos se ignoran; el relleno se limita al audio |
| `EnergySpeechDetectorTests` | 2 | El silencio no tiene habla; una región con volumen alto se encuentra en su desplazamiento |
| `HallucinationFilterTests` | 3 | Se descartan las alucinaciones conocidas de Whisper, se conserva el habla real, normalización de tildes/mayúsculas/puntuación |
| `TranscriptMergerTests` | 2 | Las pistas se intercalan por tiempo, los segmentos consecutivos de un hablante se unen; los segmentos en blanco se descartan |
| `EchoFilterTests` | 3 | Se descarta un segmento de "Me" que repite a "Others" al mismo tiempo; se conserva un texto parecido en otro momento o un habla distinta solapada |
| `ModelCatalogTests` | 3 | Modelos encontrados por nombre o por nombre de archivo; la ruta explícita gana; las URL de descarga apuntan al repositorio oficial |
| `ModelDownloaderTests` | 8 | Una descarga cortada continúa donde se quedó, comprobada entera cuando se conoce su hash; vuelve a empezar cuando el servidor no continúa o cuando el archivo del disco es demasiado grande; una segunda descarga del mismo archivo espera a la primera, y toma el relevo si esa se rinde; un error del servidor no se guarda como si fuera el modelo |
| `ModelRecommendationTests` | 1 | El modelo se ajusta a la tarjeta gráfica |
| `TranscriptLanguageTests` | 3 | Gana el idioma configurado; `auto` informa del idioma mayoritario; `auto` sin detección se queda en `auto` |
| `AccuracyAndGpuTests` | 10 | Prompt = prompt inicial y luego vocabulario; greedy y GPU automática son los valores por defecto; validación de beam/dispositivo; GPU leídas del log de whisper y preferencia por una GPU dedicada; añadir/quitar vocabulario; advertencia por un prompt demasiado largo; **el runtime de CUDA coincide con la versión de Whisper.net de `Directory.Packages.props`**, vive donde lo busca Whisper.net, se mueve con los modelos |
| `ChunkCacheTests` | 5 | Ventanas y fragmentos conservados para los mismos ajustes, descartados para otros o cuando son ilegibles; la clave depende de cada ajuste y es estable entre versiones; se escribe solo cuando cambia; una pista se puede leer mientras se graba |
| `ModelRequirementsTests` | 6 | Lo que una configuración todavía tiene que descargar, en orden de descarga, solo lo que está activado |
| `ModelStorageTests` | 7 | Carpeta de modelos por defecto; una carpeta personalizada expande las variables; se reconocen los archivos de modelo; mover modelos (se reutilizan copias idénticas, CUDA y llama.cpp se llevan también, misma carpeta = no hace nada) |

### Diarización ([módulo](../03-modules/core-diarization.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `SpeakerAssignerTests` (`Diarization/DiarizationTests.cs`) | 4 | Segmentos etiquetados por el mayor solapamiento y numerados por primera aparición; gana el hablante dominante; se usa un turno cercano cuando los límites no se solapan; sin turnos → sin cambios |
| `SessionDiarizationTests` | 6 | Los demás participantes reciben etiquetas individuales; desactivado por defecto; las voces conocidas reciben nombre, las demás se numeran; se conservan las huellas; un fallo de reconocimiento o de diarización conserva la transcripción |
| `VoiceTests` | 8 | Las voces se guardan por nombre; similitud = coseno con la huella media; cada persona da nombre a un hablante; huellas a partir de los turnos más largos (≥ 1 s); orden de primera intervención; menos threads junto a una reunión |
| `VoiceTeacherTests` | 6 | Enseñar una voz a partir de una reunión pasada: se encuentra el habla con pausas; se explican las líneas en silencio y los hablantes que faltan; se reutiliza la huella guardada; el usuario se reconoce en transcripciones antiguas |
| `SpeakerLinkerTests` (`Diarization/WindowedDiarizationTests.cs`) | 5 | La misma voz se une entre ventanas, nunca dos hablantes de una misma ventana; umbral; un número de hablantes conocido; los hablantes sin huella se quedan solos |
| `DiarizationWindowsTests` | 5 | Ventanas de diez minutos (la última más corta); `0` = pista entera; el umbral de enlace sigue al umbral de clustering; caché por límites exactos y ajustes; la caché en memoria no escribe nada |
| `LiveDiarizationTests` | 3 | Se diariza después de cada pasada en vivo; detenerse no espera a una ventana en curso; nada que diarizar → no se hace nada |

### Pipeline ([módulo](../03-modules/core-pipeline.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `RecordingEngineLifecycleTests` | 9 | Graba mientras el micrófono está en uso y escribe una transcripción combinada; el audio conservado queda enlazado; cambiar de app escribe dos transcripciones; las capturas de pantalla se guardan y conservan las reuniones cortas; las sesiones demasiado cortas se descartan; detenerse a mitad de la grabación deja la sesión pendiente; modo continuo; la transcripción lleva el nombre de la ventana de la reunión; los fallos del grabador se informan sin que se cuelgue |
| `RecordingEngineMicrophoneTests` | 5 | Graba desde el micrófono y (con `Audio.FollowAppOutput` activado) la salida que usa la app de reuniones; sigue a cada uno a otro sin una sesión nueva; por defecto la salida sigue siendo la predeterminada de Windows |
| `RecordingEnginePauseTests` | 8 | La suspensión termina la reunión donde empezó la pausa; el final de una reunión se recorta donde se soltó el micrófono solo con `CutAfterRelease`, antes de la transcripción, y mientras tanto se graba la reunión siguiente; descartar borra la reunión; pausar conserva lo grabado; una pausa termina sola (con `JumpingTime`) |
| `RecordingEngineRetryTests` | 3 | Las sesiones interrumpidas por un fallo se reanudan; una reunión que no deja de fallar se marca como fallida en lugar de reintentarse para siempre; reintentar vuelve a transcribir las reuniones fallidas |
| `RecordingEngineLiveTranscriptionTests` | 2 | Una reunión larga se transcribe mientras se graba y el modelo se descarga de memoria antes de la pasada final; no hay pasada en vivo cuando está desactivada o es corta |
| `RecordingEngineHandOffTests` | 3 | El modo de solo grabación guarda pistas comprimidas y ejecuta el hook; el hook recibe la transcripción; los detalles se escriben después de la transcripción cuando se piden |
| `RecordingEngineCompanionTests` (`Pipeline/RecordingEngineCompanionTests.cs`) | 3 | Con el ritmo de un acompañante, las pasadas en vivo empiezan enseguida y cada 15 s, incluso con `WhileRecording` desactivado, y el acompañante se entera de cada pasada, del final y de la transcripción; un ritmo `null` mantiene el del propio motor (ninguna pasada antes de 2 min); un acompañante que lanza una excepción nunca detiene la grabación ni la transcripción |
| `QueueProgressTests` | 10 | Porcentajes de progreso por fase; la pasada en vivo avanza tanto como su pista más lenta; estimación del tiempo restante; fases en orden; la cola aparece listada; la cola sobrevive al archivo de estado y los archivos de estado antiguos se siguen leyendo; barras del panel |
| `MeetingTitleSamplerTests` | 4 | Los títulos de ventana se leen como mucho cada 10 s; nada sin app/fuente/ventanas legibles; se conserva el nombre más visto; una reunión nueva vuelve a leer enseguida |
| `SessionStoreTests` | 7 | Crear/guardar/encontrar las no terminadas; encontrar solo las fallidas; las capturas de pantalla se persisten (y el diseño relativo de la 0.1.10); los nombres de carpeta que chocan se numeran; los metadatos no válidos se ignoran; mover las grabaciones vuelve a enlazar las transcripciones |
| `SessionInfoTests` | 2 | Una pista está en la carpeta de la sesión; el archivo de la sesión solo contiene lo que contenía antes |
| `SessionHookTests` | 6 | El traspaso está desactivado por defecto; rango del retardo de inicio; sin comando = nada; devuelve el código de salida, nunca lanza excepciones; la reunión se pasa como variables de entorno; sin transcripción → la variable no se define |
| `StatusFileTests` (`Pipeline/StatusFileTests.cs`) | 3 | Ida y vuelta de la instantánea; ausente o corrupto se lee como null; borrar tolera la ausencia |
| `BackgroundModeTests` | 2 | El proceso en segundo plano arranca oculto y marcado; el registro de inicio usa el modo en segundo plano |

### Salida ([módulo](../03-modules/core-output.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `TranscriptWriterTests` | 5 | El Markdown tiene front matter y líneas por hablante; las capturas de pantalla se colocan antes de la siguiente línea hablada en ambos formatos; las transcripciones vacías lo indican; formato de la hora; se usa la plantilla y no se sobrescribe nada |
| `TranscriptFormatTests` | 6 | Cada línea hablada se vuelve a leer (Markdown y texto); las líneas de capturas de pantalla no son habla; análisis del encabezado; los valores YAML se entrecomillan solo cuando hace falta |
| `TranscriptAudioTests` | 13 | El audio de la reunión se guarda junto a la transcripción, mezclado sobre un mismo reloj, tan largo como la pista más larga, el MP3 mucho más pequeño que el WAV; los tipos se analizan y se validan; las posiciones se analizan (`12:34`, `1:02:34`...) y se rechazan las no válidas; los enlaces se escriben una vez; la retención borra solo el audio de las transcripciones antiguas |
| `TranscriptFilesTests` | 2 | `.md`/`.txt` listados en cada carpeta; solo la retención salta los archivos ocultos |
| `TranscriptLibraryTests` (`Output/TranscriptLibraryTests.cs`) | 7 | Encabezados con menos datos, se ignoran los archivos ajenos; los más nuevos primero; la búsqueda necesita todos los términos, ignora las tildes, lee los resúmenes; **solo lee transcripciones de dentro de la carpeta**; se analizan fechas y periodos |
| `McpServerTests` | 5 | Se inicializa y lista herramientas **de solo lectura**; buscar/listar/leer; los errores se informan sin detenerse; estado del grabador; una respuesta por línea |

### Detección de tareas ([módulo](../03-modules/core-task-detection.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `TaskDetectorTests` (`TaskDetection/TaskDetectorTests.cs`) | 13 | Con un `FakeModel`: una tarea encontrada en las líneas nuevas se escribe con la carpeta de su proyecto; solo se envían las líneas aún no leídas, y una tarea no se lista dos veces; al final se leen las líneas a las que no habían llegado las pasadas en vivo y el archivo se mueve junto a la transcripción; una tarea enviada mientras se transcribe la reunión sigue enviada y se encuentra una vez movido su archivo; `12:34` son minutos y segundos; **el log nunca contiene lo que se dijo**; apagada no hace nada; sin un modelo utilizable no hay ritmo más rápido; una reunión pausada en su archivo deja de leerse; el atajo añade una tarjeta y vuelve a leer el minuto anterior; comprobación de "¿la misma tarea?" (theory ×2); la respuesta se lee aunque tenga texto alrededor; con el modelo local la lectura final espera su turno en la tarjeta gráfica (un `localTurn` falso, devuelto después de ella), las comprobaciones en vivo nunca esperan, y con un proveedor no hay turno (theory ×2) |
| `AgentHandoffTests` | 9 | El prompt por defecto tiene la tarea, las preguntas y su id; está en el idioma de las reuniones cuando hay uno, si no en el de la app (theory ×6); al modelo se le dice el idioma de las reuniones por su nombre; gana una plantilla de los ajustes; los enlaces abren Codex en la carpeta y Claude en su pestaña Code o en un chat; se leen las carpetas en las que confía Codex; lo que escribió el modelo nunca se toma por un marcador; un prompt largo se acorta sin partir un emoji; marcar una tarea como enviada conserva adónde fue |
| `TaskToolsTests` | 5 | El botón principal va primero y los ocultos se omiten; el enlace de una herramienta recibe el prompt, la carpeta y el título codificados; **solo se permiten enlaces con `{prompt}` y un esquema** (theory ×7: se rechazan una ruta, un programa, `file:` y un enlace vacío); los ajustes comprueban las herramientas; el atajo de tareas no puede ser el de capturas |
| `TaskMcpTests` | 2 | Las herramientas de tareas se listan (y se pueden llamar) solo mientras la detección está activada; `get_task` da la tarea con las líneas de la reunión a su alrededor, `list_tasks` la lista, `live_transcript` lee `live.md` (también solo sus últimos minutos) |

### Detalles ([módulo](../03-modules/core-details.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `MeetingDetailsTests` (`Details/DetailsTests.cs`) | 6 | Se lee el front matter del agente; un front matter ausente o sin cerrar = ninguno; los valores se limpian y se limitan; los detalles del agente ganan; la biblioteca busca en los detalles; la retención los borra |
| `DetailsPromptTests` | 7 | La transcripción se compacta; las largas se dividen por los saltos de línea; la respuesta se limpia (sin etiquetas genéricas, sin personas que no se nombraron); el prompt nombra el idioma y el vocabulario; una transcripción se prepara una vez para local y para API |
| `DetailsSettingsTests` | 3 | Valores por defecto; se rechaza un modelo desconocido, los cambios se aplican en vivo; **cada descarga está fijada (SHA-256, HTTPS, tamaño)** y solo se conservan los archivos de llama-server |
| `ApiDetailsTests` | 12 | Cada proveedor a través de su SDK real contra `FakeHttpServer` (ruta, encabezados, schema, sin clave en el cuerpo, sin rutas de archivos); las peticiones rechazadas se explican sin la clave; las respuestas denegadas no dan detalles; sin clave → no se envía nada; prueba de la clave y listado de modelos (paginado, ≤ 500); **las variables de entorno no pueden enviar la clave a otro sitio**; la clave nunca se registra en el log ni se guarda; redacción; lista de hosts permitidos |
| `ApiSettingsTests` | 8 | Claves en el Administrador de credenciales por proveedor (con `TestVault`); se rechazan las claves incorrectas; una copia con su propio home tiene su propio almacén; coherencia del catálogo; la configuración nunca contiene una clave |
| `LlamaServerTests` | 1 | Un servidor que no puede arrancar se limpia e informa del error (commit `6660627`) |
| `LocalModelTests` | 2 `[LocalModelFact]` | Ejecuta el modelo de lenguaje **real**; se salta salvo que `EARSHOT_TEST_LLM_DIR` apunte a una carpeta de modelos con llama.cpp y el modelo por defecto |

`LocalModelFactAttribute` es un atributo personalizado: un `FactAttribute` cuyo constructor define `Skip` cuando
falta la variable, así que estas pruebas aparecen como *saltadas* (no como aprobadas en silencio) en cada ejecución
normal (commit `7ab7612`: "the real-model tests show as skipped").

### Actualizaciones ([módulo](../03-modules/core-updates.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `HashedDownloadTests` (`Updates/HashedDownloadTests.cs`) | 4 | Guarda el cuerpo y devuelve el tamaño y el SHA-256, un megabyte cada vez; se detiene antes de escribir más allá del límite; un archivo que debe ser nuevo nunca se sobrescribe; una descarga que se queda muda falla en lugar de colgarse |
| `UpdateServiceTests` | 18 | Elige la release elegible más reciente (prereleases solo si se activan); se analizan las versiones y la salida de `sha256sum`; descargar → verificar → instalar renombrando; **rechaza un checksum que no coincide, un checksum ausente o ilegible, un checksum no servido por HTTPS**; limpieza de los archivos `.old`; segunda actualización mientras `.old` está en uso; la app junto a la CLI también se actualiza, sin bloquear nunca la actualización de la CLI; ejecutándose desde el código fuente no puede autoactualizarse |
| `AfterUpdateTests` | 2 | Se quita el marcador `--after-update <pid>`, los demás argumentos quedan intactos |

### Plataforma, retención, capturas de pantalla, pequeños ayudantes

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `SafeFileTests` (`Platform/SafeFileTests.cs`) | 7 | Borrados silenciosos (presente, ausente, en uso), borrado de carpetas, `Try`, escritura atómica en UTF-8 sin BOM y sin restos, que se reintenta mientras alguien está leyendo el archivo ([escrituras atómicas de archivos](../08-concepts/atomic-file-writes.md)) |
| `ShellTests` | 1 | Abrir algo que no existe se registra en el log, no lanza excepción |
| `StartupRegistrationTests` | 1 | El Earshot instalado conserva la entrada `Earshot`; una copia con su propio home recibe `Earshot.<hash>`; el nombre de sustitución para pruebas (commit `ffd3ac5`) |
| `RetentionTests` (`Retention/RetentionTests.cs`) | 13 | Las transcripciones antiguas se borran, las recientes se conservan; los archivos que Earshot no escribió nunca se tocan; las grabaciones pendientes/fallidas nunca se borran; los archivos acompañantes se van con su transcripción; la simulación (dry run) cuenta lo mismo; `0` días lo conserva todo; valores por defecto de 30 días, y una instalación nueva que guarda los textos y borra solo el audio antiguo; la configuración de una versión anterior sigue significando lo mismo; las listas de tareas se van pasados sus propios días (`TaskDetection.KeepDays`) aunque las transcripciones se queden |
| `HotkeyTests` (`Screenshots/ScreenshotTests.cs`) | 3 | Análisis y rechazo de atajos; solo se validan cuando las capturas de pantalla están activadas |
| `ScreenshotTranscriptTests` | 5 | Las capturas de pantalla se colocan y se enlazan (corchetes angulares para los espacios), se copian junto a la transcripción, se borran con las transcripciones antiguas |
| `ToneTests` | 1 | Los sonidos de aviso son archivos WAV cortos y válidos |
| `LogMessageTests` (`Diagnostics/LogMessageTests.cs`) | 2 | Las líneas de log que otras partes vuelven a leer (carga del modelo, mensajes del motor) se escriben y se reconocen en un solo lugar |
| `DurationsTests` | 2 | Las duraciones se leen como `mm:ss` / `h:mm:ss`, sin las fracciones |

### Línea de comandos ([módulo](../03-modules/cli-program-and-commands.md), [icono junto al reloj](../03-modules/cli-background-and-tray.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `CommandTests` (`Cli/CommandTests.cs`) | 15 | Con `CliRunner`: salida de `status`; validación de `recordings export`; el estado del inicio con Windows lee su propio valor del registro; `models list`; una entrada incorrecta se informa como los demás errores (commit `b66799f`); **una opción mal escrita detiene el comando** (commit `95406e0`: `cleanup --dryrun` ya no borra de verdad); los comandos de control sin grabador tienen éxito; `details key/models/run`; mover modelos y grabaciones |
| `ConfigWizardTests` | 3 | El asistente hace cada pregunta en orden (teclas con guion en una `TestConsole`), marca los modelos descargados, mueve los modelos solo cuando las respuestas son válidas |
| `ConnectTests` | 9 | `earshot connect` en una carpeta de usuario simulada: la configuración de Claude y de Codex recibe Earshot y conserva todo lo demás; la que no se puede leer o cambiar se queda como está; quitarlo lo deshace; Claude Code se conecta con su propio comando |
| `RetentionTextTests` | 1 | Qué dice `earshot status` que se borra, en cada combinación de los ajustes |
| `CtrlCCancellationTests` | 3 | Ctrl+C cancela el ámbito actual, una segunda pulsación termina el proceso, los tokens exteriores también cancelan |
| `DashboardWindowTests` | 2 | Una sola ventana de panel a la vez (nombre de objeto de kernel de prueba); un grabador más antiguo nunca hace que se vuelva a abrir |
| `RunCommandTests` | 3 | El bucle del estado en vivo redibuja después de cada espera y una vez al final |
| `SkillInstallTests` | 11 | El front matter de la skill incrustada es válido; **la copia del repositorio es igual a la incrustada**; la descripción cabe en todos los agentes; los agentes se asocian a carpetas; se detectan los agentes instalados; quitarla borra solo lo que Earshot escribió, y la skill de esta versión está en la lista que lo dice |
| `StaMessageLoopTests` | 4 | El thread del bucle de mensajes es STA, de segundo plano, con nombre, y termina en el dispose; el icono junto al reloj arranca y desaparece; un atajo de captura de pantalla ya ocupado se informa sin esperar |
| `TrayIconTests` | 12 | Insignia, paso y tooltip para cada estado (función pura `TrayIcon.Describe`); elementos del menú; tooltip cortado al límite de Windows; los globos se anuncian en orden, no se anuncia nada sobre el estado inicial |

### App ([estructura y servicios](../03-modules/app-shell-and-services.md), [páginas](../03-modules/app-pages.md))

| Clase | Pruebas | Qué demuestra |
|---|---|---|
| `ViewsTests` | 7 (5 theories ×2 aspectos + 2 facts) | Cada página y ventana (*Tareas* y *Tareas con IA* incluidas) se construye y se dispone con los estilos reales en oscuro/morado y claro/naranja; **cualquier error de binding de WPF hace fallar la prueba**; cada fila de ajuste tiene ayuda; cada botón y elemento de lista tiene un nombre para lectores de pantalla; la paleta sigue al tema; los estilos compartidos (anillo de ocupado, etiqueta con icono, indicadores de foco) funcionan; la primera ejecución cambia de idioma al momento |
| `LocalizationTests` | 10 | Cada clave usada en XAML o C# existe; cada texto tiene inglés, portugués y español con los mismos marcadores; códigos de idioma; el idioma elegido gana sobre el de Windows |
| `ThemeTests` | 7 | Sigue a Windows hasta que el usuario elige; las elecciones se recuerdan; archivo dañado → valores por defecto; cualquier acento sigue siendo legible; el contraste cumple WCAG |
| `SettingsTests` | 10 | Los cambios válidos se guardan, los no válidos se deshacen; banner de reinicio; recarga de los cambios hechos por la CLI; las opciones de audio se corresponden con la configuración |
| `DetailsTests` | 6 | La lista de reuniones lee los detalles según la configuración; las etiquetas se pueden buscar; la clave del proveedor se queda solo en el almacén |
| `DownloadableModelTests` | 6 | Filas de modelos: botones, la marca, progreso, fallos explicados según el tipo de excepción, otros errores no se tragan |
| `EngineClientTests` | 3 | Ejecutar la CLI informa del éxito; sin ella no se ejecuta nada; "instalar actualización" ejecuta `earshot update` (con `cmd.exe` haciendo de sustituto) |
| `ExecutablesTests` | 2 | Una ventana actualizada (`.old`, `.old2`) encuentra su archivo instalado; la app y la CLI se encuentran mutuamente |
| `FrontWindowTests` | 4 | Una sola ventana de Earshot a la vez entre procesos, con nombres de objetos de kernel de prueba |
| `SetupTests` | 4 | La primera ejecución escribe los nombres de los hablantes en el idioma de las reuniones |
| `SetupDownloadTests` | 14 | La primera ejecución, con una descarga falsa: los ajustes se guardan solo después de ella; los fallos se dicen y se reintentan; lo que se guarda, el asistente y los idiomas se convierten en los ajustes correctos; los textos del progreso, de cada fallo y del banner de los archivos que faltan |
| `AgentLinkTests` | 4 | El botón *Conectar* / *Desconectar* de Claude y Codex, y Claude conectado en un solo lugar |
| `StateTests` | 4 | Cómo se muestra el archivo de estado; las páginas que muestran lo que cambia (*Tareas* y *Tareas con IA* entre ellas) se actualizan al abrirse |
| `AppsTests` | 6 | La página Aplicaciones: qué aplicaciones aparecen, nombres guardados y borrados, el interruptor, entradas más amplias ("steam"), `OnlyApps` |
| `TasksTests` | 11 | Una comprobación que no cambia nada de lo mostrado conserva las tarjetas; las tareas de las reuniones recientes se muestran como tarjetas; el prompt se escribe en el idioma de las reuniones, sea cual sea el de la app; enviar abre la app elegida con el prompt, lo copia y marca la tarea como enviada; el segundo botón envía a la otra app; los botones siguen los ajustes, el principal primero; una herramienta del usuario se vuelve un botón que abre su enlace con el prompt; sin la app solo se copia el prompt; descartar y restaurar se guarda; apagada lo dice, y activarla se guarda; un proyecto se guarda en cuanto tiene nombre y carpeta |

---

## Por dentro: cómo un error de binding se convierte en un fallo de prueba

Un `{Binding Path=Titel}` erróneo en XAML no lanza ninguna excepción: WPF escribe una línea en una fuente de traza y
no muestra nada. `ViewsTests.InLook` convierte esas líneas en fallos:

```csharp
private void InLook(ThemeChoice theme, AccentChoice accent, Action<Application> test) => app.Run(application =>
{
    var bindingErrors = new BindingErrors();
    System.Diagnostics.PresentationTraceSources.Refresh();
    System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
    System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Error;
    try
    {
        ThemeService.Apply(application, new AppPreferences { Theme = theme, Accent = accent });
        test(application);
    }
    finally
    {
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
    }

    Assert.Empty(bindingErrors.Lines);
});
```

`BindingErrors` es un `TraceListener` que guarda cada línea. Cada página se muestra en una ventana sin bordes en
`Left = -10000` (fuera de la pantalla, no en la barra de tareas, sin activar), se dispone, y el dispatcher se vacía
hasta `ApplicationIdle` para que los bindings diferidos se ejecuten antes de las aserciones.

---

## Cómo ejecutar las pruebas

```powershell
dotnet test                                   # everything (both projects)
dotnet test tests/Earshot.Tests               # one project
dotnet test --filter "FullyQualifiedName~Earshot.Tests.Updates"          # a namespace (folder)
dotnet test --filter "FullyQualifiedName~UpdateServiceTests"             # a class
dotnet test --filter "FullyQualifiedName~Rejects_a_download_whose_checksum_does_not_match"   # one test
dotnet test --filter "FullyQualifiedName~ViewsTests|FullyQualifiedName~ThemeTests"          # two classes
dotnet test --collect:"XPlat Code Coverage"   # with a coverage file (coverlet)
```

`--filter` usa la sintaxis de filtros de VSTest: `~` significa "contiene", `|` significa "o", `&` significa "y".

Para ejecutar las pruebas con el modelo real:

```powershell
$env:EARSHOT_TEST_LLM_DIR = "$env:LOCALAPPDATA\Earshot\models"   # a folder with llama.cpp and the default model
dotnet test tests/Earshot.Tests --filter "FullyQualifiedName~LocalModelTests"
```

> ⚠️ **Cuidado.** Unas pocas pruebas sí tocan la máquina, siempre con sus propios nombres: el Administrador de
> credenciales (`EarshotTests.<random>/...`, eliminado al final), puertos de localhost (`FakeHttpServer`), objetos de
> kernel (`Local\Earshot.Test.<guid>`), un icono junto al reloj y un atajo global (`Ctrl+Alt+Shift+F24`) durante un
> momento, y tus dispositivos de audio reales (solo lectura, no se captura nada). Una excepción a la regla de los
> nombres propios: las pruebas de los archivos de tareas escriben solo en carpetas temporales, pero se ejecutan sin
> `EARSHOT_HOME`, así que `TaskStore` toma el mutex del Earshot instalado, `Local\Earshot.Tasks`; en el peor caso,
> uno espera al otro. Están escritas para que tu Earshot instalado siga grabando mientras las ejecutas.

---

## ¿Y si...?

| Situación | Qué pasa / qué hacer |
|---|---|
| Una prueba del motor se cuelga | El token de 30 segundos del harness la cancela; el fallo dice `Gave up waiting for: <condition>` |
| Una prueba falla antes de detener el motor | `DisposeAsync` lo detiene y oculta el error del motor, para que veas la aserción de la propia prueba |
| Una prueba de la CLI falla solo en CI | Revisa primero los códigos ANSI y los saltos de línea (commits `f4e2434`, `7a1f5b2`); reprodúcelo con `$env:GITHUB_ACTIONS = "true"` |
| Un puerto está ocupado al arrancar `FakeHttpServer` | Lo reintenta con un listener nuevo hasta 10 veces |
| Añades un ajuste | `ConfigExampleTests` falla hasta que `config.example.json` lo liste con su valor por defecto |
| Añades un texto a la app | `LocalizationTests` falla hasta que exista en los tres idiomas con los mismos marcadores |
| Añades un binding de XAML con una errata | `ViewsTests` falla con la línea del error de binding |
| Registras en el log algo sobre una tarea encontrada | `TaskDetectorTests.The_log_never_holds_what_was_said` falla si palabras de la reunión (un título, una cita) llegan al log |
| Subes de versión Whisper.net | `AccuracyAndGpuTests.Cuda_runtime_matches_the_whisper_net_version_the_app_is_built_with` falla hasta que se actualice `CudaRuntime.Packages` (URL, hash, tamaño) |
| Editas `skills/analyze-meeting/SKILL.md` | La copia incrustada se vuelve a generar a partir de él; `SkillInstallTests` comprueba que coinciden, que la descripción cabe en todos los agentes y que el hash nuevo está en `SkillRemoveCommand.Published` |

---

## Autoevaluación

1. ¿Por qué `Earshot.Tests` referencia el proyecto *ejecutable* `Earshot.Cli`?
   <details><summary>Respuesta</summary>Para llegar a sus clases <code>internal</code>, y para que <code>earshot.exe</code> se compile en la salida de las pruebas, donde <code>CliRunner</code> lo inicia como un proceso real.</details>
2. ¿Qué espera exactamente `EngineHarness.WaitForPolls(1)`, y por qué el `+ 1`?
   <details><summary>Respuesta</summary>Hasta que el motor haya completado un sondeo entero a partir de ahora. Un sondeo primero lee el micrófono y después actúa, así que ver empezar la lectura siguiente demuestra que el sondeo anterior terminó de actuar.</details>
3. ¿Qué tres cosas hacen que sea seguro ejecutar `CliRunner` mientras el Earshot real está grabando?
   <details><summary>Respuesta</summary><code>EARSHOT_HOME</code> apuntando a una carpeta temporal (datos propios, nombres de objetos de kernel propios, prefijo de almacén propio), <code>EARSHOT_CONFIG</code> eliminada y un <code>EARSHOT_STARTUP_NAME</code> único.</details>
4. ¿Por qué una prueba de WPF no puede simplemente crear una `Window` dentro de un `[Fact]`?
   <details><summary>Respuesta</summary>xUnit se ejecuta en threads MTA del thread pool sin dispatcher; WPF necesita un thread STA que ejecute un dispatcher, y un proceso solo puede tener una <code>Application</code>. <code>WpfApp</code> proporciona ese thread y esa aplicación.</details>
5. ¿Cómo hace fallar una prueba una errata en un binding de WPF, si WPF nunca lanza una excepción por ello?
   <details><summary>Respuesta</summary><code>InLook</code> conecta un <code>TraceListener</code> a <code>PresentationTraceSources.DataBindingSource</code> con nivel Error y comprueba que no haya recogido ninguna línea.</details>
6. ¿Por qué `LocalizationTests`, `StateTests` y otras comparten la colección `"Language"`?
   <details><summary>Respuesta</summary>Todas dependen del idioma actual de la app, un estático; en la misma colección nunca se ejecutan a la vez.</details>
7. ¿Cómo demuestran `ApiDetailsTests` que la clave solo va al host del proveedor, si la petición en realidad acaba en localhost?
   <details><summary>Respuesta</summary>El handler <code>Guard</code> comprueba la URI original del SDK (HTTPS, host permitido, puerto por defecto) y solo entonces la reescribe hacia el servidor falso. Una petición que llega al servidor falso estaba, por tanto, dirigida a un host permitido.</details>

📚 Para profundizar:
[xUnit: contexto compartido (fixtures, colecciones)](https://xunit.net/docs/shared-context) ·
[xUnit: ejecutar pruebas en paralelo](https://xunit.net/docs/running-tests-in-parallel) ·
[Sintaxis de filtros de `dotnet test`](https://learn.microsoft.com/dotnet/core/testing/selective-unit-tests) ·
[Pruebas con Spectre.Console](https://spectreconsole.net/cli/unit-testing) ·
[Modelo de threads de WPF](https://learn.microsoft.com/dotnet/desktop/wpf/advanced/threading-model)
