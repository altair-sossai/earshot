# Diarización de hablantes

[← Reconocimiento de voz con Whisper](03-speech-recognition-with-whisper.md) · [Inicio](../README.md) · Siguiente: [Modelos de lenguaje, locales y por API →](05-language-models-local-and-api.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Esta página enseña la diarización de hablantes desde cero y luego muestra exactamente cómo Earshot hace cada
paso. El código se explica clase por clase en [Diarización](../03-modules/core-diarization.md).

> 📖 **Desde cero:** [Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md),
> [Clustering](../08-concepts/clustering.md), [Inferencia de redes neuronales](../08-concepts/neural-network-inference.md).

## 1. El problema

Whisper escribe *qué* se dijo, no *quién* lo dijo. Earshot ya separa **a ti** de **todos los demás** sin coste
alguno, porque tu micrófono y el sonido del equipo se graban como dos pistas
([Audio](../03-modules/core-audio.md)). Pero en una llamada con cuatro colegas, la pista "Others" mezcla a los
cuatro.

La **diarización de hablantes** responde: *¿quién habló cuándo?* Su salida es una lista de **turnos**:

```
0:00:03.0 – 0:00:05.5   speaker 0
0:00:05.5 – 0:00:08.0   speaker 1
0:00:08.4 – 0:00:12.1   speaker 0
```

Los hablantes son **anónimos**: "speaker 0" solo significa "la misma voz que los otros turnos etiquetados 0".
Ponerle un *nombre* a una voz es una tarea aparte, el **reconocimiento de hablantes**, que necesita voces
aprendidas de antemano.

> 💡 **Analogía.** Imagina que ordenas un montón de cartas sin firma en pilas según la letra, sin saber quién
> las escribió. Puedes decir "estas cinco son de la misma persona", pero no quién es esa persona. Si alguien te
> da una carta firmada por Ana, entonces puedes etiquetar la pila que coincide. La analogía deja de funcionar con
> el solapamiento: dos personas hablando a la vez son como una carta escrita por dos manos.

## 2. Los tres pasos clásicos

```mermaid
flowchart LR
    A[audio] --> B["1. Segmentación<br/>¿dónde hay habla?<br/>¿dónde cambia quien habla?"]
    B --> C["2. Embeddings<br/>una huella de voz por fragmento"]
    C --> D["3. Clustering<br/>agrupar huellas parecidas"]
    D --> E[turnos: inicio, fin, hablante]
```

### Paso 1 — Segmentación (pyannote segmentation 3.0)

La primera red responde, cada pocos milisegundos: *¿está hablando alguien? ¿Es la misma persona que justo antes,
una nueva o dos a la vez?*

Earshot usa **pyannote segmentation 3.0** (`pyannote-segmentation-3-0.onnx`, licencia MIT), del proyecto
[pyannote.audio](https://github.com/pyannote/pyannote-audio). Mira **ventanas de 10 segundos** de audio a 16 kHz
y, para cada fotograma corto, dice cuáles de hasta **3 hablantes locales** están activos, permitiendo **como
máximo 2 a la vez**. Lo hace con una salida "powerset": en lugar de tres respuestas sí/no, elige una de 7 clases
(nadie, A, B, C, A+B, A+C, B+C). Las ventanas se deslizan por el audio y se solapan, así que cada momento se ve
varias veces; los resultados se combinan.

El "hablante local A" de una ventana de 10 segundos no tiene nada que ver con el "hablante local A" de la
siguiente: la segmentación solo separa voces *dentro* de una ventana. Conectarlas a lo largo de todo el audio es
el trabajo de los pasos 2 y 3.

### Paso 2 — Embeddings de hablante (WeSpeaker ResNet34)

Un **embedding** (aquí: una **huella de voz**) es una lista de números, un vector, producido por una red neuronal
entrenada para que:

- dos grabaciones de la **misma** voz den vectores que apunten casi en la **misma dirección**;
- voces **distintas** den vectores que apunten en direcciones distintas;
- lo que se dice y el volumen importen lo menos posible.

Earshot usa un modelo **WeSpeaker ResNet34** entrenado con **VoxCeleb** (miles de voces de famosos sacadas de
entrevistas), archivo `wespeaker_en_voxceleb_resnet34.onnx` (CC BY 4.0). "ResNet34" es la forma de la red: una
red convolucional residual de 34 capas, la misma familia que se usa para imágenes, aquí aplicada a un
espectrograma de la voz.

Cuánto se parecen dos huellas se mide con la **similitud del coseno**: el coseno del ángulo entre los vectores.
1 = misma dirección (misma voz, muy probablemente), 0 = sin relación, negativo = opuestos. Consulta
[Embeddings y similitud coseno](../08-concepts/embeddings-and-cosine-similarity.md).

Dentro del pipeline de sherpa-onnx, se calcula una huella para cada ventana de segmentación de 10 segundos y
cada hablante local activo en ella, a partir de los fotogramas en los que ese hablante habla solo (los
fotogramas solapados se dejan fuera). (Estas ventanas de segmentación de 10 segundos son internas de sherpa-onnx;
no son las ventanas de diarización de 10 *minutos* de Earshot de la sección 4.)

### Paso 3 — Clustering y el umbral

Ahora hay una bolsa de huellas, muchas por cada persona real. El **clustering** (agrupamiento) las agrupa sin
saber cuántos grupos hay. sherpa-onnx usa **clustering jerárquico aglomerativo**:

1. Empieza con cada huella en su propio clúster.
2. Fusiona repetidamente los dos clústeres más cercanos.
3. Se detiene según una de estas reglas:
   - un **número conocido** de clústeres (`num_clusters` > 0): se detiene cuando quedan esos;
   - un **umbral**: se detiene cuando los clústeres más cercanos están más lejos que el umbral.

"Distancia" aquí es la **distancia del coseno** = 1 − similitud del coseno. sherpa-onnx usa **enlace completo**
(complete linkage): la distancia entre dos clústeres es la distancia entre sus dos miembros *menos* parecidos,
así que un clúster solo crece cuando *todos* los que están en él están cerca.

El umbral es la perilla principal. Earshot lo expone como `Transcription.DiarizationThreshold` (por defecto 0.5):

| Umbral | Efecto |
|---|---|
| más bajo (p. ej. 0.3) | la fusión se detiene antes → **más** hablantes (una persona puede quedar dividida en dos) |
| más alto (p. ej. 0.8) | la fusión llega más lejos → **menos** hablantes (dos personas pueden quedar fusionadas) |

Consulta [Clustering](../08-concepts/clustering.md) para ver un ejemplo resuelto.

### Por dentro: limpiar los turnos

Después del clustering, cada fotograma tiene un hablante. Dos reglas pequeñas hacen que los turnos sean legibles
(valores de Earshot):

- `MinDurationOn = 0.3 s`: los segmentos de habla más cortos que esto se descartan (una tos, un "mm").
- `MinDurationOff = 0.5 s`: un hueco más corto que esto entre dos segmentos del **mismo** hablante se cierra.

## 3. sherpa-onnx

**sherpa-onnx** (del proyecto k2-fsa, el equipo de "next-gen Kaldi") es una biblioteca en C++ que ejecuta
modelos de voz (reconocimiento, VAD, diarización, embeddings de hablante) con **ONNX Runtime**, el motor de
Microsoft para ejecutar redes neuronales guardadas en el formato **ONNX** (Open Neural Network Exchange: un
formato de archivo portable para modelos entrenados). Incluye un paquete .NET, `org.k2fsa.sherpa.onnx` (Earshot
usa la 2.0.3), con las bibliotecas nativas dentro.

Para la diarización ofrece `OfflineSpeakerDiarization`, que hace los tres pasos:

| Tipo de sherpa-onnx | Earshot lo usa para |
|---|---|
| `OfflineSpeakerDiarizationConfig` | rutas de los modelos, threads, proveedor `"cpu"`, clustering (`NumClusters`, `Threshold`), `MinDurationOn/Off` |
| `OfflineSpeakerDiarization.ProcessWithCallback(samples, callback, arg)` | diarizar una ventana; el callback informa del progreso |
| `SpeakerEmbeddingExtractor` / `CreateStream` / `AcceptWaveform` / `Compute` | una huella de voz a partir de tramos elegidos de una pista |

"Offline" significa que ve de una vez todo el audio que recibe (no un flujo en vivo). Todo se ejecuta
**localmente en la CPU**; no se envía nada a ninguna parte.

## 4. Diarización por ventanas y enlace de ventanas por huella de voz

Diarizar una pista entera de 75 minutos de una vez tardaba *"unos 8 minutos"* después de terminar la reunión
(commit `5ca507b`), y solo puede empezar cuando la reunión ha terminado. En cambio, Earshot corta la pista en
**ventanas** de `Transcription.DiarizationWindowMinutes` (por defecto **10 minutos**), diariza cada ventana **en
cuanto se graba** (en segundo plano, con pocos threads, junto a la transcripción en vivo) y después **enlaza**
los hablantes de las ventanas.

```mermaid
flowchart TB
    subgraph W1["ventana 0–10 min"]
        a0["hablante 0"]
        a1["hablante 1"]
    end
    subgraph W2["ventana 10–20 min"]
        b0["hablante 0"]
        b1["hablante 1"]
        b2["hablante 2"]
    end
    subgraph W3["ventana 20–25 min"]
        c0["hablante 0"]
    end
    a0 -- "cos 0.91" --- b1
    a1 -- "cos 0.88" --- b0
    b1 -- "cos 0.86" --- c0
    M["reunión: Speaker 1 = a0+b1+c0<br/>Speaker 2 = a1+b0<br/>Speaker 3 = b2"]
```

(Similitudes *ilustrativas*.)

El problema: los números de hablante son **locales a cada ventana**. El hablante 0 de la ventana 1 puede ser el
hablante 1 de la ventana 2. La solución:

1. Cuando se diariza una ventana, se toma una **huella de voz de cada uno de sus hablantes** (a partir de hasta
   60 s de sus turnos más largos; con una alternativa más débil para alguien que apenas habló).
2. Al final, se ejecuta un segundo **clustering aglomerativo** pequeño sobre todas las huellas (ventana,
   hablante) (`SpeakerLinker`):
   - similitud del coseno media entre grupos (enlace medio, average linkage);
   - **nunca se unen dos hablantes de la misma ventana** (la diarización ya los distinguió ahí);
   - se detiene cuando el mejor par queda por debajo de la **similitud de enlace** (`1.2 − DiarizationThreshold`,
     o sea 0.7 por defecto) o, cuando `Transcription.Speakers` está definido, cuando quedan esos hablantes.

Resultados registrados en el commit `5ca507b`, sobre copias de tres llamadas reales (10, 23 y 75 minutos):

- Después de la llamada de 75 minutos, la transcripción estaba lista **99 s** después de que terminara (en lugar
  de unos 12 minutos); después de la de 23 minutos, 61 s.
- Los hablantes **coincidieron con la diarización de la pista entera en el 100 %, el 84 % y el 87 % del habla**,
  *"más o menos lo mismo que produce un pequeño cambio de ajustes (un paso de ventana de 0.15 en lugar de 0.1:
  99 %, 89 %, 87 %)"*.
- *"Se probaron y descartaron modelos de embedding más rápidos y más threads: ganaban menos de 1.5x y separaban a
  las personas."*

Poner `DiarizationWindowMinutes = 0` restaura la diarización de la pista entera después de la reunión.

## 5. De los turnos a las líneas de la transcripción

Los segmentos de Whisper y los turnos de la diarización se producen por separado y no coinciden exactamente.
`SpeakerAssigner` asigna a cada segmento de Whisper **el hablante cuyos turnos más se solapan con él** (sumando
los solapamientos por hablante), o el turno más cercano dentro de 1 s cuando nada se solapa; si no, la línea
conserva la etiqueta genérica "Others".

Después, los hablantes se numeran **por orden de primera aparición en la transcripción**: la primera persona
remota que habla es "Speaker 1" (`Output.SpeakerLabelTemplate`, por defecto `Speaker {n}`). En la pista del
micrófono de una llamada, las personas que están en la sala contigo pasan a ser "Me / Speaker 1".

## 6. Reconocer voces conocidas

La diarización da hablantes anónimos. Para ponerles nombre, Earshot mantiene una pequeña **biblioteca de voces**
(`%LOCALAPPDATA%\Earshot\voices.json`): para cada persona, una o más huellas de voz. **Solo huellas, nunca
audio**, y solo en este equipo (README, "Who is speaking?").

```mermaid
sequenceDiagram
    participant D as pista diarizada
    participant R as SpeakerRecognizer
    participant L as VoiceLibrary
    D->>R: turnos por hablante
    R->>R: Sample: turnos más largos ≥ 1 s, hasta 60 s
    R->>R: Embed → huella por hablante (necesita ≥ 3 s)
    R->>L: Similarity(voz, huella) para cada par
    R->>R: conservar pares ≥ VoiceThreshold (0.95), los más parecidos primero, uno a uno
    R-->>D: hablante 2 → "Ana"
```

- La huella de cada hablante se compara con la **huella media** de cada persona conocida (coseno).
- Los pares por debajo de `Transcription.VoiceThreshold` (por defecto **0.95**) se ignoran. *"Calibrado con
  llamadas reales: a partir de 0.95 nadie recibió un nombre equivocado; por debajo, personas distintas empezaron
  a recibirlo."* (`EarshotOptions.cs`, commit `99ef93c`).
- La correspondencia es **uno a uno, los más parecidos primero**: una persona da nombre como máximo a un
  hablante por pista.
- Los hablantes con nombre no usan número: "Ana", "Speaker 1", "Speaker 2".

Después de la diarización, la huella de cada hablante también **se guarda con la reunión**
(`others.wav.voices.json`, por etiqueta), para que más tarde se pueda enseñar una voz a partir de esa reunión
exactamente como la vio el reconocimiento.

### Enseñar una voz

Dos formas (README):

```powershell
earshot voices add Ana --transcript E:\Earshot\2026-12-04\1400-ms-teams.md --speaker "Speaker 2"
earshot voices add Ana --audio ana.m4a     # 20 s or more of that person
```

A partir de una transcripción, `VoiceTeacher`:

1. encuentra la carpeta de audio de la reunión a partir del encabezado de la transcripción (`audio:`) y elige
   `me.wav` u `others.wav`;
2. usa la huella guardada con la reunión para esa etiqueta, si la hay (no hacen falta modelos);
3. si no, lee las líneas de ese hablante (cada una hasta la línea siguiente, como máximo 20 s), encuentra el
   habla real dentro de ellas con un detector de energía (uniendo pausas de menos de 0.3 s entre palabras) y
   calcula una huella a partir de hasta 60 s;
4. la añade a la biblioteca, avisando si la nueva huella ya está muy cerca de la de otra persona.

A partir de un clip, convierte el archivo a 16 kHz mono y calcula una huella con sus primeros 60 s.

Una segunda muestra de otra reunión hace el reconocimiento más fiable: las huellas de la persona se promedian.

## 7. Cómo lo hace Earshot: resumen

| Paso | Quién | Ajuste |
|---|---|---|
| Elegir pistas | `SessionTranscriber.DiarizationTargets` | `Diarization` (Others), `DiarizeMicrophone` (Me) |
| Cortar en ventanas | `SherpaSpeakerDiarizer.Windows` | `DiarizationWindowMinutes` (10) |
| Diarizar una ventana | sherpa-onnx `OfflineSpeakerDiarization` | `DiarizationThreshold` (0.5), `Speakers` (0 = automático) |
| Diarizar mientras se graba | `LiveTranscription` → `Prediarize` | `WhileRecording` |
| Cachear ventanas | `DiarizationCache` (`*.diarization.json`) | clave = ajustes + tamaños de los modelos |
| Enlazar ventanas | `SpeakerLinker` | similitud de enlace `1.2 − threshold` |
| Líneas → hablantes | `SpeakerAssigner` | `SpeakerLabelTemplate` |
| Nombres | `SpeakerRecognizer` + `VoiceLibrary` | `VoiceThreshold` (0.95) |
| Guardar huellas | `MeetingVoices` (`*.voices.json`) | — |
| Enseñar | `VoiceTeacher` | — |

Si algo de la diarización falla, la transcripción se escribe igualmente con las etiquetas genéricas: *"Un fallo
de diarización nunca hace perder la transcripción"* (`SessionTranscriber.Diarize`).

## 8. Límites

- **Habla solapada:** la segmentación permite dos hablantes a la vez, pero Whisper escribe un solo flujo de
  texto, y una línea recibe un solo hablante.
- Las **voces parecidas** pueden fusionarse; **una misma voz en condiciones muy distintas** (auriculares y
  después el micrófono del portátil) puede dividirse.
- Las **intervenciones muy cortas** ("sí", "ok") pueden no obtener una huella fiable, o ni siquiera un hablante.
- El umbral de reconocimiento de 0.95 es estricto a propósito: un nombre equivocado es peor que "Speaker 2".

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Mide cuánto se parecen dos huellas de voz con la similitud del coseno, la operación que está
> en el centro del enlace de ventanas y del reconocimiento de voces. Guárdalo como `cosine.cs` y ejecuta
> `dotnet run cosine.cs` (.NET 10 o posterior):
>
> ```csharp
> // The vectors are illustrative "prints"; real ones come from the WeSpeaker model.
> float[] anaMonday  = [0.9f, 0.1f, 0.3f];
> float[] anaFriday  = [0.8f, 0.2f, 0.35f];
> float[] bruno      = [0.1f, 0.9f, 0.2f];
>
> Console.WriteLine($"Ana vs Ana:   {Cosine(anaMonday, anaFriday):0.000}");
> Console.WriteLine($"Ana vs Bruno: {Cosine(anaMonday, bruno):0.000}");
>
> static float Cosine(float[] a, float[] b)
> {
>     double dot = 0, na = 0, nb = 0;
>     for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
>     return (float)(dot / Math.Sqrt(na * nb));   // same formula as VoiceLibrary.Cosine
> }
> ```
>
> Después prueba `earshot transcribe <a podcast clip>.mp3 --diarize --no-save --print` con
> `$env:EARSHOT_HOME` apuntando a una carpeta temporal (antes ofrece descargar los modelos allí).

## Para profundizar

- 📚 [Documentación de diarización de hablantes de sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/speaker-diarization/index.html)
- 📚 [Repositorio de sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)
- 📚 [Ficha del modelo pyannote segmentation 3.0](https://huggingface.co/pyannote/segmentation-3.0)
- 📚 [pyannote.audio](https://github.com/pyannote/pyannote-audio)
- 📚 [WeSpeaker](https://github.com/wenet-e2e/wespeaker)
- 📚 [Conjunto de datos VoxCeleb](https://www.robots.ox.ac.uk/~vgg/data/voxceleb/)
- 📚 [ONNX](https://onnx.ai/) y [ONNX Runtime](https://onnxruntime.ai/)

## Autoevaluación

1. ¿Cuál es la diferencia entre la diarización de hablantes y el reconocimiento de hablantes?
   <details><summary>Respuesta</summary>La diarización averigua quién habló cuándo, con etiquetas anónimas (hablante 0, 1...). El reconocimiento pone un nombre conocido a una voz comparándola con voces aprendidas antes.</details>
2. ¿Cuáles son los tres pasos del pipeline clásico de diarización y qué modelo hace cada uno en Earshot?
   <details><summary>Respuesta</summary>Segmentación (pyannote segmentation 3.0), embeddings (WeSpeaker ResNet34 sobre VoxCeleb), clustering (aglomerativo, en sherpa-onnx).</details>
3. Obtienes demasiados hablantes (una persona dividida en dos). ¿Qué ajuste cambias y en qué dirección?
   <details><summary>Respuesta</summary>Sube `Transcription.DiarizationThreshold` (más alto = menos hablantes), o define `Transcription.Speakers` si sabes cuántos son.</details>
4. ¿Por qué la diarización por ventanas necesita huellas de voz de cada hablante de cada ventana?
   <details><summary>Respuesta</summary>Los números de hablante son locales a cada ventana. Las huellas son lo que `SpeakerLinker` compara para decidir qué hablantes locales de distintas ventanas son la misma persona.</details>
5. ¿Por qué nunca se enlazan dos hablantes de la misma ventana?
   <details><summary>Respuesta</summary>La diarización vio a ambos en esa ventana y los separó; unirlos contradiría esa evidencia.</details>
6. ¿Qué guarda Earshot sobre una persona conocida, y dónde?
   <details><summary>Respuesta</summary>Solo huellas de voz (vectores de números), nunca audio, en `%LOCALAPPDATA%\Earshot\voices.json` en este equipo.</details>
7. ¿Por qué el umbral de reconocimiento es tan alto como 0.95?
   <details><summary>Respuesta</summary>Se calibró con llamadas reales: a partir de 0.95 nadie recibió un nombre equivocado; por debajo, personas distintas empezaron a recibirlo. Un nombre equivocado es peor que un número.</details>
