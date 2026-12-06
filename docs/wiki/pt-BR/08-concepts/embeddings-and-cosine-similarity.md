# Embeddings e similaridade de cosseno

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um embedding é uma lista de números que uma rede neural produz para descrever alguma coisa
> (aqui, uma voz) de modo que coisas parecidas ganhem vetores apontando em direções parecidas, e a similaridade de
> cosseno mede o quanto duas dessas direções estão próximas, de −1 a 1.

## O problema que resolve

Para saber se dois trechos de áudio são da mesma pessoa, comparar as amostras diretamente não serve para nada: a
mesma pessoa dizendo palavras diferentes gera amostras completamente diferentes. Precisamos de uma descrição **da
própria voz** (faixa de tom, timbre, sotaque, o formato do trato vocal), independente das palavras, do volume e do
microfone.

Um **speaker embedding** (embedding de falante; o Earshot o chama de **impressão de voz**) é uma descrição assim: um
vetor de tamanho fixo calculado por uma rede neural treinada com milhares de falantes, de modo que:

- o mesmo falante → vetores próximos;
- falantes diferentes → vetores distantes.

Então "é a mesma pessoa?" vira "estes dois vetores estão próximos?".

## Analogia

> 💡 **Analogia.** Pense em cada voz como uma flecha saindo do centro de uma sala. A voz da Ana sempre aponta mais ou
> menos para a janela, a do Bruno para a porta. Uma gravação nova dá uma flecha nova; se ela aponta para perto da
> janela, provavelmente é a Ana. A similaridade de cosseno mede o ângulo entre duas flechas e ignora o comprimento
> delas (o quanto a gravação foi alta ou longa). Onde a analogia falha: embeddings reais têm centenas de dimensões,
> não três, e duas pessoas diferentes *podem* apontar quase na mesma direção.

## Como funciona

### O vetor

O modelo do Earshot, o WeSpeaker ResNet34 treinado no VoxCeleb (`wespeaker_en_voxceleb_resnet34.onnx`), transforma
qualquer quantidade de fala num único vetor de algumas centenas de floats (o tamanho é fixado pelo modelo; o Earshot
nunca supõe qual é). O `SpeakerEmbeddingExtractor` do sherpa-onnx o calcula: alimente-o com áudio
(`AcceptWaveform`), marque o fim (`InputFinished`), e `Compute` devolve o `float[]`.

### Similaridade de cosseno

Para dois vetores **a** e **b**:

```
cos(a, b) = (a · b) / (|a| × |b|)
          = Σ aᵢbᵢ / ( √Σ aᵢ² × √Σ bᵢ² )
```

| Valor | Significado |
|---|---|
| 1 | mesma direção |
| 0 | perpendiculares: sem relação |
| −1 | direção oposta |

A implementação do Earshot (`VoiceLibrary.Cosine`):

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

(Ela devolve 0 quando os tamanhos diferem ou quando um vetor é todo de zeros.)

**Exemplo prático** (do teste `Voices_less_alike_than_the_threshold_stay_apart`):

```
a = [1, 0]        b = [0.6, 0.8]
a · b = 1·0.6 + 0·0.8 = 0.6
|a| = 1, |b| = √(0.36 + 0.64) = 1
cos = 0.6
```

### Normalizando

Dividir um vetor pelo seu comprimento o transforma num **vetor unitário** (comprimento 1). Aí o cosseno é só o
produto escalar. O Earshot normaliza:

- toda impressão adicionada à biblioteca de vozes (`VoiceLibrary.Add`): `[3, 4]` é guardado como `[0.6, 0.8]`
  (teste `Keeps_voices_by_name_across_loads`);
- toda impressão antes de ligar janelas (`SpeakerLinker.Normalize`), para poder usar o produto escalar simples.

### Fazendo a média de várias amostras

Uma pessoa ensinada duas vezes tem duas impressões. `VoiceLibrary.Similarity` as soma (mesma direção que a média
delas) e compara a nova impressão com isso. Como cada amostra guardada é um vetor unitário, cada uma conta igual.
Teste `Similarity_is_the_cosine_to_the_average_print`: amostras `[1, 0]` e `[0, 1]` → soma `[1, 1]`; uma impressão
`[1, 1]` tem pontuação 1.0, uma impressão `[1, 0]` tem pontuação 0.707.

### Limiares no Earshot

Dois limiares diferentes, para dois trabalhos diferentes:

```mermaid
flowchart LR
    A[impressão de voz] --> B{"comparada com"}
    B -->|"o falante de outra janela"| C["liga se o cos médio ≥ 0.7<br/>(1.2 − DiarizationThreshold)"]
    B -->|"uma pessoa conhecida"| D["dá o nome se cos ≥ 0.95<br/>(VoiceThreshold)"]
```

| Uso | Limiar | Por que tão rigoroso |
|---|---|---|
| Juntar os falantes de duas janelas de diarização (`SpeakerLinker`) | 0.7 por padrão (`1.2 − DiarizationThreshold`) | As duas impressões vêm da mesma reunião, do mesmo microfone, do mesmo dia. |
| Dar a um falante o nome de uma pessoa conhecida (`SpeakerRecognizer.Match`) | **0.95** (`VoiceThreshold`) | Impressões de reuniões e condições diferentes; um nome errado é pior do que "Pessoa 2". *"Calibrated on real calls: from 0.95 no one got a wrong name; below it, different people started to."* (Calibrado em chamadas reais: a partir de 0.95 ninguém recebeu um nome errado; abaixo disso, pessoas diferentes começaram a receber.) |

