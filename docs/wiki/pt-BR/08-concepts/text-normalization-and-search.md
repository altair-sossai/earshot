# Normalização de texto e busca

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** a normalização de texto reescreve as strings numa única forma canônica (mesma caixa, sem acentos,
> espaços simples) para que uma busca simples por substring encontre "Reunião" quando o usuário digita "reuniao".

## O problema que resolve

Os usuários do Earshot falam português, espanhol, inglês... As transcrições de reuniões estão cheias de acentos
(`ação`, `reunião`, `está`), e as pessoas pesquisam do jeito que digitam com pressa: `reuniao`, `ACAO`,
`nota  fiscal`. Um `string.Contains` simples não encontra nenhum desses. Pior, o *mesmo* texto visível pode estar
guardado de duas formas diferentes no Unicode (veja abaixo), então até um copiar e colar exato pode não casar.

A busca por trás do `earshot search`, da página Reuniões do app e do `search_meetings` do servidor MCP precisa,
portanto, comparar o texto **depois de dobrar** (fold) as diferenças que não importam para uma pessoa: caixa, acentos
e espaçamento.

## Analogia

> 💡 **Analogia.** Uma biblioteca que arquiva o título de cada livro em maiúsculas e sem acentos ("REUNIAO DE
> ALINHAMENTO"), e pede aos visitantes que escrevam o pedido do mesmo jeito. Dois livros cujas capas diferem só por
> um acento ou uma maiúscula vão parar na mesma prateleira, e um pedido encontra os dois.
>
> Onde a analogia falha: a biblioteca ainda mostra a capa real. Do mesmo modo, o Earshot pesquisa no texto dobrado,
> mas mostra (e destaca) a linha original.

## Como funciona

### Unicode em dois minutos

- Um **code point** é um número para um caractere: `a` é U+0061, `ã` é U+00E3.
- Alguns caracteres também podem ser escritos como uma **letra base mais marcas combinantes**: `ã` = `a` (U+0061) +
  COMBINING TILDE (U+0303). As duas formas aparecem idênticas na tela.
- A **normalização Unicode** define formas canônicas:

| Forma | Regra | `ã` vira |
|---|---|---|
| NFC (`FormC`) | Composta: usa caracteres pré-compostos quando existem | U+00E3 |
| NFD (`FormD`) | Decomposta: letras base seguidas das marcas combinantes | U+0061 U+0303 |
| NFKC / NFKD | Também substituem caracteres de "compatibilidade" (`ﬁ` → `fi`, `²` → `2`) | — |

- Cada code point tem uma **categoria geral**. Os acentos combinantes são `Mn`, "Mark, nonspacing"
  (`UnicodeCategory.NonSpacingMark` no .NET).
- As strings do .NET são **UTF-16**: cada `char` é uma unidade de 16 bits. Caracteres acima de U+FFFF (a maioria dos
  emojis) ocupam dois `char`s, um *par substituto* (surrogate pair).

### A dobra do Earshot, passo a passo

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

Exemplo completo com `"  Reunião de\nAÇÃO "`:

| Passo | Resultado |
|---|---|
| Entrada | `␣␣Reunião de⏎AÇÃO␣` |
| `Normalize(FormD)` | `␣␣Reunia◌̃o de⏎AC◌̧A◌̃O␣` (o til U+0303 e a cedilha U+0327 se separam) |
| Descartar `NonSpacingMark` | `␣␣Reuniao de⏎ACAO␣` |
| Sequências de espaço em branco → um espaço, nenhum nas pontas | `Reuniao de ACAO` |
| `ToLowerInvariant` | `reuniao de acao` |
| `Normalize(FormC)` | `reuniao de acao` (não sobra nada para compor; isso importa para letras cujas marcas não foram descartadas) |

Escolhas que vale notar:

- **Minúsculas invariantes**, não as da cultura atual: num sistema turco, `"I".ToLower()` é `ı` (sem ponto), o que
  quebraria a correspondência. A cultura invariante dá o mesmo resultado em qualquer máquina.
- **Dobrar os dois lados e depois comparar com `Ordinal`.** Os termos da consulta e o texto da reunião passam pela
  mesma função; depois disso, `haystack.Contains(term, StringComparison.Ordinal)` é uma comparação rápida byte a byte.
  A alternativa, `CompareInfo.IndexOf(text, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)`, leva a
  cultura em conta e faz isso a cada comparação; o Earshot dobra cada texto uma vez e depois confere todos os termos.
- **O espaço em branco faz parte da dobra.** `"nota  fiscal"` com dois espaços, ou dividido entre linhas, casa com a
  frase `"nota fiscal"`.

### O que a dobra *não* faz

| Entrada | Dobrada | Por quê |
|---|---|---|
| `Straße` | `straße` | `ß` não tem decomposição; a minúscula o mantém. Uma busca por `strasse` não casa. |
| `Søren`, `Łódź` | `søren`, `łodz` | `ø` e `ł` são letras próprias, não `o`/`l` mais uma marca. |
| `ﬁle` (ligadura) | `ﬁle` | Formas de compatibilidade precisam de NFKD, que o Earshot não usa. |
| `deploys` vs `deploy` | — | Busca por substring: `deploy` casa dentro de `deploys`, mas não há stemming (redução ao radical: `deployed` ↔ `deploying`). |
| `reunião` vs `reuniões` | `reuniao` vs `reunioes` | Palavras diferentes depois da dobra; não há tratamento de plural. |

Isso é aceitável para busca de reuniões em português, espanhol e inglês, que é para o que a dobra foi ajustada.

### Da dobra à busca

O [`TranscriptLibrary.Search`](../03-modules/core-output.md#search) se apoia nela:

1. **Termos.** A regex `"([^"]+)"|\S+` divide a consulta em palavras e frases entre aspas (`"quoted phrases"`); cada uma é dobrada;
   duplicatas são removidas. `deploy "Nota  Fiscal"` → `deploy`, `nota fiscal`.
2. **Filtro de reuniões (E).** Uma reunião casa quando o seu texto dobrado (app, título, detalhes, transcrição
   inteira, resumo) contém **todos** os termos.
3. **Ranking de linhas.** Cada linha ganha uma pontuação = número de termos distintos que contém. As melhores linhas
   (5 para o MCP, 3 para a CLI) são escolhidas pela pontuação, empates pela posição, e depois mostradas na ordem de
   leitura.
4. **Sem índice.** Cada busca lê os arquivos. Com 30 dias de retenção, são algumas dezenas de transcrições, e a busca
   para depois de `limit` reuniões. Um motor de busca com *índice invertido* (termo → lista de documentos) escalaria
   para milhões, ao custo de manter o índice sincronizado com os arquivos.

### Destacando o texto original

A CLI mostra as ocorrências em amarelo **na linha original**, com acentos
([`SearchCommand.Highlight`](../../../../src/Earshot.Cli/Commands/SearchCommands.cs)). As posições na string dobrada
precisam corresponder às posições na original, então ela dobra **um `char` de cada vez**:

```csharp
// Compare letter by letter without accents; the Normalize of a single character keeps the length at 0 or 1.
var plain = new StringBuilder(text.Length);
foreach (var c in text)
{
    var n = TranscriptLibrary.Normalize(c.ToString());
    plain.Append(n.Length == 1 ? n[0] : '\0');
}
```

`ã` sozinho dobra para `a` (comprimento 1), um espaço para nada (substituído por `\0`, que nenhum termo contém), então
o índice *i* em `plain` é o índice *i* em `text`. Depois cada ocorrência de cada termo marca um intervalo, e os
trechos marcados são envolvidos em `[yellow]...[/]` do Spectre.

> ⚠️ **Atenção.** Dobrar um único `char` supõe que cada `char` é um caractere inteiro. Uma metade de par substituto
> (um dos dois `char`s de um emoji) não é Unicode válido sozinha, e o `string.Normalize` do .NET documenta uma
> `ArgumentException` para caracteres inválidos. Código que percorre strings `char` a `char` deveria iterar sobre
> `Rune`s ou elementos de texto.

### Outros lugares onde o Earshot dobra texto

- O `MeetingTitle.Slug` usa o mesmo truque de FormD-e-descartar-marcas para fazer nomes de arquivo: `"Reunião de
  Alinhamento: Q1"` → `reuniao-de-alinhamento-q1` (só letras e dígitos ASCII, o resto vira `-`).
- O `MeetingDetails.Clean` remove tags e pessoas duplicadas com `DistinctBy(TranscriptLibrary.Normalize)`, então
  `Ana` e `ána` contam uma vez só.
- O prompt de detalhes ([Core: detalhes](../03-modules/core-details.md)) dobra os nomes e a transcrição para conferir
  que uma pessoa foi de fato mencionada.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`TranscriptLibrary.Normalize` / `Terms` / `Search`](../03-modules/core-output.md#transcriptlibrary-classe-static-partial) | A dobra, o parser da consulta, o casamento com E e o ranking de linhas. |
| [`SearchCommand.Excerpt` / `Highlight`](../03-modules/core-output.md#cli-earshot-search-searchcommand) | Corta linhas longas em volta da primeira ocorrência; destaca no texto original. |
| [`McpServer`](../03-modules/core-output.md#mcpserver) | A ferramenta `search_meetings`. |
| `MeetingsViewModel` (app) | A caixa de busca da página Reuniões (veja [App: páginas](../03-modules/app-pages.md)). |
| [`MeetingDetails.Clean`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | Remove tags e pessoas duplicadas pelo valor dobrado. |
| `MeetingTitle.Slug` | Slugs para nomes de arquivo (veja [Core: detecção](../03-modules/core-detection.md)). |
| `DetailsPrompt` | Confere os nomes das pessoas contra a transcrição (veja [Core: detalhes](../03-modules/core-details.md)). |

## 🧪 Experimente

Veja a decomposição e a dobra no PowerShell (7 ou Windows PowerShell):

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

Você vai ver `U+0303 NonSpacingMark` depois do `a` de `Reunião`, e a linha final `reuniao de acao`.

## Para ir mais fundo

- 📚 [Unicode Standard Annex #15: Normalization Forms](https://unicode.org/reports/tr15/)
- 📚 [String.Normalize (Microsoft Learn)](https://learn.microsoft.com/dotnet/api/system.string.normalize)
- 📚 [Best practices for comparing strings in .NET](https://learn.microsoft.com/dotnet/standard/base-types/best-practices-strings)
- 📚 [Character encoding in .NET (chars, runes, surrogate pairs)](https://learn.microsoft.com/dotnet/standard/base-types/character-encoding-introduction)
- 📚 [CompareOptions enumeration](https://learn.microsoft.com/dotnet/api/system.globalization.compareoptions) (a alternativa que leva a cultura em conta)
- 📚 [Inverted index (Wikipédia)](https://en.wikipedia.org/wiki/Inverted_index)

## Autoavaliação

1. Por que o Earshot decompõe (FormD) antes de remover os acentos?
   <details><summary>Resposta</summary>Na forma composta, <code>ã</code> é um único code point, sem um acento separado
   para descartar. A FormD o divide em <code>a</code> + um til combinante (categoria NonSpacingMark), que pode ser
   pulado.</details>

2. Por que `ToLowerInvariant` e não `ToLower`?
   <details><summary>Resposta</summary>O <code>ToLower</code> usa a cultura atual; em turco, <code>I</code> vira em
   minúscula o <code>ı</code> sem ponto. A cultura invariante dobra do mesmo jeito em qualquer máquina.</details>

3. Uma reunião diz "nota fiscal" numa linha e "deploy" 20 minutos depois. `deploy "nota fiscal"` a encontra?
   <details><summary>Resposta</summary>Sim. A reunião casa quando o seu texto dobrado inteiro contém todos os termos;
   os termos não precisam estar na mesma linha. Depois cada linha é pontuada separadamente.</details>

4. Uma busca por `strasse` encontra `Straße`?
   <details><summary>Resposta</summary>Não. <code>ß</code> não tem decomposição Unicode, então a dobra o deixa como
   está.</details>

5. Por que o `Highlight` dobra um caractere de cada vez em vez da linha inteira?
   <details><summary>Resposta</summary>Para que as posições na string dobrada sejam iguais às posições na original;
   dobrar a linha inteira removeria caracteres (acentos, espaços extras) e deslocaria todos os índices.</details>
