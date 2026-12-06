# Markdown e front matter YAML

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** Markdown é um formato de texto puro que se lê bem do jeito que está e é renderizado como texto
> formatado, e o front matter YAML é um pequeno bloco de linhas `chave: valor` bem no topo de um arquivo Markdown que
> dá aos programas dados estruturados sobre ele.

## O problema que resolve

Uma transcrição de reunião precisa ser, ao mesmo tempo:

- **legível por uma pessoa** no Bloco de Notas, no VS Code, no Obsidian ou no GitHub, com os nomes de quem fala em
  negrito e as capturas de tela no meio do texto;
- **legível por um programa**: quando a reunião começou, qual app, qual idioma, onde está o áudio, e "este arquivo
  foi escrito pelo Earshot?";
- **texto puro**, para poder ser pesquisada, comparada (diff), sincronizada, anexada a uma conversa com um assistente
  de IA e guardada por anos sem nenhum programa especial.

O Markdown dá a primeira e a terceira; o front matter acrescenta a segunda sem quebrar as outras: ferramentas que não
conhecem front matter simplesmente o mostram como algumas linhas no topo.

## Analogia

> 💡 **Analogia.** Uma carta num envelope. O envelope (front matter) tem campos pelos quais uma máquina consegue
> ordenar: destinatário, data, selo. A carta (o corpo em Markdown) é para uma pessoa. Os Correios nunca abrem a
> carta; quem lê raramente estuda o envelope.
>
> Onde a analogia falha: um envelope de verdade é separado da carta. O front matter vive no mesmo arquivo, então um
> programa que escreve o corpo sem cuidado (digamos, um corpo que começa com `---`) pode confundir os dois.

## Como funciona

### Markdown, as partes que o Earshot usa

| Markdown | Renderiza como | O Earshot o escreve para |
|---|---|---|
| `# Transcript 2026-12-05 14:00 (ms-teams)` | Um cabeçalho de nível 1 | A linha do título. |
| `**[00:00:05] Me:** text` | **[00:00:05] Me:** text | Cada linha falada: a parte em negrito é o horário e quem fala. |
| `![alt](folder/00-12-34.png)` | Uma imagem no meio do texto | Cada captura de tela, com `Screenshot 00:12:34 - Window` como texto alternativo. |
| `[name.mp3](name.mp3)` | Um link | O áudio salvo ao lado da transcrição. |
| `<folder with spaces/x.png>` | Um link com espaços | A forma com sinais de menor/maior do CommonMark, usada quando um link tem espaços ou parênteses. |
| `_No speech detected._` | *No speech detected.* | Uma reunião vazia. |
| Uma linha vazia | Quebra de parágrafo | Depois de cada linha, para que cada linha falada seja um parágrafo próprio. |

Links relativos (`1400-teams/00-12-34.png`) são resolvidos a partir da pasta do arquivo Markdown, então a transcrição
e as suas imagens podem ser movidas juntas.

### Front matter YAML

YAML é um formato de dados baseado em indentação e em pares `chave: valor`. **Front matter** é uma convenção (vinda
de geradores de sites estáticos como Jekyll e Hugo, hoje usada pelo Obsidian, por muitos apps de notas e por
ferramentas de IA): se um arquivo Markdown **começa** com uma linha `---`, tudo até a próxima linha `---` é YAML.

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

As partes de YAML que o Earshot escreve ou lê:

| YAML | Significado |
|---|---|
| `key: value` | Um escalar simples (string, número, data, booleano, conforme o texto). |
| `key: "value"` | Uma string entre aspas duplas: `\"` e `\\` são escapes. Sempre uma string. |
| `key: 'value'` | Uma string entre aspas simples: `''` é um `'` literal. |
| `key: [a, "b, c"]` | Uma lista em linha (flow). |
| `key:` e depois linhas `- item` | Uma lista em bloco. |
| `# comment` | Ignorado (depois de um espaço). |

### O escritor do Earshot: aspas só quando necessário

[`TranscriptFormat.YamlQuote`](../../../../src/Earshot.Core/Output/TranscriptFormat.cs):

```csharp
internal static string YamlQuote(string value) =>
    value.Length > 0 && value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.') ? value : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
```

