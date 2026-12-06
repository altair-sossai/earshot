# Alucinaciones y eco

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** una *alucinación* es un texto que Whisper escribe y que nadie dijo (típicamente "Thanks for
> watching!" en un silencio), y el *eco* son las voces de los demás participantes que salen por tus altavoces y
> vuelven a entrar en tu micrófono, de forma que la misma frase aparece dos veces; Earshot elimina las dos cosas
> después de la transcripción.

## El problema que resuelve

En una transcripción en bruto acaban dos tipos distintos de líneas erróneas:

1. **Alucinaciones.** Whisper se entrenó con una enorme cantidad de vídeos de internet con subtítulos. Esos
   subtítulos terminan con "Thanks for watching", "Please subscribe", "Subtitles by the Amara.org community", o
   marcan "[Music]". Ante un silencio, ruido o música, el decodificador tiene que escribir igualmente *algo* probable,
   y esas frases son muy probables en esos datos de entrenamiento. Así que las escribe.
2. **Eco.** Sin auriculares, las voces de las otras personas salen por los altavoces del portátil y entran en tu
   micrófono. Earshot graba el micrófono (`me.wav`) y la salida del equipo (`others.wav`) por separado, así que la
   misma frase se transcribe **dos veces**: una como "Others" (el original limpio) y otra, algo deformada, como "Me".

Las dos parecen líneas reales y confundirían a quien lea la transcripción, o a una IA que la resuma.

## Analogía

> 💡 **Analogía.** Una alucinación es un taquígrafo que se adormece y escribe la frase de cierre de su serie de
> televisión favorita. El eco es un taquígrafo en una sala con un altavoz que escribe dos veces la frase de un
> invitado: una vez la que dice el invitado y otra la que sale del altavoz, atribuyéndote la segunda a ti. Dónde deja
> de funcionar: un taquígrafo real sabe cuándo se lo ha inventado; Whisper no da ninguna señal fiable, así que
> Earshot necesita reglas.

## Cómo funciona

### Alucinaciones: prevenir y luego filtrar

**Prevenir.** La mayoría de las alucinaciones vienen del silencio. Ejecutar primero un **VAD** hace que Whisper vea
sobre todo voz ([Detección de actividad de voz](voice-activity-detection.md)). Los fragmentos se cortan alrededor de
la voz, con un margen de solo 250 ms.

**Filtrar.** Lo que aún se cuela lo comprueba `HallucinationFilter.IsHallucination`, en cada segmento que devuelve
Whisper, *antes* de conservarlo:

1. **Normalizar** el texto: minúsculas, quitar los acentos (descomposición Unicode, descartar las marcas
   combinantes), convertir la puntuación en espacios, colapsar los espacios. `"[Música]"` → `"musica"`,
   `"Amara.org"` → `"amara org"`.
2. Descartar el segmento si el resultado está **vacío** (solo puntuación: `"..."`).
3. Descartarlo si el texto normalizado **entero** es una frase conocida (inglés, portugués, español):
   `thanks for watching`, `obrigado por assistir`, `gracias por ver`, `music`, `musica`, `silencio`, `applause`...
4. Descartarlo si **contiene** en cualquier parte un fragmento de créditos de subtítulos: `amara org`,
   `legendas pela comunidade`, `subtitulos realizados por`.

Solo se descartan los *segmentos enteros* que son una frase conocida. Regla del comentario del código: *"Solo firmas
inequívocas: las frases reales cortas ("obrigado", "thank you", "tchau") son habituales al final de las reuniones y
hay que conservarlas."* Prueba `Keeps_real_speech`: "Obrigado!", "Thank you.", "Tchau, pessoal." se conservan.

| Texto de Whisper | Normalizado | ¿Se descarta? |
|---|---|---|
| `Thanks for watching!` | `thanks for watching` | sí (frase conocida) |
| `[Música]` | `musica` | sí |
| `Legendas pela comunidade Amara.org` | `legendas pela comunidade amara org` | sí (frase conocida y fragmento) |
| `...` | *(vacío)* | sí |
| `Obrigado!` | `obrigado` | **no** |
| `Thanks for watching the demo, team.` | `thanks for watching the demo team` | **no** (no es la frase entera) |

`Transcription.FilterHallucinations` (activado por defecto) desactiva el filtro para hacer pruebas.

### Eco: las mismas palabras, al mismo tiempo

`EchoFilter.Remove` descarta un segmento **"Me"** cuando un segmento **"Others"**:

1. **se solapa con él en el tiempo**, con un margen de 1.5 s a cada lado (el eco llega un poco tarde, y las marcas
   de tiempo de Whisper son aproximadas), **y**
2. **contiene la mayoría de sus palabras**: la proporción de palabras (normalizadas) del segmento Me que también
   aparecen en el segmento Others es **≥ 0.6**.

```mermaid
flowchart LR
    A["Segmento Me"] --> B{"¿un segmento Others<br/>a ±1.5 s?"}
    B -- no --> K[conservar]
    B -- sí --> C{"¿≥ 60% de mis palabras<br/>en las suyas?"}
    C -- no --> K
    C -- sí --> D[descartar como eco]
```

**Ejemplo práctico** (prueba `Drops_me_segments_that_repeat_what_others_said_at_the_same_time`):

| Pista | 2–8 s |
|---|---|
| Others | "O cliente precisa de uma integração com a API de pagamentos **a fim** de janeiro." |
| Me | "O cliente precisa de uma integração com a API de pagamentos **no final** de janeiro." |

La línea Me tiene 15 palabras; 13 de ellas aparecen en la línea Others (todas menos "no" y "final"): 13 / 15 ≈ 0.87
≥ 0.6 → eco, se descarta. La copia del micrófono está algo deformada (pasó por un altavoz y por una sala), y por eso
la regla tolera diferencias.

Solo se descartan líneas "Me": la grabación por loopback ("Others") es el original digital; la copia del micrófono
es el eco.

Dos pruebas muestran lo que se **conserva**: la misma frase dicha un minuto después
(`Keeps_similar_text_said_at_a_different_time`) y una respuesta distinta que se solapa en el tiempo
(`Keeps_overlapping_but_different_speech`).

> ⚠️ **Cuidado.** Una respuesta corta real que repite lo de la otra persona en el mismo momento ("Sim." mientras
> ella dice "Sim.") también se descarta. La regla no puede distinguir un eco de "Sim" de tu propio "Sim".

`Transcription.RemoveEcho` (activado por defecto) lo controla. Se ejecuta a nivel de reunión en `SessionTranscriber`,
después de transcribir las dos pistas y antes de la diarización (así que las etiquetas siguen siendo las genéricas
"Me" y "Others").

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`HallucinationFilter`](../03-modules/core-transcription.md#hallucinationfilter) | Frases y fragmentos conocidos, `Normalize`. |
| [`WhisperTranscriber.TranscribeRegionsAsync`](../03-modules/core-transcription.md#transcriberegionsasync-fragmento-a-fragmento) | Aplica el filtro a cada segmento antes de guardarlo en la caché. |
| [`WhisperTranscriber.DetectSpeech`](../03-modules/core-transcription.md#detectspeech-encontrar-los-fragmentos) | Primero el VAD, para que Whisper rara vez vea silencio. |
| [`EchoFilter`](../03-modules/core-transcription.md#echofilter) | Descarta las líneas "Me" que repiten líneas "Others" solapadas. |
| [`SessionTranscriber`](../03-modules/core-pipeline.md) | Ejecuta `EchoFilter` cuando `RemoveEcho` está activado. |
| [Normalización de texto y búsqueda](text-normalization-and-search.md) | La misma idea de quitar los acentos se usa para la búsqueda en las transcripciones. |

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Reproduce la normalización y la similitud de eco de Earshot. Guárdalo como `echo.cs` y ejecuta
> `dotnet run echo.cs`:
>
> ```csharp
> using System.Globalization;
> using System.Text;
>
> var me = Words("O cliente precisa de uma integração com a API de pagamentos no final de janeiro.");
> var others = Words("O cliente precisa de uma integração com a API de pagamentos a fim de janeiro.").ToHashSet();
> Console.WriteLine($"similarity = {(double)me.Count(others.Contains) / me.Count:0.00}  (≥ 0.60 → echo)");
> Console.WriteLine(Normalize("[Música]"));
>
> static List<string> Words(string text) => Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
>
> static string Normalize(string text)   // same steps as HallucinationFilter.Normalize
> {
>     var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
>     var b = new StringBuilder();
>     var lastWasSpace = true;
>     foreach (var c in decomposed)
>     {
>         if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
>         if (char.IsLetterOrDigit(c)) { b.Append(c); lastWasSpace = false; }
>         else if (!lastWasSpace) { b.Append(' '); lastWasSpace = true; }
>     }
>     return b.ToString().Trim();
> }
> ```
>
> Resultado esperado: `similarity = 0.87` y `musica`.

## Para profundizar

- 📚 [Artículo de Whisper (sección sobre transcripción de audio largo y modos de fallo)](https://arxiv.org/abs/2212.04356)
- 📚 [Discusiones de OpenAI Whisper sobre alucinaciones](https://github.com/openai/whisper/discussions)
- 📚 [Microsoft Learn: normalización Unicode (`String.Normalize`)](https://learn.microsoft.com/en-us/dotnet/api/system.string.normalize)
- 📚 [Eco acústico (Wikipedia, en inglés)](https://en.wikipedia.org/wiki/Echo_suppression_and_cancellation)

## Autoevaluación

1. ¿Por qué Whisper escribe "Thanks for watching" en un silencio?
   <details><summary>Respuesta</summary>Se entrenó con subtítulos de vídeos de internet donde esa frase es muy habitual; cuando no hay voz, el decodificador escribe un texto que era probable en sus datos de entrenamiento.</details>
2. ¿Por qué "Obrigado!" se conserva pero "Obrigado por assistir." se descarta?
   <details><summary>Respuesta</summary>Los agradecimientos reales cortos son habituales al final de las reuniones; solo las frases hechas inequívocas (que el segmento entero sea "obrigado por assistir") se tratan como alucinaciones.</details>
3. ¿Por qué el filtro de eco solo descarta líneas "Me"?
   <details><summary>Respuesta</summary>La pista "Others" es el loopback digital, el original. La copia de la misma frase que capta el micrófono es el eco.</details>
4. ¿Qué dos condiciones tienen que cumplirse para que una línea "Me" se descarte como eco?
   <details><summary>Respuesta</summary>Una línea "Others" se solapa con ella con un margen de 1.5 s, y al menos el 60% de las palabras normalizadas de la línea Me aparecen en esa línea Others.</details>
5. ¿Qué voz real puede perder el filtro de eco?
   <details><summary>Respuesta</summary>Una respuesta corta que repite lo que la otra persona dice en el mismo momento (p. ej., las dos dicen "Sim."), que parece exactamente un eco.</details>
