# Conceitos

[← Plano de estudo](../07-study-plan.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

Uma página por conceito, explicado **do zero**. Todas as páginas têm a mesma forma:

- **Em uma frase**: a ideia, curta.
- **O problema que resolve**: por que o conceito existe, afinal.
- **💡 Analogia**: uma comparação do dia a dia, e onde ela deixa de funcionar.
- **Como funciona**: a mecânica, com um diagrama ou um exemplo resolvido usando valores reais do Earshot.
- **Onde aparece no Earshot**: as classes que o usam, com links.
- **🧪 Experimente**: um comando ou um programa minúsculo para vê-lo na sua própria máquina.
- **Para ir mais fundo**: 📚 documentação oficial.
- **Autoavaliação**: perguntas com respostas escondidas.

As outras páginas da wiki linkam cada termo técnico para cá na primeira vez em que ele aparece, então você pode
ler os módulos diretamente e voltar aqui quando um termo for novo.

## Por onde começar

Se você nunca estudou áudio nem reconhecimento de fala, leia estas primeiro, nesta ordem. Elas são o
vocabulário da wiki inteira:

1. [Amostragem e PCM](sampling-and-pcm.md): o que uma "faixa mono de 16 kHz" realmente é.
2. [Formato de arquivo WAV](wav-file-format.md): como essas amostras são guardadas no disco.
3. [RMS e decibéis](rms-and-decibels.md): como um programa decide que um trecho de áudio é "silêncio".
4. [Endpoints e sessões de áudio](audio-endpoints-and-sessions.md): como o Windows sabe qual app usa o
   microfone, que é como o Earshot percebe uma reunião.
5. [Espectrograma e escala mel](spectrogram-and-mel.md): o que o Whisper realmente "vê".
6. [Inferência de redes neurais](neural-network-inference.md): o que "rodar um modelo" significa.
7. [Embeddings e similaridade de cosseno](embeddings-and-cosine-similarity.md) e [Clustering](clustering.md):
   como as vozes são distinguidas.

Depois, dependendo do módulo que você estiver lendo, escolha nos grupos abaixo.

## Todos os conceitos

| Grupo | Páginas |
|---|---|
| Som e arquivos de áudio | [Amostragem e PCM](sampling-and-pcm.md), [Formato de arquivo WAV](wav-file-format.md), [RMS e decibéis](rms-and-decibels.md), [MP3 e compressão de áudio](mp3-and-audio-compression.md) |
| Áudio do Windows | [Endpoints e sessões de áudio](audio-endpoints-and-sessions.md), [Interop COM](com-interop.md), [Registro do Windows](windows-registry.md) |
| Fala e aprendizado de máquina | [Espectrograma e escala mel](spectrogram-and-mel.md), [Detecção de atividade de voz](voice-activity-detection.md), [Inferência de redes neurais](neural-network-inference.md), [Quantização de modelos](model-quantization.md), [Runtimes de GPU: CUDA e Vulkan](gpu-runtimes-cuda-vulkan.md), [Alucinações e eco](hallucinations-and-echo.md) |
| Vozes | [Embeddings e similaridade de cosseno](embeddings-and-cosine-similarity.md), [Clustering](clustering.md) |
| Modelos de linguagem e a rede | [Modelos de linguagem grandes](large-language-models.md), [HTTP e servidores de loopback](http-and-loopback-servers.md), [JSON-RPC e MCP](json-rpc-and-mcp.md) |
| Processos e concorrência | [Processo e thread](process-and-thread.md), [Async/await e cancelamento](async-await-and-cancellation.md), [Fila produtor-consumidor](producer-consumer-queue.md), [Objetos nomeados do kernel](named-kernel-objects.md), [Comunicação entre processos](inter-process-communication.md), [Job objects](job-objects.md), [Variáveis de ambiente](environment-variables.md) |
| Chamando o Windows | [P/Invoke](p-invoke.md), [Laço de mensagens e STA](message-loop-and-sta.md), [Teclas de atalho globais](global-hotkeys.md), [Captura de tela](screen-capture.md), [Console e terminal](console-and-terminal.md) |
| Arquivos e texto | [Escritas atômicas de arquivo](atomic-file-writes.md), [Markdown e front matter YAML](markdown-and-yaml-front-matter.md), [Normalização de texto e busca](text-normalization-and-search.md) |
| Segurança | [Hash criptográfico](cryptographic-hash.md), [Gerenciador de Credenciais](credential-manager.md), [Assinatura de código](code-signing.md) |
| Interface do usuário | [Data binding](data-binding.md), [Acessibilidade e UI Automation](accessibility-and-ui-automation.md), [Contraste de cores (WCAG)](color-contrast-wcag.md), [Localização e culturas](localization-and-cultures.md) |
| Build e entrega | [IL, JIT e compilação ahead-of-time](il-jit-and-ahead-of-time.md), [Testes automatizados](automated-tests.md), [GitHub Actions](github-actions.md), [Versionamento semântico](semantic-versioning.md), [Instaladores por usuário](per-user-installers.md) |

## Como os conceitos se ligam

```mermaid
flowchart LR
    PCM[Amostragem e PCM] --> WAV[Formato de arquivo WAV]
    PCM --> RMS[RMS e decibéis]
    PCM --> MP3[Compressão MP3]
    RMS --> VAD[Detecção de atividade de voz]
    PCM --> SPEC[Espectrograma e mel]
    SPEC --> NN[Inferência de redes neurais]
    NN --> Q[Quantização de modelos]
    NN --> GPU[Runtimes de GPU]
    NN --> EMB[Embeddings e similaridade de cosseno]
    EMB --> CL[Clustering]
    NN --> HAL[Alucinações e eco]
    NN --> LLM[Grandes modelos de linguagem]
    LLM --> HTTP[HTTP e servidores de loopback]
    HTTP --> MCP[JSON-RPC e MCP]
    EP[Endpoints e sessões de áudio] --> COM[Interop COM]
    EP --> REG[Registro do Windows]
    PT[Processo e thread] --> AA[Async/await e cancelamento]
    AA --> PCQ[Fila produtor-consumidor]
    PT --> NKO[Objetos nomeados do kernel]
    NKO --> IPC[Comunicação entre processos]
    PT --> JOB[Job objects]
    PT --> PINV[P/Invoke]
    PINV --> MSG[Loop de mensagens e STA]
    MSG --> HK[Atalhos de teclado globais]
```
