# Diarização de falantes

[← Reconhecimento de fala com o Whisper](03-speech-recognition-with-whisper.md) · [Início](../README.md) · Próximo: [Modelos de linguagem, locais e por API →](05-language-models-local-and-api.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Esta página ensina diarização de falantes do zero e depois mostra exatamente como o Earshot faz cada etapa. O
código é explicado classe por classe em [Diarização](../03-modules/core-diarization.md).

> 📖 **Do zero:** [Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md),
> [Clustering](../08-concepts/clustering.md), [Inferência de redes neurais](../08-concepts/neural-network-inference.md).

## 1. O problema

O Whisper escreve *o que* foi dito, não *quem* disse. O Earshot já separa **você** de **todo o resto** de graça,
porque o seu microfone e o som do computador são gravados em duas faixas
([Áudio](../03-modules/core-audio.md)). Mas numa chamada com quatro colegas, a faixa "Others" mistura os quatro.

A **diarização de falantes** responde: *quem falou quando?* A saída dela é uma lista de **turnos**:

```
0:00:03.0 – 0:00:05.5   speaker 0
0:00:05.5 – 0:00:08.0   speaker 1
0:00:08.4 – 0:00:12.1   speaker 0
```

Os falantes são **anônimos**: "speaker 0" só quer dizer "a mesma voz dos outros turnos marcados com 0". Dar um
*nome* a uma voz é outra tarefa, o **reconhecimento de falantes**, que precisa de vozes aprendidas antes.

> 💡 **Analogia.** Imagine separar uma pilha de cartas sem assinatura em montes pela caligrafia, sem saber quem as
> escreveu. Dá para dizer "estas cinco são da mesma pessoa", mas não quem é essa pessoa. Se alguém te entrega uma
> carta assinada pela Ana, aí você consegue etiquetar o monte que combina com ela. A analogia deixa de funcionar
> quando há sobreposição: duas pessoas falando ao mesmo tempo é como uma carta escrita por duas mãos.

## 2. As três etapas clássicas

```mermaid
flowchart LR
    A[áudio] --> B["1. Segmentação<br/>onde há fala?<br/>onde muda quem fala?"]
    B --> C["2. Embeddings<br/>uma impressão de voz por trecho"]
    C --> D["3. Clusterização<br/>agrupar impressões parecidas"]
    D --> E[turnos: início, fim, falante]
```

### Etapa 1 — Segmentação (pyannote segmentation 3.0)

A primeira rede responde, a cada poucos milissegundos: *tem alguém falando? É a mesma pessoa de antes, uma nova,
ou duas ao mesmo tempo?*

O Earshot usa o **pyannote segmentation 3.0** (`pyannote-segmentation-3-0.onnx`, licença MIT), do projeto
[pyannote.audio](https://github.com/pyannote/pyannote-audio). Ele olha **janelas de 10 segundos** de áudio a 16 kHz
e, para cada frame curto, diz quais de até **3 falantes locais** estão ativos, permitindo **no máximo 2 ao mesmo
tempo**. Ele faz isso com uma saída "powerset": em vez de três respostas sim/não, escolhe uma entre 7 classes
(ninguém, A, B, C, A+B, A+C, B+C). As janelas deslizam pelo áudio e se sobrepõem, então cada momento é visto várias
vezes; os resultados são combinados.

O "falante local A" de uma janela de 10 segundos não tem nada a ver com o "falante local A" da próxima: a
segmentação só separa vozes *dentro* de uma janela. Ligá-las ao longo de todo o áudio é trabalho das etapas 2 e 3.

### Etapa 2 — Embeddings de falante (WeSpeaker ResNet34)

Um **embedding** (aqui: uma **impressão de voz**) é uma lista de números, um vetor, produzido por uma rede neural
treinada de forma que:

- duas gravações da **mesma** voz deem vetores apontando quase na **mesma direção**;
- vozes **diferentes** deem vetores apontando em direções diferentes;
- o que é dito, e o volume, importem o mínimo possível.

O Earshot usa um modelo **WeSpeaker ResNet34** treinado no **VoxCeleb** (milhares de vozes de celebridades tiradas
de entrevistas), arquivo `wespeaker_en_voxceleb_resnet34.onnx` (CC BY 4.0). "ResNet34" é o formato da rede: uma rede
convolucional residual de 34 camadas, a mesma família usada para imagens, aqui aplicada a um espectrograma da voz.

O quanto duas impressões se parecem é medido com a **similaridade de cosseno**: o cosseno do ângulo entre os
vetores. 1 = mesma direção (mesma voz, muito provavelmente), 0 = sem relação, negativo = opostas. Veja
[Embeddings e similaridade de cosseno](../08-concepts/embeddings-and-cosine-similarity.md).

Dentro do pipeline do sherpa-onnx, uma impressão é calculada para cada janela de segmentação de 10 segundos e para
cada falante local ativo nela, a partir dos frames em que esse falante fala sozinho (os frames com sobreposição
ficam de fora). (Essas janelas de segmentação de 10 segundos são internas ao sherpa-onnx; não são as janelas de
diarização de 10 *minutos* do Earshot, da seção 4.)

### Etapa 3 — Clusterização, e o limiar

Agora há um saco de impressões, muitas por pessoa real. A **clusterização** as agrupa sem saber quantos grupos
existem. O sherpa-onnx usa **clusterização hierárquica aglomerativa**:

1. Comece com cada impressão no seu próprio cluster.
2. Junte repetidamente os dois clusters mais próximos.
3. Pare de acordo com uma destas regras:
   - um **número conhecido** de clusters (`num_clusters` > 0): pare quando restarem esses tantos;
   - um **limiar**: pare quando os clusters mais próximos estiverem mais distantes que o limiar.

"Distância" aqui é a **distância de cosseno** = 1 − similaridade de cosseno. O sherpa-onnx usa **complete
linkage** (ligação completa): a distância entre dois clusters é a distância entre os seus dois membros *menos*
parecidos, então um cluster só cresce quando *todos* nele estão próximos.

O limiar é o principal botão de ajuste. O Earshot o expõe como `Transcription.DiarizationThreshold` (padrão 0.5):

| Limiar | Efeito |
|---|---|
| mais baixo (ex.: 0.3) | a junção para mais cedo → **mais** falantes (uma pessoa pode ser dividida em duas) |
| mais alto (ex.: 0.8) | a junção vai mais longe → **menos** falantes (duas pessoas podem ser juntadas) |

Veja [Clustering](../08-concepts/clustering.md) para um exemplo resolvido.

### Por dentro: limpando os turnos

Depois da clusterização, todo frame tem um falante. Duas regrinhas deixam os turnos legíveis (valores do Earshot):

- `MinDurationOn = 0.3 s`: trechos de fala mais curtos que isso são descartados (uma tosse, um "hm").
- `MinDurationOff = 0.5 s`: um intervalo mais curto que isso entre dois trechos do **mesmo** falante é fechado.

## 3. sherpa-onnx

O **sherpa-onnx** (do projeto k2-fsa, a equipe do "next-gen Kaldi") é uma biblioteca C++ que roda modelos de fala
(reconhecimento, VAD, diarização, embeddings de falante) com o **ONNX Runtime**, o motor da Microsoft para rodar
redes neurais salvas no formato **ONNX** (Open Neural Network Exchange: um formato de arquivo portátil para modelos
treinados). Ele tem um pacote .NET, `org.k2fsa.sherpa.onnx` (o Earshot usa a 2.0.3), com as bibliotecas nativas
dentro.

Para diarização ele oferece `OfflineSpeakerDiarization`, que faz as três etapas:

| Tipo do sherpa-onnx | O Earshot usa para |
|---|---|
| `OfflineSpeakerDiarizationConfig` | caminhos dos modelos, threads, provider `"cpu"`, clusterização (`NumClusters`, `Threshold`), `MinDurationOn/Off` |
| `OfflineSpeakerDiarization.ProcessWithCallback(samples, callback, arg)` | diarizar uma janela; o callback informa o progresso |
| `SpeakerEmbeddingExtractor` / `CreateStream` / `AcceptWaveform` / `Compute` | uma impressão de voz a partir de trechos escolhidos de uma faixa |

"Offline" quer dizer que ele vê de uma vez todo o áudio que recebe (não um fluxo ao vivo). Tudo roda **localmente
na CPU**; nada é enviado para lugar nenhum.

## 4. Diarização em janelas e ligação das janelas por impressão de voz

Diarizar uma faixa inteira de 75 minutos de uma vez levava *"about 8 minutes"* (cerca de 8 minutos) depois do fim
da reunião (commit `5ca507b`), e só pode começar quando a reunião acaba. Em vez disso, o Earshot corta a faixa em
**janelas** de `Transcription.DiarizationWindowMinutes` (padrão **10 minutos**), diariza cada janela **assim que ela
é gravada** (em segundo plano, com poucas threads, ao lado da transcrição ao vivo) e **liga** os falantes das
janelas depois.

```mermaid
flowchart TB
    subgraph W1["janela 0–10 min"]
        a0["falante 0"]
        a1["falante 1"]
    end
    subgraph W2["janela 10–20 min"]
        b0["falante 0"]
        b1["falante 1"]
        b2["falante 2"]
    end
    subgraph W3["janela 20–25 min"]
        c0["falante 0"]
    end
    a0 -- "cos 0.91" --- b1
    a1 -- "cos 0.88" --- b0
    b1 -- "cos 0.86" --- c0
    M["reunião: Speaker 1 = a0+b1+c0<br/>Speaker 2 = a1+b0<br/>Speaker 3 = b2"]
```

(Similaridades *ilustrativas*.)

O problema: os números dos falantes são **locais a cada janela**. O falante 0 da janela 1 pode ser o falante 1 da
janela 2. A solução:

1. Quando uma janela é diarizada, tire uma **impressão de voz para cada um dos seus falantes** (de até 60 s dos
   turnos mais longos dele; com uma alternativa mais fraca para quem quase não falou).
2. No fim, rode uma segunda **clusterização aglomerativa**, pequena, sobre todas as impressões (janela, falante)
   (`SpeakerLinker`):
   - similaridade de cosseno média entre grupos (average linkage, ligação média);
   - **nunca junte dois falantes da mesma janela** (a diarização já os distinguiu ali);
   - pare quando o melhor par estiver abaixo da **similaridade de ligação** (`1.2 − DiarizationThreshold`, ou seja,
     0.7 por padrão) ou, quando `Transcription.Speakers` estiver definido, quando restarem esses tantos falantes.

Resultados relatados no commit `5ca507b`, em cópias de três chamadas reais (10, 23 e 75 minutos):

- Depois da chamada de 75 minutos, a transcrição ficou pronta **99 s** depois do fim (em vez de cerca de 12
  minutos); depois da chamada de 23 minutos, 61 s.
- Os falantes **concordaram com a diarização da faixa inteira em 100%, 84% e 87% da fala**, *"about as much as a
  small change of settings does (a window step of 0.15 instead of 0.1: 99%, 89%, 87%)"* (mais ou menos o mesmo que
  uma pequena mudança de configuração: um passo de janela de 0.15 em vez de 0.1).
- *"Faster embedding models and more threads were tried and dropped: they gained less than 1.5x and split people
  apart."* (Modelos de embedding mais rápidos e mais threads foram testados e descartados: ganharam menos de 1,5x e
  dividiam pessoas.)

