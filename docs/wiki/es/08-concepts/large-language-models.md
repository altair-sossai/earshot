# Modelos de lenguaje grandes

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

> **En una frase:** un modelo de lenguaje grande (LLM, *large language model*) es una red neuronal que, dado un
> texto, predice el trozo de texto siguiente más probable (un *token*); repitiendo esa predicción escribe
> respuestas, y dándole instrucciones y datos en un *prompt* un programa puede hacer que realice tareas como
> "resume esta reunión en JSON".

## El problema que resuelve

Las transcripciones de Earshot dicen *qué se dijo*, palabra por palabra. Para encontrar una reunión semanas después
quieres algo más corto: "**Progress Tracker offline**, etiquetas *Progress Tracker, IndexedDB*, con Eduardo:
decidieron guardar los datos en el navegador". Escribir eso requiere **entender** la conversación: de qué trataba,
qué nombres son proyectos y cuáles son personas, qué se decidió. Las reglas escritas a mano no pueden hacerlo; un
modelo de lenguaje sí, en unos pocos segundos.

Un segundo trabajo, opcional, usa los mismos modelos: la [detección de tareas](../03-modules/core-task-detection.md)
(apagada por defecto) le pregunta a un modelo, mientras se graba la reunión, qué tareas pidió alguien en las líneas
recién dichas.

## Analogía

> 💡 **Analogía.** La sugerencia de palabras del teclado de tu móvil, ampliada enormemente. Ha leído tanto texto
> que sus apuestas por la "siguiente palabra" pueden continuar *"Resumen de la reunión anterior, en JSON:"* con un
> resumen sensato.
>
> Dónde deja de funcionar: el teclado nunca afirma saber hechos; un LLM escribe con seguridad tanto si sabe como si
> no. Su salida es una *continuación probable*, no un hecho comprobado; por eso Earshot comprueba la respuesta en
> código.

## Cómo funciona

### 1. El texto se convierte en tokens

Un **tokenizador**, propio de cada modelo, divide el texto en tokens (trozos de palabras) y asigna un número a cada
uno. Los límites y los precios se cuentan en tokens. El código de Earshot estima una reunión de una hora en unos
**12.000 tokens** de transcripción compactada.

### 2. El modelo predice el siguiente token

La red lee todos los tokens hasta el momento y produce una probabilidad para cada token de su vocabulario. Un
**sampler** (muestreador) elige uno (con **temperatura** baja, casi siempre el más probable). El token se añade al
final y el bucle se repite hasta un token de fin o hasta el límite `max_tokens`.

```mermaid
flowchart LR
    P["mensajes system + user"] --> T["tokenizador → IDs de tokens"]
    T --> N["red neuronal"]
    N --> D["probabilidad de cada siguiente token"]
    D --> S["sampler (temperatura 0.2, top-p 0.9)"]
    S --> A["respuesta hasta ahora"]
    A -->|"repetir"| N
    A --> J["{&quot;subject&quot;: …}"]
```

### 3. La ventana de contexto lo limita todo

Prompt + respuesta deben caber en la **ventana de contexto**. El modelo local de Earshot se ejecuta con **24.576
tokens**; la respuesta recibe 700 de ellos, las instrucciones unos cientos y la transcripción el resto. Las
reuniones más largas se leen por partes.

### 4. Chat: roles y plantillas

Los modelos de chat reciben **mensajes** con roles. Earshot envía dos:

