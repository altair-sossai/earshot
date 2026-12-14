# Wiki de desenvolvimento do Earshot

[English](../en/README.md) · [Español](../es/README.md)

Bem-vindo à wiki de desenvolvimento do **Earshot**, o programa para Windows que percebe quando uma reunião online
começa, grava os dois lados da chamada e a transforma em transcrição no seu próprio computador.

Esta wiki foi escrita para quem programa bem em C#, mas ainda não conhece este código nem os assuntos em que ele
se apoia: áudio digital, a pilha de áudio do Windows (WASAPI), reconhecimento de fala com Whisper, diarização de
falantes, modelos de linguagem, WPF, publicação em arquivo único (single-file), GitHub Actions. Cada classe é
explicada, cada decisão é justificada e cada tecnologia tem link para a sua documentação oficial.

> **Escopo:** esta wiki explica o **código e a engenharia**. Para aprender a *usar* o Earshot, leia o
> [manual de uso](../../manual.pt-BR.md) e o [README](../../../README.pt-BR.md).

> Conferida contra o código em 10/12/2026 (commit `94c0968`, publicado como `v0.1.38`).

---

## Por onde começar

1. [O que o Earshot faz](01-overview/01-what-earshot-does.md)
2. [A vida de uma reunião](01-overview/03-life-of-a-meeting.md), do microfone acendendo até a transcrição no
   disco
3. [Pipeline](03-modules/core-pipeline.md), o coração do gravador (`RecordingEngine`)
4. [Transcrição](03-modules/core-transcription.md), onde o áudio vira texto

Para estudar a fundo, siga o **[Plano de estudo](07-study-plan.md)**.

> **É novo em áudio, reconhecimento de fala ou nas entranhas do Windows?** Comece pelos **[Conceitos](08-concepts/README.md)**:
> uma página por termo (amostragem, WAV, decibéis, sessões de áudio, espectrograma, embeddings, clustering, mutex,
> job object, hash, MCP...), explicado do zero, com uma analogia, um exemplo com valores reais e onde aparece no
> Earshot. As outras páginas linkam cada termo para lá.

### Trilhas de leitura

| Se você quer... | Leia nesta ordem |
|---|---|
| **Entender o produto** (o que ele garante e o que não garante) | [O que o Earshot faz](01-overview/01-what-earshot-does.md) → [A vida de uma reunião](01-overview/03-life-of-a-meeting.md) → [Modelo de ameaças](06-security-and-privacy/01-threat-model.md) |
| **Mudar o código** | [Arquitetura](01-overview/02-architecture.md) → [Índice de módulos](03-modules/README.md) → [Testes](04-tests/01-tests.md) → o módulo que você vai mudar |
| **Entender como o som vira transcrição** | [Áudio digital](02-fundamentals/01-digital-audio.md) → [Áudio do Windows e WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) → [Áudio](03-modules/core-audio.md) → [Reconhecimento de fala com o Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) → [Transcrição](03-modules/core-transcription.md) → [Diarização de falantes](02-fundamentals/04-speaker-diarization.md) → [Diarização](03-modules/core-diarization.md) → [Saída](03-modules/core-output.md) |
| **Entender as partes de IA** (resumos, tarefas, agentes) | [Modelos de linguagem](02-fundamentals/05-language-models-local-and-api.md) → [Detalhes da reunião](03-modules/core-details.md) → [Detecção de tarefas](03-modules/core-task-detection.md) → [Saída › servidor MCP](03-modules/core-output.md) → [Skill para agentes](03-modules/agent-skill.md) |
| **Entender as janelas** (ícone perto do relógio, painel, aplicativo) | [Aplicativos de console com Spectre](02-fundamentals/09-console-apps-with-spectre.md) → [CLI: Program e comandos](03-modules/cli-program-and-commands.md) → [CLI: segundo plano e ícone](03-modules/cli-background-and-tray.md) → [WPF e MVVM](02-fundamentals/08-wpf-and-mvvm.md) → [App: shell e serviços](03-modules/app-shell-and-services.md) → [App: páginas](03-modules/app-pages.md) |
| **Entender como uma release é construída e entregue** | [Publicação .NET](02-fundamentals/06-dotnet-publishing.md) → [Build e publicação](05-operations/01-build-and-publish.md) → [CI e release](05-operations/02-ci-and-release.md) → [Instalador](05-operations/03-installer.md) → [Atualizações](03-modules/core-updates.md) |

