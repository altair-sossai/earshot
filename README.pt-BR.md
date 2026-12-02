# Earshot

**Transcrição automática e privada de reuniões no Windows.** O Earshot roda em segundo plano, percebe
quando um app (Teams, Google Meet, Zoom, Slack, Discord…) começa a usar o microfone, grava os dois lados
da chamada e transcreve tudo localmente com o [Whisper](https://github.com/openai/whisper). Você recebe um
arquivo Markdown por reunião, na pasta que escolher, pronto para ler, pesquisar ou entregar a um
assistente de IA para virar notas.

[Read in English](README.md)

- **Nada para lembrar.** A gravação começa e termina sozinha.
- **Os dois lados da chamada.** Seu microfone ("Me") e o que o computador reproduz ("Others") são gravados
  em trilhas separadas e unidos em uma única transcrição em ordem cronológica.
- **100% local.** O áudio nunca sai da sua máquina. Sem conta, sem telemetria, sem nuvem.
- **Acelerado por GPU.** CUDA, Vulkan ou CPU, escolhido automaticamente.
- **Trata silêncio e eco.** O VAD Silero pula o silêncio, e o eco dos alto-falantes captado pelo microfone
  (sem fone) é removido.
- **À prova de falhas.** O áudio vai para o disco durante a gravação, e sessões interrompidas são
  transcritas na próxima inicialização.
- **Atualização automática** pelas Releases do GitHub.

## Instalação

1. Baixe o `earshot-win-x64.exe` da [última release](https://github.com/altair-sossai/earshot/releases/latest).
2. Coloque-o em uma pasta, por exemplo `%LOCALAPPDATA%\Programs\Earshot\`.
3. Execute. Na primeira vez ele faz algumas perguntas (idioma, modelo, pasta das transcrições…), baixa o
   modelo do Whisper e oferece iniciar junto com o Windows.

Requisitos: Windows 10/11 x64. GPU é opcional, mas recomendada para os modelos grandes (qualquer GPU com
Vulkan funciona).

## Uso

```powershell
earshot                       # igual a "earshot run": observa o microfone, grava e transcreve
earshot run --minimized       # usado ao iniciar com o Windows
earshot record                # grava agora (reuniões presenciais); Enter para parar
earshot transcribe call.m4a   # transcreve um arquivo de áudio existente
earshot status                # configuração, sessões pendentes, transcrições recentes
earshot config                # configuração interativa
earshot config show           # todas as configurações
earshot config set Transcription.Language pt
earshot devices               # microfones e alto-falantes
earshot models list           # modelos disponíveis
earshot models download large-v3-turbo-q5_0 --use
earshot startup enable        # iniciar minimizado no logon (disable / status)
earshot update                # verifica e instala nova versão
```

Fechar a janela ou apertar Ctrl+C encerra com segurança: a gravação atual é finalizada e transcrita na
próxima inicialização.

## Como funciona

1. **Detecção.** A cada poucos segundos o Earshot pergunta ao Windows quais processos têm uma sessão de
   captura ativa em algum microfone (a mesma informação do mixer de volume). Quando aparece um app
   relevante, a sessão começa. Quedas curtas (mute, troca de dispositivo) não dividem a reunião, e a
   sessão termina após `GraceSeconds` sem nenhum app usando o microfone. Ferramentas de ditado são
   ignoradas por padrão (`Trigger.IgnoredApps`).
2. **Gravação.** O microfone e o loopback da saída de áudio são gravados como dois WAV 16 kHz mono com o
   mesmo relógio, alinhados mesmo quando a chamada fica em silêncio.
3. **Transcrição.** Cada trilha passa por detecção de voz e pelo Whisper. Os trechos são intercalados por
   tempo, falas seguidas da mesma pessoa são unidas, eco e alucinações conhecidas do Whisper são
   descartados, e o arquivo é gravado conforme `Output.FileNameTemplate`.
4. **Limpeza.** O áudio é apagado depois da transcrição, a menos que `Audio.KeepAudio` seja `true`.

## Configuração

O arquivo fica em `%APPDATA%\Earshot\config.json`. Edite com `earshot config`,
`earshot config set <chave> <valor>` ou à mão. O [`config.example.json`](config.example.json) mostra todas
as chaves, e a tabela completa está no [README em inglês](README.md#configuration). Reinicie o Earshot
depois de alterar.

## Privacidade e consentimento

O Earshot grava conversas. **Sempre avise os participantes que a reunião está sendo gravada e transcrita**
e siga a legislação aplicável (LGPD, GDPR…).

Por design:

- áudio e transcrições ficam no seu computador;
- os únicos acessos à rede são o download de modelos (Hugging Face) e a verificação e download de
  atualizações (GitHub), que pode ser desligada com `Updates.AutoCheck = false`;
- os logs (`%LOCALAPPDATA%\Earshot\logs`) só têm metadados, nunca o texto transcrito.

## Dicas

- **Use fone de ouvido** para o melhor resultado. Sem fone, o filtro de eco remove a maioria das falas
  duplicadas.
- Coloque nomes de pessoas, clientes e produtos em `Transcription.InitialPrompt`.
- Sem GPU, use `large-v3-turbo-q5_0`: bem mais rápido, com precisão parecida.
- Jogos e apps de chat de voz também usam o microfone. Adicione-os em `Trigger.IgnoredApps` (por exemplo
  `steam, discord`) ou use `Trigger.OnlyApps`.

## Build

Veja a seção [Building](README.md#building) do README em inglês.

## Licença

[MIT](LICENSE)