Definir `DiarizationWindowMinutes = 0` volta à diarização da faixa inteira depois da reunião.

## 5. Dos turnos às linhas da transcrição

Os segmentos do Whisper e os turnos da diarização são feitos separadamente e não se alinham exatamente.
`SpeakerAssigner` dá a cada segmento do Whisper **o falante cujos turnos mais se sobrepõem a ele** (somando as
sobreposições por falante), ou o turno mais próximo dentro de 1 s quando nada se sobrepõe; caso contrário, a linha
fica com o rótulo genérico "Others".

Os falantes são então numerados **na ordem em que aparecem pela primeira vez na transcrição**: a primeira pessoa
remota a falar é "Speaker 1" (`Output.SpeakerLabelTemplate`, padrão `Speaker {n}`). Na faixa do microfone de uma
chamada, as pessoas na sala com você viram "Me / Speaker 1".

## 6. Reconhecendo vozes conhecidas

A diarização dá falantes anônimos. Para dar nomes a eles, o Earshot mantém uma pequena **biblioteca de vozes**
(`%LOCALAPPDATA%\Earshot\voices.json`): para cada pessoa, uma ou mais impressões de voz. **Só impressões, nunca
áudio**, e só neste computador (README, "Who is speaking?").

```mermaid
sequenceDiagram
    participant D as faixa diarizada
    participant R as SpeakerRecognizer
    participant L as VoiceLibrary
    D->>R: turnos por falante
    R->>R: Sample: turnos mais longos ≥ 1 s, até 60 s
    R->>R: Embed → impressão por falante (precisa de ≥ 3 s)
    R->>L: Similarity(voz, impressão) para cada par
    R->>R: fica com pares ≥ VoiceThreshold (0.95), mais parecidos primeiro, um para um
    R-->>D: falante 2 → "Ana"
```