`ms-teams` é escrito sem aspas; `Revisão do "contrato"` vira `"Revisão do \"contrato\""`; um caminho do Windows vira
`"C:\\Users\\...\\recordings\\20261205-140000-ms-teams"` (cada barra invertida duplicada). As datas são escritas
pelo próprio Earshot em ISO 8601 (`2026-12-05T14:00:00-03:00`), que os parsers de YAML leem como timestamps.

> ⚠️ **Atenção.** "Sem aspas quando só há letras, dígitos, `-`, `_` e `.`" é seguro para o leitor do próprio
> Earshot, que trata todo valor como string. Um parser completo de YAML 1.1, porém, lê algumas palavras simples
> como outros tipos: `no`, `yes`, `on`, `off` viram booleanos e `1.0` vira um número. Esse é o famoso "problema da
> Noruega": o código ISO do idioma norueguês, `no`, escrito como `language: no`, é lido como `false` por esses
> parsers. Escritores que miram em qualquer leitor de YAML colocam esses valores entre aspas.

### Os leitores do Earshot: pequenos, baseados em linhas, de propósito

O Earshot não usa uma biblioteca de YAML. Ele tem dois leitores pequenos, cada um para um formato conhecido:

1. **Cabeçalhos de transcrição** ([`TranscriptLibrary.TryParseMarkdownHeader`](../03-modules/core-output.md#transcriptlibrary-classe-static-partial)):
   lê no máximo as 30 primeiras linhas, exige que a linha 1 seja `---`, encontra o `---` de fechamento, exige entre
   eles uma linha começando com `generator: Earshot`, e então divide cada linha no **primeiro** `:` (assim
   `start: 2026-12-05T14:00:00-03:00` mantém os seus dois-pontos) e tira as aspas com `YamlUnquote`, o inverso exato
   de `YamlQuote`.
2. **Detalhes no resumo de um agente** ([`MeetingDetailsFile.ParseFrontMatter`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile)):
   o resumo é escrito por um agente de IA, então ele aceita mais: listas em linha com vírgulas entre aspas, listas em
   bloco, aspas simples e duplas, comentários, uma marca de ordem de bytes antes do primeiro `---` e sinônimos
   (`title` para `subject`, `keywords` para `tags`...). Um front matter que nunca fecha não é front matter.

Por que não uma biblioteca? Os formatos são fixos e minúsculos, os leitores têm algumas dezenas de linhas cada, o
Earshot é publicado com trimming num único arquivo (menos dependências), e um leitor tolerante feito à mão nunca lança
exceção diante de uma saída estranha de um agente: ele só encontra menos valores.

### O front matter como assinatura

A linha `generator: Earshot <version>` não é enfeite: é como o Earshot reconhece os próprios arquivos. A retenção só
apaga arquivos que a carregam **dentro de um front matter que começa na linha 1** (a mesma regra da lista de
reuniões, commit `4b647a6`). Três notas que **não** são transcrições, de
`RetentionTests.Notes_that_only_mention_the_marker_are_not_transcripts`:

```text
# How Earshot marks its files                    <- marcador só no corpo
Each transcript has a line `generator: Earshot 0.1.0`.

---                                              <- o front matter do próprio usuário...
title: My notes
---

generator: Earshot                               <- ...e o marcador abaixo dele

Things to do                                     <- um .txt que termina como uma transcrição
- try Earshot                                       mas não começa como uma
-- Generated by Earshot
```

Transcrições em texto não têm front matter, então carregam uma **linha de cabeçalho** e um **rodapé** no lugar:
`Transcript 2026-12-04 09:02 - 09:14 (ms-teams, pt, model): Title` ... `-- Generated by Earshot 0.1.35`.

### Codificação e finais de linha

- Os arquivos são UTF-8 **sem** marca de ordem de bytes (BOM). Com um BOM, a primeira linha seria `\uFEFF---`, e
  muitos leitores de front matter (incluindo um ingênuo `line == "---"`) não enxergariam o front matter. O leitor de
  resumos do Earshot ainda remove um BOM, caso um agente tenha escrito um.
- O Earshot escreve com `AppendLine`, ou seja, CRLF no Windows. Os seus leitores dividem em `\n` e removem o `\r`,
  então arquivos editados em outro sistema (LF) são lidos da mesma forma. O `LinkAudioFiles` mantém o final de linha
  que o arquivo já usa.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`TranscriptWriter.RenderMarkdown`](../03-modules/core-output.md#rendermarkdown) | Escreve o front matter, o cabeçalho, o link do áudio, as linhas faladas e as capturas de tela. |
| [`TranscriptFormat`](../03-modules/core-output.md#transcriptformat-classe-internal-static-partial) | `YamlQuote` / `YamlUnquote` e os padrões de linha compartilhados pelo escritor e pelos leitores. |
| [`TranscriptLibrary`](../03-modules/core-output.md#transcriptlibrary-classe-static-partial) | Lê os cabeçalhos das transcrições; tira o front matter do agente dos resumos antes de pesquisá-los. |
| [`MeetingDetailsFile.ParseFrontMatter`](../03-modules/core-output.md#detailssource-meetingdetails-meetingdetailsfile) | Lê assunto, tags, pessoas e resumo do resumo de um agente. |
| [`TranscriptWriter.LinkAudioFiles` / `RelinkAudio`](../03-modules/core-output.md#pequenos-auxiliares) | Editam o front matter de uma transcrição existente. |
| [`RetentionService`](../03-modules/core-retention.md) | Apaga só os arquivos cujo front matter carrega o marcador. |
| [`skills/analyze-meeting/SKILL.md`](../03-modules/agent-skill.md) | Diz ao agente para escrever o front matter de detalhes no topo do resumo. |

## 🧪 Experimente

Escreva um arquivo parecido com uma transcrição numa pasta temporária e leia o front matter dele como o Earshot faz
(dividindo no primeiro `:`). Precisa do PowerShell 7 (por causa do `utf8NoBOM`):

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

Repare que `start` mantém o horário (a divisão é só no primeiro dois-pontos), e que `language: no` aqui é apenas o
texto `no`, enquanto um parser de YAML 1.1 o leria como `false`. O título ainda tem as aspas: o `YamlUnquote` do
Earshot as removeria e transformaria `\"` de volta em `"`.

## Para ir mais fundo

- 📚 [CommonMark specification](https://spec.commonmark.org/) (links com sinais de menor/maior, ênfase)
- 📚 [GitHub Flavored Markdown spec](https://github.github.com/gfm/)
- 📚 [YAML 1.2.2 specification](https://yaml.org/spec/1.2.2/)
- 📚 [Jekyll: front matter](https://jekyllrb.com/docs/front-matter/) (de onde vem a convenção)
- 📚 [Unicode byte order mark (BOM) FAQ](https://www.unicode.org/faq/utf_bom.html#BOM)

## Autoavaliação

1. O que faz de um bloco de linhas um "front matter" para os leitores do Earshot?
   <details><summary>Resposta</summary>A primeira linha do arquivo é exatamente <code>---</code> e uma linha
   posterior é <code>---</code>; as linhas entre elas são o front matter. Para uma transcrição, o marcador
   <code>generator: Earshot</code> também precisa estar dentro dele.</details>

2. Por que o leitor de cabeçalhos divide cada linha só no primeiro dois-pontos?
   <details><summary>Resposta</summary>Valores como <code>2026-12-05T14:00:00-03:00</code> e caminhos do Windows
   contêm dois-pontos.</details>

3. Por que `title: "Revisão do \"contrato\""` está entre aspas e `app: ms-teams` não?
   <details><summary>Resposta</summary>O <code>YamlQuote</code> só escreve sem aspas os valores feitos de letras,
   dígitos, <code>-</code>, <code>_</code> e <code>.</code>; o título tem espaços e aspas.</details>

4. O que dá errado com um BOM UTF-8 no início de um arquivo Markdown?
   <details><summary>Resposta</summary>A primeira linha passa a ser o caractere invisível U+FEFF seguido de
   <code>---</code>, então leitores que comparam a linha com <code>---</code> não encontram o front matter.</details>

5. Por que um arquivo Markdown do usuário que menciona `generator: Earshot` nunca pode ser apagado pela retenção?
   <details><summary>Resposta</summary>A retenção exige o marcador dentro de um front matter que começa na linha 1 (a
   regra da lista de reuniões). Uma menção no corpo, ou abaixo do front matter do próprio usuário, não conta.</details>
