# Clustering

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el clustering (agrupamiento) agrupa elementos parecidos sin que nadie diga cuáles son los
> grupos; en Earshot agrupa huellas de voz para que cada grupo sea una persona, y un umbral (o un número conocido)
> decide cuándo dejar de agrupar.

## El problema que resuelve

La diarización produce muchas huellas de voz: una por cada tramo corto en que alguien habla
([Diarización de hablantes](../02-fundamentals/04-speaker-diarization.md)). Nadie ha dicho cuántas personas hay,
ni a quién pertenece cada huella. Necesitamos juntar las huellas de la misma voz y mantener separadas las voces
distintas. Eso es **clustering**: agrupamiento no supervisado por similitud.

Earshot lo hace dos veces:

1. **dentro de cada ventana de diarización**, a cargo de sherpa-onnx (huellas de fragmentos de segmentación de 10
   segundos → hablantes de la ventana);
2. **entre ventanas**, a cargo del `SpeakerLinker` propio de Earshot (hablantes de cada ventana → hablantes de la
   reunión).

## Analogía

> 💡 **Analogía.** Vacías un bote de botones mezclados sobre una mesa y los clasificas sin una lista de colores:
> empiezas con cada botón solo, vas juntando los dos montones que más se parecen y paras cuando los montones que
> quedan son claramente distintos. "Claramente distintos" es tu umbral: si eres estricto, acabas con muchos montones
> pequeños; si eres laxo, mezclas el azul marino con el negro. Dónde deja de funcionar: los botones no cambian de
> color; una voz en unos auriculares y la misma voz en el micrófono de un portátil pueden parecer dos "colores".

## Cómo funciona

### Clustering aglomerativo (jerárquico)

1. Inicio: cada elemento es su propio cluster.
2. Encuentra los dos clusters **más cercanos**; fusiónalos.
3. Repite hasta que una regla de parada diga basta.

"Más cercanos" necesita una distancia entre elementos y una regla para la distancia entre **grupos** (el
*linkage*, o enlace):

| Linkage | Distancia entre grupos | Comportamiento |
|---|---|---|
| single | el par de miembros más cercano | cadenas largas; puede unir a personas distintas a través de una sola huella ambigua |
| **complete** | el par de miembros más lejano | grupos compactos: todos los de un grupo están cerca de todos los demás |
| **average** | la media sobre todos los pares | término medio |

Reglas de parada:

- **umbral**: parar cuando los grupos más cercanos que quedan están a más de *t* de distancia;
- **número**: parar cuando quedan *k* grupos.

### Por dentro de sherpa-onnx

La diarización de sherpa-onnx agrupa los embeddings con **complete linkage** sobre la **distancia coseno**
(1 − similitud coseno, consulta [Embeddings y similitud coseno](embeddings-and-cosine-similarity.md)). Earshot le
pasa:

- `Clustering.NumClusters` = `Transcription.Speakers` cuando se conoce y la pista es una sola ventana; si no, `-1`;
- `Clustering.Threshold` = `Transcription.DiarizationThreshold` (por defecto **0.5**), que se usa cuando no se da el
  número.

**Ejemplo práctico** (huellas *ilustrativas*, vectores unitarios en 2-D dados por su ángulo; umbral 0.5):

| Huella | Ángulo |
|---|---|
| A1 | 0° |
| A2 | 10° |
| A3 | 20° |
| B1 | 80° |
| B2 | 90° |

Distancia coseno = 1 − cos(diferencia de ángulos): 10° → 0.015, 20° → 0.060, 70° → 0.658, 80° → 0.826,
90° → 1.000.

| Paso | Grupos más cercanos (complete linkage) | Distancia | Acción |
|---|---|---|---|
| 1 | {A1} {A2} | 0.015 | fusionar |
| 2 | {B1} {B2} | 0.015 | fusionar |
| 3 | {A1,A2} {A3} | max(0.060, 0.015) = 0.060 | fusionar |
| 4 | {A1,A2,A3} {B1,B2} | max = d(A1,B2) = 1.000 | 1.000 > 0.5 → **parar** |

Dos hablantes. Con un umbral de 1.1, el paso 4 también fusionaría: un hablante. Con 0.01, no se fusiona nada:
cinco hablantes. Ese es el mando que expone `DiarizationThreshold`: **más alto = menos hablantes**.

### Por dentro del `SpeakerLinker` de Earshot

Unir ventanas también es aglomerativo, escrito en C# en
[`SpeakerLinker.cs`](../../../../src/Earshot.Core/Diarization/SpeakerLinker.cs), con tres diferencias:

- **average linkage** sobre la **similitud** coseno (más alta = más cercana);
- una **restricción cannot-link** (no se pueden unir): dos hablantes de la misma ventana nunca están en un mismo
  grupo (la diarización ya los distinguió ahí), y un hablante sin huella no puede unirse a nadie;
- parar cuando la mejor similitud media está por debajo de `1.2 − DiarizationThreshold` (0.7 por defecto) o, con
  `Transcription.Speakers` definido, cuando quedan ese número de grupos.

```mermaid
flowchart TD
    A["cada (ventana, hablante)<br/>en su propio grupo"] --> B["para cada par de grupos<br/>que puede unirse"]
    B --> C["coseno medio de<br/>todos los pares de miembros"]
    C --> D{"¿mejor ≥ 0.7?<br/>(o número no alcanzado)"}
    D -- sí --> E[fusionar el mejor par]
    E --> B
    D -- no --> F["numerar los grupos por<br/>primera ventana"]
```

