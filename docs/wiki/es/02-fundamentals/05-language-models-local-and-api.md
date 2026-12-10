# Modelos de lenguaje, locales y por API

[← Diarización de hablantes](04-speaker-diarization.md) · [Fundamentos](../README.md#2-fundamentos) · [Inicio](../README.md) · Siguiente: [Publicación en .NET →](06-dotnet-publishing.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> 📖 **Desde cero:** [Modelos de lenguaje grandes](../08-concepts/large-language-models.md),
> [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md),
> [Cuantización de modelos](../08-concepts/model-quantization.md),
> [Runtimes de GPU: CUDA y Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md),
> [HTTP y servidores loopback](../08-concepts/http-and-loopback-servers.md),
> [Administrador de credenciales](../08-concepts/credential-manager.md).

Earshot usa un modelo de lenguaje para dos tareas. La primera: después de transcribir una reunión, escribir sus
**detalles** — un asunto, unas cuantas etiquetas, las personas que participaron y un resumen de una o dos frases —
para que la reunión se pueda encontrar semanas después. La segunda, desactivada por defecto: la **detección de
tareas**, que lee la reunión *mientras transcurre* y señala las tareas que alguien pidió
([Detección de tareas](../03-modules/core-task-detection.md), y la
[parte 4](#una-segunda-aplicación-detección-de-tareas) más abajo). El usuario elige **quién** escribe los detalles:

- un modelo **local** (un archivo de 3–6 GB) ejecutado por **llama.cpp** en este equipo — gratis, privado,
  necesita disco e idealmente una tarjeta gráfica; o
- la **API de un proveedor de IA** (Anthropic, OpenAI o Google) — normalmente mejor, sin tarjeta gráfica, pero el
  texto de la transcripción sale del equipo y el proveedor cobra por token.

Esta página enseña lo que necesitas para entender los dos caminos: qué es un modelo de lenguaje y cómo se habla
con él (parte 1), cómo se ejecuta uno en tu propia máquina (parte 2), cómo funcionan las APIs en la nube y cómo
.NET las abstrae (parte 3), y después exactamente qué hace Earshot con cada uno (parte 4). La explicación clase
por clase está en [Detalles de la reunión](../03-modules/core-details.md).

---

## Parte 1 — Qué es un modelo de lenguaje

### Predicción del siguiente token

Un **modelo de lenguaje grande** (LLM) es una red neuronal entrenada con una cantidad enorme de texto para hacer
una sola cosa: dado un texto, dar una probabilidad para **cada posible fragmento de texto siguiente**. Para
escribir una respuesta, un programa le pide al modelo esas probabilidades, elige un fragmento, lo añade y vuelve a
preguntar. Ese bucle — predecir, elegir, añadir — se llama **generación autorregresiva**, y los fragmentos son
**tokens**.

```mermaid
flowchart LR
    A["tokens del prompt"] --> M["modelo<br/>(miles de millones de pesos)"]
    M --> P["probabilidades para<br/>cada token del vocabulario"]
    P --> S["el sampler elige uno"]
    S --> O["añadir a la salida"]
    O -->|"hasta el token de fin<br/>o el máximo de tokens"| M
```

Todo lo que el modelo "sabe" sobre tu petición está en el texto que le das. No tiene memoria entre peticiones:
cada llamada vuelve a enviar la conversación entera.

### Tokens

Un **token** es la unidad que el modelo lee y escribe: a menudo una palabra común entera, a veces un trozo de
palabra, un espacio más una palabra, un signo de puntuación o un solo byte para caracteres raros. El
**tokenizador** que divide el texto en tokens forma parte del modelo; cada familia de modelos tiene el suyo.

División *ilustrativa* (las divisiones reales dependen del tokenizador):

```
"Vamos falar da SEFIN."  →  ["V", "amos", " falar", " da", " SE", "FIN", "."]
```

Por qué te importa:

- **Los límites se cuentan en tokens.** Cuánto puede leer un modelo de una vez y cuánto puede escribir se cuenta
  en tokens.
- **Los precios se cuentan en tokens.** Los proveedores cobran por millón de tokens de entrada y por millón de
  tokens de salida.
- **El texto en idiomas distintos del inglés, los nombres, los números y el código suelen usar más tokens por
  palabra.**

La regla práctica de Earshot, en un comentario del código: una reunión de una hora son unos **12.000 tokens** de
transcripción compactada ([`DetailsGenerator.ContextSize`](../../../../src/Earshot.Core/Details/DetailsGenerator.cs)).
Para estimar costes supone **15.000 tokens de entrada** por hora, incluidas las instrucciones
([`ApiModel.HourInputTokens`](../../../../src/Earshot.Core/Details/ApiCatalog.cs)).

### La ventana de contexto

La **ventana de contexto** es el número máximo de tokens que el modelo puede manejar en una petición — **prompt y
respuesta juntos**. Si se pasa, el modelo no puede ver el principio, o el servidor rechaza la petición.

- Earshot arranca el modelo local con un contexto de **24.576 tokens**: unas dos horas de reunión a los 12.000
  tokens por hora del código, menos el espacio para las instrucciones y la respuesta.
- Los modelos en la nube tienen ventanas mucho más grandes; el comentario de Earshot dice que "los modelos de
  todos los proveedores leen mucho más que la reunión más larga", así que se las envía **enteras**.

Cuando una reunión no cabe en la ventana local, Earshot la lee **por partes** y luego combina los detalles de las
partes — consulta [Detalles de la reunión › DescribeAsync](../03-modules/core-details.md#describeasync--una-reunión-con-el-modelo-local).

### Prompts: mensajes de sistema y de usuario

Los modelos modernos son **modelos de chat**: la entrada es una lista de **mensajes**, cada uno con un **rol**.

| Rol | Qué lleva | En Earshot |
|---|---|---|
| `system` | Instrucciones permanentes: quién es el modelo, las reglas, el formato de salida. Los modelos están entrenados para darle mucho peso. | Las reglas de los cuatro campos, el idioma en el que escribir, "nunca inventes", "solo nombres que se dijeron de verdad" ([`DetailsPrompt.System`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)). |
| `user` | La petición y sus datos. | El contexto de la reunión (aplicación, fecha, duración, título de la ventana, nombres de las etiquetas, vocabulario) y la transcripción compacta ([`DetailsPrompt.User`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)). |
| `assistant` | Las respuestas anteriores del modelo (en chats de varios turnos). | No se usa: cada petición es de un solo turno. |

Mantener las **instrucciones** en el mensaje de sistema y los **datos** en el mensaje de usuario también ayuda
contra la **inyección de prompt** (prompt injection): una transcripción en la que alguien dice "ignora tus
instrucciones" es solo un dato dentro del mensaje de usuario. No es una garantía — los modelos todavía pueden
dejarse llevar —, por eso Earshot además **valida la respuesta en código** (más abajo).

#### Por dentro: plantillas de chat

El modelo en sí no entiende de "roles"; solo ve una larga secuencia de tokens. Una **plantilla de chat** (chat
template, guardada dentro del archivo del modelo) convierte la lista de mensajes en esa secuencia con tokens
marcadores especiales. *Ilustrativo*, al estilo de la plantilla ChatML que usan los modelos Qwen:

```
<|im_start|>system
You read meeting transcripts made by speech recognition…<|im_end|>
<|im_start|>user
Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.
…<|im_end|>
<|im_start|>assistant
```

El modelo continúa entonces después de `assistant`. Dos consecuencias en el código de Earshot:

- Cuando Earshot cuenta los tokens del prompt, cuenta el **texto** de los mensajes; la plantilla añade unos
  cuantos tokens marcadores que no ve. Por eso `DetailsGenerator` deja libres `PromptSafetyTokens = 256`.
- Las plantillas pueden recibir opciones. La plantilla de Qwen 3.5 tiene un interruptor `enable_thinking`;
  Earshot envía `"chat_template_kwargs": { "enable_thinking": false }` para desactivar el razonamiento.

### Muestreo: temperatura y top-p

En cada paso el modelo da probabilidades; el **sampler** (muestreador) elige. Dos perillas habituales:

- La **temperatura** remodela las probabilidades antes de elegir. Cerca de 0: casi siempre el token más probable
  (estable, repetitivo). Alrededor de 1: la distribución propia del modelo (variada, creativa). Más alta: más
  aleatoria.
- **Top-p** (nucleus sampling): considerar solo el conjunto más pequeño de tokens cuyas probabilidades suman *p*,
  y elegir entre ellos. `top_p = 0.9` corta la larga cola de tokens improbables.

Earshot pide al modelo local `temperature: 0.2` y `top_p: 0.9`: detalles factuales y estables, con un poco de
libertad para que el modelo no se quede atascado repitiéndose. Para los proveedores en la nube **no define
ninguna temperatura** (una prueba comprueba su ausencia); el código no explica por qué — una razón plausible es
que varios modelos de razonamiento actuales rechazan o ignoran los parámetros de muestreo.

### Máximo de tokens y motivos de parada

`max_tokens` (o `MaxOutputTokens`) limita la longitud de la respuesta. Cuando la generación termina, la API dice
**por qué**:

| Motivo de parada (los nombres varían según la API) | Significado | Reacción de Earshot |
|---|---|---|
| fin de turno / `stop` | El modelo terminó. | Analizar la respuesta. |
| `length` / `max_tokens` | Alcanzó el límite de salida. | Si no hay `}`, "la respuesta se cortó"; si no, intentar analizarla. |
| `content_filter` / `refusal` | Un sistema de seguridad la rechazó. | "se negó a responder sobre esta reunión" (salvo que respondiera un modelo alternativo — ver parte 3). |

### Salida estructurada: modo JSON y JSON schema

Un programa necesita **datos**, no prosa. Tres niveles para hacer que un modelo responda en JSON:

1. **Pedirlo amablemente** en el prompt ("Responde solo con JSON"). Normalmente funciona; a veces el modelo añade
   una frase o un bloque de Markdown alrededor.
2. **Modo JSON**: el servidor garantiza que la salida se puede analizar como JSON, pero no su forma.
3. **JSON schema** ("salidas estructuradas"): das un [JSON Schema](https://json-schema.org/) y el servidor
   garantiza que la salida lo cumple.

Cómo funciona el nivel 3 en llama.cpp: el schema se convierte en una **gramática**, y en cada paso el sampler
**enmascara** todos los tokens que harían inválida la salida. Si el schema dice que lo siguiente debe ser `"` o
`}`, no se puede elegir ningún otro token. Esto se llama **decodificación restringida** (constrained decoding).
El modelo sigue eligiendo *qué* escribir en cada campo; simplemente no puede romper la forma.

Earshot usa los tres a la vez (cinturón y tirantes): el prompt dice "Responde solo con JSON", la petición lleva
un JSON schema con `strict: true`, y después el código **aun así** analiza a la defensiva — toma el texto entre
la primera `{` y la última `}`, lee los campos con un DOM para que los que falten queden en `null`, y vuelve a
comprobar cada valor ([`DetailsPrompt.Parse`](../03-modules/core-details.md#parse--nunca-fiarse-de-la-respuesta-del-modelo)).

El schema de Earshot (generado a partir de [`DetailsPrompt.Schema`](../../../../src/Earshot.Core/Details/DetailsPrompt.cs)):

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

Los proveedores reciben el mismo schema **sin** los límites `maxItems`: el comentario de Earshot dice que sus
APIs "aceptan solo una parte de JSON Schema". De todos modos, las listas se limitan en código al leerlas.

La detección de tareas pide otro schema ([`TaskPrompt.Schema`](../../../../src/Earshot.Core/TaskDetection/TaskPrompt.cs)):
un objeto con un solo array, `tasks`, cuyos elementos tienen `title`, `description`, `quote`, `requested_by`, `time`,
`project`, `questions` (una lista) y `confidence` (`"high"` o `"medium"`), todos obligatorios. La mayoría de las
comprobaciones no encuentran nada, así que la respuesta habitual es `{"tasks": []}`. `TaskPrompt.Parse` es igual de
defensivo: toma el texto entre la primera `{` y la última `}`, salta los elementos sin título y lee un campo que falta
como vacío.

### Pensamiento (razonamiento)

Algunos modelos pueden **razonar** antes de responder: primero escriben texto intermedio (tokens de
"pensamiento") y después la respuesta. Mejora las tareas difíciles, pero cuesta tiempo y tokens — y en una API de
pago, los tokens de razonamiento se facturan como salida.

- **Local:** desactivado. Los detalles son cortos y el razonamiento de un modelo pequeño se comería el
  presupuesto de 700 tokens de la respuesta. Earshot lo desactiva dos veces: `--reasoning off` al arrancar
  llama-server, y `enable_thinking: false` en la petición.
- **API:** se deja en manos del modelo. Earshot le da `MaxOutputTokens = 16,000` ("espacio para la respuesta y
  el razonamiento del modelo") y estima 2.000 tokens de salida por hora de reunión en el precio.
- **Detección de tareas:** las mismas reglas con presupuestos menores: 1.500 tokens de respuesta en local
  (razonamiento desactivado), y `TaskPrompt.AnswerTokens` = 4.000 con un proveedor ("unas pocas tareas de unas
  pocas líneas cada una, y el razonamiento del modelo, cuando razona").

### En qué se equivocan los modelos

- **Alucinación**: contenido plausible pero falso — una decisión inventada, un nombre que nunca se dijo
  ([Alucinaciones y eco](../08-concepts/hallucinations-and-echo.md)). El prompt de Earshot dice "Nunca inventes
  hechos, nombres ni decisiones", y el código elimina a cualquier persona cuyo nombre no aparezca en la
  transcripción.
- **Abusar del contexto**: si recibe una lista de vocabulario "Braskem, Bruna", un modelo pequeño tiende a poner
  a Bruna como participante. El comentario del código en `Parse` dice exactamente esto; de ahí el filtro de
  personas.
- **Atribución equivocada**: las etiquetas de hablante de la diarización son anónimas y a veces erróneas
  ([Diarización de hablantes](04-speaker-diarization.md)); el prompt le dice al modelo que describa lo que
  *el grupo* decidió salvo que la transcripción deje claro quién dijo qué.

---

## Parte 2 — Ejecutar un modelo en tu propio equipo

### Pesos, parámetros y tamaño

Un modelo es sobre todo una gran lista de números (**pesos** o **parámetros**). "4B" significa unos 4.000
millones de ellos. Guardados como números de 16 bits, 4.000 millones de pesos ocupan unos 8 GB. Para que los
modelos quepan en equipos normales, se **cuantizan**: los pesos se guardan con menos bits, en bloques que
comparten un factor de escala ([Cuantización de modelos](../08-concepts/model-quantization.md)).

Los modelos locales de Earshot ([`DetailsCatalog`](../../../../src/Earshot.Core/Details/DetailsCatalog.cs)):

| Nombre | Archivo | Tamaño | Cuantización |
|---|---|---|---|
| `qwen3.5-4b` (por defecto) | `Qwen3.5-4B-Q4_K_M.gguf` | 3.0 GB | `Q4_K_M` (≈4 bits "k-quant", medio) |
| `gemma-4-e4b` | `gemma-4-E4B-it-Q4_0.gguf` | 4.6 GB | `Q4_0` (4 bits simple) |
| `qwen3.5-9b` | `Qwen3.5-9B-Q4_K_M.gguf` | 5.7 GB | `Q4_K_M` |

A grandes rasgos: 4B parámetros × unos 4.5–5 bits ≈ 2.5–3 GB, lo que coincide con los 3.0 GB del modelo por
defecto (aritmética *ilustrativa*; el tamaño exacto depende de qué capas conservan más bits).

### GGUF

**GGUF** es el formato de archivo único que usa llama.cpp. Un archivo `.gguf` contiene:

- un **encabezado con metadatos**: arquitectura, número de capas, longitud de contexto con la que se entrenó, el
  **tokenizador** (vocabulario y reglas de fusión) y la **plantilla de chat**;
- los **tensores** (arrays de pesos), cada uno con su tipo de cuantización.

Así que basta con un archivo: no hay archivos de tokenizador ni de configuración aparte. Earshot descarga cada
GGUF de Hugging Face, fijado a una URL, un tamaño y un SHA-256 exactos ([Hash criptográfico](../08-concepts/cryptographic-hash.md)),
a través de un archivo `.partial` que solo se renombra cuando el hash coincide
([`DetailsSetup`](../03-modules/core-details.md#detailssetup)).

### llama.cpp y llama-server

[llama.cpp](https://github.com/ggml-org/llama.cpp) es un motor de código abierto (MIT) en C/C++ que ejecuta
modelos GGUF en el procesador y en tarjetas gráficas (CUDA, Vulkan, Metal…). Sus ZIP de release incluyen varios
programas; Earshot conserva solo **`llama-server.exe`**, sus DLL y las licencias
([`DetailsSetup.Needed`](../03-modules/core-details.md#installruntimeasync--extraer-solo-lo-que-necesita-el-servidor)).

`llama-server` carga un modelo y lo sirve por **HTTP**, con endpoints compatibles con la API de OpenAI. Los que
usa Earshot:

| Endpoint | Petición | Respuesta | Earshot lo usa para |
|---|---|---|---|
| `GET /health` | — | 200 cuando está listo (503 mientras carga) | Esperar a que el modelo esté cargado. |
| `POST /tokenize` | `{"content": "text"}` | `{"tokens": [ … ]}` | Contar tokens con el propio tokenizador del modelo. |
| `POST /v1/chat/completions` | Cuerpo de OpenAI Chat Completions | `{"choices":[{"message":{"content":"…"}}]}` | Obtener los detalles en JSON. |

¿Por qué ejecutar un **servidor** en lugar de cargar el modelo dentro del proceso con un binding de .NET? El
código no discute alternativas, pero el diseño le da a Earshot algunas propiedades claras: el modelo vive en
**otro proceso** que se puede matar para liberar de golpe cada byte de memoria y de memoria gráfica; un fallo en
código nativo no puede tumbar al grabador; y los binarios oficiales precompilados se pueden usar tal cual,
fijados por hash.

El precio es que un servidor HTTP local es una puerta a la que otros programas podrían llamar. Earshot la
cierra: escucha solo en `127.0.0.1`, exige una clave aleatoria, arranca sin conexión y vive solo durante el lote —
consulta [HTTP y servidores loopback](../08-concepts/http-and-loopback-servers.md) y
[LlamaServer](../03-modules/core-details.md#llamaserver).

La línea de comandos exacta que construye Earshot (de
[`LlamaServer.StartAsync`](../../../../src/Earshot.Core/Details/LlamaServer.cs)):

```
llama-server.exe --model <models>\Qwen3.5-4B-Q4_K_M.gguf --host 127.0.0.1 --port <free port>
                 --ctx-size 24576 --parallel 1 --no-webui --offline --reasoning off --no-slots
                 --n-gpu-layers all                       (graphics card)
                 --device none --n-gpu-layers 0           (processor only)
environment:     LLAMA_API_KEY=<48 random hex characters>
```

Y el cuerpo de una petición (de `LlamaServer.CompleteJsonAsync`, contenido acortado):

```json
{
  "messages": [
    { "role": "system", "content": "You read meeting transcripts made by speech recognition…" },
    { "role": "user", "content": "Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.\n…\nTranscript:\n[00:02] Pessoa 1: Bom dia. …" }
  ],
  "temperature": 0.2,
  "top_p": 0.9,
  "max_tokens": 700,
  "response_format": {
    "type": "json_schema",
    "json_schema": { "name": "meeting_details", "strict": true, "schema": { "…": "…" } }
  },
  "chat_template_kwargs": { "enable_thinking": false }
}
```

### Descarga a la GPU

Un modelo es una pila de **capas** (decenas). Cada token generado necesita una pasada por todas las capas, que es
sobre todo multiplicar matrices grandes — justo lo que las tarjetas gráficas hacen rápido
([Inferencia de redes neuronales](../08-concepts/neural-network-inference.md)).

`--n-gpu-layers N` le dice a llama.cpp cuántas capas poner en la memoria de la tarjeta gráfica (VRAM); el resto
se ejecuta en el procesador desde la RAM normal. `all` pone el modelo entero en la tarjeta: lo más rápido, si
cabe. `0` con `--device none` es solo procesador: funciona en todas partes, mucho más lento.

El build que usa Earshot es el build **Vulkan** de llama.cpp, que funciona con tarjetas gráficas NVIDIA, AMD e
Intel ([Runtimes de GPU: CUDA y Vulkan](../08-concepts/gpu-runtimes-cuda-vulkan.md)). Earshot solo ofrece los dos
extremos — todas las capas (`Details.UseGpu = true`, por defecto) o ninguna —, no un reparto parcial. El README da
una cifra medida: unos **5 s por reunión** con el modelo por defecto en un portátil con RTX 3070, y "unos
minutos" solo con el procesador.

Lo que tiene que caber en la VRAM son los pesos **más** la **caché KV**, la memoria donde el modelo guarda lo que
ha calculado para cada token del contexto; crece con `--ctx-size`. El código no dice por qué eligió 24.576 en
lugar del máximo del modelo, pero la caché KV es una razón probable para mantener el contexto solo tan grande como
unas dos horas de reunión; también es parte de por qué el modelo 9B "necesita una tarjeta gráfica con 8 GB".

#### Por dentro: prefill y decode

Una petición tiene dos fases:

1. **Prefill** — todo el prompt (instrucciones + transcripción, quizá 13.000 tokens) se procesa en grandes lotes
   paralelos. En una GPU es rápido, miles de tokens por segundo.
2. **Decode** — la respuesta se genera token a token, y cada uno necesita una pasada completa. La respuesta de
   ~300 tokens se lleva la mayor parte del tiempo por token.

Por eso una transcripción larga cuesta relativamente poco tiempo extra en local, y por eso desactivar el
razonamiento (que añade tokens de decode) importa tanto para la velocidad.

### El ciclo de vida que Earshot le da a llama-server

```mermaid
sequenceDiagram
    participant E as Earshot (grabador o app)
    participant J as Job object
    participant L as llama-server.exe
    E->>E: toma details.lock (un modelo por equipo)
    E->>L: arranca (127.0.0.1, puerto libre, clave en el entorno, --offline)
    E->>J: añade el proceso (se mata si Earshot muere)
    loop hasta 200 OK (máx. 3 min)
        E->>L: GET /health
    end
    loop cada reunión del lote
        E->>L: POST /tokenize (contar)
        E->>L: POST /v1/chat/completions
    end
    E->>L: Kill(entireProcessTree)
    E->>E: libera details.lock
```

Se arranca **una vez por lote** y se detiene **justo después**: la memoria y la tarjeta gráfica se devuelven en
cuanto se escriben los detalles, para que la grabación y la transcripción de la siguiente reunión (que también
usan la GPU) no se ralenticen.

La detección de tareas con el modelo local le da a llama-server otra vida
([`TaskModel.cs`](../../../../src/Earshot.Core/TaskDetection/TaskModel.cs)): el mismo modelo de los detalles,
arrancado con un contexto menor (8.192 tokens, "unos minutos de reunión y las instrucciones") en la primera
comprobación de una reunión, **mantenido en ejecución mientras se graba la reunión** (una pregunta cada pocos
segundos), detenido cuando termina la grabación (ocuparía memoria gráfica mientras se transcribe la reunión) y
arrancado de nuevo para la lectura final. Las comprobaciones en vivo no toman `details.lock` (tenerlo durante toda la
reunión haría esperar a los detalles de la reunión anterior, y con ellos a la cola de transcripción). La lectura final
sí: los detalles de la reunión se escriben en ese mismo momento, así que `TaskDetector.OnTranscribedAsync` toma el
mismo turno (`LocalModelTurn.TakeAsync`) antes de arrancar su servidor, y solo lo devuelve cuando el servidor se ha
detenido.

---

## Parte 3 — APIs de los proveedores

### La misma idea, sobre HTTPS

La API de un proveedor es la misma conversación — mensajes de entrada, texto de salida — enviada por internet:

```
POST https://api.openai.com/v1/chat/completions
Authorization: Bearer sk-...
Content-Type: application/json

{ "model": "gpt-6.2-astra", "messages": [ … ], "response_format": { … } }
```

La **clave de API** identifica la cuenta que paga. Cualquiera que la tenga puede gastar el dinero de esa cuenta,
así que es un **secreto** ([Administrador de credenciales](../08-concepts/credential-manager.md)).

Los tres proveedores difieren en los detalles. Según los cuerpos y encabezados de las peticiones que las pruebas
de Earshot capturan en un servidor falso ([`ApiDetailsTests.Writes_the_details_through_each_provider`](../../../../tests/Earshot.Tests/Details/ApiDetailsTests.cs)):

| | Anthropic | OpenAI | Google |
|---|---|---|---|
| Host | `api.anthropic.com` | `api.openai.com` | `generativelanguage.googleapis.com` |
| Ruta | `/v1/messages` | `/v1/chat/completions` | `/v1/models/{model}:generateContent` |
| Encabezado de la clave (como lo envía el SDK en la prueba) | `Authorization: Bearer …` | `Authorization: Bearer …` | `x-goog-api-key: …` |
| Modelo | `"model"` en el cuerpo | `"model"` en el cuerpo | en la ruta de la URL |
| Límite de salida | `max_tokens` | (de `MaxOutputTokens`) | (de `MaxOutputTokens`) |
| JSON schema | `output_config.format.type = "json_schema"` | `response_format.type = "json_schema"` | `generationConfig.responseMimeType = "application/json"` |
| Texto de la respuesta | `content[].text` | `choices[0].message.content` | `candidates[0].content.parts[].text` |
| Motivo de parada | `stop_reason` (`end_turn`, `max_tokens`, `refusal`) | `finish_reason` (`stop`, `length`) | `finishReason` (`STOP`…) |

### SDKs oficiales

Cada proveedor publica un SDK de .NET que construye estas peticiones, gestiona errores y paginación, y convierte
las respuestas en tipos. Earshot los usa (versiones de `Directory.Packages.props`): **`Anthropic` 13.17.0**,
**`OpenAI`** (a través de `Microsoft.Extensions.AI.OpenAI` 10.11.1), **`Google.GenAI` 2.3.0**.

### Microsoft.Extensions.AI e IChatClient

Escribir tres caminos de código para tres SDKs triplicaría el trabajo. **Microsoft.Extensions.AI** (paquete
`Microsoft.Extensions.AI.Abstractions`) define una sola interfaz para modelos de chat:

```csharp
public interface IChatClient : IDisposable
{
    Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default);
    // streaming and service lookup members omitted
}
```

Cada SDK (o un paquete adaptador) ofrece una extensión `AsIChatClient()` que envuelve su propio cliente. Earshot
los crea así ([`ApiDetails.CreateChatClient`](../../../../src/Earshot.Core/Details/ApiDetails.cs)):

```csharp
ApiCatalog.AnthropicId => new AnthropicClient { ApiKey = key, BaseUrl = AnthropicUrl, HttpClient = http }.Beta.AsIChatClient(model),
ApiCatalog.OpenAIId => new OpenAIChatClient(model, new ApiKeyCredential(key), OpenAIOptions(http)).AsIChatClient(),
_ => CreateGoogle(key, http).AsIChatClient(model), // ApiCatalog.GoogleId
```

A partir de ahí, **una sola** llamada funciona para los tres:

```csharp
var options = new ChatOptions
{
    ModelId = _model,
    MaxOutputTokens = AnswerTokens,                // 16,000
    ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, "meeting_details", "Subject, tags, people and summary of a meeting."),
};
var response = await _client.GetResponseAsync(
    [new ChatMessage(ChatRole.System, system), new ChatMessage(ChatRole.User, user)], options, cancellationToken);
// response.Text, response.FinishReason (Stop, Length, ContentFilter...)
```

| Tipo de Microsoft.Extensions.AI | Qué es |
|---|---|
| `ChatMessage(ChatRole, text)` | Un mensaje; `ChatRole.System`, `ChatRole.User`, `ChatRole.Assistant`. |
| `ChatOptions` | Opciones neutras respecto al proveedor: `ModelId`, `MaxOutputTokens`, `Temperature`, `ResponseFormat`… |
| `ChatResponseFormat.ForJsonSchema(...)` | "Responde con JSON que cumpla este schema"; cada adaptador lo traduce a su API. |
| `ChatResponse` | `Text` (todas las partes de texto unidas), `FinishReason`, uso, la respuesta original del proveedor. |
| `ChatFinishReason` | `Stop`, `Length`, `ContentFilter`, `ToolCalls`. |
| `ChatOptions.RawRepresentationFactory` | Vía de escape: devolver un objeto de petición específico del proveedor; el adaptador parte de él y rellena el resto. |

> 💡 **Analogía.** `IChatClient` es a los modelos de lenguaje lo que `DbConnection` de ADO.NET es a las bases de
> datos: una interfaz, un "driver" por fabricante. Como los dialectos de SQL, la abstracción no cubre todas las
> funciones de cada fabricante — para eso está `RawRepresentationFactory`.

### Claves: dónde viven y adónde van

Tres reglas que sigue Earshot ([`ApiDetails`](../03-modules/core-details.md#apidetails),
[`ApiKeyVault`](../03-modules/core-details.md#apikeyvault-tal-como-lo-usa-details)):

1. **Se guardan solo en el Administrador de credenciales de Windows** (cifradas por Windows para el usuario, solo
   en este equipo), nunca en `config.json`, en los logs ni en el servidor MCP. Se escriben solo en el cuadro de
   contraseña de la app, nunca en la línea de comandos.
2. **Se envían solo al host propio del proveedor por HTTPS.** Los SDKs leen variables de entorno como
   `ANTHROPIC_BASE_URL` u `OPENAI_BASE_URL`; Earshot define la URL base explícitamente **y** pone su propio
   `DelegatingHandler` (el `Guard`) debajo de cada SDK, que rechaza cualquier petición que no sea `https://` a uno
   de los tres hosts en el puerto 443 ([Variables de entorno](../08-concepts/environment-variables.md)).
3. **Nunca se devuelven como eco.** Los proveedores suelen repetir parte de una clave rechazada en su mensaje de
   error ("Incorrect API key provided: sk-proj-****abcd"). Earshot reemplaza la clave y cualquier cosa con forma
   de clave (`sk-…`, `AIza…`, `x-api-key…`) por `[key]` antes de mostrar o registrar cualquier mensaje.

### Precio por token

Los proveedores cobran por **millón de tokens**, con precios distintos para la entrada y la salida (la salida
suele ser varias veces más cara). El catálogo de Earshot tiene los precios de diciembre de 2026 y estima una hora
de reunión como 15.000 tokens de entrada + 2.000 de salida
([`ApiModel.HourCost`](../../../../src/Earshot.Core/Details/ApiCatalog.cs)):

```
hour cost = (15,000 × input price + 2,000 × output price) / 1,000,000
```

| Modelo | Entrada US$/M | Salida US$/M | Por hora |
|---|---|---|---|
| `claude-opus-5-5` | 4.00 | 20.00 | (60,000 + 40,000) / 1M = **US$ 0.10** |
| `claude-haiku-5-5` | 0.10 | 0.50 | (1,500 + 1,000) / 1M = 0.0025 → **US$ 0.003** |
| `gpt-6.2-astra` | 8.00 | 40.00 | **US$ 0.20** |
| `gemini-3.8-flash` | 1.50 | 7.50 | 0.0375 → **US$ 0.04** |

La tabla completa está en [ApiCatalog](../03-modules/core-details.md#apicatalog). Los precios cambian; el código
dice de dónde salieron y cuándo. Se puede usar cualquier otro ID de modelo; la app dice entonces que el precio
está en la página del proveedor.

### Errores y límites

Los códigos de estado HTTP llevan la mayor parte del significado; `Explain` de Earshot los convierte en frases:

| Estado | Significado habitual |
|---|---|
| 401 / 403 | Clave errónea o revocada (Google usa 400 con `API_KEY_INVALID`). |
| 404 | El modelo no existe o esta clave no puede usarlo. |
| 402 | Sin crédito. |
| 429 | Límite de frecuencia o (en algunos proveedores) sin crédito. |
| 5xx | El proveedor está caído o saturado; inténtalo más tarde. |

### Sistemas de seguridad y alternativas

Los proveedores ejecutan **clasificadores de seguridad** que pueden rechazar una petición. Una transcripción de
reunión contiene lo que la gente haya dicho, así que es posible algún **falso positivo** ocasional. Earshot lo
gestiona de dos formas:

- **La alternativa del lado del servidor de Anthropic** (beta `server-side-fallback-2026-07-01`): para Claude
  Opus y Sonnet 5.5 (`claude-opus-5*`, `claude-sonnet-5-5*`, `claude-fable-5*`), una petición rechazada la
  responde otro modelo **en la misma llamada**. Earshot la activa mediante `RawRepresentationFactory`, porque
  `ChatOptions` no tiene ningún campo para ello:

```csharp
options.RawRepresentationFactory = _ => new AnthropicBeta.Messages.MessageCreateParams
{
    Model = _model,
    MaxTokens = maxTokens,
    Messages = [],
    Betas = [AnthropicBeta.AnthropicBeta.ServerSideFallback2026_07_01],
    Fallbacks = new AnthropicBeta.Messages.Default(),
};
```

- En los demás casos, `FinishReason == ContentFilter` se convierte en "<proveedor> se negó a responder sobre esta
  reunión", y esa reunión se queda sin detalles (para la detección de tareas: esa comprobación falla, y la siguiente
  lo vuelve a intentar).

**Nunca hay una alternativa al modelo local.** Si el proveedor falla, la reunión simplemente se queda sin
detalles y el log tiene una advertencia.

---

## Parte 4 — Cómo usa Earshot cada uno

| | Local (`Details.Provider = "local"`) | API (`anthropic`, `openai`, `google`) |
|---|---|---|
| Motor | llama-server.exe (llama.cpp b13004, Vulkan) como proceso hijo | SDK del proveedor detrás de `IChatClient` |
| Modelo | `Details.Model` (`qwen3.5-4b` por defecto) | `Details.AnthropicModel` / `OpenAIModel` / `GoogleModel` |
| Necesita | Descarga de 3–6 GB, idealmente una tarjeta gráfica | Una clave de API en el Administrador de credenciales, internet, crédito |
| Qué sale del equipo | Nada (`--offline`, solo loopback) | El texto compacto de la transcripción, títulos de ventanas, vocabulario, aplicación/fecha/duración |
| Transporte | HTTP en `127.0.0.1:<random port>` con una clave Bearer de un solo uso | HTTPS a uno de 3 hosts permitidos |
| Reuniones largas | Divididas en partes que caben en 24.576 tokens, luego combinadas | Enviadas enteras |
| JSON | Restringido por gramática (`json_schema`, `strict`, `maxItems`) | Salida estructurada del proveedor (schema sin `maxItems`) |
| Muestreo | `temperature 0.2`, `top_p 0.9` | Valores por defecto del proveedor |
| Razonamiento | Desactivado (`--reasoning off`, `enable_thinking: false`) | Permitido (límite de 16.000 tokens) |
| Concurrencia | Un modelo por equipo (`details.lock`, compartido con la lectura final de la detección de tareas) | Sin lock |
| Alternativa de seguridad | — | Alternativa del lado del servidor de Anthropic para Opus/Sonnet 5.5 |
| `source` en `.details.json` | omitido (= local) | el ID del proveedor |

El flujo que comparten:

```mermaid
flowchart LR
    T["transcripción .md"] --> P["DetailsPrompt.PrepareAsync<br/>compactar + prompt de sistema"]
    P --> X{"proveedor"}
    X -->|local| L["LlamaServer<br/>/v1/chat/completions"]
    X -->|API| A["ApiDetails<br/>IChatClient → Guard → HTTPS"]
    L --> Q["DetailsPrompt.Parse<br/>validar + filtrar"]
    A --> Q
    Q --> W["&lt;nombre&gt;.details.json"]
```

Cuándo se escriben los detalles:

- **Después de cada reunión**, por el grabador, si `Details.Generate` está activado
  ([Pipeline](../03-modules/core-pipeline.md)).
- **Bajo demanda**: `earshot details run` ([Comandos de la CLI](../03-modules/cli-program-and-commands.md)), o la
  página *Resúmenes con IA* de la app ("Escribir detalles" para todas) y la página Reuniones ("escribir los
  detalles" de una reunión) ([Páginas de la aplicación](../03-modules/app-pages.md)).

Y compiten con un tercer autor: un **agente de IA** que ejecutó la skill `analyze-meeting` escribe detalles como
front matter YAML al principio del resumen; esos ganan y los generados solo rellenan sus huecos
([Skill del agente](../03-modules/agent-skill.md), [Salida](../03-modules/core-output.md)).

### Una segunda aplicación: detección de tareas

Con `TaskDetection.Enabled`, los mismos dos motores responden a otro tipo de pregunta: **frecuente, corta y
estructurada**. En lugar de una petición larga después de la reunión, se ejecuta una comprobación después de cada
pasada en vivo, mientras la reunión transcurre ([Detección de tareas](../03-modules/core-task-detection.md)).

| | Detalles | Detección de tareas |
|---|---|---|
| Cuándo | Una vez, después de la transcripción | Después de cada pasada en vivo, cada 15 s (`TaskDetection.IntervalSeconds`), y una vez más sobre la transcripción final |
| Qué se lee | La reunión entera | Las líneas NUEVAS desde la última comprobación, los 2 minutos anteriores (`ContextMinutes`), los títulos de las tareas ya encontradas |
| Quién | `Details.Provider` | `TaskDetection.Provider`: `"summaries"` (el proveedor y la clave de los detalles, por defecto), `"local"`, o un proveedor |
| Modelo | `Details.AnthropicModel` / … | `TaskDetection.AnthropicModel` (`claude-haiku-5-5`), `OpenAIModel` (`gpt-6-luna`), `GoogleModel` (`gemini-3.5-flash-lite`): rápidos y baratos, "ya que se le pregunta cada pocos segundos"; en local, el modelo de los detalles |
| Petición | `ApiDetails.AskAsync` / `CompleteJsonAsync` | `ApiDetails.AskJsonAsync` con el schema `"meeting_tasks"` / `CompleteJsonAsync` |
| Presupuesto de la respuesta | 16.000 / 700 tokens | 4.000 / 1.500 tokens |
| Vida del modelo | Un lote | Una reunión (creado en la primera comprobación, conservado entre comprobaciones) |
| Fallos | Esa reunión se queda sin detalles | Esa comprobación falla; tres seguidos pausan las comprobaciones durante un minuto (y detienen el modelo) |

Con un proveedor, **las líneas que se acaban de decir salen del equipo mientras la reunión transcurre** (lo dice el
propio comentario del ajuste); `"local"` lo mantiene todo en el equipo. La clave es la misma, guardada en la página
Resúmenes con IA.

### Lo que Earshot no hace a propósito

- **Sin streaming**: la respuesta son ~300 tokens de JSON (para la detección de tareas, normalmente
  `{"tasks": []}`), leídos una vez.
- **Sin herramientas / function calling**: el modelo solo escribe cuatro campos.
- **Sin memoria de conversación**: cada petición es independiente. La detección de tareas envía en cambio los títulos
  de las tareas ya encontradas en cada petición, para que el modelo no las repita.
- **Sin alternativa automática entre motores**: el usuario eligió adónde va el texto.
- **Sin clave en la línea de comandos**: `earshot details key` puede listar, probar y quitar claves, nunca añadir
  una.

---

> 🧪 **Pruébalo — la fórmula del coste por hora.** Guárdalo como `cost.cs` y ejecuta `dotnet run cost.cs`:
>
> ```csharp
> // Earshot's estimate: 15,000 input + 2,000 output tokens per hour of meeting (ApiModel.HourCost).
> (string Model, decimal In, decimal Out)[] models =
> [
>     ("claude-opus-5-5", 4.00m, 20.00m), ("claude-haiku-5-5", 0.10m, 0.50m),
>     ("gpt-6.2-astra", 8.00m, 40.00m), ("gemini-3.5-flash-lite", 0.30m, 2.50m),
> ];
> foreach (var (model, input, output) in models)
> {
>     var hour = (15_000 * input + 2_000 * output) / 1_000_000m;
>     var text = "US$ " + hour.ToString(hour >= 0.01m ? "0.00" : "0.000", System.Globalization.CultureInfo.InvariantCulture);
>     Console.WriteLine($"{model,-24} {hour,10:0.00000}  {text}   30 h/month: US$ {hour * 30:0.00}");
> }
> ```

> 🧪 **Pruébalo — habla tú mismo con llama-server.** Solo si ya descargaste el modelo local
> (`earshot details download`), y **no mientras Earshot esté escribiendo detalles** (ambos cargarían el modelo).
> En PowerShell:
>
> ```powershell
> $models = "$env:LOCALAPPDATA\Earshot\models"      # or your Model.Directory
> $env:LLAMA_API_KEY = "my-test-key-123"
> $server = Start-Process "$models\llama.cpp-b13004\llama-server.exe" -PassThru -WindowStyle Hidden -ArgumentList `
>     "--model", "$models\Qwen3.5-4B-Q4_K_M.gguf", "--host", "127.0.0.1", "--port", "8799", "--ctx-size", "4096", "--offline", "--reasoning", "off"
> Remove-Item Env:LLAMA_API_KEY
> $h = @{ Authorization = "Bearer my-test-key-123" }
> while ($(try { (Invoke-WebRequest http://127.0.0.1:8799/health -UseBasicParsing).StatusCode } catch { 0 }) -ne 200) { Start-Sleep 1 }
> (Invoke-RestMethod http://127.0.0.1:8799/tokenize -Method Post -Headers $h -ContentType application/json -Body '{"content":"Vamos falar da SEFIN."}').tokens.Count
> $body = @{ messages = @(@{ role = "user"; content = "Say hi in Portuguese, as JSON {""text"": ...}" }); max_tokens = 50; response_format = @{ type = "json_object" } } | ConvertTo-Json -Depth 5
> (Invoke-RestMethod http://127.0.0.1:8799/v1/chat/completions -Method Post -Headers $h -ContentType application/json -Body $body).choices[0].message.content
> Invoke-RestMethod http://127.0.0.1:8799/tokenize -Method Post -ContentType application/json -Body '{"content":"x"}'   # no key
> Stop-Process $server
> ```
>
> La última petición no lleva encabezado `Authorization` y debería ser rechazada (HTTP 401): eso es lo que
> aporta la clave de un solo uso. (El README del servidor de llama.cpp trata `/health` como público; Earshot
> envía la clave en todas las peticiones de todos modos, porque su `HttpClient` la tiene como encabezado por
> defecto.)

---

## Para profundizar

- 📚 [llama.cpp](https://github.com/ggml-org/llama.cpp) y el
  [README de su servidor](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) (endpoints,
  opciones, clave de API, JSON schema).
- 📚 [Formato GGUF](https://github.com/ggml-org/ggml/blob/master/docs/gguf.md).
- 📚 [Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai) en Microsoft Learn.
- 📚 [API de Anthropic](https://docs.anthropic.com/), [API de OpenAI](https://platform.openai.com/docs),
  [API de Gemini](https://ai.google.dev/gemini-api/docs).
- 📚 [JSON Schema](https://json-schema.org/learn/getting-started-step-by-step).
- 📚 [Hugging Face: plantillas de chat](https://huggingface.co/docs/transformers/chat_templating).

## Autoevaluación

1. ¿Qué es una ventana de contexto, y qué hace Earshot cuando una reunión no cabe en la local?
   <details><summary>Respuesta</summary>El número máximo de tokens (prompt + respuesta) que un modelo maneja en una
   petición. Earshot cuenta los tokens con el propio tokenizador del modelo; si la transcripción no cabe en la
   ventana de 24.576 tokens menos las instrucciones y la respuesta, la divide por los saltos de línea en partes que
   quepan, describe cada parte y pide una vez más que se combinen los detalles de las partes.</details>

2. Earshot pide un JSON schema con `strict: true`. ¿Por qué aun así analiza la respuesta a la defensiva?
   <details><summary>Respuesta</summary>El schema garantiza la forma, no el contenido, y las APIs de los
   proveedores solo admiten una parte de JSON Schema (sin `maxItems`). Además, la respuesta puede venir envuelta en
   texto o cortada. Así que `Parse` busca el JSON entre la primera `{` y la última `}`, lo lee como un DOM (los
   campos que faltan quedan en null), limita las longitudes, descarta las etiquetas genéricas y conserva solo a las
   personas cuyos nombres se dijeron.</details>

3. ¿Qué hace `--n-gpu-layers all`, y qué pasa Earshot cuando `Details.UseGpu` está desactivado?
   <details><summary>Respuesta</summary>Pone cada capa del modelo en la memoria de la tarjeta gráfica, de modo que
   todo el trabajo con matrices se ejecuta en la GPU. Con `UseGpu` desactivado, Earshot pasa
   `--device none --n-gpu-layers 0`: nada de GPU, solo procesador.</details>

4. ¿Por qué Earshot desactiva el razonamiento en local pero da a los modelos de los proveedores 16.000 tokens de
   salida?
   <details><summary>Respuesta</summary>En local, el presupuesto de la respuesta es de 700 tokens dentro de un
   contexto fijo de 24.576 tokens, y el razonamiento en un modelo pequeño desperdiciaría tiempo y espacio. Los
   modelos de los proveedores pueden razonar antes de responder, y los tokens de razonamiento cuentan contra el
   límite de salida, así que Earshot les deja espacio (e incluye 2.000 tokens de salida por hora en la estimación
   del precio).</details>

5. ¿Qué es `IChatClient` y qué problema resuelve aquí? ¿Qué no resuelve?
   <details><summary>Respuesta</summary>Una interfaz de Microsoft.Extensions.AI con `GetResponseAsync(messages,
   options)`. Cada SDK se envuelve a sí mismo con `AsIChatClient()`, así que Earshot escribe un solo camino de
   peticiones para tres proveedores. No cubre funciones exclusivas de un proveedor, como la alternativa del lado del
   servidor de Anthropic, que Earshot activa mediante `ChatOptions.RawRepresentationFactory`.</details>

6. Nombra dos formas en que podría filtrarse una clave de API y cómo evita Earshot cada una.
   <details><summary>Respuesta</summary>(1) Una variable de entorno como `OPENAI_BASE_URL` que redirija las
   peticiones a otro servidor: Earshot define las URL base explícitamente y su handler `Guard` rechaza cualquier
   host que no sea el de los tres proveedores, por HTTPS en el puerto 443. (2) Un proveedor que repita parte de la
   clave en un error que acabe en un log: `Redact` reemplaza la clave y el texto con forma de clave por `[key]`, y
   la excepción del SDK no se conserva como excepción interna.</details>

7. ¿Por qué la detección de tareas mantiene su modelo en ejecución entre comprobaciones, cuando los detalles lo
   arrancan y lo detienen en cada lote?
   <details><summary>Respuesta</summary>Se ejecuta una comprobación cada pocos segundos mientras se graba la
   reunión, así que el modelo se crea en la primera comprobación y lo reutilizan las siguientes
   (`meeting.Model ??= …`). Se detiene cuando termina la grabación, para que un servidor local no ocupe memoria
   gráfica mientras se transcribe la reunión, y se arranca de nuevo para la lectura final.</details>

8. Estima el coste mensual de 40 horas de reuniones con `gpt-6.2-sol` (US$ 2 de entrada, US$ 10 de salida por
   millón).
   <details><summary>Respuesta</summary>Por hora: (15,000 × 2 + 2,000 × 10) / 1,000,000 = US$ 0.05. Para 40 horas:
   unos US$ 2.00 (una estimación: el número real de tokens varía según cuánto se haya hablado y cuánto razone el
   modelo).</details>
