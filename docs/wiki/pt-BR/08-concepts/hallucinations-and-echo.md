# Alucinações e eco

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** uma *alucinação* é um texto que o Whisper escreve sem que ninguém o tenha dito (tipicamente
> "Thanks for watching!" no silêncio), e *eco* é a voz dos outros participantes saindo dos seus alto-falantes e
> voltando para o seu microfone, fazendo a mesma frase aparecer duas vezes; o Earshot remove os dois depois da
> transcrição.

## O problema que resolve

Dois tipos diferentes de falas erradas acabam numa transcrição bruta:

1. **Alucinações.** O Whisper foi treinado com uma quantidade enorme de vídeos da internet com legendas. Essas
   legendas terminam com "Thanks for watching", "Please subscribe", "Subtitles by the Amara.org community", ou marcam
   "[Music]". Diante de silêncio, ruído ou música, o decodificador ainda precisa escrever *alguma coisa* provável, e
   essas frases são muito prováveis nesses dados de treino. Então ele as escreve.
2. **Eco.** Sem fones de ouvido, a voz das outras pessoas sai dos alto-falantes do notebook e entra no seu
   microfone. O Earshot grava o microfone (`me.wav`) e a saída do computador (`others.wav`) separadamente, então a
   mesma frase é transcrita **duas vezes**: uma como "Others" (o original limpo) e outra, um pouco distorcida, como
   "Me".

As duas parecem falas reais e enganariam quem lê a transcrição, ou uma IA que a resume.

## Analogia

> 💡 **Analogia.** Uma alucinação é um estenógrafo que cochila e escreve a frase de encerramento do seu programa de
> TV favorito. Eco é um estenógrafo numa sala com um alto-falante que escreve a frase de um convidado duas vezes:
> uma vinda do convidado, outra vinda do alto-falante, atribuindo a segunda a você. Onde a analogia falha: um
> estenógrafo de verdade sabe quando inventou algo; o Whisper não dá nenhum sinal confiável, então o Earshot precisa
> de regras.

## Como funciona

### Alucinações: prevenir, depois filtrar

**Prevenir.** A maioria das alucinações vem do silêncio. Rodar um **VAD** antes faz o Whisper ver principalmente
fala ([Detecção de atividade de voz](voice-activity-detection.md)). Os trechos são cortados em volta da fala, com
uma folga de só 250 ms.

**Filtrar.** O que ainda passa é conferido por `HallucinationFilter.IsHallucination`, em cada segmento que o
Whisper devolve, *antes* de ele ser guardado:

1. **Normalizar** o texto: minúsculas, remover acentos (decomposição Unicode, descartando as marcas combinantes),
   trocar a pontuação por espaços, juntar espaços repetidos. `"[Música]"` → `"musica"`, `"Amara.org"` →
   `"amara org"`.
2. Descartar o segmento se o resultado for **vazio** (só pontuação: `"..."`).
3. Descartá-lo se o texto normalizado **inteiro** for uma frase conhecida (inglês, português, espanhol):
   `thanks for watching`, `obrigado por assistir`, `gracias por ver`, `music`, `musica`, `silencio`, `applause`...
4. Descartá-lo se ele **contiver**, em qualquer posição, um fragmento de crédito de legenda: `amara org`,
   `legendas pela comunidade`, `subtitulos realizados por`.

Só são descartados os *segmentos inteiros* que são uma frase conhecida. Regra do comentário no código: *"Only
unambiguous signatures: short real utterances ("obrigado", "thank you", "tchau") are common at the end of meetings
and must be kept."* (Só assinaturas inequívocas: falas reais curtas, como "obrigado", "thank you", "tchau", são
comuns no fim das reuniões e precisam ser mantidas.) Teste `Keeps_real_speech`: "Obrigado!", "Thank you.",
"Tchau, pessoal." são mantidas.

| Texto do Whisper | Normalizado | Descartado? |
|---|---|---|
| `Thanks for watching!` | `thanks for watching` | sim (frase conhecida) |
| `[Música]` | `musica` | sim |
| `Legendas pela comunidade Amara.org` | `legendas pela comunidade amara org` | sim (frase conhecida e fragmento) |
| `...` | *(vazio)* | sim |
| `Obrigado!` | `obrigado` | **não** |
| `Thanks for watching the demo, team.` | `thanks for watching the demo team` | **não** (não é a frase inteira) |

`Transcription.FilterHallucinations` (ligado por padrão) desliga o filtro para testes.

### Eco: mesmas palavras, mesmo momento

`EchoFilter.Remove` descarta um segmento **"Me"** quando um segmento **"Others"**:

1. **se sobrepõe a ele no tempo**, com uma folga de 1.5 s de cada lado (o eco chega um pouco atrasado, e os
   timestamps do Whisper são aproximados), **e**
2. **contém a maior parte das palavras dele**: a fração das palavras (normalizadas) do segmento Me que também
   aparecem no segmento Others é **≥ 0.6**.

