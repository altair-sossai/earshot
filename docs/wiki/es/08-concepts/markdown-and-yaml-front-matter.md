# Markdown y front matter YAML

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** Markdown es un formato de texto plano que se lee bien tal cual y se muestra como texto con
> formato, y el front matter YAML es un pequeño bloque de líneas `key: value` en la parte superior de un archivo
> Markdown que da a los programas datos estructurados sobre él.

## El problema que resuelve

La transcripción de una reunión debe ser, al mismo tiempo:

- **legible para una persona** en el Bloc de notas, VS Code, Obsidian o GitHub, con los nombres de quien habla en
  negrita y las capturas de pantalla integradas;
- **legible para un programa**: cuándo empezó la reunión, qué app, qué idioma, dónde está el audio, y "¿este
  archivo lo escribió Earshot?";
- **texto plano**, para que se pueda buscar, comparar, sincronizar, adjuntar a un chat con un asistente de IA y
  conservar durante años sin un programa especial.

Markdown da lo primero y lo tercero; el front matter añade lo segundo sin estropear lo demás: las herramientas que
no conocen el front matter simplemente lo muestran como unas líneas al principio.

## Analogía

> 💡 **Analogía.** Una carta en un sobre. El sobre (front matter) tiene campos por los que una máquina puede
> clasificar: destinatario, fecha, sello. La carta (cuerpo Markdown) es para una persona. La oficina de correos
> nunca abre la carta; el lector rara vez estudia el sobre.
>
> Dónde deja de funcionar: un sobre real está separado de la carta. El front matter vive en el mismo archivo, así
> que un programa que escriba el cuerpo sin cuidado (por ejemplo, un cuerpo que empiece por `---`) puede confundir
> los dos.

## Cómo funciona

### Markdown, las partes que usa Earshot

| Markdown | Se muestra como | Earshot lo escribe para |
|---|---|---|
| `# Transcript 2026-12-05 14:00 (ms-teams)` | Un encabezado de nivel 1 | La línea de título. |
| `**[00:00:05] Me:** text` | **[00:00:05] Me:** text | Cada línea hablada: la parte en negrita es la hora y quien habla. |
| `![alt](folder/00-12-34.png)` | Una imagen integrada | Cada captura de pantalla, con `Screenshot 00:12:34 - Window` como texto alternativo. |
| `[name.mp3](name.mp3)` | Un enlace | El audio guardado junto a la transcripción. |
| `<folder with spaces/x.png>` | Un enlace con espacios | La forma con corchetes angulares de CommonMark, usada cuando un enlace tiene espacios o paréntesis. |
| `_No speech detected._` | *No speech detected.* | Una reunión vacía. |
| Una línea vacía | Salto de párrafo | Después de cada línea, para que cada línea hablada sea su propio párrafo. |

Los enlaces relativos (`1400-teams/00-12-34.png`) se resuelven desde la carpeta del archivo Markdown, así que la
transcripción y sus imágenes pueden moverse juntas.

### Front matter YAML

YAML es un formato de datos basado en la indentación y en pares `key: value`. El **front matter** es una convención
(de generadores de sitios estáticos como Jekyll y Hugo, hoy usada por Obsidian, muchas apps de notas y herramientas
de IA): si un archivo Markdown **empieza** con una línea `---`, todo lo que hay hasta la siguiente línea `---` es
YAML.

```markdown
---
app: ms-teams
title: "Revisão do \"contrato\""
start: 2026-12-01T09:00:00-03:00
duration: 00:30:00
language: pt
audio_files: ["0900-ms-teams-revisao.mp3"]
generator: Earshot 0.1.35
---

# Transcript 2026-12-01 09:00 (ms-teams): Revisão do "contrato"
```

Las piezas de YAML que Earshot escribe o lee:

| YAML | Significado |
|---|---|
| `key: value` | Un escalar plano (cadena, número, fecha o booleano según el texto). |
| `key: "value"` | Una cadena entre comillas dobles: `\"` y `\\` son escapes. Siempre es una cadena. |
| `key: 'value'` | Una cadena entre comillas simples: `''` es una `'` literal. |
| `key: [a, "b, c"]` | Una lista en línea (flow). |
| `key:` y luego líneas `- item` | Una lista en bloque. |
| `# comment` | Se ignora (tras un espacio). |

### El escritor de Earshot: comillas solo cuando hacen falta

[`TranscriptFormat.YamlQuote`](../../../../src/Earshot.Core/Output/TranscriptFormat.cs):

```csharp
internal static string YamlQuote(string value) =>
    value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? value : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
```

