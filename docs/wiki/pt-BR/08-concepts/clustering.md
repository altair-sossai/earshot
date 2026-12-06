# Clustering

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** clustering (agrupamento) junta itens parecidos sem que ninguém diga quais são os grupos; no
> Earshot ele agrupa impressões de voz para que cada grupo seja uma pessoa, e um limiar (ou uma contagem conhecida)
> decide quando parar de agrupar.

## O problema que resolve

A diarização produz muitas impressões de voz: uma para cada trecho curto em que alguém fala
([Diarização de falantes](../02-fundamentals/04-speaker-diarization.md)). Ninguém disse quantas pessoas existem, nem
a quem pertence cada impressão. Precisamos juntar as impressões da mesma voz e manter vozes diferentes separadas.
Isso é **clustering**: agrupamento não supervisionado por similaridade.

O Earshot faz isso duas vezes:

1. **dentro de cada janela de diarização**, pelo sherpa-onnx (impressões de pedaços de segmentação de 10 segundos →
   falantes da janela);
2. **entre janelas**, pelo próprio `SpeakerLinker` do Earshot (falantes de cada janela → falantes da reunião).

## Analogia

> 💡 **Analogia.** Você esvazia um pote de botões misturados numa mesa e os separa sem uma lista de cores: começa
> com cada botão sozinho, vai juntando os dois montes que parecem mais iguais e para quando os montes que sobram
> são claramente diferentes. "Claramente diferentes" é o seu limiar: rigoroso demais, e você termina com muitos
> montinhos; frouxo demais, e você mistura azul-marinho com preto. Onde a analogia falha: botões não mudam de cor;
> uma voz num headset e a mesma voz no microfone de um notebook podem parecer duas "cores".

## Como funciona

### Clustering aglomerativo (hierárquico)

1. Início: cada item é o seu próprio cluster.
2. Encontre os dois clusters **mais próximos**; junte-os.
3. Repita até que uma regra de parada diga para parar.

"Mais próximos" exige uma distância entre itens e uma regra para a distância entre **grupos** (o *linkage*, ou
critério de ligação):

| Linkage | Distância entre grupos | Comportamento |
|---|---|---|
| single (simples) | o par de membros mais próximo | cadeias longas; pode juntar pessoas diferentes por causa de uma única impressão ambígua |
| **complete** (completo) | o par de membros mais distante | grupos compactos: todos de um grupo estão perto de todos os outros |
| **average** (médio) | a média sobre todos os pares | meio-termo |

Regras de parada:

- **limiar**: parar quando os grupos restantes mais próximos estão mais distantes do que *t*;
- **contagem**: parar quando sobram *k* grupos.

### Por dentro do sherpa-onnx

A diarização do sherpa-onnx agrupa os embeddings com **complete linkage** sobre a **distância de cosseno**
(1 − similaridade de cosseno, veja [Embeddings e similaridade de cosseno](embeddings-and-cosine-similarity.md)). O
Earshot passa:

- `Clustering.NumClusters` = `Transcription.Speakers` quando ele é conhecido e a faixa é uma única janela; caso
  contrário, `-1`;
- `Clustering.Threshold` = `Transcription.DiarizationThreshold` (padrão **0.5**), usado quando a contagem não é
  informada.

**Exemplo prático** (impressões *ilustrativas*, vetores unitários 2-D dados pelo ângulo; limiar 0.5):

| Impressão | Ângulo |
|---|---|
| A1 | 0° |
| A2 | 10° |
| A3 | 20° |
| B1 | 80° |
| B2 | 90° |

Distância de cosseno = 1 − cos(diferença de ângulo): 10° → 0.015, 20° → 0.060, 70° → 0.658, 80° → 0.826, 90° → 1.000.

| Passo | Grupos mais próximos (complete linkage) | Distância | Ação |
|---|---|---|---|
| 1 | {A1} {A2} | 0.015 | juntar |
| 2 | {B1} {B2} | 0.015 | juntar |
| 3 | {A1,A2} {A3} | max(0.060, 0.015) = 0.060 | juntar |
| 4 | {A1,A2,A3} {B1,B2} | max = d(A1,B2) = 1.000 | 1.000 > 0.5 → **parar** |

Dois falantes. Com um limiar de 1.1, o passo 4 também juntaria: um falante. Com 0.01, nada se junta: cinco
falantes. É esse o botão que `DiarizationThreshold` expõe: **maior = menos falantes**.

### Por dentro do `SpeakerLinker` do Earshot

Juntar janelas também é aglomerativo, escrito em C# em
[`SpeakerLinker.cs`](../../../../src/Earshot.Core/Diarization/SpeakerLinker.cs), com três diferenças:

- **average linkage** sobre a **similaridade** de cosseno (maior = mais próximo);
- uma **restrição cannot-link** (não podem se ligar): dois falantes da mesma janela nunca ficam num mesmo grupo (a
  diarização já os separou ali), e um falante sem impressão não pode se juntar a ninguém;
