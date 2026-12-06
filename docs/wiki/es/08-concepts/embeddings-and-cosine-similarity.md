# Embeddings y similitud coseno

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un embedding es una lista de números que produce una red neuronal para describir algo (aquí, una
> voz) de forma que las cosas parecidas reciben vectores que apuntan en direcciones parecidas, y la similitud coseno
> mide lo cerca que están dos de esas direcciones, de −1 a 1.

## El problema que resuelve

Para saber si dos tramos de audio son de la misma persona, comparar las muestras directamente no sirve de nada: la
misma persona diciendo palabras distintas da muestras completamente distintas. Necesitamos una descripción de **la
voz en sí** (rango de tono, timbre, acento, la forma del tracto vocal), independiente de las palabras, del volumen y
del micrófono.

Un **speaker embedding** (embedding de hablante; Earshot lo llama **huella de voz**) es una descripción así: un
vector de longitud fija calculado por una red neuronal entrenada con miles de hablantes de forma que:

- el mismo hablante → vectores cercanos;
- hablantes distintos → vectores alejados.

Entonces "¿es la misma persona?" se convierte en "¿están cerca estos dos vectores?".

## Analogía

> 💡 **Analogía.** Piensa en cada voz como una flecha que sale del centro de una habitación. La voz de Ana siempre
> apunta más o menos hacia la ventana; la de Bruno, hacia la puerta. Una grabación nueva da una flecha nueva; si
> apunta cerca de la ventana, probablemente es Ana. La similitud coseno mide el ángulo entre dos flechas e ignora lo
> largas que son (lo fuerte o lo larga que fue la grabación). Dónde deja de funcionar: los embeddings reales tienen
> cientos de dimensiones, no tres, y dos personas distintas *pueden* apuntar casi en la misma dirección.

## Cómo funciona

### El vector

El modelo de Earshot, WeSpeaker ResNet34 entrenado con VoxCeleb (`wespeaker_en_voxceleb_resnet34.onnx`), convierte
cualquier cantidad de voz en un único vector de unos cientos de floats (la longitud la fija el modelo; Earshot nunca
la presupone). El `SpeakerEmbeddingExtractor` de sherpa-onnx lo calcula: le das audio (`AcceptWaveform`), marcas el
final (`InputFinished`) y `Compute` devuelve el `float[]`.

### Similitud coseno

Para dos vectores **a** y **b**:

```
cos(a, b) = (a · b) / (|a| × |b|)
          = Σ aᵢbᵢ / ( √Σ aᵢ² × √Σ bᵢ² )
```

| Valor | Significado |
|---|---|
| 1 | misma dirección |
| 0 | perpendiculares: sin relación |
| −1 | dirección opuesta |

La implementación de Earshot (`VoiceLibrary.Cosine`):

```csharp
double dot = 0, na = 0, nb = 0;
for (var i = 0; i < a.Length; i++)
{
    dot += a[i] * b[i];
    na += a[i] * a[i];
    nb += b[i] * b[i];
}

return na == 0 || nb == 0 ? 0 : (float)(dot / Math.Sqrt(na * nb));
```

(Devuelve 0 cuando las longitudes son distintas o un vector es todo ceros.)

**Ejemplo práctico** (de la prueba `Voices_less_alike_than_the_threshold_stay_apart`):

```
a = [1, 0]        b = [0.6, 0.8]
a · b = 1·0.6 + 0·0.8 = 0.6
|a| = 1, |b| = √(0.36 + 0.64) = 1
cos = 0.6
```

### Normalizar

Dividir un vector por su longitud lo convierte en un **vector unitario** (longitud 1). Entonces el coseno es
simplemente el producto escalar. Earshot normaliza:

- cada huella que se añade a la biblioteca de voces (`VoiceLibrary.Add`): `[3, 4]` se guarda como `[0.6, 0.8]`
  (prueba `Keeps_voices_by_name_across_loads`);
- cada huella antes de enlazar ventanas (`SpeakerLinker.Normalize`), para poder usar el producto escalar simple.

### Promediar varias muestras

Una persona enseñada dos veces tiene dos huellas. `VoiceLibrary.Similarity` las suma (misma dirección que su media)
y compara la huella nueva con eso. Como cada muestra guardada es un vector unitario, cada una cuenta lo mismo. Prueba
`Similarity_is_the_cosine_to_the_average_print`: muestras `[1, 0]` y `[0, 1]` → suma `[1, 1]`; una huella `[1, 1]`
puntúa 1.0, una huella `[1, 0]` puntúa 0.707.

### Umbrales en Earshot

Dos umbrales distintos, para dos tareas distintas:

```mermaid
flowchart LR
    A[huella de voz] --> B{"comparada con"}
    B -->|"el hablante de otra ventana"| C["enlazar si el cos medio ≥ 0.7<br/>(1.2 − DiarizationThreshold)"]
    B -->|"una persona conocida"| D["nombrar si cos ≥ 0.95<br/>(VoiceThreshold)"]
```

| Uso | Umbral | Por qué tan estricto |
|---|---|---|
| Unir los hablantes de dos ventanas de diarización (`SpeakerLinker`) | 0.7 por defecto (`1.2 − DiarizationThreshold`) | Las dos huellas vienen de la misma reunión, el mismo micrófono, el mismo día. |
| Dar a un hablante el nombre de una persona conocida (`SpeakerRecognizer.Match`) | **0.95** (`VoiceThreshold`) | Huellas de reuniones y condiciones distintas; un nombre equivocado es peor que "Speaker 2". *"Calibrado con llamadas reales: a partir de 0.95 nadie recibió un nombre equivocado; por debajo, empezaron a recibirlo personas distintas."* |

### Cuánta voz necesita una huella