**Ejemplo práctico** (prueba `A_known_number_of_speakers_joins_the_most_alike_until_it_is_reached`): tres ventanas,
un hablante en cada una, huellas `[1,0,0]`, `[0.6,0.8,0]`, `[0,0,1]`, `count = 2`, `minSimilarity = 0.99`. El par
más parecido son las dos primeras (coseno 0.6). Sin un número, 0.6 < 0.99 lo detendría; con `count = 2` se fusiona
de todos modos, lo que da `[0, 0, 1]`.

### Elegir el umbral

| Síntoma | Cambio |
|---|---|
| Una persona aparece como "Speaker 1" y "Speaker 3" | sube `DiarizationThreshold` (p. ej. 0.6), o define `Speakers` |
| Dos personas se funden en un solo hablante | baja `DiarizationThreshold` (p. ej. 0.4) |
| Sabes exactamente quién asiste | define `Transcription.Speakers` |

Validación: `DiarizationThreshold` tiene que ser > 0 y < 2 (la distancia coseno está entre 0 y 2); `Speakers`
0–20.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`SherpaSpeakerDiarizer.Config`](../03-modules/core-diarization.md#cachekey-diarization-config-dispose) | Pasa `NumClusters` y `Threshold` a sherpa-onnx. |
| [`SherpaSpeakerDiarizer.LinkSimilarity`](../03-modules/core-diarization.md#helpers-estáticos) | Convierte el umbral de clustering en la similitud de enlace (`1.2 − t`, limitada a 0.1–0.95). |
| [`SpeakerLinker.Link`](../03-modules/core-diarization.md#localspeaker-y-speakerlinker) | Clustering con average linkage y restricciones de los hablantes de las ventanas. |
| [`SpeakerRecognizer.Match`](../03-modules/core-diarization.md#speakerrecognizer) | No es clustering: un *emparejamiento* voraz uno a uno de hablantes con voces conocidas. |
| [`ConfigValidator`](../03-modules/core-configuration.md) | Comprobaciones de rango para el umbral y el número de hablantes. |

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Ejecuta un clustering con complete linkage sobre el ejemplo práctico y cambia el umbral. Guarda
> esto como `cluster.cs` y ejecuta `dotnet run cluster.cs`:
>
> ```csharp
> double[] angles = [0, 10, 20, 80, 90];
> foreach (var threshold in new[] { 0.01, 0.5, 1.1 })
> {
>     var groups = angles.Select((_, i) => new List<int> { i }).ToList();
>     while (groups.Count > 1)
>     {
>         var (best, a, b) = (double.MaxValue, 0, 0);
>         for (var i = 0; i < groups.Count; i++)
>             for (var j = i + 1; j < groups.Count; j++)
>             {
>                 var d = groups[i].SelectMany(x => groups[j].Select(y => Distance(angles[x], angles[y]))).Max(); // complete linkage
>                 if (d < best) (best, a, b) = (d, i, j);
>             }
>         if (best > threshold) break;
>         groups[a].AddRange(groups[b]);
>         groups.RemoveAt(b);
>     }
>     Console.WriteLine($"threshold {threshold}: {groups.Count} speaker(s)");
> }
>
> static double Distance(double a, double b) => 1 - Math.Cos((a - b) * Math.PI / 180);   // cosine distance
> ```
>
> Resultado esperado: 5, 2 y 1 hablantes.

## Para profundizar

- 📚 [Agrupamiento jerárquico (Wikipedia, en inglés)](https://en.wikipedia.org/wiki/Hierarchical_clustering)
- 📚 [scikit-learn: clustering aglomerativo y linkage](https://scikit-learn.org/stable/modules/clustering.html#hierarchical-clustering)
- 📚 [Diarización de hablantes de sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/speaker-diarization/index.html)
- 📚 [Código fuente de sherpa-onnx: fast-clustering.cc](https://github.com/k2-fsa/sherpa-onnx/blob/master/sherpa-onnx/csrc/fast-clustering.cc)

## Autoevaluación

1. En el clustering aglomerativo, ¿qué decide cuándo parar?
   <details><summary>Respuesta</summary>Un umbral (parar cuando los grupos más cercanos están más lejos que él) o un número objetivo de grupos.</details>
2. Si subes `DiarizationThreshold` de 0.5 a 0.7: ¿más o menos hablantes?
   <details><summary>Respuesta</summary>Menos: la fusión continúa hasta distancias mayores, tanto dentro de las ventanas como (a través de la similitud de enlace más baja) entre ventanas.</details>
3. ¿Qué es el complete linkage, y por qué le va bien a las voces?
   <details><summary>Respuesta</summary>La distancia entre dos grupos es la distancia entre sus miembros más lejanos. Un grupo solo crece si todos los que están en él están cerca, lo que evita encadenar a personas distintas a través de una sola huella ambigua.</details>
4. ¿Qué restricción añade `SpeakerLinker` que el clustering de sherpa-onnx no tiene?
   <details><summary>Respuesta</summary>Dos hablantes de la misma ventana nunca se pueden unir, y un hablante sin huella no se une a nadie.</details>
5. ¿Emparejar hablantes con voces conocidas es un clustering?
   <details><summary>Respuesta</summary>No. `SpeakerRecognizer.Match` es un emparejamiento voraz uno a uno contra voces conocidas fijas, con un umbral (0.95).</details>