- A impressão de cada falante é comparada com a **impressão média** de cada pessoa conhecida (cosseno).
- Pares abaixo de `Transcription.VoiceThreshold` (padrão **0.95**) são ignorados. *"Calibrated on real calls: from
  0.95 no one got a wrong name; below it, different people started to."* (Calibrado em chamadas reais: a partir de
  0.95 ninguém recebeu um nome errado; abaixo disso, pessoas diferentes começaram a receber.) (`EarshotOptions.cs`,
  commit `99ef93c`).
- A correspondência é **um para um, mais parecidos primeiro**: uma pessoa dá nome a no máximo um falante por faixa.
- Falantes com nome não usam número: "Ana", "Speaker 1", "Speaker 2".

Depois da diarização, a impressão de cada falante também é **salva com a reunião** (`others.wav.voices.json`, por
rótulo), para que depois se possa ensinar uma voz a partir daquela reunião exatamente como o reconhecimento a viu.

### Ensinando uma voz

Dois jeitos (README):

```powershell
earshot voices add Ana --transcript E:\Earshot\2026-12-04\1400-ms-teams.md --speaker "Speaker 2"
earshot voices add Ana --audio ana.m4a     # 20 s or more of that person
```

A partir de uma transcrição, `VoiceTeacher`:

1. encontra a pasta de áudio da reunião pelo cabeçalho da transcrição (`audio:`) e escolhe `me.wav` ou
   `others.wav`;