- parar quando a melhor similaridade média fica abaixo de `1.2 − DiarizationThreshold` (0.7 por padrão), ou, com
  `Transcription.Speakers` definido, quando sobram essa quantidade de grupos.

```mermaid
flowchart TD
    A["cada (janela, falante)<br/>no seu próprio grupo"] --> B["para cada par de grupos<br/>que pode se juntar"]
    B --> C["cosseno médio de<br/>todos os pares de membros"]
    C --> D{"melhor ≥ 0.7?<br/>(ou contagem não atingida)"}
    D -- sim --> E[juntar o melhor par]
    E --> B
    D -- não --> F["numerar os grupos pela<br/>primeira janela"]
```

**Exemplo prático** (teste `A_known_number_of_speakers_joins_the_most_alike_until_it_is_reached`): três janelas,
um falante em cada, impressões `[1,0,0]`, `[0.6,0.8,0]`, `[0,0,1]`, `count = 2`, `minSimilarity = 0.99`. O par mais
parecido são as duas primeiras (cosseno 0.6). Sem contagem, 0.6 < 0.99 faria parar; com `count = 2` ele junta mesmo
assim, dando `[0, 0, 1]`.

### Escolhendo o limiar

| Sintoma | Mudança |
|---|---|
| Uma pessoa aparece como "Pessoa 1" e "Pessoa 3" | aumente `DiarizationThreshold` (ex.: 0.6), ou defina `Speakers` |
| Duas pessoas são juntadas num único falante | diminua `DiarizationThreshold` (ex.: 0.4) |
| Você sabe exatamente quem participa | defina `Transcription.Speakers` |

Validação: `DiarizationThreshold` precisa ser > 0 e < 2 (a distância de cosseno fica entre 0 e 2); `Speakers` de 0
a 20.

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`SherpaSpeakerDiarizer.Config`](../03-modules/core-diarization.md#cachekey-diarization-config-dispose) | Passa `NumClusters` e `Threshold` para o sherpa-onnx. |
| [`SherpaSpeakerDiarizer.LinkSimilarity`](../03-modules/core-diarization.md#funções-auxiliares-estáticas) | Converte o limiar do clustering na similaridade de ligação (`1.2 − t`, limitada a 0.1–0.95). |
| [`SpeakerLinker.Link`](../03-modules/core-diarization.md#localspeaker-e-speakerlinker) | Clustering com average linkage e restrições, sobre os falantes das janelas. |
| [`SpeakerRecognizer.Match`](../03-modules/core-diarization.md#speakerrecognizer) | Não é clustering: um *pareamento* guloso um-para-um de falantes com vozes conhecidas. |
| [`ConfigValidator`](../03-modules/core-configuration.md) | Verificação de faixa do limiar e da contagem de falantes. |

## 🧪 Experimente

> 🧪 **Experimente.** Rode clustering com complete linkage sobre o exemplo prático e mude o limiar. Salve como
> `cluster.cs` e rode `dotnet run cluster.cs`:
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
> Esperado: 5, 2 e 1 falante(s).

## Para ir mais fundo

- 📚 [Clustering hierárquico (Wikipédia)](https://en.wikipedia.org/wiki/Hierarchical_clustering)
- 📚 [scikit-learn: clustering aglomerativo e linkage](https://scikit-learn.org/stable/modules/clustering.html#hierarchical-clustering)
- 📚 [Diarização de falantes do sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/speaker-diarization/index.html)
- 📚 [Código-fonte do sherpa-onnx: fast-clustering.cc](https://github.com/k2-fsa/sherpa-onnx/blob/master/sherpa-onnx/csrc/fast-clustering.cc)

## Autoavaliação

1. No clustering aglomerativo, o que decide quando parar?
   <details><summary>Resposta</summary>Um limiar (parar quando os grupos mais próximos estão mais distantes do que ele) ou uma contagem-alvo de grupos.</details>
2. Aumentar `DiarizationThreshold` de 0.5 para 0.7: mais ou menos falantes?
   <details><summary>Resposta</summary>Menos: as junções continuam até distâncias maiores, tanto dentro das janelas quanto (pela similaridade de ligação menor) entre janelas.</details>
3. O que é complete linkage, e por que ele combina com vozes?
   <details><summary>Resposta</summary>A distância entre dois grupos é a distância entre os seus membros mais distantes. Um grupo só cresce se todos nele estiverem próximos, o que evita encadear pessoas diferentes por causa de uma única impressão ambígua.</details>
4. Que restrição o `SpeakerLinker` acrescenta que o clustering do sherpa-onnx não tem?
   <details><summary>Resposta</summary>Dois falantes da mesma janela nunca podem ser juntados, e um falante sem impressão não se junta a ninguém.</details>
5. Parear falantes com vozes conhecidas é um clustering?
   <details><summary>Resposta</summary>Não. `SpeakerRecognizer.Match` é um pareamento guloso um-para-um contra vozes conhecidas fixas, com um limiar (0.95).</details>