`ms-teams` se escribe tal cual; `Revisão do "contrato"` se convierte en `"Revisão do \"contrato\""`; una ruta de
Windows se convierte en `"C:\\Users\\...\\recordings\\20261205-140000-ms-teams"` (cada barra invertida duplicada).
Las fechas las escribe el propio Earshot en ISO 8601 (`2026-12-05T14:00:00-03:00`), que los parsers de YAML leen
como marcas de tiempo.

> ⚠️ **Cuidado.** "Tal cual cuando solo hay letras, dígitos, `-`, `_` y `.`" es seguro para el lector propio de
> Earshot, que trata todos los valores como cadenas. Un parser completo de YAML 1.1, en cambio, lee algunas
> palabras planas como otros tipos: `no`, `yes`, `on`, `off` se convierten en booleanos y `1.0` en un número. Es el
> famoso "problema de Noruega": el código de idioma ISO del noruego, `no`, escrito como `language: no`, esos parsers
> lo leen como `false`. Los escritores que apuntan a cualquier lector de YAML ponen esos valores entre comillas.

### Los lectores de Earshot: pequeños, por líneas, a propósito

Earshot no usa ninguna biblioteca de YAML. Tiene dos lectores pequeños, cada uno para una forma conocida:

1. **Cabeceras de transcripciones** ([`TranscriptLibrary.TryParseMarkdownHeader`](../03-modules/core-output.md#transcriptlibrary-clase-estática-parcial)):
   lee como mucho las 30 primeras líneas, exige que la línea 1 sea `---`, busca el `---` de cierre, exige una línea
   que empiece por `generator: Earshot` entre ellos, y luego divide cada línea por los **primeros** `:` (así
   `start: 2026-12-05T14:00:00-03:00` conserva sus dos puntos) y quita las comillas con `YamlUnquote`, el inverso
   exacto de `YamlQuote`.
2. **Detalles en el resumen de un agente** ([`MeetingDetailsFile.ParseFrontMatter`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile)):
   el resumen lo escribe un agente de IA, así que acepta más: listas en línea con comas entre comillas, listas en
   bloque, comillas simples y dobles, comentarios, una marca de orden de bytes antes del primer `---`, y sinónimos
   (`title` por `subject`, `keywords` por `tags`...). Un front matter que nunca se cierra no es front matter.

¿Por qué no una biblioteca? Las formas son fijas y diminutas, cada lector ocupa unas pocas decenas de líneas,
Earshot se publica con trimming como un único archivo (menos dependencias), y un lector hecho a mano y tolerante
nunca lanza una excepción ante una salida rara de un agente: simplemente encuentra menos valores.

### El front matter como firma

La línea `generator: Earshot <version>` no es decoración: es la forma en que Earshot reconoce sus propios archivos.
La retención borra solo los archivos que la llevan **dentro de un front matter que empieza en la línea 1** (la
misma regla que la lista de reuniones, commit `4b647a6`). Tres notas que **no** son transcripciones, de
`RetentionTests.Notes_that_only_mention_the_marker_are_not_transcripts`:

```text
# How Earshot marks its files                    <- marker only in the body
Each transcript has a line `generator: Earshot 0.1.0`.

---                                              <- the user's own front matter...
title: My notes
---

generator: Earshot                               <- ...and the marker below it

Things to do                                     <- a .txt that ends like a transcript
- try Earshot                                       but does not start like one
-- Generated by Earshot
```

Las transcripciones en texto no tienen front matter, así que llevan en su lugar una **línea de cabecera** y un
**pie**: `Transcript 2026-12-04 09:02 - 09:14 (ms-teams, pt, model): Title` ... `-- Generated by Earshot 0.1.35`.

### Codificación y finales de línea

- Los archivos son UTF-8 **sin** marca de orden de bytes (BOM). Con un BOM, la primera línea sería `\uFEFF---`, y
  muchos lectores de front matter (incluido un ingenuo `line == "---"`) no verían el front matter. El lector de
  resúmenes de Earshot aun así quita un BOM, por si un agente lo escribió.
- Earshot escribe con `AppendLine`, es decir, CRLF en Windows. Sus lectores dividen por `\n` y recortan `\r`, así
  que los archivos editados en otro sistema (LF) se leen igual. `LinkAudioFiles` conserva el final de línea que el
  archivo ya use.

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`TranscriptWriter.RenderMarkdown`](../03-modules/core-output.md#rendermarkdown) | Escribe el front matter, el encabezado, el enlace al audio, las líneas habladas y las capturas de pantalla. |
| [`TranscriptFormat`](../03-modules/core-output.md#transcriptformat-clase-estática-parcial-interna) | `YamlQuote` / `YamlUnquote` y los patrones de línea que comparten el escritor y los lectores. |
| [`TranscriptLibrary`](../03-modules/core-output.md#transcriptlibrary-clase-estática-parcial) | Lee las cabeceras de las transcripciones; quita el front matter del agente de los resúmenes antes de buscar en ellos. |
| [`MeetingDetailsFile.ParseFrontMatter`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | Lee el asunto, las etiquetas, las personas y el resumen del resumen de un agente. |
| [`TranscriptWriter.LinkAudioFiles` / `RelinkAudio`](../03-modules/core-output.md#pequeños-métodos-auxiliares) | Editan el front matter de una transcripción existente. |
| [`RetentionService`](../03-modules/core-retention.md) | Borra solo los archivos cuyo front matter lleva la marca. |
| [`skills/analyze-meeting/SKILL.md`](../03-modules/agent-skill.md) | Le dice al agente que escriba el front matter de los detalles al principio del resumen. |

## 🧪 Pruébalo

Escribe un archivo parecido a una transcripción en una carpeta temporal y lee su front matter como lo hace Earshot
(dividiendo por los primeros `:`). Necesita PowerShell 7 (por `utf8NoBOM`):

```powershell
$file = Join-Path $env:TEMP "front-matter-demo.md"
@'
---
app: ms-teams
title: "Revisão do \"contrato\""
start: 2026-12-01T09:00:00-03:00
language: no
generator: Earshot 0.1.35
---

# Transcript 2026-12-01 09:00 (ms-teams)
'@ | Set-Content $file -Encoding utf8NoBOM

$lines = Get-Content $file
$end = [array]::IndexOf($lines, '---', 1)
$lines[1..($end - 1)] | ForEach-Object { $k, $v = $_ -split ':', 2; '{0,-10} = [{1}]' -f $k.Trim(), $v.Trim() }
```

Fíjate en que `start` conserva su hora (se divide solo por los primeros dos puntos), y en que `language: no` aquí es
solo el texto `no`, mientras que un parser de YAML 1.1 lo leería como `false`. El título aún tiene sus comillas: el
`YamlUnquote` de Earshot las quitaría y convertiría `\"` de nuevo en `"`.

## Para profundizar

- 📚 [Especificación de CommonMark](https://spec.commonmark.org/) (enlaces con corchetes angulares, énfasis)
- 📚 [Especificación de GitHub Flavored Markdown](https://github.github.com/gfm/)
- 📚 [Especificación de YAML 1.2.2](https://yaml.org/spec/1.2.2/)
- 📚 [Jekyll: front matter](https://jekyllrb.com/docs/front-matter/) (de donde viene la convención)
- 📚 [Unicode byte order mark (BOM) FAQ](https://www.unicode.org/faq/utf_bom.html#BOM)

## Autoevaluación

1. ¿Qué hace que un bloque de líneas sea "front matter" para los lectores de Earshot?
   <details><summary>Respuesta</summary>La primera línea del archivo es exactamente <code>---</code> y una línea
   posterior es <code>---</code>; las líneas de en medio son el front matter. En una transcripción, la marca
   <code>generator: Earshot</code> también debe estar dentro.</details>

2. ¿Por qué el lector de cabeceras divide cada línea solo por los primeros dos puntos?
   <details><summary>Respuesta</summary>Valores como <code>2026-12-05T14:00:00-03:00</code> y las rutas de Windows
   contienen dos puntos.</details>

3. ¿Por qué `title: "Revisão do \"contrato\""` va entre comillas pero `app: ms-teams` no?
   <details><summary>Respuesta</summary><code>YamlQuote</code> escribe tal cual solo los valores formados por
   letras, dígitos, <code>-</code>, <code>_</code> y <code>.</code>; el título tiene espacios y comillas.</details>

4. ¿Qué sale mal con un BOM de UTF-8 al principio de un archivo Markdown?
   <details><summary>Respuesta</summary>La primera línea pasa a ser el carácter invisible U+FEFF seguido de
   <code>---</code>, así que los lectores que comparan la línea con <code>---</code> no encuentran el front
   matter.</details>

5. ¿Por qué un archivo Markdown del usuario que menciona `generator: Earshot` nunca puede ser borrado por la
   retención?
   <details><summary>Respuesta</summary>La retención exige la marca dentro de un front matter que empiece en la
   línea 1 (la regla de la lista de reuniones). Una mención en el cuerpo, o debajo del front matter propio del
   usuario, no cuenta.</details>