Demasiada poca voz da una huella poco fiable. Las reglas de Earshot:

| Regla | Valor | Dónde |
|---|---|---|
| Voz total mínima para una huella | 3 s | `SherpaVoiceEmbedder.MinSpeech` |
| Tomada de como mucho | 60 s, primero los turnos más largos | `SpeakerRecognizer.SampleLength`, `Sample` |
| Se ignoran los turnos de menos de | 1 s | `SpeakerRecognizer.MinTurn` |
| Alternativa solo para enlazar ventanas | 0.5 s en total, turnos ≥ 0.2 s | `SherpaSpeakerDiarizer.MinLinkSpeech`, `MinLinkTurn` |

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`SherpaVoiceEmbedder`](../03-modules/core-diarization.md#ivoiceembedder-y-sherpavoiceembedder) | Calcula una huella a partir de tramos elegidos de una pista. |
| [`SpeakerRecognizer`](../03-modules/core-diarization.md#speakerrecognizer) | Elige los tramos; empareja huellas con voces conocidas (≥ 0.95, uno a uno). |
| [`SpeakerLinker`](../03-modules/core-diarization.md#localspeaker-y-speakerlinker) | Normaliza y compara huellas de ventanas distintas (coseno medio). |
| [`VoiceLibrary`](../03-modules/core-diarization.md#knownvoice-y-voicelibrary) | Guarda huellas normalizadas por persona; `Cosine`, `Similarity`. |
| [`MeetingVoices`](../03-modules/core-diarization.md#meetingvoices) | Guarda la huella de cada hablante de la reunión por etiqueta. |
| [`VoiceTeacher`](../03-modules/core-diarization.md#voiceproblem-voicelesson-y-voiceteacher) | Aprende una huella; avisa cuando está a ≥ 0.95 de otra persona. |
| Clustering de sherpa-onnx ([Clustering](clustering.md)) | Usa la *distancia* coseno (1 − coseno) entre embeddings. |

La misma idea (textos como vectores, comparados por coseno) la usan los buscadores y los modelos de lenguaje; Earshot
solo la usa para voces.

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Reproduce la regla de reconocimiento de Earshot: promedia las muestras de una persona, compara
> una huella nueva y aplica el umbral de 0.95. Guárdalo como `voices.cs` y ejecuta `dotnet run voices.cs`:
>
> ```csharp
> float[][] anaSamples = [Normalize([0.9f, 0.1f, 0.3f]), Normalize([0.85f, 0.15f, 0.35f])];
> float[] newSpeaker = [0.88f, 0.12f, 0.33f];
> float[] otherSpeaker = [0.6f, 0.5f, 0.4f];
>
> var sum = new float[3];
> foreach (var s in anaSamples) for (var i = 0; i < 3; i++) sum[i] += s[i];
>
> foreach (var p in new[] { newSpeaker, otherSpeaker })
> {
>     var score = Cosine(sum, p);
>     Console.WriteLine($"score {score:0.000} → {(score >= 0.95f ? "Ana" : "Speaker N")}");
> }
>
> static float[] Normalize(float[] v) { var n = MathF.Sqrt(v.Sum(x => x * x)); return v.Select(x => x / n).ToArray(); }
> static float Cosine(float[] a, float[] b)
> {
>     double dot = 0, na = 0, nb = 0;
>     for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
>     return (float)(dot / Math.Sqrt(na * nb));
> }
> ```
>
> El primer hablante puntúa alrededor de 1.00 y pasa a ser "Ana". El segundo es "bastante parecido" (alrededor de
> 0.87) pero sigue por debajo de 0.95: se queda como "Speaker N". Ese es el
> rigor que compra el umbral por defecto.

## Para profundizar

- 📚 [Similitud coseno (Wikipedia, en inglés)](https://en.wikipedia.org/wiki/Cosine_similarity)
- 📚 [sherpa-onnx: identificación de hablantes / embeddings](https://k2-fsa.github.io/sherpa/onnx/speaker-identification/index.html)
- 📚 [WeSpeaker](https://github.com/wenet-e2e/wespeaker)
- 📚 [VoxCeleb](https://www.robots.ox.ac.uk/~vgg/data/voxceleb/)
- 📚 [Microsoft Learn: embeddings en .NET](https://learn.microsoft.com/en-us/dotnet/ai/conceptual/embeddings)

## Autoevaluación

1. ¿Por qué Earshot compara voces con la similitud coseno y no con la distancia entre vectores?
   <details><summary>Respuesta</summary>El coseno solo mira la dirección, no la longitud, así que la cantidad o el volumen de la voz que produjo la huella importa menos. (Con vectores normalizados, las dos son equivalentes de todos modos.)</details>
2. ¿Cuánto vale cos([1, 0], [0.6, 0.8])?
   <details><summary>Respuesta</summary>0.6.</details>
3. ¿Por qué `VoiceLibrary.Add` normaliza las huellas?
   <details><summary>Respuesta</summary>Para que cada muestra tenga longitud 1 y cuente lo mismo cuando las muestras de una persona se suman (se promedian) para comparar.</details>
4. ¿Por qué el umbral para nombrar a una persona (0.95) es mucho más alto que el de unir ventanas (0.7)?
   <details><summary>Respuesta</summary>Las huellas de las ventanas vienen de la misma reunión y el mismo micrófono, así que una similitud más baja ya significa "la misma persona"; nombrar compara entre reuniones, y un nombre equivocado es peor que un número. 0.95 se calibró para que nadie recibiera un nombre equivocado.</details>
5. ¿Con cuánta voz como mínimo se hace una huella para el reconocimiento?
   <details><summary>Respuesta</summary>3 segundos en total (de turnos de al menos 1 s); con menos, el resultado es `null`.</details>