2. usa a impressão salva com a reunião para aquele rótulo, se houver (sem precisar de modelos);
3. senão, lê as linhas daquele falante (cada uma até a linha seguinte, no máximo 20 s), encontra a fala de verdade
   dentro delas com um detector de energia (juntando pausas abaixo de 0.3 s entre palavras) e calcula uma impressão
   a partir de até 60 s;
4. adiciona a impressão à biblioteca, avisando se a nova impressão já está muito perto da de outra pessoa.

A partir de um clipe, converte o arquivo para 16 kHz mono e calcula uma impressão a partir dos primeiros 60 s.

Uma segunda amostra de outra reunião deixa o reconhecimento mais confiável: as impressões da pessoa são somadas em
uma média.

## 7. Como o Earshot faz: resumo

| Etapa | Quem | Configuração |
|---|---|---|
| Escolher faixas | `SessionTranscriber.DiarizationTargets` | `Diarization` (Others), `DiarizeMicrophone` (Me) |
| Cortar em janelas | `SherpaSpeakerDiarizer.Windows` | `DiarizationWindowMinutes` (10) |
| Diarizar uma janela | sherpa-onnx `OfflineSpeakerDiarization` | `DiarizationThreshold` (0.5), `Speakers` (0 = automático) |
| Diarizar durante a gravação | `LiveTranscription` → `Prediarize` | `WhileRecording` |
| Guardar janelas em cache | `DiarizationCache` (`*.diarization.json`) | chave = configurações + tamanhos dos modelos |
| Ligar janelas | `SpeakerLinker` | similaridade de ligação `1.2 − threshold` |
| Linhas → falantes | `SpeakerAssigner` | `SpeakerLabelTemplate` |
| Nomes | `SpeakerRecognizer` + `VoiceLibrary` | `VoiceThreshold` (0.95) |
| Salvar impressões | `MeetingVoices` (`*.voices.json`) | — |
| Ensinar | `VoiceTeacher` | — |

Se qualquer coisa falhar na diarização, a transcrição ainda é escrita com os rótulos genéricos: *"A diarization
failure never loses the transcript"* (uma falha na diarização nunca perde a transcrição) (`SessionTranscriber.Diarize`).

## 8. Limites

- **Fala sobreposta:** a segmentação permite dois falantes ao mesmo tempo, mas o Whisper escreve um só fluxo de
  texto, e uma linha recebe só um falante.
- **Vozes parecidas** podem ser juntadas; **uma mesma voz em condições muito diferentes** (headset, depois o
  microfone do notebook) pode ser dividida.
