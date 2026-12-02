<p align="center"><img src="assets/favicon.png" alt="Earshot" width="96"></p>

# Earshot

[![CI](https://github.com/altair-sossai/earshot/actions/workflows/ci.yml/badge.svg)](https://github.com/altair-sossai/earshot/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/altair-sossai/earshot)](https://github.com/altair-sossai/earshot/releases/latest)
[![Licença: MIT-0](https://img.shields.io/badge/licen%C3%A7a-MIT--0-blue.svg)](LICENSE)
![Plataforma](https://img.shields.io/badge/plataforma-Windows%2010%2F11%20x64-informational)

**Transcrição automática e privada de reuniões no Windows.**

O Earshot roda em segundo plano. Quando um app como Teams, Google Meet, Zoom, Slack ou Discord começa a
usar o microfone, ele grava **os dois lados da chamada**, transcreve **no seu próprio computador** com o
[Whisper](https://github.com/openai/whisper) e salva um arquivo Markdown por reunião, na pasta que você
escolher. Nenhum bot entra na chamada, nada é enviado para a nuvem, e você não precisa lembrar de apertar
"gravar".

Use as transcrições como estão, pesquise nelas ou entregue a um assistente de IA para virar ata, lista de
tarefas ou documento de requisitos.

[Read in English](README.md)

```markdown
# Transcript 2026-12-02 14:00 (ms-teams)

**[00:00:05] Pessoa 1:** Bom dia. Podemos começar pela integração de pagamentos?

**[00:00:11] Eu:** Claro. A API precisa estar pronta até o fim de janeiro.

**[00:00:19] Pessoa 2:** Também precisamos de estorno e de um relatório diário de conciliação.
```

## Recursos

| | |
|---|---|
| **Sem as mãos** | Detecta reuniões pelos apps que usam o microfone; começa e termina sozinho. |
| **Os dois lados** | Seu microfone (*Me*) e o som do computador (*Others*) viram trilhas separadas, unidas em ordem cronológica. |
| **Quem falou o quê** | Diarização opcional diferencia os outros participantes: *Pessoa 1*, *Pessoa 2*… |
| **100% local** | Whisper e os modelos de diarização rodam na sua máquina. Sem conta, sem telemetria, sem nuvem. |
| **Acelerado por GPU** | CUDA, Vulkan ou CPU, escolhido automaticamente. Qualquer GPU com driver Vulkan funciona. |
| **Saída limpa** | Detecção de voz pula o silêncio; eco dos alto-falantes e alucinações comuns do Whisper são removidos. |
| **Limpeza automática** | Transcrições e gravações antigas são apagadas após um período configurável (7 dias por padrão). |
| **À prova de falhas** | O áudio vai para o disco durante a gravação; sessões interrompidas são transcritas na próxima inicialização. |
| **Sempre atualizado** | Atualiza-se sozinho pelas Releases do GitHub (com SHA-256), só quando não há reunião em andamento. |
| **Fica na bandeja** | Roda como ícone perto do relógio (ponto vermelho ao gravar); o painel abre quando você quiser. |
| **Prints da tela** | Aperte `Shift+Win+X` durante a reunião para capturar a janela em primeiro plano; a imagem entra na transcrição naquele minuto. |
| **Um arquivo só** | Um único `earshot.exe`, sem instalador e sem precisar de administrador. |

## Começando

1. Baixe o **`earshot-win-x64.exe`** da [última release](https://github.com/altair-sossai/earshot/releases/latest)
   e salve como `earshot.exe` em uma pasta, por exemplo `%LOCALAPPDATA%\Programs\Earshot\`.
2. Dê dois cliques. Uma configuração rápida pergunta o idioma das reuniões, o modelo do Whisper, onde salvar
   as transcrições e se deve iniciar com o Windows. O modelo é baixado uma única vez (cerca de 1 GB no padrão).
3. O Earshot passa a rodar como **ícone perto do relógio** e a janela mostra o painel ao vivo. Feche ou
   minimize a janela quando quiser: a gravação continua. Entre em uma reunião: o ícone ganha um ponto
   vermelho e, alguns segundos depois do fim da chamada, a transcrição aparece na sua pasta.

Pronto. Se você ativou *iniciar com o Windows*, o Earshot abre em segundo plano (só o ícone) a cada logon.
Clique com o botão direito no ícone para **Show status**, **Open transcripts folder** e **Exit Earshot**.

> Na primeira execução o SmartScreen do Windows pode alertar sobre editor desconhecido (o executável não é
> assinado). Clique em **Mais informações → Executar assim mesmo**, ou compile a partir do código.

**Requisitos:** Windows 10/11 x64. GPU recomendada para os modelos grandes; sem GPU, use
`large-v3-turbo-q5_0`.

## Comandos

```powershell
earshot                       # inicia o gravador em segundo plano (ícone) e mostra o painel
earshot run --background      # só o ícone na bandeja (usado ao iniciar com o Windows)
earshot run --foreground      # grava dentro desta janela de console
earshot stop                  # encerra o gravador em segundo plano
earshot record                # grava agora, ex.: reunião presencial (Enter para parar)
earshot transcribe call.m4a   # transcreve um arquivo de áudio (wav, mp3, m4a...)
earshot transcribe call.m4a --diarize --speakers 3
earshot status                # configuração, sessões pendentes, transcrições recentes
earshot config                # configuração interativa
earshot config show           # todas as configurações
earshot config set Transcription.Language pt
earshot devices               # microfones e alto-falantes
earshot models list           # modelos disponíveis
earshot models download large-v3-turbo-q5_0 --use
earshot models move E:\Earshot\models   # guarda os modelos (grandes) em outro disco
earshot startup enable        # iniciar minimizado no logon (também: disable, status)
earshot cleanup --dry-run     # o que a retenção apagaria
earshot update                # verifica e instala nova versão
```

## Como funciona

1. **Detecção.** A cada poucos segundos o Earshot pergunta ao Windows quais processos têm uma sessão de
   captura ativa em algum microfone (a mesma informação do mixer de volume). Quando aparece um app
   relevante, a sessão começa, gravando do mesmo microfone que esse app usa. Quedas curtas (mute, troca de
   dispositivo) não dividem a reunião. Se o app que iniciou a sessão solta o microfone enquanto outro o
   usa (você saiu de uma reunião no navegador e entrou em outra no Teams), a nova reunião ganha a sua
   própria sessão após `GraceSeconds`.
2. **Gravação.** Microfone e loopback da saída de áudio viram dois WAV 16 kHz mono com o mesmo relógio.
3. **Transcrição.** Cada trilha passa por detecção de voz (Silero) e pelo Whisper. Falas de *Me* que só
   repetem o som dos alto-falantes são descartadas (eco).
4. **Falantes.** Com a diarização ligada, a trilha *Others* é separada por voz e cada fala recebe o falante
   correspondente.
5. **Saída.** As falas são ordenadas por tempo, falas seguidas da mesma pessoa são unidas, e o arquivo é
   gravado conforme `Output.FileNameTemplate`.
6. **Manutenção.** O áudio é apagado após a transcrição (a menos que `Audio.KeepAudio` esteja ligado);
   transcrições e gravações mais antigas que `Retention.Days` são apagadas de hora em hora.

### Quem está falando?

- **Você × todos os outros** é sempre confiável: microfone e som do computador são trilhas diferentes.
- **Diferenciar os outros** (`Transcription.Diarization = true`) rotula cada voz remota como *Speaker 1*,
  *Speaker 2*… (troque com `Output.SpeakerLabelTemplate`, ex.: `Pessoa {n}`). Funciona bem com áudio limpo;
  falas sobrepostas e vozes muito parecidas podem ser confundidas. Use `Transcription.Speakers` quando souber
  quantas pessoas vão falar.
- **Nomes reais** não são adivinhados. Ao entregar a transcrição a um assistente de IA, diga quem participou;
  em geral ele deduz quem é quem pelo contexto.
- **Reunião presencial** (todos na sala, um microfone): ligue `Transcription.DiarizeMicrophone`.

Para ligar a diarização:

```powershell
earshot config set Transcription.Diarization true
earshot config set Output.SpeakerLabelTemplate "Pessoa {n}"
```

## Prints durante a reunião

Enquanto uma reunião está sendo gravada, aperte **`Shift+Win+X`** para capturar a janela em primeiro plano
(a tela compartilhada, um documento, um quadro...). Não há nada para clicar: um "tique" curto e baixo e um
contorno azul rápido em volta da janela confirmam que o print foi salvo. Um som mais grave e um contorno
vermelho (mais uma notificação na bandeja) indicam que não foi salvo, por exemplo porque nenhuma reunião
está sendo gravada.

Cada print é salvo na hora na pasta das transcrições (`Output.TranscriptsDir`), numa pasta com o mesmo nome
da transcrição da reunião, e entra na transcrição no momento em que foi tirado. Uma reunião com prints
nunca é descartada, mesmo se for mais curta que `Trigger.MinSessionSeconds`:

```text
2026-12-02/1400-ms-teams.md
2026-12-02/1400-ms-teams/00-12-34.png
```

```markdown
**[00:12:30] Pessoa 1:** Essa é a tela de conciliação, com os estornos do dia...

![Screenshot 00:12:34 - Conciliação - Google Chrome](1400-ms-teams/00-12-34.png)

**[00:12:41] Me:** Então o filtro por data fica aqui em cima?
```

Para trocar o atalho: `earshot config set Screenshots.Hotkey "Ctrl+Alt+S"` (modificadores `Ctrl`, `Alt`,
`Shift`, `Win`; teclas `A`-`Z`, `0`-`9`, `F1`-`F24`, `PrintScreen`...) e reinicie o Earshot. O som e o
contorno podem ser desligados com `Screenshots.Sound` e `Screenshots.Flash`. Se a área de trabalho ou a
barra de tarefas estiver em primeiro plano, o monitor inteiro sob o mouse é capturado. Para outra janela ou
um recorte, continue usando sua ferramenta de print de sempre. A retenção apaga os prints junto com a
transcrição. O "tique" sai nos seus alto-falantes: se você compartilhar a tela *com o som do computador*, os
outros podem ouvi-lo.

## Da transcrição às tarefas (skill do Claude)

O Earshot vem com uma [skill](skills/analyze-meeting/SKILL.md) para o [Claude Code](https://claude.com/claude-code)
que lê a transcrição dentro do seu projeto e devolve: resumo, decisões, requisitos (com o minuto da
reunião), onde cada requisito cai no código (existe / parcial / não existe), tarefas sugeridas, prazos e
as dúvidas para confirmar com o cliente. Ela entende os erros típicos do reconhecimento de voz e responde
em português quando você escreve em português.

```powershell
earshot skill install                    # para todos os projetos (~/.claude/skills)
earshot skill install --project .        # versionada junto com um projeto (.claude/skills)
```

Depois, no Claude Code, dentro do projeto: *"Tive uma reunião com o cliente, analise este arquivo:
E:\Earshot\2026-12-02\1430-ms-teams.md"* (ou `/analyze-meeting <arquivo>`).

## Configuração

O arquivo fica em `%APPDATA%\Earshot\config.json`. Edite com `earshot config`,
`earshot config set <chave> <valor>` ou à mão. O [`config.example.json`](config.example.json) mostra todas as
chaves, e a tabela completa está no [README em inglês](README.md#configuration). Reinicie o Earshot depois de
alterar.

Os modelos (~1 GB) ficam em `%LOCALAPPDATA%\Earshot\models` por padrão. Para guardá-los em outro disco,
use `earshot models move E:\Earshot\models`: os arquivos são movidos e `Model.Directory` é atualizado.

Só um Earshot observa e grava por vez: abrir outro (ou `earshot record`) com um já rodando apenas avisa que
ele já está em execução.

A retenção (`Retention.Days`, padrão 7; `0` = nunca apagar) só apaga transcrições escritas pelo Earshot
(identificadas por uma marca no arquivo), nunca outros arquivos seus na mesma pasta, e nunca gravações que
ainda não foram transcritas.

## Privacidade e consentimento

O Earshot grava conversas. **Avise os participantes que a reunião está sendo gravada e transcrita** e siga a
legislação aplicável (LGPD, GDPR…).

- Áudio e transcrições ficam no seu computador.
- Os únicos acessos à rede são o download de modelos (Hugging Face, GitHub) e a verificação de atualizações
  (GitHub), que pode ser desligada com `Updates.AutoCheck = false`.
- Os logs (`%LOCALAPPDATA%\Earshot\logs`) só têm metadados, nunca o que foi dito.

## Solução de problemas

| Problema | O que fazer |
|---|---|
| Um jogo ou chat de voz inicia gravações | Adicione em `Trigger.IgnoredApps` (ex.: `steam` cobre todos os jogos da Steam) ou liste seus apps de reunião em `Trigger.OnlyApps`. |
| Cada fala aparece duas vezes (*Me* e *Others*) | Você está usando alto-falantes: mantenha `Transcription.RemoveEcho = true` ou use fone. |
| Nomes e jargões errados | Coloque-os em `Transcription.InitialPrompt` e fixe `Transcription.Language` em vez de `auto`. |
| Transcrição lenta | Use `large-v3-turbo-q5_0`; veja a linha `runtime:` da transcrição para confirmar o uso da GPU. |
| Nada é gravado | Rode `earshot devices`; confira se o app não está em `IgnoredApps`; veja `%LOCALAPPDATA%\Earshot\logs`. |
| Pessoas de mais ou de menos | Defina `Transcription.Speakers` ou ajuste `Transcription.DiarizationThreshold` (maior = menos pessoas). |

## Compilando

Veja [Building from source](README.md#building-from-source) no README em inglês. Contribuições são bem-vindas:
veja o [CONTRIBUTING.md](CONTRIBUTING.md); problemas de segurança, o [SECURITY.md](SECURITY.md).

## Créditos

Bibliotecas e modelos: veja [Credits](README.md#credits). Ícone:
[Escrever mensagem](https://www.flaticon.com/br/icone-gratis/escrever-mensagem_5911097), criado por
[Secret Studio](https://www.flaticon.com/br/autores/secret-studio) - [Flaticon](https://www.flaticon.com).

## Licença

O Earshot é distribuído sob a licença [MIT No Attribution (MIT-0)](LICENSE): faça o que quiser com ele (usar,
copiar, modificar, vender, relicenciar), sem precisar dar crédito.

Componentes de terceiros mantêm suas próprias licenças: as bibliotecas e modelos listados nos créditos (MIT,
Apache 2.0, CC BY 4.0) e o ícone, usado sob a [licença do Flaticon](https://www.flaticon.com/legal) (gratuito
com atribuição). Quem redistribuir o Earshot e não quiser essa atribuição pode trocar
`src/Earshot.Cli/favicon.ico` e `assets/favicon.png`.
