# Wiki para desarrolladores de Earshot

[English](../en/README.md) · [Português](../pt-BR/README.md)

Te damos la bienvenida a la wiki para desarrolladores de **Earshot**, el programa para Windows que se da cuenta de
cuándo empieza una reunión en línea, graba los dos lados de la llamada y la convierte en una transcripción en tu
propio equipo.

Esta wiki está escrita para alguien que programa bien en C#, pero que todavía no conoce este código ni los temas en
los que se apoya: audio digital, la pila de audio de Windows (WASAPI), reconocimiento de voz con Whisper,
diarización de hablantes, modelos de lenguaje, WPF, publicación en un único archivo (single-file), GitHub Actions.
Cada clase se explica, cada decisión se justifica y cada tecnología enlaza a su documentación oficial.

> **Alcance:** esta wiki explica el **código y la ingeniería**. Para aprender a *usar* Earshot, lee la
> [guía del usuario](../../manual.es.md) y el [README](../../../README.md).

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

---

## Por dónde empezar

1. [Qué hace Earshot](01-overview/01-what-earshot-does.md)
2. [La vida de una reunión](01-overview/03-life-of-a-meeting.md), desde que se enciende el micrófono hasta la
   transcripción en el disco
3. [Pipeline](03-modules/core-pipeline.md), el corazón del grabador (`RecordingEngine`)
4. [Transcripción](03-modules/core-transcription.md), donde el audio se convierte en texto

Para estudiar a fondo, sigue el **[Plan de estudio](07-study-plan.md)**.

> **¿Es nuevo para ti el audio, el reconocimiento de voz o el funcionamiento interno de Windows?** Empieza por
> **[Conceptos](08-concepts/README.md)**: una página por término (muestreo, WAV, decibelios, sesiones de audio,
> espectrograma, embeddings, clustering, mutex, job object, hash, MCP...), explicado desde cero, con una analogía,
> un ejemplo con valores reales y dónde aparece en Earshot. Las demás páginas enlazan cada término allí.

### Recorridos de lectura

| Si quieres... | Lee en este orden |
|---|---|
| **Entender el producto** (lo que garantiza y lo que no) | [Qué hace Earshot](01-overview/01-what-earshot-does.md) → [La vida de una reunión](01-overview/03-life-of-a-meeting.md) → [Modelo de amenazas](06-security-and-privacy/01-threat-model.md) |
| **Cambiar el código** | [Arquitectura](01-overview/02-architecture.md) → [Índice de módulos](03-modules/README.md) → [Pruebas](04-tests/01-tests.md) → el módulo que vayas a cambiar |
| **Entender cómo el sonido se convierte en transcripción** | [Audio digital](02-fundamentals/01-digital-audio.md) → [Audio de Windows y WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) → [Audio](03-modules/core-audio.md) → [Reconocimiento de voz con Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) → [Transcripción](03-modules/core-transcription.md) → [Diarización de hablantes](02-fundamentals/04-speaker-diarization.md) → [Diarización](03-modules/core-diarization.md) → [Salida](03-modules/core-output.md) |
| **Entender las partes de IA** (resúmenes, tareas, agentes) | [Modelos de lenguaje](02-fundamentals/05-language-models-local-and-api.md) → [Detalles de la reunión](03-modules/core-details.md) → [Detección de tareas](03-modules/core-task-detection.md) → [Salida › servidor MCP](03-modules/core-output.md) → [Skill para agentes](03-modules/agent-skill.md) |
| **Entender las ventanas** (icono junto al reloj, panel, app) | [Apps de consola con Spectre](02-fundamentals/09-console-apps-with-spectre.md) → [CLI: Program y comandos](03-modules/cli-program-and-commands.md) → [CLI: segundo plano e icono junto al reloj](03-modules/cli-background-and-tray.md) → [WPF y MVVM](02-fundamentals/08-wpf-and-mvvm.md) → [App: shell y servicios](03-modules/app-shell-and-services.md) → [App: páginas](03-modules/app-pages.md) |
| **Entender cómo se construye y se distribuye una release** | [Publicación en .NET](02-fundamentals/06-dotnet-publishing.md) → [Compilar y publicar](05-operations/01-build-and-publish.md) → [CI y release](05-operations/02-ci-and-release.md) → [Instalador](05-operations/03-installer.md) → [Actualizaciones](03-modules/core-updates.md) |

