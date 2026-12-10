# Plan de estudio

[← Puntos de atención](06-security-and-privacy/02-points-of-attention.md) · [Inicio](README.md) · Siguiente: [Conceptos →](08-concepts/README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

Una ruta en **8 etapas** para dominar Earshot, precedida de una etapa 0 para quien nunca haya estudiado audio
digital ni reconocimiento de voz. Cada etapa tiene lectura, práctica y preguntas (las respuestas están al final de
la página). Tiempo estimado: de 20 a 30 horas.

> ⚠️ **Antes de cualquier práctica:** puede que tu Earshot instalado esté grabando. Todos los ejercicios de abajo
> ejecutan una copia de Earshot compilada desde el código fuente con su propia carpeta de datos, así que nunca toca
> tus reuniones reales, tus ajustes ni tu bloqueo:
>
> ```powershell
> $env:EARSHOT_HOME = "$env:TEMP\earshot-study"
> ```
>
> Defínela en cada terminal nueva antes de `dotnet run`. Nunca ejecutes `earshot stop` sin ella: eso detendría el
> grabador real.

---

## Etapa 0 — Conceptos desde cero (3–4 h, sáltate lo que ya sepas)

- [ ] [Conceptos: por dónde empezar](08-concepts/README.md#por-dónde-empezar) ⭐ (el mapa y el orden de lectura)
- [ ] Sonido: [Muestreo y PCM](08-concepts/sampling-and-pcm.md), [Formato de archivo WAV](08-concepts/wav-file-format.md), [RMS y decibelios](08-concepts/rms-and-decibels.md), [MP3 y compresión de audio](08-concepts/mp3-and-audio-compression.md)
- [ ] Audio en Windows: [Endpoints y sesiones de audio](08-concepts/audio-endpoints-and-sessions.md), [COM interop](08-concepts/com-interop.md), [Registro de Windows](08-concepts/windows-registry.md)
- [ ] Aprendizaje automático: [Espectrograma y escala mel](08-concepts/spectrogram-and-mel.md), [Inferencia de redes neuronales](08-concepts/neural-network-inference.md), [Cuantización de modelos](08-concepts/model-quantization.md), [Embeddings y similitud coseno](08-concepts/embeddings-and-cosine-similarity.md), [Clustering](08-concepts/clustering.md)
- [ ] Procesos: [Proceso y thread](08-concepts/process-and-thread.md), [Async/await y cancelación](08-concepts/async-await-and-cancellation.md), [Objetos del kernel con nombre](08-concepts/named-kernel-objects.md)

**Práctica**

- [ ] Haz el **🧪 Pruébalo** de cada página que leas. Los demás conceptos (MCP, job objects, WCAG...) están en la
  [lista completa](08-concepts/README.md), para consultarlos cuando aparezcan en etapas posteriores.

## Etapa 1 — La visión de conjunto (1–2 h)

- [ ] [Qué hace Earshot](01-overview/01-what-earshot-does.md)
- [ ] [La vida de una reunión](01-overview/03-life-of-a-meeting.md) ⭐
- [ ] [Arquitectura](01-overview/02-architecture.md)
- [ ] Hojea el [Glosario](01-overview/04-glossary.md)

**Práctica**

- [ ] Compila y ejecuta las pruebas (consulta [Pruebas](04-tests/01-tests.md) para saber qué tocan en tu equipo):

  ```powershell
  dotnet test
  ```

- [ ] Con `EARSHOT_HOME` definida, ejecuta `dotnet run --project src/Earshot.Cli -- status` y
  `dotnet run --project src/Earshot.Cli -- config show`. Encuentra dentro de `EARSHOT_HOME` cada carpeta que
  muestran.
- [ ] Lee [`RecordingEngine.cs`](../../../src/Earshot.Core/Pipeline/RecordingEngine.cs) de arriba abajo,
  siguiendo el diagrama de secuencia de la vida de una reunión.

**Preguntas**

1. ¿Qué proceso graba una reunión cuando la ventana de la app está abierta: `earshot-app.exe` o `earshot.exe`?
   ¿Por qué una reunión nunca se puede grabar dos veces?
2. ¿Qué envía Earshot por la red de forma predeterminada y qué no envía nunca?
3. ¿Dónde vive el audio de una reunión mientras se graba y adónde va la transcripción?

## Etapa 2 — Oír la reunión: detección y audio (3–4 h)

- [ ] [Audio digital](02-fundamentals/01-digital-audio.md)
- [ ] [Audio de Windows y WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) ⭐
- [ ] [Detección](03-modules/core-detection.md)
- [ ] [Audio](03-modules/core-audio.md) ⭐

**Práctica**

- [ ] Abre **Configuración → Privacidad y seguridad → Micrófono** mientras hay una llamada en curso y después
  mira la clave del registro que muestra la página de detección. Es la misma información que Earshot consulta
  periódicamente.
- [ ] Graba una prueba corta con la copia de estudio: `dotnet run --project src/Earshot.Cli -- record` (Enter la
  detiene). Abre `me.wav` y `others.wav` en Audacity: ¿tienen la misma duración? ¿Dónde está el relleno de
  silencio?
- [ ] Ejecuta el 🧪 de la cabecera WAV de [Formato de archivo WAV](08-concepts/wav-file-format.md) sobre una de las
  pistas.

**Preguntas**

4. ¿Por qué hay dos pistas en lugar de un único archivo estéreo?
5. El loopback no entrega nada mientras el equipo está en silencio. ¿Cómo se mantienen alineadas las dos pistas a
   pesar de eso?
6. ¿Cómo decide `MicActivityTracker` que una reunión terminó, y que empezó una nueva en otra app?
7. ¿Por qué `IgnoredApps = ["steam"]` no oculta `MSTeams`?

## Etapa 3 — Del sonido al texto: Whisper (3–4 h)

- [ ] [Reconocimiento de voz con Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) ⭐
- [ ] [Detección de actividad de voz](08-concepts/voice-activity-detection.md), [Runtimes de GPU](08-concepts/gpu-runtimes-cuda-vulkan.md), [Alucinaciones y eco](08-concepts/hallucinations-and-echo.md)
- [ ] [Transcripción](03-modules/core-transcription.md)

**Práctica**

- [ ] Transcribe un tramo de la grabación de prueba dos veces, una con cada modelo que tengas:
  `dotnet run --project src/Earshot.Cli -- transcribe <path>\others.wav --from 0:00 --to 0:30 --no-save`.
- [ ] Ejecuta `dotnet run --project src/Earshot.Cli -- gpu` y encuentra la línea del log que dice qué runtime y qué
  GPU se eligieron.
- [ ] Añade una palabra con `vocabulary add` y lee cuánto del presupuesto del prompt de Whisper ocupa.

**Preguntas**

8. ¿Por qué un fragmento de voz dura como máximo 28 s?
9. ¿En qué orden prueba Earshot los runtimes y cómo distingue una GPU dedicada de una integrada?
10. ¿Cuándo se reutiliza un fragmento en caché (`*.chunks.json`) y por qué los límites tienen que coincidir
    exactamente?
11. ¿Por qué la búsqueda en haz (beam search) está desactivada de forma predeterminada?

## Etapa 4 — Quién lo dijo: diarización y voces (2–3 h)

- [ ] [Diarización de hablantes](02-fundamentals/04-speaker-diarization.md)
- [ ] [Diarización](03-modules/core-diarization.md)

**Práctica**

- [ ] Haz a mano el 🧪 de similitud del coseno de [Embeddings y similitud coseno](08-concepts/embeddings-and-cosine-similarity.md)
  y el 🧪 de clustering de [Clustering](08-concepts/clustering.md), y luego compáralos con `SpeakerLinker`.

**Preguntas**

12. ¿Por qué la pista *Others* se diariza en ventanas de 10 minutos y cómo se unen los hablantes de las ventanas?
13. ¿Qué se guarda cuando le enseñas una voz a Earshot? ¿Qué no se guarda nunca?
14. ¿Qué le pasa a la transcripción cuando la diarización falla?

## Etapa 5 — El corazón: el pipeline y la transcripción (4–5 h)

- [ ] [Concurrencia y procesos](02-fundamentals/07-concurrency-and-processes.md)
- [ ] [Cola productor-consumidor](08-concepts/producer-consumer-queue.md), [Escrituras atómicas de archivos](08-concepts/atomic-file-writes.md)
- [ ] [Pipeline](03-modules/core-pipeline.md) ⭐⭐ (la página más larga y más importante)
- [ ] [Salida](03-modules/core-output.md), [Markdown y front matter YAML](08-concepts/markdown-and-yaml-front-matter.md), [Normalización de texto y búsqueda](08-concepts/text-normalization-and-search.md)
- [ ] [Retención](03-modules/core-retention.md)

**Práctica**

- [ ] Con la copia de estudio grabando (`record`, fuera de cualquier reunión real: la copia tiene su propio
  bloqueo, así que también grabaría una llamada real), mata el proceso en el Administrador de tareas, vuelve a
  iniciar la copia con `run --foreground` y observa el log: la sesión interrumpida se encuentra y se transcribe.
- [ ] Abre el `session.json` de una grabación en cada estado (Recording, Pending, Done).
- [ ] Ejecuta `cleanup --dry-run` y comprueba, en `RetentionService`, por qué se borraría cada archivo de la lista.

**Preguntas**

15. ¿Dónde está la cola de transcripción real y duradera? ¿Qué añade el `Channel<SessionInfo>`?
16. ¿Qué le pasa a una transcripción en curso cuando ejecutas `earshot stop`?
17. ¿Cómo se da cuenta el motor de que el equipo se suspendió durante una llamada?
18. ¿Qué línea de una transcripción le permite a la retención saber que puede borrar el archivo?

## Etapa 6 — Resúmenes, agentes y MCP (2–3 h)

- [ ] [Modelos de lenguaje, locales y por API](02-fundamentals/05-language-models-local-and-api.md)
- [ ] [Modelos de lenguaje grandes](08-concepts/large-language-models.md), [HTTP y servidores loopback](08-concepts/http-and-loopback-servers.md), [Administrador de credenciales](08-concepts/credential-manager.md)
- [ ] [Detalles de la reunión](03-modules/core-details.md)
- [ ] [Detección de tareas](03-modules/core-task-detection.md) (función opcional, apagada por defecto)
- [ ] [JSON-RPC y MCP](08-concepts/json-rpc-and-mcp.md) y la sección de MCP de [Salida](03-modules/core-output.md)
- [ ] [Skill para agentes](03-modules/agent-skill.md)

**Práctica**

- [ ] Habla con `earshot mcp` a mano: inícialo con la copia de estudio y pega una petición `initialize` y una
  petición `tools/list`, un JSON por línea (la página del concepto MCP muestra los mensajes).
- [ ] Con la copia de estudio, graba una prueba corta con `record` (pide algo en voz alta: "añade una columna a la
  hoja") y ejecuta `dotnet run --project src/Earshot.Cli -- tasks replay <recording id>` (necesita el modelo de
  lenguaje local descargado o la clave de un proveedor guardada, y activa la detección solo para esa ejecución): la
  reunión se reproduce de nuevo como si fuera en vivo, y cada tarea encontrada se muestra con cuánto tiempo después
  de decirse apareció. Luego `config set TaskDetection.Enabled true` y ejecuta `tools/list` de nuevo: tres
  herramientas más.

**Preguntas**

19. ¿Por qué el modelo local se ejecuta como un proceso `llama-server.exe` aparte y cómo se ata a la vida de
    Earshot?
20. Enumera tres cosas que hace Earshot para que una clave de API no pueda filtrarse ni ir al host equivocado.
21. ¿Por qué nunca se confía en la respuesta del modelo tal cual? Nombra dos comprobaciones que se le aplican.

## Etapa 7 — Las ventanas: CLI, icono junto al reloj y app (3–4 h)

- [ ] [Apps de consola con Spectre](02-fundamentals/09-console-apps-with-spectre.md), [CLI: Program y comandos](03-modules/cli-program-and-commands.md)
- [ ] [Bucle de mensajes y STA](08-concepts/message-loop-and-sta.md), [CLI: segundo plano e icono junto al reloj](03-modules/cli-background-and-tray.md), [CLI: capturas de pantalla](03-modules/cli-screenshots.md)
- [ ] [WPF y MVVM](02-fundamentals/08-wpf-and-mvvm.md), [App: shell y servicios](03-modules/app-shell-and-services.md), [App: páginas](03-modules/app-pages.md)
- [ ] [Configuración](03-modules/core-configuration.md), [Plataforma](03-modules/core-platform.md)

**Práctica**

- [ ] Ejecuta `dotnet run --project src/Earshot.Cli -- cleanup --dryrun` (falta un guion) y lee por qué falla.
- [ ] Activa el Narrador y recorre la página de configuración *Grabación* de la app: ¿qué dice en cada fila?
  Compáralo con `SettingRow`.
- [ ] Cambia un ajuste en la app y observa cómo el log del grabador lo recoge sin reiniciar.

**Preguntas**

22. ¿Por qué el icono junto al reloj y el atajo de teclado de las capturas de pantalla necesitan cada uno su
    propio thread STA dentro de un programa de consola?
23. ¿Qué hace que una opción desconocida sea un error en la CLI y qué bug lo motivó?
24. ¿Cómo mantiene la app legible su color de énfasis, sea cual sea el color que use Windows?
25. ¿Qué ajustes necesitan un reinicio y cómo se entera el usuario?

## Etapa 8 — Ponerlo en manos de la gente: build, CI, instalador, actualizaciones, seguridad (2–3 h)

- [ ] [Publicación en .NET](02-fundamentals/06-dotnet-publishing.md)
- [ ] [Compilar y publicar](05-operations/01-build-and-publish.md), [CI y release](05-operations/02-ci-and-release.md) ⭐, [Instalador](05-operations/03-installer.md)
- [ ] [Actualizaciones](03-modules/core-updates.md), [Hash criptográfico](08-concepts/cryptographic-hash.md), [Firma de código](08-concepts/code-signing.md)
- [ ] [Pruebas](04-tests/01-tests.md)
- [ ] [Modelo de amenazas](06-security-and-privacy/01-threat-model.md), [Puntos de atención](06-security-and-privacy/02-points-of-attention.md)
- [ ] [Soporte y resolución de problemas](05-operations/04-support-and-troubleshooting.md)

**Práctica**

- [ ] Publica los dos ejecutables en local y compara sus tamaños con y sin `-p:EarshotTrim=false`.
- [ ] En GitHub, abre la última ejecución de los workflows *CI*, *Auto release* y *Release* y relaciona cada paso
  con la página de CI.
- [ ] Descarga un archivo de una release y su `.sha256` y compruébalo con `Get-FileHash`.

**Preguntas**

26. ¿Qué commits producen una release nueva y cuáles no?
27. ¿Por qué `earshot.exe` no se puede publicar con Native AOT?
28. ¿Cómo sustituye Earshot su propio ejecutable mientras está en marcha y qué pasa si el nuevo no consigue
    arrancar?
29. Elige un punto de [Puntos de atención](06-security-and-privacy/02-points-of-attention.md) y escribe la prueba
    que lo demostraría.

---

## Respuestas

<details><summary>Etapa 1</summary>

1. `earshot.exe`, ejecutándose como `earshot run --background` (el icono junto al reloj). La app nunca graba:
   inicia el grabador cuando no está en marcha y habla con él. El grabador tiene el mutex con nombre
   `Local\Earshot.Run`; un segundo grabador no puede tomarlo y se cierra. Consulta
   [Arquitectura](01-overview/02-architecture.md).
2. De forma predeterminada: las descargas de modelos (Hugging Face, GitHub) cuando tú las eliges, y la comprobación
   de actualizaciones contra GitHub Releases. Nunca: audio, transcripciones, telemetría. El texto de la
   transcripción solo sale si eliges un proveedor de IA para los detalles de la reunión, o si activas la detección
   de tareas con un proveedor. Consulta
   [Qué hace Earshot](01-overview/01-what-earshot-does.md).
3. Mientras graba: `Output.AudioDir` (`%LOCALAPPDATA%\Earshot\recordings\<id>\me.wav` y `others.wav`), escrito
   directamente allí. La transcripción va a `Output.TranscriptsDir`, una carpeta por día.

</details>

<details><summary>Etapa 2</summary>

4. Tu micrófono y el sonido del equipo vienen de dispositivos distintos, con formatos y relojes distintos;
   mantenerlos separados es lo que hace que *Me* frente a *Others* sea siempre fiable y permite transcribir y
   filtrar (eco) cada uno por su cuenta. Consulta [Audio](03-modules/core-audio.md).
5. Las dos pistas se escriben contra un único reloj compartido (`Stopwatch`): cuando una pista se queda atrás más
   de 300 ms, se escribe silencio; un temporizador rellena el loopback cada 2 s mientras el equipo está en
   silencio.
6. Tras `Trigger.GraceSeconds` (20 s) sin ninguna app relevante usando el micrófono; cuando la app que inició la
   sesión suelta el micrófono mientras otra app lo está usando, un evento *Switched* inicia una sesión nueva.
   Consulta [Detección](03-modules/core-detection.md).
7. Desde el commit `e4925b2`, un patrón tiene que coincidir con el **inicio de una palabra** del nombre o de la
   ruta de la app, no con cualquier subcadena: `steam` inicia una palabra en `Steam\steamapps\...`, pero no en
   `MSTeams`.

</details>

<details><summary>Etapa 3</summary>

8. El codificador de Whisper lee ventanas fijas de 30 segundos; limitar los fragmentos a 28 s mantiene cada
   fragmento, con su relleno, dentro de una sola ventana, así que no se corta ninguna voz. Consulta
   [Transcripción](03-modules/core-transcription.md).
9. `Cuda`, `Vulkan`, `Cpu` (la CPU siempre la última). La GPU integrada es la que el log de Vulkan de whisper.cpp
   marca con `uma: 1`; entonces Earshot vuelve a cargar el modelo en la dedicada.
10. Solo cuando los ajustes que cambian el texto (modelo, idioma, prompt, vocabulario, VAD...) producen la misma
    clave de caché **y** el inicio y el final del fragmento son exactamente los mismos; eso es lo que hace que una
    transcripción hecha durante la reunión sea idéntica a una hecha después.
11. Medido: alrededor de un 40% más lenta, sin mejor texto, y a veces se saltaba una frase.

</details>

<details><summary>Etapa 4</summary>

12. Para que la mayor parte del trabajo se haga mientras la reunión todavía sigue: al final solo queda la última
    ventana (una llamada de 75 minutos pasó de ~12 min a menos de 2 min). Los hablantes de las ventanas se unen
    comparando sus huellas de voz (`SpeakerLinker`), sin unir nunca a dos hablantes de la misma ventana.
13. Solo huellas de voz (vectores de números) en `voices.json`; nunca audio.
14. No se pierde nada: la transcripción se escribe con las etiquetas genéricas (*Others*/*Speaker N*).

</details>

<details><summary>Etapa 5</summary>

15. En el disco: el `session.json` de cada carpeta de grabación, con su estado (Pending, Transcribing, Done,
    Failed). El canal solo entrega las sesiones del bucle de consulta al único worker dentro de una misma
    ejecución; al arrancar, las sesiones sin terminar se vuelven a encontrar en el disco. Consulta
    [Pipeline](03-modules/core-pipeline.md).
16. La reunión actual se termina y se guarda como Pending; el worker se detiene; una transcripción cancelada vuelve
    a Pending y se le devuelve el intento, y se transcribe en el siguiente arranque.
17. Dos tics de consulta separados por más de 60 s (`SleepGapThreshold`): la reunión termina en el último tic antes
    del hueco y se recorta el silencio rellenado durante la suspensión.
18. La marca en el front matter (`generator: Earshot ...`) para Markdown, o `-- Generated by Earshot` para texto.
    Los archivos sin ella nunca se borran. Consulta [Retención](03-modules/core-retention.md).

</details>

<details><summary>Etapa 6</summary>

19. llama.cpp es un programa nativo con su propio runtime de GPU; ejecutarlo como un proceso aparte lo mantiene
    fuera de la memoria de Earshot y permite detenerlo justo después del trabajo. Se mete en un job object con
    kill-on-close, así que muere con Earshot, incluso si Earshot falla. Consulta
    [Detalles de la reunión](03-modules/core-details.md).
20. Tres cualesquiera de estas: se guarda solo en el Administrador de credenciales, nunca en archivos ni en logs;
    se escribe solo en un cuadro de contraseña, nunca en la línea de comandos; se envía solo por HTTPS a una lista
    fija de hosts permitidos (se ignoran las variables de entorno que cambian la URL base); el texto que parece una
    clave se elimina de los mensajes de error; solo se muestran los últimos caracteres.
21. Los modelos pueden producir contenido erróneo o inventado. Entre las comprobaciones: solo se analiza el texto
    entre la primera `{` y la última `}`; las personas solo se conservan si sus nombres se dicen en la
    transcripción; las etiquetas genéricas se descartan; cada campo tiene un límite de longitud.

</details>

<details><summary>Etapa 7</summary>

22. Los dos usan funciones de Windows que envían mensajes de ventana al thread que los creó (el icono de
    notificación, `RegisterHotKey`); ese thread tiene que ejecutar un bucle de mensajes, y el thread principal de
    un programa de consola no lo hace. Consulta [Bucle de mensajes y STA](08-concepts/message-loop-and-sta.md).
23. El análisis estricto de Spectre.Console.Cli (commit `95406e0`): `cleanup --dryrun` antes ignoraba la opción
    mal escrita y borraba de verdad.
24. `ThemeService` mezcla cualquier color de énfasis hacia el negro o el blanco en pasos del 5% hasta que su
    contraste con el texto alcanza 4.5:1 (WCAG AA). Consulta [Contraste de color](08-concepts/color-contrast-wcag.md).
25. `Trigger.Mode`, `Trigger.PollSeconds`, `Trigger.ChunkMinutes`, `Output.AudioDir`, `Screenshots`, `Updates` (la
    lista de solo-con-reinicio de `LiveConfig`). `earshot config set` y el log lo dicen; la app muestra un aviso de
    reinicio. Consulta [Configuración](03-modules/core-configuration.md).

</details>

<details><summary>Etapa 8</summary>

26. Un push a `main` que cambia algo además de `**.md` y `LICENSE` ejecuta la CI; cuando la CI pasa,
    `auto-release.yml` crea el tag de la siguiente versión de parche y llama a `release.yml`. Los commits que solo
    tocan documentación no ejecutan nada. Un push de un tag `v*` o una ejecución manual publica cualquier versión.
    Consulta [CI y release](05-operations/02-ci-and-release.md).
27. El icono junto al reloj usa Windows Forms y la app usa WPF; ninguno de los dos admite Native AOT. En su lugar,
    Earshot usa trimming más ReadyToRun. Consulta [Publicación en .NET](02-fundamentals/06-dotnet-publishing.md).
28. Descarga `earshot.exe.new`, comprueba su SHA-256, renombra el exe en ejecución a `.old`, pone el nuevo en su
    lugar y lo inicia con `--after-update <pid>`; si un paso falla, el exe antiguo se vuelve a poner en su sitio.
    Consulta [Actualizaciones](03-modules/core-updates.md).
29. Respuesta abierta. Una buena prueba nombra la entrada, la salida esperada y la salida actual (incorrecta).

</details>
