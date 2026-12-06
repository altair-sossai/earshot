# Normalización de texto y búsqueda

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** la normalización de texto reescribe las cadenas en una forma canónica (las mismas mayúsculas y
> minúsculas, sin acentos, espacios simples) para que una simple búsqueda de subcadenas encuentre "Reunião" cuando
> el usuario escribe "reuniao".

## El problema que resuelve

Los usuarios de Earshot hablan portugués, español, inglés... Las transcripciones de las reuniones están llenas de
acentos (`ação`, `reunião`, `está`), y la gente busca como escribe con prisa: `reuniao`, `ACAO`, `nota  fiscal`. Un
`string.Contains` simple no encuentra ninguno de ellos. Peor aún, el *mismo* texto visible se puede guardar de dos
formas distintas en Unicode (ver más abajo), así que incluso un copiar y pegar exacto puede no coincidir.

Por eso, la búsqueda que hay detrás de `earshot search`, de la página Reuniones de la app y de la herramienta
`search_meetings` del servidor MCP debe comparar el texto **después de eliminar** las diferencias que no le importan
a una persona: mayúsculas y minúsculas, acentos y espacios.

## Analogía

> 💡 **Analogía.** Una biblioteca que archiva el título de cada libro en mayúsculas y sin acentos ("REUNIAO DE
> ALINHAMENTO"), y pide a los visitantes que escriban su petición de la misma forma. Dos libros cuyas portadas solo
> se diferencian por un acento o una mayúscula acaban en el mismo estante, y una petición encuentra los dos.
>
> Dónde se detiene: la biblioteca te sigue mostrando la portada real. Earshot, del mismo modo, busca en el texto
> plegado pero muestra (y resalta) la línea original.

## Cómo funciona

### Unicode en dos minutos

- Un **punto de código** (code point) es un número para un carácter: `a` es U+0061, `ã` es U+00E3.
- Algunos caracteres también se pueden escribir como una **letra base más marcas combinantes**: `ã` = `a` (U+0061)
  + COMBINING TILDE (U+0303). Las dos formas se ven idénticas en pantalla.
- La **normalización Unicode** define formas canónicas:

| Forma | Regla | `ã` se convierte en |
|---|---|---|
| NFC (`FormC`) | Compuesta: usar caracteres precompuestos cuando existen | U+00E3 |
| NFD (`FormD`) | Descompuesta: letras base seguidas de marcas combinantes | U+0061 U+0303 |
| NFKC / NFKD | Además reemplazan los caracteres de "compatibilidad" (`ﬁ` → `fi`, `²` → `2`) | — |

- Cada punto de código tiene una **categoría general**. Los acentos combinantes son `Mn`, "Mark, nonspacing" (marca
  sin espacio; `UnicodeCategory.NonSpacingMark` en .NET).
- Las cadenas de .NET son **UTF-16**: cada `char` es una unidad de 16 bits. Los caracteres por encima de U+FFFF (la
  mayoría de los emoji) ocupan dos `char`, un *par sustituto* (surrogate pair).

### El plegado de Earshot, paso a paso

[`TranscriptLibrary.Normalize`](../../../../src/Earshot.Core/Output/TranscriptLibrary.cs):

```csharp
var builder = new StringBuilder(text.Length);
var space = false;
foreach (var c in text.Normalize(NormalizationForm.FormD))
{
    if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
    {
        continue;
    }

    if (char.IsWhiteSpace(c))
    {
        space = true;
        continue;
    }

    if (space && builder.Length > 0)
    {
        builder.Append(' ');
    }

    space = false;
    builder.Append(char.ToLowerInvariant(c));
}

return builder.ToString().Normalize(NormalizationForm.FormC);
```

Ejemplo completo con `"  Reunião de\nAÇÃO "`:

| Paso | Resultado |
|---|---|
| Entrada | `␣␣Reunião de⏎AÇÃO␣` |
| `Normalize(FormD)` | `␣␣Reunia◌̃o de⏎AC◌̧A◌̃O␣` (la tilde U+0303 y la cedilla U+0327 se separan) |
| Quitar `NonSpacingMark` | `␣␣Reuniao de⏎ACAO␣` |
| Secuencias de espacios → un espacio, ninguno en los extremos | `Reuniao de ACAO` |
| `ToLowerInvariant` | `reuniao de acao` |
| `Normalize(FormC)` | `reuniao de acao` (no queda nada que componer; importa para las letras cuyas marcas no se quitaron) |

Decisiones en las que vale la pena fijarse:

- **Minúsculas invariantes**, no las de la cultura actual: en un sistema turco, `"I".ToLower()` es `ı` (sin punto),
  lo que rompería las coincidencias. La cultura invariante da el mismo resultado en todas las máquinas.
- **Plegar los dos lados y luego comparar con `Ordinal`.** Los términos de la consulta y el texto de la reunión
  pasan por la misma función; después, `haystack.Contains(term, StringComparison.Ordinal)` es una comparación rápida
  byte a byte. La alternativa,
  `CompareInfo.IndexOf(text, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)`, depende de la
  cultura y hace esto en cada comparación; Earshot pliega cada texto una vez y luego comprueba todos los términos.
- **Los espacios forman parte del plegado.** `"nota  fiscal"` con dos espacios, o partido entre líneas, coincide con
  la frase `"nota fiscal"`.

### Lo que el plegado *no* hace

| Entrada | Plegado | Por qué |
|---|---|---|
| `Straße` | `straße` | `ß` no tiene descomposición; las minúsculas la conservan. Una búsqueda de `strasse` no coincide. |
| `Søren`, `Łódź` | `søren`, `łodz` | `ø` y `ł` son letras propias, no `o`/`l` más una marca. |
| `ﬁle` (ligadura) | `ﬁle` | Las formas de compatibilidad requieren NFKD, que Earshot no usa. |
| `deploys` frente a `deploy` | — | Búsqueda de subcadenas: `deploy` coincide dentro de `deploys`, pero no hay stemming (reducción a la raíz: `deployed` ↔ `deploying`). |
| `reunião` frente a `reuniões` | `reuniao` frente a `reunioes` | Palabras distintas tras el plegado; no se tratan los plurales. |

Esto es aceptable para buscar reuniones en portugués, español e inglés, que es para lo que está ajustado el
plegado.

### Del plegado a la búsqueda

[`TranscriptLibrary.Search`](../03-modules/core-output.md#search) se apoya en él:

1. **Términos.** La regex `"([^"]+)"|\S+` divide la consulta en palabras y `"frases entre comillas"`; cada una se
   pliega; se quitan los duplicados. `deploy "Nota  Fiscal"` → `deploy`, `nota fiscal`.
2. **Filtro de reuniones (AND).** Una reunión coincide cuando su texto plegado (app, título, detalles, transcripción
   completa, resumen) contiene **todos** los términos.
3. **Clasificación de líneas.** Cada línea recibe una puntuación = número de términos distintos que contiene. Las
   mejores líneas (5 para MCP, 3 para la CLI) se toman por puntuación, los empates por posición, y luego se muestran
   en orden de lectura.
4. **Sin índice.** Cada búsqueda lee los archivos. Con 30 días de retención son unas pocas decenas de
   transcripciones, y la búsqueda se detiene tras `limit` reuniones. Un motor de búsqueda con un *índice invertido*
   (término → lista de documentos) escalaría a millones, a cambio de mantener el índice sincronizado con los
   archivos.

### Resaltar el texto original

La CLI muestra las coincidencias en amarillo **en la línea original**, con los acentos incluidos
([`SearchCommand.Highlight`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs)). Las posiciones en la cadena
plegada deben corresponder a posiciones en la original, así que pliega **un `char` cada vez**:

```csharp
// Compare letter by letter without accents; the Normalize of a single character keeps the length at 0 or 1.
var plain = new StringBuilder(text.Length);
foreach (var c in text)
{
    var n = TranscriptLibrary.Normalize(c.ToString());
    plain.Append(n.Length == 1 ? n[0] : '\0');
}
```

`ã` sola se pliega a `a` (longitud 1), un espacio a nada (sustituido por `\0`, que ningún término contiene), así que
el índice *i* en `plain` es el índice *i* en `text`. Después, cada aparición de cada término marca un rango, y las
secuencias marcadas se envuelven en el `[yellow]...[/]` de Spectre.

> ⚠️ **Cuidado.** Plegar un solo `char` supone que cada `char` es un carácter completo. Una mitad de un par
> sustituto (uno de los dos `char` de un emoji) no es Unicode válido por sí sola, y el `string.Normalize` de .NET
> documenta una `ArgumentException` para los caracteres no válidos. El código que recorre cadenas `char` a `char`
> debería iterar en su lugar sobre `Rune`s o sobre elementos de texto.

### Otros lugares donde Earshot pliega texto

- `MeetingTitle.Slug` usa el mismo truco de FormD y quitar marcas para crear nombres de archivo:
  `"Reunião de Alinhamento: Q1"` → `reuniao-de-alinhamento-q1` (solo letras ASCII y dígitos; el resto se convierte
  en `-`).
- `MeetingDetails.Clean` quita las etiquetas y personas duplicadas con `DistinctBy(TranscriptLibrary.Normalize)`,
  así que `Ana` y `ána` cuentan una sola vez.
- El prompt de detalles ([Core: detalles](../03-modules/core-details.md)) pliega los nombres y la transcripción para
  comprobar que una persona realmente se mencionó.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`TranscriptLibrary.Normalize` / `Terms` / `Search`](../03-modules/core-output.md#transcriptlibrary-clase-estática-parcial) | El plegado, el parser de consultas, la coincidencia AND y la clasificación de líneas. |
| [`SearchCommand.Excerpt` / `Highlight`](../03-modules/core-output.md#cli-earshot-search-searchcommand) | Corta las líneas largas alrededor de la primera coincidencia; resalta en el texto original. |
| [`McpServer`](../03-modules/core-output.md#mcpserver) | Herramienta `search_meetings`. |
| `MeetingsViewModel` (app) | El cuadro de búsqueda de la página Reuniones (consulta [App: páginas](../03-modules/app-pages.md)). |
| [`MeetingDetails.Clean`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | Quita los duplicados de etiquetas y personas por su valor plegado. |
| `MeetingTitle.Slug` | Slugs para los nombres de archivo (consulta [Core: detección](../03-modules/core-detection.md)). |
| `DetailsPrompt` | Compara los nombres de las personas con la transcripción (consulta [Core: detalles](../03-modules/core-details.md)). |

## 🧪 Pruébalo

Observa la descomposición y el plegado en PowerShell (7 o Windows PowerShell):

```powershell
$s = "Reunião de AÇÃO"
$d = $s.Normalize([Text.NormalizationForm]::FormD)
$d.ToCharArray() | ForEach-Object {
  '{0}  U+{1:X4}  {2}' -f $_, [int]$_, [Globalization.CharUnicodeInfo]::GetUnicodeCategory($_)
}
$folded = -join ($d.ToCharArray() | Where-Object {
  [Globalization.CharUnicodeInfo]::GetUnicodeCategory($_) -ne 'NonSpacingMark' })
$folded.ToLowerInvariant()
"Straße".Normalize([Text.NormalizationForm]::FormD).ToLowerInvariant()   # ß survives
```

Verás `U+0303 NonSpacingMark` después de la `a` de `Reunião`, y la línea final `reuniao de acao`.

## Para profundizar

- 📚 [Unicode Standard Annex #15: Normalization Forms](https://unicode.org/reports/tr15/)
- 📚 [String.Normalize (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.string.normalize)
- 📚 [Best practices for comparing strings in .NET](https://learn.microsoft.com/dotnet/standard/base-types/best-practices-strings)
- 📚 [Character encoding in .NET (chars, runes, pares sustitutos)](https://learn.microsoft.com/dotnet/standard/base-types/character-encoding-introduction)
- 📚 [Enumeración CompareOptions](https://learn.microsoft.com/dotnet/api/system.globalization.compareoptions) (la alternativa que depende de la cultura)
- 📚 [Inverted index (Wikipedia)](https://en.wikipedia.org/wiki/Inverted_index)

## Autoevaluación

1. ¿Por qué Earshot descompone (FormD) antes de quitar los acentos?
   <details><summary>Respuesta</summary>En la forma compuesta, <code>ã</code> es un solo punto de código sin un
   acento separado que quitar. FormD lo divide en <code>a</code> + una tilde combinante (categoría NonSpacingMark),
   que se puede saltar.</details>

2. ¿Por qué `ToLowerInvariant` y no `ToLower`?
   <details><summary>Respuesta</summary><code>ToLower</code> usa la cultura actual; en turco, <code>I</code> pasa a
   la <code>ı</code> sin punto. La cultura invariante pliega igual en todas las máquinas.</details>

3. Una reunión dice "nota fiscal" en una línea y "deploy" 20 minutos después. ¿La encuentra `deploy "nota fiscal"`?
   <details><summary>Respuesta</summary>Sí. La reunión coincide cuando todo su texto plegado contiene todos los
   términos; los términos no tienen que estar en la misma línea. Después, cada línea se puntúa por
   separado.</details>

4. ¿Una búsqueda de `strasse` encuentra `Straße`?
   <details><summary>Respuesta</summary>No. <code>ß</code> no tiene descomposición Unicode, así que el plegado la deja
   tal cual.</details>

5. ¿Por qué `Highlight` pliega un carácter cada vez en lugar de la línea entera?
   <details><summary>Respuesta</summary>Para que las posiciones en la cadena plegada sean iguales a las posiciones en
   la original; plegar la línea entera eliminaría caracteres (acentos, espacios extra) y desplazaría todos los
   índices.</details>