```mermaid
flowchart LR
    subgraph Fundamentals["2. Fundamentos"]
        F1[Áudio digital]
        F2[WASAPI]
        F3[Whisper]
        F4[Diarização]
        F5[Modelos de linguagem]
        F8[WPF e MVVM]
        F9[Spectre.Console]
    end
    subgraph Modules["3. Módulos"]
        M1[Detecção]
        M2[Áudio]
        M3[Transcrição]
        M4[Diarização]
        M5[Pipeline]
        M6[Detalhes]
        M7[CLI]
        M8[App]
        M9[Detecção de tarefas]
    end
    F1 --> M2
    F2 --> M1
    F2 --> M2
    F3 --> M3
    F4 --> M4
    M1 --> M5
    M2 --> M5
    M3 --> M5
    M4 --> M5
    F5 --> M6
    F5 --> M9
    M9 -.->|companheiro| M5
    F9 --> M7
    F8 --> M8
```

### O que você precisa para acompanhar os exemplos

Muitas páginas têm blocos **🧪 Experimente** com comandos e pequenos programas. Para rodá-los:

| Ferramenta | Para quê | Onde conseguir |
|---|---|---|
| SDK do .NET 11 | Compilar o Earshot e rodar os exemplos em C# com `dotnet run app.cs` (um único arquivo `.cs`, sem projeto) | [Download do .NET](https://dotnet.microsoft.com/download) |
| PowerShell | Registro do Windows, processos, arquivos, hashes | Vem com o Windows |
| Uma cópia do Earshot com a sua própria pasta de dados | Testar comandos sem mexer nas suas reuniões reais: `$env:EARSHOT_HOME = "$env:TEMP\earshot-dev"` | Compilada a partir do código-fonte ([Build e publicação](05-operations/01-build-and-publish.md)) |
| Audacity (opcional) | Olhar as faixas WAV, a forma de onda e o espectrograma delas | [audacityteam.org](https://www.audacityteam.org) |

⚠️ Nunca rode experimentos contra o seu `%LOCALAPPDATA%\Earshot` real ou a sua pasta de transcrições. Defina
`EARSHOT_HOME` para uma pasta temporária antes: a cópia passa a ter a sua própria configuração, logs, gravações,
trava e `earshot stop`, e não atrapalha o Earshot instalado.

---

## Mapa da wiki

### 1. Visão geral
| Página | Conteúdo |
|---|---|
| [O que o Earshot faz](01-overview/01-what-earshot-does.md) | O problema, as garantias, os três executáveis, os arquivos no disco, o que vai para a internet |
| [Arquitetura](01-overview/02-architecture.md) | Projetos, pastas, convenções, um só gravador para a CLI e o aplicativo, processos, pastas de dados |
| [A vida de uma reunião](01-overview/03-life-of-a-meeting.md) | Cada passo, em ordem, com diagramas |
| [Glossário](01-overview/04-glossary.md) | Termos de áudio, Windows, aprendizado de máquina e do Earshot |

### 2. Fundamentos
| Página | Assunto |
|---|---|
| [Áudio digital](02-fundamentals/01-digital-audio.md) | Amostragem, PCM, taxa de amostragem, canais, reamostragem, relógios, MP3 |
| [Áudio do Windows e WASAPI](02-fundamentals/02-windows-audio-and-wasapi.md) | Endpoints, captura e loopback, sessões de áudio, o repositório de consentimento do microfone, NAudio |
| [Reconhecimento de fala com o Whisper](02-fundamentals/03-speech-recognition-with-whisper.md) | O modelo, whisper.cpp, Whisper.net, prompts, decodificação, VAD, runtimes |
| [Diarização de falantes](02-fundamentals/04-speaker-diarization.md) | Segmentação, embeddings, clustering, sherpa-onnx, janelas, vozes conhecidas |
| [Modelos de linguagem, locais e por API](02-fundamentals/05-language-models-local-and-api.md) | LLMs, llama.cpp, GGUF, APIs dos provedores, `IChatClient` |
| [Publicação .NET](02-fundamentals/06-dotnet-publishing.md) | Arquivo único autocontido, trimming, ReadyToRun, por que não Native AOT |
| [Concorrência e processos](02-fundamentals/07-concurrency-and-processes.md) | Tasks, cancelamento, locks, objetos nomeados do kernel, processos filhos |
| [WPF e MVVM](02-fundamentals/08-wpf-and-mvvm.md) | XAML, binding, MVVM Toolkit, MahApps.Metro |
| [Aplicativos de console com Spectre](02-fundamentals/09-console-apps-with-spectre.md) | Spectre.Console, comandos, renderização ao vivo, códigos de saída |

### 3. [Módulos](03-modules/README.md)
| Módulo | Responsabilidade |
|---|---|
| [Configuração](03-modules/core-configuration.md) | `config.json`, cada opção, validação, recarga ao vivo, pastas de dados |
| [Detecção](03-modules/core-detection.md) | Qual app está usando o microfone, quando uma reunião começa e termina, o título da reunião |
| [Áudio](03-modules/core-audio.md) | Duas faixas alinhadas (microfone e loopback), escrita de WAV, exportação para MP3 |
| [Transcrição](03-modules/core-transcription.md) | Whisper, runtimes e GPU, modelos, VAD, filtros de eco e de alucinação, vocabulário |
| [Diarização](03-modules/core-diarization.md) | Distinguir quem falou, janelas, vozes conhecidas |
| [Pipeline](03-modules/core-pipeline.md) | `RecordingEngine`: sessões, fila, transcrição ao vivo, pausa, status, hook, o companheiro que acompanha a reunião |
| [Saída](03-modules/core-output.md) | O arquivo de transcrição, a biblioteca e a pesquisa, o servidor MCP |
| [Detalhes da reunião](03-modules/core-details.md) | Assunto, tags, pessoas e resumo, de um modelo local ou da API de um provedor |
| [Detecção de tarefas](03-modules/core-task-detection.md) | Opcional, desligada por padrão: enquanto a reunião é gravada, as tarefas que alguém pediu viram cartões; um clique abre uma no app do Codex ou do Claude, com o prompt escrito e não enviado |
| [Platform](03-modules/core-platform.md) | Peças do Win32: trava e sinais, atalhos de teclado, janelas, inicialização, cofre de credenciais, processos filhos |
| [Retenção](03-modules/core-retention.md) | Apagar reuniões antigas com segurança |
| [Atualizações](03-modules/core-updates.md) | Autoatualização a partir do GitHub Releases |
| [Auxiliares compartilhados](03-modules/core-shared.md) | `AppInfo`, `Log`, `SafeFile`, `JsonCacheFile`, `HashedDownload`, `Durations` |
| [CLI: Program e comandos](03-modules/cli-program-and-commands.md) | `earshot.exe` e cada comando |
| [CLI: segundo plano e ícone](03-modules/cli-background-and-tray.md) | O gravador em segundo plano, o ícone perto do relógio, o painel |
| [CLI: capturas de tela](03-modules/cli-screenshots.md) | `Shift+Win+X` durante uma reunião |
| [App: shell e serviços](03-modules/app-shell-and-services.md) | `earshot-app.exe`: inicialização, temas, idiomas, conversa com o gravador |
| [App: páginas](03-modules/app-pages.md) | Cada página da janela, o seu view-model e a sua view |
| [Skill para agentes](03-modules/agent-skill.md) | `analyze-meeting`: o que ela diz a um agente de IA e como é instalada; conectar o Claude e o Codex às reuniões |

### 4. [Testes](04-tests/01-tests.md)

### 5. Operações
| Página | Assunto |
|---|---|
| [Build e publicação](05-operations/01-build-and-publish.md) | Compilar, rodar a partir do código-fonte, publicar os dois executáveis |
| [CI e release](05-operations/02-ci-and-release.md) | Os três workflows do GitHub Actions, versões automáticas, assinatura de código |
| [Instalador](05-operations/03-installer.md) | O instalador NSIS por usuário |
| [Suporte e solução de problemas](05-operations/04-support-and-troubleshooting.md) | Logs, status, transcrições que falharam, problemas comuns |

### 6. Segurança e privacidade
| Página | Assunto |
|---|---|
| [Modelo de ameaças](06-security-and-privacy/01-threat-model.md) | O que é protegido, de quem e como |
| [Pontos de atenção](06-security-and-privacy/02-points-of-attention.md) | Observações encontradas ao escrever esta wiki |

### 7. [Plano de estudo](07-study-plan.md)

### 8. [Conceitos](08-concepts/README.md)
Uma página por conceito, explicado do zero: o que é, por que existe, uma analogia, um exemplo com valores do
projeto e onde aparece no Earshot.

---

## Fatos rápidos

| Item | Valor |
|---|---|
| Tipo | Programa de bandeja do Windows (ícone perto do relógio) + comandos de console (`earshot.exe`) e uma janela (`earshot-app.exe`) |
| Runtime | .NET 11 (`net11.0-windows`), `win-x64`, executáveis autocontidos de arquivo único |
| Projetos | `Earshot.Core` (sem interface), `Earshot.Cli` (Spectre.Console, ícone de bandeja em Windows Forms), `Earshot.App` (WPF, MahApps.Metro, CommunityToolkit.Mvvm) |
| Reconhecimento de fala | whisper.cpp via Whisper.net; runtimes CUDA, Vulkan, CPU; modelo padrão `large-v3-q5_0` |
| Diarização | sherpa-onnx: segmentação pyannote 3.0 + embeddings WeSpeaker ResNet34 |
| Detalhes da reunião | llama.cpp (`llama-server`) com Qwen 3.5 / Gemma 4, ou Anthropic, OpenAI, Google via `Microsoft.Extensions.AI` |
| Áudio | NAudio (captura e loopback WASAPI), duas faixas WAV mono de 16 kHz por reunião |
| Pastas de dados | `%APPDATA%\Earshot\config.json`; `%LOCALAPPDATA%\Earshot` (logs, gravações, modelos, vozes); transcrições em `Documents\Earshot\Transcripts`; tudo numa pasta só com `EARSHOT_HOME` |
| Testes | xUnit, `tests/Earshot.Tests` e `tests/Earshot.App.Tests` (558 `[Fact]`/`[Theory]` em 14/12/2026) |
| CI/CD | GitHub Actions: `ci.yml` em cada push e PR; `auto-release.yml` cria a tag da próxima versão de patch quando a CI passa na `main`; `release.yml` publica os executáveis, o instalador e os seus SHA-256 |
| Distribuição | GitHub Releases: `earshot-setup.exe`, `earshot-win-x64.exe`, `earshot-app-win-x64.exe` (+ `.sha256`) |
| Licença | MIT-0 |

## Convenções

- Os caminhos são relativos à raiz do repositório, por exemplo
  [`src/Earshot.Core/Pipeline/RecordingEngine.cs`](../../../src/Earshot.Core/Pipeline/RecordingEngine.cs).
- Os trechos de código são cópias do código real, às vezes encurtados com `// ...`. Os comentários de
  documentação XML (`///`) são omitidos quando só repetem o texto.
- Os diagramas estão em [Mermaid](https://mermaid.js.org/), renderizados pelo GitHub.
- **💡 Analogia** explica um conceito com uma comparação. **⚠️ Atenção** aponta armadilhas.
- **🧪 Experimente** propõe um comando ou um programa curto para observar o conceito na sua máquina.
- Seções **"Por dentro"** descem um nível; seções **"E se...?"** cobrem casos de borda.
- Números marcados como *ilustrativo* só deixam um exemplo concreto; todos os outros foram conferidos no código,
  no README ou no histórico do git.
- Links **📚** apontam para a documentação oficial.
- Termos técnicos têm link para a sua página em [Conceitos](08-concepts/README.md). Caixas **📖 Do zero** no
  início de uma seção dizem quais páginas de conceito ler antes.
- As mesmas páginas existem em [inglês](../en/README.md) e [espanhol](../es/README.md), com os mesmos nomes de
  arquivo, então um link de um idioma pode virar o de outro trocando `pt-BR` no caminho.
