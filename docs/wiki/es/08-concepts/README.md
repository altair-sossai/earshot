# Conceptos

[← Plan de estudio](../07-study-plan.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Una página por concepto, explicado **desde cero**. Todas las páginas tienen la misma forma:

- **En una frase**: la idea, en corto.
- **El problema que resuelve**: por qué existe el concepto.
- **💡 Analogía**: una comparación de la vida cotidiana, y dónde deja de funcionar.
- **Cómo funciona**: la mecánica, con un diagrama o un ejemplo resuelto con valores reales de Earshot.
- **Dónde aparece en Earshot**: las clases que lo usan, con enlaces.
- **🧪 Pruébalo**: un comando o un programa diminuto para verlo en tu propio equipo.
- **Para profundizar**: 📚 documentación oficial.
- **Autoevaluación**: preguntas con las respuestas ocultas.

Las demás páginas de la wiki enlazan aquí cada término técnico la primera vez que aparece, así que puedes leer los
módulos directamente y volver cuando un término te resulte nuevo.

## Por dónde empezar

Si nunca has estudiado audio ni reconocimiento de voz, lee primero estas páginas, en este orden. Son el
vocabulario de toda la wiki:

1. [Muestreo y PCM](sampling-and-pcm.md): qué es en realidad una "pista mono de 16 kHz".
2. [Formato de archivo WAV](wav-file-format.md): cómo se guardan esas muestras en el disco.
3. [RMS y decibelios](rms-and-decibels.md): cómo decide un programa que un tramo de audio es "silencio".
4. [Endpoints y sesiones de audio](audio-endpoints-and-sessions.md): cómo sabe Windows qué app usa el
   micrófono, que es como Earshot se da cuenta de que hay una reunión.
5. [Espectrograma y escala mel](spectrogram-and-mel.md): lo que Whisper "ve" de verdad.
6. [Inferencia de redes neuronales](neural-network-inference.md): qué significa "ejecutar un modelo".
7. [Embeddings y similitud coseno](embeddings-and-cosine-similarity.md) y [Clustering](clustering.md):
   cómo se distinguen las voces.

Después, según el módulo que estés leyendo, elige entre los grupos de abajo.

## Todos los conceptos

| Grupo | Páginas |
|---|---|
| Sonido y archivos de audio | [Muestreo y PCM](sampling-and-pcm.md), [Formato de archivo WAV](wav-file-format.md), [RMS y decibelios](rms-and-decibels.md), [MP3 y compresión de audio](mp3-and-audio-compression.md) |
| Audio en Windows | [Endpoints y sesiones de audio](audio-endpoints-and-sessions.md), [COM interop](com-interop.md), [Registro de Windows](windows-registry.md) |
| Voz y aprendizaje automático | [Espectrograma y escala mel](spectrogram-and-mel.md), [Detección de actividad de voz](voice-activity-detection.md), [Inferencia de redes neuronales](neural-network-inference.md), [Cuantización de modelos](model-quantization.md), [Runtimes de GPU: CUDA y Vulkan](gpu-runtimes-cuda-vulkan.md), [Alucinaciones y eco](hallucinations-and-echo.md) |
| Voces | [Embeddings y similitud coseno](embeddings-and-cosine-similarity.md), [Clustering](clustering.md) |
| Modelos de lenguaje y la red | [Modelos de lenguaje grandes](large-language-models.md), [HTTP y servidores loopback](http-and-loopback-servers.md), [JSON-RPC y MCP](json-rpc-and-mcp.md) |
| Procesos y concurrencia | [Proceso y thread](process-and-thread.md), [Async/await y cancelación](async-await-and-cancellation.md), [Cola productor-consumidor](producer-consumer-queue.md), [Objetos del kernel con nombre](named-kernel-objects.md), [Comunicación entre procesos](inter-process-communication.md), [Job objects](job-objects.md), [Variables de entorno](environment-variables.md) |
| Llamar a Windows | [P/Invoke](p-invoke.md), [Bucle de mensajes y STA](message-loop-and-sta.md), [Atajos de teclado globales](global-hotkeys.md), [Captura de pantalla](screen-capture.md), [Consola y terminal](console-and-terminal.md) |
| Archivos y texto | [Escrituras atómicas de archivos](atomic-file-writes.md), [Markdown y front matter YAML](markdown-and-yaml-front-matter.md), [Normalización de texto y búsqueda](text-normalization-and-search.md) |
| Seguridad | [Hash criptográfico](cryptographic-hash.md), [Administrador de credenciales](credential-manager.md), [Firma de código](code-signing.md) |
| Interfaz de usuario | [Data binding](data-binding.md), [Accesibilidad y UI Automation](accessibility-and-ui-automation.md), [Contraste de color (WCAG)](color-contrast-wcag.md), [Localización y culturas](localization-and-cultures.md) |
| Compilar y distribuir | [IL, JIT y compilación anticipada (ahead-of-time)](il-jit-and-ahead-of-time.md), [Pruebas automatizadas](automated-tests.md), [GitHub Actions](github-actions.md), [Versionado semántico](semantic-versioning.md), [Instaladores por usuario](per-user-installers.md) |

## Cómo se conectan los conceptos

```mermaid
flowchart LR
    PCM[Muestreo y PCM] --> WAV[Formato de archivo WAV]
    PCM --> RMS[RMS y decibelios]
    PCM --> MP3[Compresión MP3]
    RMS --> VAD[Detección de actividad de voz]
    PCM --> SPEC[Espectrograma y mel]
    SPEC --> NN[Inferencia de redes neuronales]
    NN --> Q[Cuantización de modelos]
    NN --> GPU[Runtimes de GPU]
    NN --> EMB[Embeddings y similitud del coseno]
    EMB --> CL[Clustering]
    NN --> HAL[Alucinaciones y eco]
    NN --> LLM[Grandes modelos de lenguaje]
    LLM --> HTTP[Servidores HTTP y de loopback]
    HTTP --> MCP[JSON-RPC y MCP]
    EP[Endpoints y sesiones de audio] --> COM[Interoperabilidad COM]
    EP --> REG[Registro de Windows]
    PT[Proceso y thread] --> AA[Async/await y cancelación]
    AA --> PCQ[Cola productor-consumidor]
    PT --> NKO[Objetos del kernel con nombre]
    NKO --> IPC[Comunicación entre procesos]
    PT --> JOB[Job objects]
    PT --> PINV[P/Invoke]
    PINV --> MSG[Bucle de mensajes y STA]
    MSG --> HK[Atajos de teclado globales]
```