```mermaid
flowchart LR
    subgraph Fundamentals["2. Fundamentos"]
        F1[Audio digital]
        F2[WASAPI]
        F3[Whisper]
        F4[Diarización]
        F5[Modelos de lenguaje]
        F8[WPF y MVVM]
        F9[Spectre.Console]
    end
    subgraph Modules["3. Módulos"]
        M1[Detección]
        M2[Audio]
        M3[Transcripción]
        M4[Diarización]
        M5[Pipeline]
        M6[Detalles]
        M7[CLI]
        M8[App]
        M9[Detección de tareas]
    end
    F1 --> M2
    F2 --> M1
    F2 --> M2
    F3 --> M3
    F4 --> M4
    M1 --> M5
    M2 --> M5
    M3 --> M5
    M4 --> M5
    F5 --> M6
    F5 --> M9
    M9 -.->|acompañante| M5
    F9 --> M7
    F8 --> M8
```

### Lo que necesitas para seguir los ejemplos

Muchas páginas tienen bloques **🧪 Pruébalo** con comandos y pequeños programas. Para ejecutarlos:

| Herramienta | Para qué | Dónde conseguirla |
|---|---|---|
| SDK de .NET 11 | Compilar Earshot y ejecutar los ejemplos en C# con `dotnet run app.cs` (un único archivo `.cs`, sin proyecto) | [Descargar .NET](https://dotnet.microsoft.com/download) |
| PowerShell | Registro, procesos, archivos, hashes | Viene con Windows |
| Una copia de Earshot con su propia carpeta de datos | Probar comandos sin tocar tus reuniones reales: `$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"` | Compilada desde el código fuente ([Compilar y publicar](05-operations/01-build-and-publish.md)) |
| Audacity (opcional) | Ver las pistas WAV, su forma de onda y su espectrograma | [audacityteam.org](https://www.audacityteam.org) |

⚠️ Nunca hagas experimentos con tu `%LOCALAPPDATA%\Earshot` real ni con tu carpeta de transcripciones. Antes,
apunta `EARSHOT_HOME` a una carpeta temporal: así la copia tiene su propia configuración, sus logs, sus grabaciones,
su bloqueo y su `earshot stop`, y no molesta al Earshot instalado.

---

## Mapa de la wiki

### 1. Visión general
| Página | Contenido |
|---|---|
| [Qué hace Earshot](01-overview/01-what-earshot-does.md) | El problema, las garantías, los tres ejecutables, los archivos en el disco, lo que sale a internet |
| [Arquitectura](01-overview/02-architecture.md) | Proyectos, carpetas, convenciones, un único grabador para la CLI y la app, procesos, carpetas de datos |
| [La vida de una reunión](01-overview/03-life-of-a-meeting.md) | Cada paso, en orden, con diagramas |
| [Glosario](01-overview/04-glossary.md) | Términos de audio, de Windows, de aprendizaje automático y de Earshot |

### 2. Fundamentos
| Página | Tema |
|---|---|
| [Audio digital](02-fundamentals/01-digital-audio.md) | Muestreo, PCM, frecuencia de muestreo, canales, remuestreo, relojes, MP3 |
| [Audio de Windows y WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) | Endpoints, captura y loopback, sesiones de audio, el almacén de consentimiento del micrófono, NAudio |
| [Reconocimiento de voz con Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) | El modelo, whisper.cpp, Whisper.net, prompts, decodificación, VAD, runtimes |
| [Diarización de hablantes](02-fundamentals/04-speaker-diarization.md) | Segmentación, embeddings, clustering, sherpa-onnx, ventanas, voces conocidas |
| [Modelos de lenguaje, locales y por API](02-fundamentals/05-language-models-local-and-api.md) | LLMs, llama.cpp, GGUF, APIs de proveedores, `IChatClient` |
| [Publicación en .NET](02-fundamentals/06-dotnet-publishing.md) | Single-file autocontenido, trimming, ReadyToRun, por qué no Native AOT |
| [Concurrencia y procesos](02-fundamentals/07-concurrency-and-processes.md) | Tasks, cancelación, locks, objetos del kernel con nombre, procesos hijos |
| [WPF y MVVM](02-fundamentals/08-wpf-and-mvvm.md) | XAML, binding, MVVM Toolkit, MahApps.Metro |
| [Apps de consola con Spectre](02-fundamentals/09-console-apps-with-spectre.md) | Spectre.Console, comandos, renderizado en vivo, códigos de salida |

### 3. [Módulos](03-modules/README.md)
| Módulo | Responsabilidad |
|---|---|
| [Configuración](03-modules/core-configuration.md) | `config.json`, cada opción, validación, recarga en vivo, carpetas de datos |
| [Detección](03-modules/core-detection.md) | Qué app está usando el micrófono, cuándo empieza y termina una reunión, el título de la reunión |
| [Audio](03-modules/core-audio.md) | Dos pistas alineadas (micrófono y loopback), escritura de WAV, exportación a MP3 |
| [Transcripción](03-modules/core-transcription.md) | Whisper, runtimes y GPU, modelos, VAD, filtros de eco y de alucinaciones, vocabulario |
| [Diarización](03-modules/core-diarization.md) | Distinguir a las personas que hablan, ventanas, voces conocidas |
| [Pipeline](03-modules/core-pipeline.md) | `RecordingEngine`: sesiones, cola, transcripción en vivo, pausa, estado, hook, el acompañante que sigue una reunión |
| [Salida](03-modules/core-output.md) | El archivo de transcripción, la biblioteca y la búsqueda, el servidor MCP |
| [Detalles de la reunión](03-modules/core-details.md) | Asunto, etiquetas, personas y resumen, con un modelo local o con la API de un proveedor |
| [Detección de tareas](03-modules/core-task-detection.md) | Opcional, apagada por defecto: mientras se graba una reunión, las tareas que alguien pidió se vuelven tarjetas; un clic abre una en la app de Codex o de Claude, con el prompt escrito y sin enviar |
| [Plataforma](03-modules/core-platform.md) | Piezas de Win32: bloqueo y señales, atajos de teclado, ventanas, inicio con Windows, almacén de credenciales, procesos hijos |
| [Retención](03-modules/core-retention.md) | Borrar reuniones antiguas de forma segura |
| [Actualizaciones](03-modules/core-updates.md) | Autoactualización desde GitHub Releases |
| [Helpers compartidos](03-modules/core-shared.md) | `AppInfo`, `Log`, `SafeFile`, `JsonCacheFile`, `HashedDownload`, `Durations` |
| [CLI: Program y comandos](03-modules/cli-program-and-commands.md) | `earshot.exe` y cada comando |
| [CLI: segundo plano e icono junto al reloj](03-modules/cli-background-and-tray.md) | El grabador en segundo plano, el icono junto al reloj, el panel |
| [CLI: capturas de pantalla](03-modules/cli-screenshots.md) | `Shift+Win+X` durante una reunión |
| [App: shell y servicios](03-modules/app-shell-and-services.md) | `earshot-app.exe`: arranque, temas, idiomas, comunicación con el grabador |
| [App: páginas](03-modules/app-pages.md) | Cada página de la ventana, su view-model y su vista |
| [Skill para agentes](03-modules/agent-skill.md) | `analyze-meeting`: qué le dice a un agente de IA y cómo se instala; conectar Claude y Codex a las reuniones |

### 4. [Pruebas](04-tests/01-tests.md)

### 5. Operaciones
| Página | Tema |
|---|---|
| [Compilar y publicar](05-operations/01-build-and-publish.md) | Compilar, ejecutar desde el código fuente, publicar los dos ejecutables |
| [CI y release](05-operations/02-ci-and-release.md) | Los tres workflows de GitHub Actions, versiones automáticas, firma de código |
| [Instalador](05-operations/03-installer.md) | El instalador NSIS por usuario |
| [Soporte y resolución de problemas](05-operations/04-support-and-troubleshooting.md) | Logs, estado, transcripciones fallidas, problemas comunes |

### 6. Seguridad y privacidad
| Página | Tema |
|---|---|
| [Modelo de amenazas](06-security-and-privacy/01-threat-model.md) | Qué se protege, de quién y cómo |
| [Puntos de atención](06-security-and-privacy/02-points-of-attention.md) | Observaciones encontradas al escribir esta wiki |

### 7. [Plan de estudio](07-study-plan.md)

### 8. [Conceptos](08-concepts/README.md)
Una página por concepto, explicado desde cero: qué es, por qué existe, una analogía, un ejemplo con valores del
proyecto y dónde aparece en Earshot.

---

## Datos rápidos

| Elemento | Valor |
|---|---|
| Tipo | Programa de Windows con icono junto al reloj + comandos de consola (`earshot.exe`) y una ventana (`earshot-app.exe`) |
| Runtime | .NET 11 (`net11.0-windows`), `win-x64`, ejecutables single-file autocontenidos |
| Proyectos | `Earshot.Core` (sin interfaz), `Earshot.Cli` (Spectre.Console, icono junto al reloj con Windows Forms), `Earshot.App` (WPF, MahApps.Metro, CommunityToolkit.Mvvm) |
| Reconocimiento de voz | whisper.cpp a través de Whisper.net; runtimes CUDA, Vulkan, CPU; modelo predeterminado `large-v3-q5_0` |
| Diarización | sherpa-onnx: segmentación pyannote 3.0 + embeddings WeSpeaker ResNet34 |
| Detalles de la reunión | llama.cpp (`llama-server`) con Qwen 3.5 / Gemma 4, o Anthropic, OpenAI, Google a través de `Microsoft.Extensions.AI` |
| Audio | NAudio (captura y loopback con WASAPI), dos pistas WAV mono de 16 kHz por reunión |
| Carpetas de datos | `%APPDATA%\Earshot\config.json`; `%LOCALAPPDATA%\Earshot` (logs, grabaciones, modelos, voces); transcripciones en `Documents\Earshot\Transcripts`; todo en una sola carpeta con `EARSHOT_HOME` |
| Pruebas | xUnit, `tests/Earshot.Tests` y `tests/Earshot.App.Tests` (553 `[Fact]`/`[Theory]` el 14/12/2026) |
| CI/CD | GitHub Actions: `ci.yml` en cada push y PR; `auto-release.yml` crea el tag de la siguiente versión de parche cuando la CI pasa en `main`; `release.yml` publica los ejecutables, el instalador y sus SHA-256 |
| Distribución | GitHub Releases: `earshot-setup.exe`, `earshot-win-x64.exe`, `earshot-app-win-x64.exe` (+ `.sha256`) |
| Licencia | MIT-0 |

## Convenciones

- Las rutas son relativas a la raíz del repositorio, por ejemplo
  [`src/Earshot.Core/Pipeline/RecordingEngine.cs`](../../../src/Earshot.Core/Pipeline/RecordingEngine.cs).
- Los fragmentos de código son copias del código real, a veces acortadas con `// ...`. Los comentarios de
  documentación XML (`///`) se omiten cuando solo repiten el texto.
- Los diagramas están en [Mermaid](https://mermaid.js.org/), que GitHub renderiza.
- **💡 Analogía** explica un concepto con una comparación. **⚠️ Cuidado** señala trampas.
- **🧪 Pruébalo** propone un comando o un programa corto para observar el concepto en tu equipo.
- Las secciones **"Por dentro"** bajan un nivel más; las secciones **"¿Y si...?"** cubren casos límite.
- Los números marcados como *ilustrativo* solo sirven para hacer concreto un ejemplo; todos los demás se
  comprobaron en el código, en el README o en el historial de git.
- Los enlaces **📚** apuntan a documentación oficial.
- Los términos técnicos enlazan a su página en [Conceptos](08-concepts/README.md). Los recuadros **📖 Desde cero**
  al inicio de una sección dicen qué páginas de conceptos conviene leer antes.
- Las mismas páginas existen en [inglés](../en/README.md) y en [portugués](../pt-BR/README.md), con los mismos
  nombres de archivo, así que un enlace de un idioma se convierte en otro cambiando `es` en la ruta.