```mermaid
flowchart LR
    A["Segmento Me"] --> B{"um segmento Others<br/>dentro de ±1.5 s?"}
    B -- não --> K[manter]
    B -- sim --> C{"≥ 60% das minhas palavras<br/>nas dele?"}
    C -- não --> K
    C -- sim --> D[descartar como eco]
```

**Exemplo prático** (teste `Drops_me_segments_that_repeat_what_others_said_at_the_same_time`):

| Faixa | 2–8 s |
|---|---|
| Others | "O cliente precisa de uma integração com a API de pagamentos **a fim** de janeiro." |
| Me | "O cliente precisa de uma integração com a API de pagamentos **no final** de janeiro." |

A fala Me tem 15 palavras; 13 delas aparecem na fala Others (todas menos "no" e "final"): 13 / 15 ≈ 0.87 ≥ 0.6 →
eco, descartada. A cópia do microfone vem um pouco distorcida (passou por um alto-falante e pela sala), e é por isso
que a regra tolera diferenças.

Só falas "Me" são descartadas: a gravação de loopback ("Others") é o original digital, a cópia do microfone é o eco.

Dois testes mostram o que é **mantido**: a mesma frase dita um minuto depois
(`Keeps_similar_text_said_at_a_different_time`) e uma resposta diferente que se sobrepõe no tempo
(`Keeps_overlapping_but_different_speech`).

> ⚠️ **Atenção.** Uma resposta curta de verdade que repete a outra pessoa no mesmo momento ("Sim." enquanto ela diz
> "Sim.") também é descartada. A regra não consegue distinguir um eco de "Sim" do seu próprio "Sim".

`Transcription.RemoveEcho` (ligado por padrão) controla isso. Ele roda no nível da reunião, em `SessionTranscriber`,
depois que as duas faixas são transcritas e antes da diarização (então os rótulos ainda são os genéricos "Me" e
"Others").

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`HallucinationFilter`](../03-modules/core-transcription.md#hallucinationfilter) | Frases e fragmentos conhecidos, `Normalize`. |
| [`WhisperTranscriber.TranscribeRegionsAsync`](../03-modules/core-transcription.md#transcriberegionsasync-trecho-por-trecho) | Aplica o filtro a cada segmento antes de guardá-lo em cache. |
| [`WhisperTranscriber.DetectSpeech`](../03-modules/core-transcription.md#detectspeech-encontrando-os-trechos) | VAD primeiro, para que o Whisper raramente veja silêncio. |
| [`EchoFilter`](../03-modules/core-transcription.md#echofilter) | Descarta falas "Me" que repetem falas "Others" sobrepostas. |
| [`SessionTranscriber`](../03-modules/core-pipeline.md) | Roda o `EchoFilter` quando `RemoveEcho` está ligado. |
| [Normalização de texto e busca](text-normalization-and-search.md) | A mesma ideia de remover acentos é usada na pesquisa nas transcrições. |

## 🧪 Experimente

> 🧪 **Experimente.** Reproduza a normalização e a similaridade de eco do Earshot. Salve como `echo.cs` e rode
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
> Esperado: `similarity = 0.87` e `musica`.

## Para ir mais fundo

- 📚 [Artigo do Whisper (seção sobre transcrição de áudios longos e modos de falha)](https://arxiv.org/abs/2212.04356)
- 📚 [Discussões do OpenAI Whisper sobre alucinações](https://github.com/openai/whisper/discussions)
- 📚 [Microsoft Learn: normalização Unicode (`String.Normalize`)](https://learn.microsoft.com/en-us/dotnet/api/system.string.normalize)
- 📚 [Eco acústico (Wikipédia)](https://en.wikipedia.org/wiki/Echo_suppression_and_cancellation)

## Autoavaliação

1. Por que o Whisper escreve "Thanks for watching" no silêncio?
   <details><summary>Resposta</summary>Ele foi treinado com legendas de vídeos da internet em que essa frase é muito comum; sem fala, o decodificador escreve um texto que era provável nos seus dados de treino.</details>
2. Por que "Obrigado!" é mantido, mas "Obrigado por assistir." é descartado?
   <details><summary>Resposta</summary>Agradecimentos curtos de verdade são comuns no fim das reuniões; só frases prontas inequívocas (o segmento inteiro sendo "obrigado por assistir") são tratadas como alucinações.</details>
3. Por que o filtro de eco só descarta falas "Me"?
   <details><summary>Resposta</summary>A faixa "Others" é o loopback digital, o original. A cópia da mesma frase captada pelo microfone é o eco.</details>
4. Quais duas condições precisam valer para uma fala "Me" ser descartada como eco?
   <details><summary>Resposta</summary>Uma fala "Others" se sobrepõe a ela dentro de 1.5 s, e pelo menos 60% das palavras normalizadas da fala Me aparecem nessa fala Others.</details>
5. Que fala real o filtro de eco pode perder?
   <details><summary>Resposta</summary>Uma resposta curta que repete o que a outra pessoa diz no mesmo momento (ex.: as duas dizem "Sim."), que parece exatamente um eco.</details>