### Quanta fala uma impressão precisa

Fala de menos gera uma impressão pouco confiável. As regras do Earshot:

| Regra | Valor | Onde |
|---|---|---|
| Fala total mínima para uma impressão | 3 s | `SherpaVoiceEmbedder.MinSpeech` |
| Tirada de no máximo | 60 s, turnos mais longos primeiro | `SpeakerRecognizer.SampleLength`, `Sample` |
| Ignorando turnos menores que | 1 s | `SpeakerRecognizer.MinTurn` |
| Alternativa só para ligar janelas | 0.5 s no total, turnos ≥ 0.2 s | `SherpaSpeakerDiarizer.MinLinkSpeech`, `MinLinkTurn` |

## Onde aparece no Earshot

| Classe | O que faz com isso |
|---|---|
| [`SherpaVoiceEmbedder`](../03-modules/core-diarization.md#ivoiceembedder-e-sherpavoiceembedder) | Calcula uma impressão a partir de trechos escolhidos de uma faixa. |
| [`SpeakerRecognizer`](../03-modules/core-diarization.md#speakerrecognizer) | Escolhe os trechos; pareia impressões com vozes conhecidas (≥ 0.95, um-para-um). |
| [`SpeakerLinker`](../03-modules/core-diarization.md#localspeaker-e-speakerlinker) | Normaliza e compara impressões de janelas diferentes (cosseno médio). |
| [`VoiceLibrary`](../03-modules/core-diarization.md#knownvoice-e-voicelibrary) | Guarda impressões normalizadas por pessoa; `Cosine`, `Similarity`. |
| [`MeetingVoices`](../03-modules/core-diarization.md#meetingvoices) | Salva a impressão de cada falante da reunião pelo rótulo. |
| [`VoiceTeacher`](../03-modules/core-diarization.md#voiceproblem-voicelesson-e-voiceteacher) | Aprende uma impressão; avisa quando ela está ≥ 0.95 próxima de outra pessoa. |
| Clustering do sherpa-onnx ([Clustering](clustering.md)) | Usa a *distância* de cosseno (1 − cosseno) entre embeddings. |

A mesma ideia (textos como vetores, comparados por cosseno) é usada por mecanismos de busca e modelos de linguagem;
o Earshot só a usa para vozes.

## 🧪 Experimente

> 🧪 **Experimente.** Reproduza a regra de reconhecimento do Earshot: faça a média das amostras de uma pessoa,
> compare uma nova impressão, aplique o limiar de 0.95. Salve como `voices.cs` e rode `dotnet run voices.cs`:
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
> O primeiro falante tem pontuação de cerca de 1.00 e vira "Ana". O segundo é "bem parecido" (cerca de 0.87), mas
> ainda fica abaixo de 0.95: continua "Speaker N". Esse é o
> rigor que o limiar padrão garante.

## Para ir mais fundo

- 📚 [Similaridade de cosseno (Wikipédia)](https://en.wikipedia.org/wiki/Cosine_similarity)
- 📚 [sherpa-onnx: identificação de falantes / embeddings](https://k2-fsa.github.io/sherpa/onnx/speaker-identification/index.html)
- 📚 [WeSpeaker](https://github.com/wenet-e2e/wespeaker)
- 📚 [VoxCeleb](https://www.robots.ox.ac.uk/~vgg/data/voxceleb/)
- 📚 [Microsoft Learn: Embeddings no .NET](https://learn.microsoft.com/en-us/dotnet/ai/conceptual/embeddings)

## Autoavaliação

1. Por que o Earshot compara vozes com similaridade de cosseno e não com a distância entre os vetores?
   <details><summary>Resposta</summary>O cosseno olha só a direção, não o comprimento, então a quantidade ou o volume da fala que produziu a impressão importa menos. (Com vetores normalizados, os dois são equivalentes de qualquer forma.)</details>
2. Quanto é cos([1, 0], [0.6, 0.8])?
   <details><summary>Resposta</summary>0.6.</details>
3. Por que `VoiceLibrary.Add` normaliza as impressões?
   <details><summary>Resposta</summary>Para que cada amostra tenha comprimento 1 e conte igual quando as amostras de uma pessoa são somadas (é feita a média) para a comparação.</details>
4. Por que o limiar para dar nome a uma pessoa (0.95) é tão mais alto que o de juntar janelas (0.7)?
   <details><summary>Resposta</summary>As impressões das janelas vêm da mesma reunião e do mesmo microfone, então uma similaridade menor já significa "mesma pessoa"; dar nome compara entre reuniões, e um nome errado é pior do que um número. O 0.95 foi calibrado para que ninguém recebesse um nome errado.</details>
5. Qual é a menor quantidade de fala a partir da qual se faz uma impressão para reconhecimento?
   <details><summary>Resposta</summary>3 segundos no total (de turnos de pelo menos 1 s); menos que isso dá `null`.</details>