- **Falas muito curtas** ("sim", "ok") podem não render uma impressão confiável, nem mesmo um falante.
- O limiar de reconhecimento de 0.95 é rígido de propósito: um nome errado é pior que "Speaker 2".

## 🧪 Experimente

> 🧪 **Experimente.** Meça o quanto duas impressões de voz se parecem com a similaridade de cosseno, a operação no
> centro da ligação de janelas e do reconhecimento de vozes. Salve como `cosine.cs` e rode `dotnet run cosine.cs`
> (.NET 10 ou mais recente):
>
> ```csharp
> // The vectors are illustrative "prints"; real ones come from the WeSpeaker model.
> float[] anaMonday  = [0.9f, 0.1f, 0.3f];
> float[] anaFriday  = [0.8f, 0.2f, 0.35f];
> float[] bruno      = [0.1f, 0.9f, 0.2f];
>
> Console.WriteLine($"Ana vs Ana:   {Cosine(anaMonday, anaFriday):0.000}");
> Console.WriteLine($"Ana vs Bruno: {Cosine(anaMonday, bruno):0.000}");
>
> static float Cosine(float[] a, float[] b)
> {
>     double dot = 0, na = 0, nb = 0;
>     for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
>     return (float)(dot / Math.Sqrt(na * nb));   // same formula as VoiceLibrary.Cosine
> }
> ```
>
> Depois experimente `earshot transcribe <a podcast clip>.mp3 --diarize --no-save --print` com
> `$env:EARSHOT_HOME` apontando para uma pasta temporária (ele oferece baixar os modelos lá antes).

## Para ir mais fundo

- 📚 [Documentação de diarização de falantes do sherpa-onnx](https://k2-fsa.github.io/sherpa/onnx/speaker-diarization/index.html)
- 📚 [Repositório do sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)
- 📚 [Model card do pyannote segmentation 3.0](https://huggingface.co/pyannote/segmentation-3.0)
- 📚 [pyannote.audio](https://github.com/pyannote/pyannote-audio)
- 📚 [WeSpeaker](https://github.com/wenet-e2e/wespeaker)
- 📚 [Conjunto de dados VoxCeleb](https://www.robots.ox.ac.uk/~vgg/data/voxceleb/)
- 📚 [ONNX](https://onnx.ai/) e [ONNX Runtime](https://onnxruntime.ai/)

## Autoavaliação

1. Qual é a diferença entre diarização de falantes e reconhecimento de falantes?
   <details><summary>Resposta</summary>A diarização descobre quem falou quando, com rótulos anônimos (speaker 0, 1...). O reconhecimento dá um nome conhecido a uma voz, comparando-a com vozes aprendidas antes.</details>
2. Quais são as três etapas do pipeline clássico de diarização, e qual modelo faz cada uma no Earshot?
   <details><summary>Resposta</summary>Segmentação (pyannote segmentation 3.0), embeddings (WeSpeaker ResNet34 treinado no VoxCeleb), clusterização (aglomerativa, no sherpa-onnx).</details>
3. Você está recebendo falantes demais (uma pessoa dividida em duas). Que configuração você muda, e em que direção?
   <details><summary>Resposta</summary>Aumente `Transcription.DiarizationThreshold` (mais alto = menos falantes), ou defina `Transcription.Speakers` se souber quantos são.</details>
4. Por que a diarização em janelas precisa de impressões de voz de todos os falantes de todas as janelas?
   <details><summary>Resposta</summary>Os números dos falantes são locais a cada janela. As impressões são o que o `SpeakerLinker` compara para decidir quais falantes locais, em janelas diferentes, são a mesma pessoa.</details>
5. Por que dois falantes da mesma janela nunca são ligados?
   <details><summary>Resposta</summary>A diarização viu os dois naquela janela e os separou; juntá-los contradiria essa evidência.</details>
6. O que o Earshot guarda sobre uma pessoa conhecida, e onde?
   <details><summary>Resposta</summary>Só impressões de voz (vetores de números), nunca áudio, em `%LOCALAPPDATA%\Earshot\voices.json`, neste computador.</details>
7. Por que o limiar de reconhecimento é tão alto, 0.95?
   <details><summary>Resposta</summary>Foi calibrado em chamadas reais: a partir de 0.95 ninguém recebeu um nome errado; abaixo disso, pessoas diferentes começaram a receber. Um nome errado é pior que um número.</details>