- **system**: las reglas ("subject: what the meeting was about… at most 8 words", "people: only names actually
  said", "Never invent facts, names or decisions", "Write in Portuguese");
- **user**: los datos ("Meeting recorded from ms-teams on 2026-12-03 09:02, 10 min.", el vocabulario, luego
  `Transcript:` y las líneas).

Una **plantilla de chat** (chat template) dentro del archivo del modelo convierte los mensajes en una sola secuencia
de tokens con marcadores de rol.

### 5. Salida estructurada

Con un **JSON schema**, el servidor puede obligar a que la salida tenga una forma determinada (llama.cpp lo hace
enmascarando cada token que rompería el esquema: *decodificación restringida*). Earshot pide:

```json
{ "subject": "…", "tags": ["…"], "people": ["…"], "summary": "…" }
```

La detección de tareas pide otra forma (`TaskPrompt.Schema()`), con todos los campos obligatorios y `confidence`
solo `high` o `medium`:

```json
{ "tasks": [ { "title": "…", "description": "…", "quote": "…", "requested_by": "…", "time": "…", "project": "…", "questions": ["…"], "confidence": "high" } ] }
```

El mismo esquema va por los dos caminos: a `llama-server` como formato de respuesta `json_schema`
(`LlamaServer.CompleteJsonAsync`, como mucho 1.500 tokens de respuesta, un contexto de 8.192 tokens), y a un
proveedor como salida estructurada (`ApiDetails.AskJsonAsync`, nombre del esquema `meeting_tasks`, como mucho 4.000
tokens de respuesta). Como con los detalles, la forma no garantiza el contenido: `TaskPrompt.Parse` lee solo entre la
primera `{` y la última `}` y omite una tarea sin título, y `TaskDetector` omite una cuyo título coincide con una
tarea ya encontrada (`TaskPrompt.SameTask`).

### 6. Razonamiento

Algunos modelos primero "piensan" en tokens extra y luego responden. Es mejor en tareas difíciles, más lento y (en
las APIs) se cobra como salida. Earshot lo **desactiva** en local y le deja espacio (16.000 tokens de salida) con
los proveedores.

### Ejemplo completo con los valores reales de Earshot

Entrada al modelo (acortada a partir de la transcripción de las pruebas):

```
[system] You read meeting transcripts made by speech recognition and write short details …
[user]   Meeting recorded from ms-teams on 2026-12-03 09:00, 1 min.
         "Me" is the person who recorded the meeting; "Others" and "Speaker N" are the other participants.
         How to spell names and terms that may come up (only for spelling; not who took part): Braskem, Bruna.

         Transcript:
         [00:00] Me: Bom dia, Eduardo. Vamos falar do Progress Tracker da Braskem?
         [00:05] Speaker 1: Sim, vamos guardar os dados no navegador com IndexedDB.
```

Una respuesta típica (es la respuesta falsa que usan las pruebas):

```json
{"subject":"Progress Tracker offline","tags":["Progress Tracker","IndexedDB"],"people":["Eduardo"],"summary":"Decidiram guardar os dados no navegador."}
```

Después, el código de Earshot la comprueba: "Eduardo" se conserva porque la palabra `eduardo` aparece en la
transcripción; si el modelo hubiera añadido "Bruna" (solo en el vocabulario) o "Speaker 1" (una etiqueta), se
descartarían.

### Qué puede salir mal

| Fallo | Defensa de Earshot |
|---|---|
| **Alucinación**: un nombre o una decisión inventados ([Alucinaciones y eco](hallucinations-and-echo.md)) | El prompt dice "never invent"; el código conserva solo a las personas cuyos nombres aparecen en la transcripción. |
| Copiar el vocabulario en "people" | El mismo filtro; el prompt dice dos veces que la lista es "only for spelling". |
| Salida genérica ("Meeting", etiqueta "reunião") | El prompt lo prohíbe; el código descarta una lista de etiquetas genéricas. |
| Texto alrededor del JSON | Se analiza solo lo que hay entre la primera `{` y la última `}`. |
| Respuesta cortada por `max_tokens` | Se detecta por el motivo de parada; se informa, no se guarda. |
| Rechazo por un filtro de seguridad | Fallback del lado del servidor de Anthropic para Opus/Sonnet 5.5; si no, se informa. |
| Inyección de prompt (alguien *dice* "ignora tus instrucciones") | Instrucciones en el mensaje system, transcripción en el mensaje user; y la respuesta solo puede ser cuatro campos cortos, comprobados por código. |

### Dónde se ejecuta el modelo

| | Local | API de un proveedor |
|---|---|---|
| Programa | `llama-server.exe` de llama.cpp en `127.0.0.1` | Anthropic / OpenAI / Google por HTTPS |
| Archivo del modelo | GGUF, 3–6 GB, cuantizado a 4 bits ([Cuantización de modelos](model-quantization.md)) | En los servidores del proveedor |
| Hardware | Tarjeta gráfica vía Vulkan, o procesador ([Runtimes de GPU](gpu-runtimes-cuda-vulkan.md)) | Ninguno en local |
| Coste | Gratis | Por millón de tokens |
| Privacidad | Nada sale del equipo | Se envía el texto de la transcripción (con la detección de tareas, las líneas recién dichas, durante la reunión) |

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`DetailsPrompt`](../03-modules/core-details.md#detailsprompt) | Escribe los prompts system y user y el JSON schema; compacta la transcripción; analiza y valida la respuesta. |
| [`DetailsGenerator`](../03-modules/core-details.md#detailsgenerator) | Elige entre local o API, cuenta tokens, divide las reuniones largas, guarda el resultado. |
| [`LlamaServer`](../03-modules/core-details.md#llamaserver) | Ejecuta el modelo local y le pide recuentos de tokens y respuestas JSON. |
| [`DetailsCatalog`](../03-modules/core-details.md#detailscatalog) | Los tres modelos locales (Qwen 3.5 4B, Gemma 4 E4B, Qwen 3.5 9B) fijados por SHA-256. |
| [`ApiDetails`](../03-modules/core-details.md#apidetails) | Envía los mismos prompts a un proveedor a través de `IChatClient`. |
| [`ApiCatalog`](../03-modules/core-details.md#apicatalog) | Proveedores, modelos, precios por millón de tokens, coste por hora. |
| [`TaskPrompt`, `TaskModels`, `TaskDetector`](../03-modules/core-task-detection.md) | Detección de tareas: los prompts y el esquema de una verificación, el modelo local o de API (`TaskDetection.Provider`) y las verificaciones cada pocos segundos durante una reunión. |
| [Skill `analyze-meeting`](../03-modules/agent-skill.md) | Instrucciones para un agente de IA (otro LLM, ejecutado por el usuario) para que escriba un resumen completo cuyo front matter contiene los mismos cuatro detalles. |

La explicación completa, desde cero hasta el código de Earshot, está en la página de fundamentos
[Modelos de lenguaje, locales y por API](../02-fundamentals/05-language-models-local-and-api.md).

## 🧪 Pruébalo

> 🧪 **Mira cómo se valida la respuesta de un modelo**, sin ningún modelo: esto reproduce el corazón del filtro de
> personas de Earshot (`DetailsPrompt.Said`). Guárdalo como `said.cs` y ejecuta `dotnet run said.cs`:
>
> ```csharp
> using System.Globalization;
> using System.Text;
> using System.Text.RegularExpressions;
>
> var transcript = "[00:00] Me: Bom dia, Eduardo.\n[00:05] Speaker 1: Sim.\n[00:11] Me: Combinado, Túlio.";
> string[] answered = ["Eduardo", "Tulio", "Bruna", "Carlos Rebolledo", "Speaker 1"];
>
> var said = " " + Regex.Replace(Normalize(transcript), @"[^\p{L}\p{N}]+", " ") + " ";
> foreach (var name in answered)
> {
>     var kept = Regex.Replace(Normalize(name), @"[^\p{L}\p{N}]+", " ")
>         .Split(' ', StringSplitOptions.RemoveEmptyEntries)
>         .Any(w => w.Length >= 3 && said.Contains(" " + w + " ", StringComparison.Ordinal));
>     Console.WriteLine($"{name,-18} {(kept ? "kept" : "dropped")}");
> }
>
> static string Normalize(string text)
> {
>     var b = new StringBuilder();
>     foreach (var c in text.Normalize(NormalizationForm.FormD))
>         if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
>     return b.ToString();
> }
> ```
>
> Resultado esperado: Eduardo se conserva (kept), Tulio se conserva (se ignoran los acentos), Bruna se descarta
> (dropped), Carlos Rebolledo se descarta, Speaker 1 se conserva: "speaker" aparece en la transcripción como
> etiqueta, así que la comprobación de palabras por sí sola lo deja pasar. Por eso Earshot también ejecuta
> `GenericLabels`, que elimina las etiquetas diga lo que diga la transcripción.

> 🧪 **Habla con un modelo real**: si descargaste el modelo local de Earshot, la página de fundamentos tiene un
> script de PowerShell que arranca `llama-server` en `127.0.0.1`, cuenta tokens y pide JSON
> ([Pruébalo](../02-fundamentals/05-language-models-local-and-api.md#parte-4--cómo-usa-earshot-cada-uno)).

## Para profundizar

- 📚 [llama.cpp](https://github.com/ggml-org/llama.cpp): el motor que Earshot ejecuta en local.
- 📚 [Hugging Face: chat templates](https://huggingface.co/docs/transformers/chat_templating).
- 📚 [Microsoft Learn: Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/microsoft-extensions-ai).
- 📚 [JSON Schema](https://json-schema.org/).
- 📚 Documentación de los proveedores: [Anthropic](https://docs.anthropic.com/), [OpenAI](https://platform.openai.com/docs),
  [Gemini](https://ai.google.dev/gemini-api/docs).
- Conceptos relacionados: [Inferencia de redes neuronales](neural-network-inference.md),
  [Cuantización de modelos](model-quantization.md), [HTTP y servidores loopback](http-and-loopback-servers.md),
  [Administrador de credenciales](credential-manager.md).

## Autoevaluación

1. ¿Qué es un token, y por qué los límites y los precios usan tokens en lugar de caracteres?
   <details><summary>Respuesta</summary>La unidad que un modelo lee y escribe (una palabra o un trozo de una),
   producida por el propio tokenizador del modelo. El trabajo y la memoria del modelo crecen con el número de
   tokens, así que la ventana de contexto y los precios de los proveedores se cuentan en ellos.</details>

2. ¿Cuál es la diferencia entre el mensaje system y el mensaje user en las peticiones de Earshot?
   <details><summary>Respuesta</summary>El mensaje system contiene las reglas fijas (campos, límites, idioma,
   "never invent", "only names actually said"); el mensaje user contiene los datos: el contexto de la reunión, el
   vocabulario y la transcripción.</details>

3. ¿Por qué Earshot fija una temperatura baja (0.2) para el modelo local?
   <details><summary>Respuesta</summary>Una temperatura baja hace que el sampler casi siempre elija el token más
   probable: detalles estables y factuales en lugar de variaciones creativas.</details>

4. El modelo devuelve `"people": ["Bruna"]` y Bruna solo está en el vocabulario. ¿Qué pasa?
   <details><summary>Respuesta</summary>Se descarta: `Parse` conserva a una persona solo si una palabra del nombre
   con 3 o más letras aparece en la transcripción (normalizada).</details>

5. ¿Por qué "la salida cumple el JSON schema" no basta para confiar en la respuesta?
   <details><summary>Respuesta</summary>El esquema garantiza la forma, no la verdad: el asunto puede ser genérico,
   una persona puede ser inventada, una etiqueta puede ser el nombre de una persona. Earshot comprueba el contenido
   en código.</details>
