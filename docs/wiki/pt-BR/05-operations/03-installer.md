# Instalador

[← CI e release](02-ci-and-release.md) · [Início](../README.md) · Próximo: [Suporte e solução de problemas →](04-support-and-troubleshooting.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Do zero:** [Instaladores por usuário](../08-concepts/per-user-installers.md),
> [Registro do Windows](../08-concepts/windows-registry.md) e [Variáveis de ambiente](../08-concepts/environment-variables.md).

Pasta: [`installer/`](../../../../installer)

```
installer/
├── earshot.nsi   ← o script NSIS: o que o earshot-setup.exe e o uninstall.exe fazem (301 linhas)
├── build.ps1     ← encontra/instala o NSIS, compila o earshot.nsi e, na CI, instala + confere + desinstala o resultado
└── path.ps1      ← adiciona ou remove a pasta de instalação no PATH do usuário sem mexer em mais nada
```

| Fora da pasta | Papel |
|---|---|
| `.github/workflows/ci.yml`, `release.yml` | Rodam o `build.ps1` depois do publish ([CI e release](02-ci-and-release.md)) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Substitui mais tarde o `earshot.exe` (e o `earshot-app.exe`) **dentro da pasta instalada**; o instalador só coloca a primeira cópia lá ([Atualizações](../03-modules/core-updates.md)) |
| [`StopCommand`](../../../../src/Earshot.Cli/Commands/StopCommand.cs) | O `earshot stop`, usado pelo instalador para fechar um Earshot em execução |
| [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) | Grava o valor de iniciar com o Windows que o desinstalador remove |
| [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | As pastas de dados que o desinstalador pode apagar |
| [`src/Earshot.Cli/favicon.ico`](../../../../src/Earshot.Cli/favicon.ico) | O ícone do instalador |
| Seções "Comece em 3 passos", "Instalando em detalhes" e "Compilando" do README | O lado do usuário da mesma história |

---

## Para que serve

O Earshot são dois executáveis self-contained ([Build e publicação](01-build-and-publish.md)). Um usuário poderia
simplesmente baixar o `earshot-win-x64.exe` e executá-lo, e o README ainda oferece essa opção. Mas a maioria das
pessoas espera um programa de instalação que:

- coloque o programa numa pasta razoável **sem pedir senha de administrador**;
- crie **atalhos no menu Iniciar e na área de trabalho**, uma entrada em *Configurações → Aplicativos → Aplicativos
  instalados*, e faça o `earshot` funcionar em qualquer terminal novo (PATH) e no Win+R;
- **atualize** um Earshot em execução sem perder a reunião que está sendo gravada;
- **desinstale** de forma limpa, mantendo os dados do usuário a não ser que ele peça, e sem nunca apagar
  transcrições.

O instalador foi adicionado no commit `c718388` (04/12/2026). A sua escolha principal é a pasta:
`%LOCALAPPDATA%\Programs\Earshot`, "a pasta que os usuários existentes já têm e que o 'earshot update' continua
atualizando". Como a pasta pertence ao usuário, tanto o instalador quanto o autoatualizador conseguem escrever nela
sem elevação (veja [Instaladores por usuário](../08-concepts/per-user-installers.md)).

> 💡 **Analogia.** O instalador é a empresa de mudança: ela traz os móveis uma vez, etiqueta os cômodos (atalhos,
> PATH) e registra o endereço (Aplicativos instalados). Depois disso, o `earshot update` é a pessoa que troca uma
> cadeira por uma nova sem chamar a transportadora de novo. A analogia deixa de funcionar na desinstalação: a
> transportadora também volta para levar tudo embora, e deixa os seus diários (transcrições) para trás de
> propósito.

```mermaid
flowchart LR
    subgraph Build["hora do build (CI)"]
        PUB["publish/earshot.exe<br/>publish-app/earshot-app.exe"] --> BPS["build.ps1"]
        BPS -->|"makensis -DVERSION -DEXE -DAPPEXE -DOUTFILE"| NSI["earshot.nsi + path.ps1"]
        NSI --> SETUP["earshot-setup.exe"]
        SETUP -->|"só na CI"| TEST["instalação silenciosa → checagens → desinstalação silenciosa → checagens"]
    end
    subgraph User["máquina do usuário"]
        SETUP2["earshot-setup.exe"] --> DIR["%LOCALAPPDATA%\Programs\Earshot<br/>earshot.exe, earshot-app.exe, uninstall.exe"]
        SETUP2 --> REG["HKCU: Uninstall\Earshot, App Paths\earshot.exe, Environment\Path"]
        SETUP2 --> LNK["atalhos no menu Iniciar + área de trabalho"]
        DIR -.->|"depois: earshot update"| DIR
    end
```

---

## NSIS em cinco minutos

O [NSIS](https://nsis.sourceforge.io) (Nullsoft Scriptable Install System) é uma ferramenta gratuita que compila um
script (`.nsi`) num pequeno programa de instalação para Windows. O compilador é o `makensis.exe`. O que você
precisa para ler o `earshot.nsi`:

| Ideia do NSIS | Significado | Exemplo no `earshot.nsi` |
|---|---|---|
| `!define`, `!ifdef`, `!ifndef`, `!include`, `!insertmacro` | Comandos **de tempo de compilação** (começam com `!`), como o pré-processador do C. Eles decidem o que vai *para dentro* do setup; não rodam na máquina do usuário | `!ifdef APPEXE` inclui o app só quando o build o passa |
| `${NAME}` | Uma constante de tempo de compilação, substituída durante a compilação | `${VERSION}` |
| `$INSTDIR`, `$LOCALAPPDATA`, `$SMPROGRAMS`, `$DESKTOP`, `$APPDATA`, `$SYSDIR`, `$PLUGINSDIR` | Variáveis **de tempo de execução**, avaliadas na máquina do usuário | `$INSTDIR\earshot.exe` |
| `$0`...`$9`, `Var X` | Registradores de tempo de execução / variáveis declaradas (todas strings) | `Var WasRunning` |
| `Section` | Um bloco de passos de instalação. Um nome começando com `-` fica oculto (não é uma escolha do usuário); `un.` o torna parte do **desinstalador**; `/o` significa "desmarcado por padrão" | `Section "-Install"`, `Section /o "un.$(DataSection)" SecData` |
| `Function` | Uma rotina que pode ser chamada; `un.onInit` é um callback que o desinstalador roda ao iniciar | `Function Launch` |
| `!macro` | Um bloco de código colado no tempo de compilação (com parâmetros) | `!macro StopEarshot UN` |
| `File` | Embute um arquivo no setup no tempo de compilação e o extrai no tempo de execução | `File "/oname=earshot.exe" "${EXE}"` |
| Plugins (`nsExec::...`) | DLLs chamadas pelo script; o `nsExec` roda um programa sem janela de console | `nsExec::ExecToStack` |
| A pilha (`Push`/`Pop`) | Os plugins devolvem valores numa pilha | `Pop $1` |
| `LogicLib` (`${If}`...`${EndIf}`) | Condições legíveis em vez de saltos | `${If} ${Silent}` |
| `LangString` / `$(Name)` | Uma string por idioma; o setup escolhe uma no tempo de execução | `$(WelcomeText)` |
| MUI2 | "Modern User Interface 2": páginas de assistente padrão | `MUI_PAGE_WELCOME` |

📚 [Documentação do NSIS](https://nsis.sourceforge.io/Docs/) ·
[Modern UI 2](https://nsis.sourceforge.io/Docs/Modern%20UI%202/Readme.html) ·
[LogicLib](https://nsis.sourceforge.io/LogicLib)

---

## `earshot.nsi`, linha por linha

### Cabeçalho e configurações globais (linhas 1–16)

```nsis
; Build:  makensis /INPUTCHARSET UTF8 /DVERSION=1.2.3 /DEXE=path\to\earshot.exe [/DAPPEXE=path\to\earshot-app.exe] /DOUTFILE=path\to\earshot-setup.exe installer\earshot.nsi
; ...
; Silent:  earshot-setup.exe /S [/D=C:\other\folder]     (the folder must be the last argument)
;          uninstall.exe /S                              (keeps settings, models and recordings)
;          uninstall.exe /S /DELETEDATA                  (deletes them too; transcripts are always kept)

Unicode true
ManifestDPIAware true
RequestExecutionLevel user
SetCompressor /SOLID lzma
```

- O cabeçalho documenta o comando de build e as **opções silenciosas**. `/S` (silencioso) e `/D=` (pasta de
  instalação) existem em todo setup NSIS; o `/D=` precisa vir por último porque pode conter espaços e não vai entre
  aspas. O `/DELETEDATA` é do próprio Earshot (veja `un.onInit` abaixo).
- `Unicode true`: um setup Unicode, para que os acentos do português e do espanhol e qualquer nome de pasta funcionem. O próprio
  script também precisa ser lido como UTF-8: é o `/INPUTCHARSET UTF8` do comando de build.
- `ManifestDPIAware true`: o setup avisa ao Windows que lida com DPI alto, para o texto não ficar borrado.
- **`RequestExecutionLevel user`**: o manifesto do setup **não** pede elevação. O Windows nunca mostra o aviso do
  UAC (de administrador). É isso que o torna um instalador por usuário; também significa que o script *não
  consegue* escrever em `Program Files` nem em `HKLM`, e ele nem tenta.
- `SetCompressor /SOLID lzma`: comprime todos os arquivos embutidos como um único fluxo LZMA (a melhor taxa; os
  arquivos são bundles .NET parecidos).

### Defines de tempo de compilação (linhas 18–45)

```nsis
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!ifndef EXE
  !define EXE "..\publish\earshot.exe"
!endif
!ifndef OUTFILE
  !define OUTFILE "earshot-setup.exe"
!endif
; What the shortcuts open: the app when it is part of the installer, else the command line.
!ifdef APPEXE
  !define SHORTCUT_EXE "earshot-app.exe"
!else
  !define SHORTCUT_EXE "earshot.exe"
!endif

!define APP "Earshot"
!define REPO "https://github.com/altair-sossai/earshot"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot"
; Lets Win+R and the Start menu search run "earshot" (the PATH entry below covers terminals).
!define APP_PATHS_KEY "Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe"
; Overridable so a test build never touches the real start-with-Windows entry or PATH.
!ifndef RUN_KEY
  !define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!endif
!ifndef ENV_KEY
  !define ENV_KEY "Environment"
!endif
```

- `/DNAME=valor` na linha de comando do `makensis` define uma constante **antes** de o script rodar; o `!ifndef` dá
  os padrões para um build feito à mão.
- `SHORTCUT_EXE`: desde o commit `7de571b` ("Ship the app"), os atalhos abrem o app WPF quando o build o inclui, e
  a linha de comando caso contrário. Todo build de verdade o inclui.
- Os quatro caminhos do registro ficam todos sob `HKCU` (usados mais adiante com `WriteRegStr HKCU ...`):

| Chave sob `HKCU\` | Finalidade |
|---|---|
| `Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot` | A entrada em *Aplicativos instalados* |
| `...\App Paths\earshot.exe` | Permite que o Win+R e a pesquisa do Iniciar executem `earshot` |
| `...\Run` | Iniciar com o Windows (gravado pelo próprio Earshot, removido pelo desinstalador) |
| `Environment` | As variáveis de ambiente do usuário, incluindo `Path` |

- `RUN_KEY` e `ENV_KEY` podem ser sobrescritas "para que um build de teste nunca mexa na entrada real de iniciar com
  o Windows nem no PATH". Repare que o `build.ps1` **não** as passa: o teste dele mexe, sim, no PATH real do usuário
  (e o restaura). Só quem compila à mão com `/DENV_KEY=...` usa isso.

### Includes, nomes e recurso de versão (linhas 47–70)

```nsis
!include "MUI2.nsh"
!include "WinMessages.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "StrFunc.nsh"
!include "Sections.nsh"
${StrStr}
${UnStrStr}

Name "${APP}"
Caption "${APP} ${VERSION}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\Earshot"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
BrandingText "${APP} ${VERSION}"
```

| Include | Fornece |
|---|---|
| `MUI2.nsh` | As páginas do assistente |
| `WinMessages.nsh` | As constantes `WM_SETTINGCHANGE` e `HWND_BROADCAST` |
| `LogicLib.nsh` | `${If}`, `${AndIf}`, `${IfNot}` |
| `FileFunc.nsh` | `${GetSize}`, `${GetParameters}`, `${GetOptions}` |
| `StrFunc.nsh` | `${StrStr}` (encontrar uma substring). As funções do StrFunc precisam ser **declaradas** uma vez antes do uso: `${StrStr}` para o instalador, `${UnStrStr}` para o desinstalador (o NSIS mantém separadas as funções do instalador e do desinstalador) |
| `Sections.nsh` | `SelectSection` (marcar uma seção pelo código) |

- `InstallDir`: a pasta padrão. `$LOCALAPPDATA` é `C:\Users\<você>\AppData\Local`.
- `InstallDirRegKey`: se o Earshot já foi instalado antes, lê a pasta dele na entrada de desinstalação, para que
  uma reinstalação por cima de uma pasta personalizada com `/D=` vá para o mesmo lugar.
- `Caption`/`BrandingText` colocam a versão na barra de título (commit `7671a95`).

```nsis
!searchparse /noerrors "${VERSION}-" "" NUMVERSION "-" ; "1.2.3-rc.1" -> "1.2.3" (file versions are numeric)
VIProductVersion "${NUMVERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "${APP}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileDescription" "${APP} setup"
VIAddVersionKey /LANG=0 "CompanyName" "Earshot contributors"
VIAddVersionKey /LANG=0 "LegalCopyright" "MIT No Attribution (MIT-0)"
```

O **recurso de versão** é o que o Explorer mostra em *Propriedades → Detalhes*. A sua parte binária
(`VIProductVersion`) precisa ter quatro números (`a.b.c.d`). O `!searchparse` corta `${VERSION}` no primeiro `-`;
um `-` é acrescentado antes, para que um `0.1.36` simples (sem `-`) também case. Assim `0.1.36` → `0.1.36.0`, e
`0.2.0-rc.1` → `0.2.0.0`. Os campos de texto mantêm a versão completa. `ProductName` = `Earshot` é o que a restrição
`product-name` do SignPath confere quando o instalador é assinado ([CI e release](02-ci-and-release.md)).

### Páginas e idiomas (linhas 72–127)

```nsis
; No folder page: %LOCALAPPDATA%\Programs\Earshot suits everyone (and /D= still picks another folder).
!define MUI_WELCOMEPAGE_TEXT "$(WelcomeText)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TEXT "$(FinishText)"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "$(LaunchText)"
!define MUI_FINISHPAGE_RUN_FUNCTION Launch
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(ManualText)"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION OpenManual
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "PortugueseBR"
!insertmacro MUI_LANGUAGE "Spanish"
```

- **Instalação:** Boas-vindas → progresso (InstFiles) → Conclusão. Sem página de licença, sem página de pasta, sem
  componentes (commit `7671a95`: "sem página de pasta nem de licença (Avançar, Avançar, Concluir; o /D= ainda
  escolhe outra pasta)").
- A página de conclusão tem duas caixas de seleção: **Abrir o Earshot** (`MUI_FINISHPAGE_RUN`, marcada por padrão,
  chama `Launch`) e **Ler o manual de uso** (`SHOWREADME`, desmarcada, chama `OpenManual`). Os defines `MUI_*`
  colocados antes da macro de uma página configuram aquela página.
- **Desinstalação:** Confirmação → **Componentes** (a única caixa opcional, "Apagar também configurações, modelos,
  vozes e gravações") → progresso → Conclusão.
- Três idiomas: inglês, português do Brasil e espanhol. Cada linha `LangString` dá um texto por idioma; `$(WelcomeText)`
  escolhe o certo no tempo de execução. O texto de boas-vindas promete que "uma reunião sendo gravada é guardada e
  transcrita depois"; o de conclusão diz que "três passos rápidos preparam tudo e o reconhecimento de fala é baixado
  (cerca de 1 GB, só uma vez)". Ele é curto de propósito: a página corta o que não cabe acima das suas duas caixas. O
  link do manual aponta para o manual naquele idioma.

### A macro `StopEarshot` (linhas 129–143)

```nsis
Var WasRunning

; Stops the Earshot of this installation (it finishes the current recording first). $0 = 1 when it was running.
!macro StopEarshot UN
  StrCpy $0 0
  ${If} ${FileExists} "$INSTDIR\earshot.exe"
    nsExec::ExecToStack '"$INSTDIR\earshot.exe" stop'
    Pop $1
    Pop $2
    ${${UN}StrStr} $3 $2 "stopped"
    ${If} $3 != ""
      StrCpy $0 1
    ${EndIf}
  ${EndIf}
!macroend
```

Linha por linha:

1. `$0 = 0` (supõe "não estava rodando").
2. Só se já houver um Earshot instalado nesta pasta.
3. Roda o **`earshot.exe stop`** da cópia *instalada*, oculto. O `ExecToStack` empilha o código de saída e depois a
   saída capturada. `Pop $1` = código de saída, `Pop $2` = texto da saída.
4. `${${UN}StrStr}`: o parâmetro `UN` da macro é `""` para o instalador e `"Un"` para o desinstalador, então isto
   se expande para `${StrStr}` ou `${UnStrStr}`. Ele procura `stopped` na saída.
5. Se encontrar, `$0 = 1`.

Por que pedir ao Earshot que pare em vez de matá-lo? O `earshot stop`
([StopCommand](../../../../src/Earshot.Cli/Commands/StopCommand.cs)) sinaliza o gravador em segundo plano, que
**termina a gravação atual** (ela é transcrita na próxima inicialização) e sai:

```csharp
if (!EngineControl.IsRunningElsewhere() || !EngineControl.RequestStop())
{
    Ui.Info("Earshot is not running.");
    return 0;
}

var deadline = DateTime.UtcNow.AddSeconds(15);
while (EngineControl.IsRunningElsewhere() && DateTime.UtcNow < deadline)
{
    Thread.Sleep(250);
}

if (EngineControl.IsRunningElsewhere())
{
    Ui.Warning("Earshot is still finishing; it will stop in a moment.");
    return 1;
}

Ui.Success("Earshot stopped.");
return 0;
```

Então a macro devolve `1` só para "Earshot stopped.". "Earshot is not running." e "still finishing" dão `0`. A
checagem depende do texto em inglês da CLI (as mensagens da CLI não são traduzidas, então isso vale hoje).

### A macro `UserPath` (linhas 145–153)

```nsis
; Adds or removes the install folder in the user's PATH, so "earshot ..." works in any new terminal. Done by
; path.ps1: NSIS strings are cut at 1024 characters, which would truncate a long PATH.
!macro UserPath ACTION
  InitPluginsDir
  File "/oname=$PLUGINSDIR\path.ps1" "path.ps1"
  nsExec::Exec '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\path.ps1" ${ACTION} "$INSTDIR" "${ENV_KEY}"'
  Pop $0
  SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
!macroend
```

- **Por que PowerShell e não NSIS?** O build padrão do NSIS limita as strings a 1024 caracteres. O PATH de um usuário
  costuma ser maior; lê-lo numa variável do NSIS e gravá-lo de volta iria **cortá-lo**, destruindo as entradas de
  outros programas (commit `3000d3a`).
- `InitPluginsDir` cria o `$PLUGINSDIR`, uma pasta temporária que o NSIS apaga ao sair; o `File` extrai ali o
  `path.ps1` embutido.
- `powershell.exe` pelo caminho completo (`$SYSDIR\WindowsPowerShell\v1.0\`): o Windows PowerShell 5.1, presente em
  todo Windows 10/11. `-NoProfile` (não roda os scripts de perfil do usuário), `-NonInteractive`, `-ExecutionPolicy
  Bypass` (roda este script mesmo que a política proíba scripts; vale só para este processo).
- `Pop $0` descarta o código de saída: uma falha no PATH não faz a instalação falhar.
- **`WM_SETTINGCHANGE` com `"Environment"`** é transmitida a todas as janelas de nível superior. O Explorer a escuta
  e recarrega o ambiente, então os terminais abertos **depois** pelo Explorer ou pelo menu Iniciar veem o novo PATH.
  `/TIMEOUT=5000`: não espera mais de 5 s por uma janela travada. Os terminais já abertos continuam com o PATH
  antigo.

### Seção `-Install` (linhas 155–205)

```nsis
Section "-Install"
  SetOutPath "$INSTDIR"
  !insertmacro StopEarshot ""
  StrCpy $WasRunning $0

  ; A Windows executable can be renamed while it runs: if Earshot is still finishing, it takes the new
  ; version at its next start (and deletes the old one, as after "earshot update").
  Delete "$INSTDIR\earshot.exe.old"
  Rename "$INSTDIR\earshot.exe" "$INSTDIR\earshot.exe.old"
  File "/oname=earshot.exe" "${EXE}"
!ifdef APPEXE
  ; An open app window keeps running the old version and reopens itself as the new one.
  Delete "$INSTDIR\earshot-app.exe.old"
  Rename "$INSTDIR\earshot-app.exe" "$INSTDIR\earshot-app.exe.old"
  File "/oname=earshot-app.exe" "${APPEXE}"
!endif
  WriteUninstaller "$INSTDIR\uninstall.exe"
  !insertmacro UserPath add
```

1. `SetOutPath` cria o `$INSTDIR` (se necessário) e o torna o destino do `File`.
2. Para o Earshot instalado e guarda se ele estava rodando.
3. **O truque de renomear.** O Windows não deixa sobrescrever nem apagar um `.exe` em execução, mas **deixa**
   renomeá-lo. Então: apaga um `.old` que tenha sobrado, renomeia o exe atual para `.old`, grava o novo. Se o
   Earshot ainda estava terminando (ou a janela do app está aberta), o processo antigo continua rodando a partir do
   `.old`; a versão nova roda na próxima inicialização, e o Earshot apaga os arquivos `.old` ao iniciar, como depois
   de um `earshot update` (o commit `884aa44` adicionou essa limpeza). É o mesmo truque que o `UpdateService.Swap`
   usa.
4. `WriteUninstaller` gera o `uninstall.exe` (as seções `un.` deste mesmo script).
5. Adiciona a pasta ao PATH.

```nsis
  CreateDirectory "$SMPROGRAMS\${APP}"
  ; Their names are in the language of the installer, which an update can bring in another one.
  Delete "$SMPROGRAMS\${APP}\*.lnk"
  Delete "$SMPROGRAMS\${APP}\*.url"
  CreateShortcut "$SMPROGRAMS\${APP}\${APP}.lnk" "$INSTDIR\${SHORTCUT_EXE}" "" "$INSTDIR\${SHORTCUT_EXE}" 0
  WriteINIStr "$SMPROGRAMS\${APP}\$(ManualName).url" "InternetShortcut" "URL" "$(ManualUrl)"
  CreateShortcut "$SMPROGRAMS\${APP}\$(UninstallName).lnk" "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${SHORTCUT_EXE}" "" "$INSTDIR\${SHORTCUT_EXE}" 0

  WriteRegStr HKCU "${APP_PATHS_KEY}" "" "$INSTDIR\earshot.exe"
  WriteRegStr HKCU "${APP_PATHS_KEY}" "Path" "$INSTDIR"
```

- `$SMPROGRAMS` é a pasta de programas do menu Iniciar **do usuário**
  (`%APPDATA%\Microsoft\Windows\Start Menu\Programs`), porque o setup não é elevado. Três entradas: *Earshot* (o
  app), o manual de uso e *Desinstalar o Earshot*. `CreateShortcut <lnk> <destino> <argumentos> <arquivo do ícone>
  <índice do ícone>`.
  As entradas antigas são apagadas antes: os nomes delas estão no idioma do instalador, então uma atualização em outro
  idioma deixaria as duas.
- O manual de uso é um **atalho de Internet**: um arquivo `.url` é um arquivo INI com uma seção
  `[InternetShortcut]` e uma chave `URL=`, que o `WriteINIStr` grava diretamente.
- Um atalho para o app na área de trabalho.
- **App Paths:** o valor padrão é o caminho completo do exe, `Path` é a pasta. O Win+R `earshot` e a pesquisa do
  Iniciar o encontram assim, mesmo sem o PATH. Ele aponta para o `earshot.exe` (a CLI): o Win+R inicia a
  configuração da primeira execução ou o painel.

```nsis
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Earshot contributors"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\earshot.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "${REPO}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" "$0"
```

A **entrada de desinstalação** é uma chave do registro cujos valores *Aplicativos instalados* lê:

| Valor | Aparece como / usado para |
|---|---|
| `DisplayName`, `DisplayVersion`, `Publisher`, `DisplayIcon` | A linha na lista |
| `InstallLocation` | Onde ele está (lido de volta também pelo `InstallDirRegKey`) |
| `URLInfoAbout` | "Link de suporte" |
| `UninstallString` | O que *Desinstalar* executa. Entre aspas, porque o caminho pode conter espaços |
| `QuietUninstallString` | O que as ferramentas executam para uma desinstalação silenciosa |
| `NoModify`, `NoRepair` = 1 | Escondem os botões "Modificar"/"Reparar" (não há nada a modificar) |
| `EstimatedSize` | Tamanho em **KB** como DWORD. `${GetSize}` com `/S=0K` devolve o tamanho da pasta em KB em `$0`; o `IntFmt` o transforma numa string hexadecimal que o `WriteRegDWORD` aceita |

O teste do instalador no `build.ps1` lê depois o `DisplayVersion` de volta para conferi-lo.

```nsis
  ; A silent update puts back the Earshot it closed (the finish page offers it otherwise).
  ${If} ${Silent}
  ${AndIf} $WasRunning == 1
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${EndIf}
SectionEnd
```

Numa instalação **silenciosa** (sem página de conclusão) que fechou um Earshot em execução, ele é iniciado de novo
em segundo plano (ícone perto do relógio). Numa instalação interativa, quem faz isso é a caixa "Abrir o Earshot" da
página de conclusão.

### `Launch` e `OpenManual` (linhas 207–227)

```nsis
Function Launch
!ifdef APPEXE
  Exec '"$INSTDIR\earshot-app.exe"'
  Return
!endif
  ReadEnvStr $0 "EARSHOT_HOME"
  ${If} $0 == ""
    StrCpy $0 "$APPDATA\Earshot"
  ${EndIf}
  ${If} ${FileExists} "$0\config.json"
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${Else}
    Exec '"$INSTDIR\earshot.exe"'
  ${EndIf}
FunctionEnd

Function OpenManual
  ExecShell "open" "$(ManualUrl)"
FunctionEnd
```

- Com o app (todo build de verdade): abre o app; ele roda as suas próprias boas-vindas da primeira execução ou
  mostra a sua janela.
- Sem o app: descobre onde a configuração estaria (`EARSHOT_HOME` ou `%APPDATA%\Earshot`, a mesma regra do
  [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)). Configurado antes →
  `run --background`; nunca configurado → `earshot.exe` puro, que inicia a configuração da primeira execução num
  console.
- `!ifdef APPEXE ... Return !endif`: quando o app está incluído, o código depois do `Return` ainda é compilado, mas
  nunca é alcançado.
- `ExecShell "open" <url>` abre o navegador padrão.

### Seção `-un.Program` (linhas 229–266)

```nsis
Section "-un.Program"
  !insertmacro StopEarshot "Un"
  ; While the folder still exists, so a short (8.3) or long spelling of it is recognized.
  !insertmacro UserPath remove

  ; Start with Windows: only the entry of this installation.
  ReadRegStr $0 HKCU "${RUN_KEY}" "${APP}"
  ${UnStrStr} $1 $0 "$INSTDIR\earshot.exe"
  ${If} $1 != ""
    DeleteRegValue HKCU "${RUN_KEY}" "${APP}"
  ${EndIf}
```

1. Para o Earshot (a versão da macro para o desinstalador).
2. Remove a entrada do PATH **primeiro**, enquanto a pasta ainda existe: o `path.ps1` converte os caminhos para a
   forma longa com `GetLongPathName`, que só funciona para caminhos existentes (commit `50b685d`: o teste de
   desinstalação da CI falhou porque o caminho temporário do runner estava escrito `C:\Users\RUNNER~1\...`).
3. **Iniciar com o Windows:** lê o valor `Earshot` da chave Run e o apaga **só se ele contiver o caminho do exe
   desta instalação**. Uma cópia portátil em outro lugar que se registrou com o mesmo nome é deixada em paz.
   (O [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) grava
   `"<exe>" run --background` no valor `Earshot`, ou `Earshot.<hash>` para uma cópia com o seu próprio
   `EARSHOT_HOME`.)

```nsis
  ; The app window of this installation, if open (closing it never stops a recording).
  nsExec::Exec `"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "Get-Process earshot-app -ErrorAction SilentlyContinue | Where-Object { $$_.Path -like '$INSTDIR\earshot-app.exe*' } | Stop-Process -Force"`
  Pop $0
```

Fecha a janela do app **desta** instalação: lista os processos `earshot-app`, mantém aqueles cujo caminho do exe
começa com esta pasta e os mata. `$$_` é o escape do NSIS para um `$_` literal (o "item atual" do PowerShell). Crases
delimitam a string do NSIS porque ela contém tanto `"` quanto `'`. Matar a janela é seguro: o gravador é um processo
separado (`earshot.exe`), já parado acima.

```nsis
  ; Claude and Codex no longer look for the meetings here (only the entries that point to this installation).
  nsExec::Exec '"$INSTDIR\earshot.exe" connect all --remove'
  Pop $0
  ; Nor do the agents keep Earshot's skill (one the user changed stays).
  nsExec::Exec '"$INSTDIR\earshot.exe" skill remove'
  Pop $0
```

Desfaz o [`earshot connect`](../03-modules/agent-skill.md#conectar-o-claude-e-o-codex-earshot-connect), enquanto o
`earshot.exe` ainda existe: a entrada do Earshot sai das configurações do Claude e do Codex, e todo o resto delas fica.
Depois, o [`earshot skill remove`](../03-modules/agent-skill.md#remover-a-skill-earshot-skill-remove) tira a skill
`analyze-meeting` das pastas deles, a não ser que o usuário a tenha mudado. Os dois resultados são ignorados: uma falha
aqui não para a desinstalação.

```nsis
  Delete "$INSTDIR\earshot.exe"
  Delete "$INSTDIR\earshot.exe.old*"
  Delete "$INSTDIR\earshot-app.exe"
  Delete "$INSTDIR\earshot-app.exe.old*"
  Delete "$INSTDIR\earshot-app.exe.new"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"

  Delete "$SMPROGRAMS\${APP}\*.lnk"
  Delete "$SMPROGRAMS\${APP}\*.url"
  RMDir "$SMPROGRAMS\${APP}"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegKey HKCU "${APP_PATHS_KEY}"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
```

- Apaga todo arquivo que o Earshot possa ter deixado: os exes, `.old`, `.old2`... (o `Swap` do atualizador usa
  `.oldN` quando o `.old` está travado; commit `46248a5`), o `.new` do app baixado pela metade e o desinstalador.
- `RMDir` **sem** `/r`: remove a pasta só se ela estiver vazia agora. Se um usuário colocou arquivos próprios ali,
  eles ficam. (Apagar uma pasta recursivamente a partir de um desinstalador é um jeito clássico de destruir os dados
  de um usuário quando a pasta de instalação foi mal escolhida.)
- Atalhos, App Paths e a entrada de desinstalação saem por último.

### Seção `SecData`: apagar dados, opcional (linhas 268–287)

```nsis
; Unticked by default (and in a silent uninstall). Transcripts are never deleted: they may be anywhere.
Section /o "un.$(DataSection)" SecData
  ReadEnvStr $0 "EARSHOT_HOME"
  ${If} $0 != ""
    RMDir /r "$0\models"
    RMDir /r "$0\recordings"
    RMDir /r "$0\logs"
    RMDir /r "$0\updates"
    Delete "$0\*.json"
  ${Else}
    RMDir /r "$LOCALAPPDATA\Earshot\models"
    RMDir /r "$LOCALAPPDATA\Earshot\recordings"
    RMDir /r "$LOCALAPPDATA\Earshot\logs"
    RMDir /r "$LOCALAPPDATA\Earshot\updates"
    Delete "$LOCALAPPDATA\Earshot\*.json"
    RMDir "$LOCALAPPDATA\Earshot"
    Delete "$APPDATA\Earshot\*.json"
    RMDir "$APPDATA\Earshot"
  ${EndIf}
SectionEnd
```

- `/o` = desmarcada por padrão. O rótulo dela é a string `DataSection` ("Apagar também configurações, modelos, vozes
  e gravações"); `SecData` é o id da seção, usado abaixo.
- Ela espelha a organização das pastas do Earshot ([Configuração](../03-modules/core-configuration.md)):
  - com `EARSHOT_HOME` definido, tudo fica sob essa única pasta;
  - senão, os dados **locais** (`models`, `recordings`, `logs`, `updates` e arquivos JSON como `status.json`,
    `voices.json`, `app.json`) ficam em `%LOCALAPPDATA%\Earshot`, e as configurações **roaming** (`config.json`) em
    `%APPDATA%\Earshot`.
- `RMDir /r` só nas subpastas com nome do próprio Earshot; `*.json` só no nível superior; as pastas-mãe só se
  estiverem vazias.
- **As transcrições nunca são apagadas** ("elas podem estar em qualquer lugar": o usuário escolheu a pasta; por
  padrão, `Documents\Earshot\Transcripts`). Modelos ou gravações movidos para uma pasta personalizada pelas
  configurações também não são apagados (README: "logs e gravações guardados no local padrão").

### `un.onInit` e a descrição (linhas 289–301)

```nsis
Function un.onInit
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/DELETEDATA" $1
  ${IfNot} ${Errors}
    !insertmacro SelectSection ${SecData}
  ${EndIf}
FunctionEnd
```

Quando o desinstalador inicia, lê a sua linha de comando; se `/DELETEDATA` estiver presente (o `GetOptions` liga a
flag de erro quando não está), marca a `SecData`. É assim que uma desinstalação **silenciosa** também consegue apagar
dados, já que ela não tem página de Componentes. As três últimas linhas ligam o texto `DataDescription` à caixa
(mostrado ao passar o mouse sobre ela).

```mermaid
sequenceDiagram
    participant U as uninstall.exe
    participant E as earshot.exe (instalado)
    participant P as path.ps1
    participant R as registro HKCU
    U->>U: un.onInit: /DELETEDATA? marca SecData
    U->>E: earshot stop (termina a gravação)
    U->>P: remove "$INSTDIR" do Environment\Path
    U->>R: apaga Run\Earshot só se apontar para cá
    U->>U: mata o earshot-app.exe desta pasta
    U->>U: apaga exes, .old*, .new, uninstall.exe, RMDir (se vazia)
    U->>R: apaga as chaves App Paths e Uninstall
    opt SecData marcada
        U->>U: apaga models, recordings, logs, updates, *.json (nunca as transcrições)
    end
```

---

## `path.ps1`, linha por linha

```powershell
param(
    [Parameter(Mandatory)] [ValidateSet('add', 'remove')] [string] $Action,
    [Parameter(Mandatory)] [string] $Dir,
    [string] $Key = 'Environment'
)

$ErrorActionPreference = 'Stop'
```

Três argumentos: o que fazer, qual pasta e a chave sob `HKCU` (normalmente `Environment`; o define `ENV_KEY` do NSIS
é repassado). O `Stop` faz qualquer erro derrubar o script.

```powershell
Add-Type -Namespace Earshot -Name Native -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
public static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);
'@
```

O `Add-Type` compila na hora uma pequena classe C#, com uma declaração [P/Invoke](../08-concepts/p-invoke.md) do
`GetLongPathName` do Win32, que transforma `C:\Users\RUNNER~1` (um "nome curto" 8.3) em `C:\Users\runneradmin`.

```powershell
# The same folder can be written several ways (C:\Users\RUNNER~1\..., %LOCALAPPDATA%\..., a trailing \):
# compare the full, long, expanded form.
function Get-Canonical([string] $path) {
    $expanded = [Environment]::ExpandEnvironmentVariables($path).Trim().TrimEnd('\')
    if ($expanded -eq '') { return '' }
    try { $expanded = [IO.Path]::GetFullPath($expanded) } catch { return $expanded }
    $long = New-Object System.Text.StringBuilder 32768
    if ([Earshot.Native]::GetLongPathName($expanded, $long, 32768) -gt 0) { $expanded = $long.ToString() }
    return $expanded.TrimEnd('\')
}
```

**Forma canônica**, usada só para *comparar*: expande as `%VARIÁVEIS%`, tira espaços e uma `\` no final, torna o
caminho absoluto (`GetFullPath`; texto inválido é comparado como está), converte nomes curtos em longos (32768 é o
tamanho máximo de um caminho no Windows), tira a `\` de novo. Duas grafias da mesma pasta geram o mesmo texto.

```powershell
$target = Get-Canonical $Dir
$env = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key, $true)
try {
    $current = [string]$env.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $kind = if ($env.GetValueNames() -contains 'Path') { $env.GetValueKind('Path') } else { [Microsoft.Win32.RegistryValueKind]::ExpandString }
```

- Abre (ou cria) `HKCU\Environment` para escrita. (A variável se chama `$env`, o que é permitido mas fácil de
  confundir com o drive `$env:` do PowerShell; aqui ela é uma variável comum.)
- **`DoNotExpandEnvironmentNames`**: lê o texto cru, com `%USERPROFILE%` etc. ainda sem expandir. Uma leitura normal
  os expandiria, e gravar isso de volta congelaria no PATH os valores de hoje.
- **Mantém o tipo do valor.** O `Path` de um usuário normalmente é `REG_EXPAND_SZ` (uma string cujas `%VARS%` o
  Windows expande ao montar o ambiente). Gravá-lo de volta como `REG_SZ` interromperia essa expansão. Quando ainda
  não existe `Path`, ele é criado como `ExpandString`.

```powershell
    # Only our own entry changes: the rest of the text (empty entries, a trailing ';') stays as it was, so an
    # uninstall gives back exactly the PATH from before the install.
    $entries = @($current -split ';')
    $isTarget = { param($entry) $entry -ne '' -and (Get-Canonical $entry) -ieq $target }

    if ($Action -eq 'add') {
        if (@($entries | Where-Object { & $isTarget $_ }).Count -gt 0) { return }
        $folder = $Dir.TrimEnd('\')
        $new = if ($current -eq '') { $folder } elseif ($current.EndsWith(';')) { "$current$folder;" } else { "$current;$folder" }
    } else {
        $kept = @($entries | Where-Object { -not (& $isTarget $_) })
        if ($kept.Count -eq $entries.Count) { return }
        $new = $kept -join ';'
    }
```

- `$isTarget` é um script block (um pequeno lambda): "esta entrada não vazia é a nossa pasta", comparada sem
  diferenciar maiúsculas de minúsculas (`-ieq`) na forma canônica.
- **add:** se a pasta já está lá em qualquer grafia, não faz nada (reinstalar não cria duplicatas). Senão, a
  acrescenta, respeitando o estilo existente:

| PATH antes | Depois de `add C:\E` |
|---|---|
| *(vazio)* | `C:\E` |
| `C:\A;C:\B` | `C:\A;C:\B;C:\E` |
| `C:\A;C:\B;` | `C:\A;C:\B;C:\E;` |

  *(Nomes de pasta ilustrativos.)*
- **remove:** mantém toda entrada que não é a nossa (inclusive as vazias, para que `;;` e um `;` no final
  sobrevivam). Se nada foi removido, não faz nada. Aplicar `remove` ao "depois" de cada linha devolve exatamente o
  "antes"; foi isso que o commit `4a76c80` corrigiu ("o path.ps1 descartava entradas vazias e um ';' no final... a
  checagem da CI falhava por isso").

```powershell
    if ($new -eq '') {
        $env.DeleteValue('Path', $false)
    } else {
        $env.SetValue('Path', $new, $kind)
    }
} finally {
    $env.Dispose()
}
```

Um resultado vazio apaga o valor (um valor `Path` vazio não serve para nada). Senão, grava com o tipo original. A
chave do registro é sempre fechada.

---

## `build.ps1`, linha por linha

```powershell
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string] $AppExe,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Out,
    [switch] $Test
)

$ErrorActionPreference = 'Stop'

$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) {
    $makensis = @("${env:ProgramFiles(x86)}\NSIS\makensis.exe", "$env:ProgramFiles\NSIS\makensis.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $makensis) {
    choco install nsis -y --no-progress | Out-Null
    $makensis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
}
```

**Encontrar o NSIS:** no PATH, senão nas pastas de instalação padrão, senão instalá-lo com o **Chocolatey**
(`choco`, um gerenciador de pacotes do Windows presente nos runners Windows do GitHub). `${env:ProgramFiles(x86)}`
precisa de chaves por causa dos parênteses no nome da variável.

```powershell
$exePath = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null
$outPath = Join-Path (Resolve-Path (Split-Path -Parent $Out)).Path (Split-Path -Leaf $Out)
# The script is UTF-8 without a BOM: without saying so, makensis reads it as ANSI and the accents come out broken.
$defines = @('-INPUTCHARSET', 'UTF8', "-DVERSION=$Version", "-DEXE=$exePath", "-DOUTFILE=$outPath")
if ($AppExe) { $defines += "-DAPPEXE=$((Resolve-Path $AppExe).Path)" }
& $makensis -V2 @defines (Join-Path $PSScriptRoot 'earshot.nsi')
if ($LASTEXITCODE -ne 0) { throw "makensis failed ($LASTEXITCODE)" }
Write-Host "Built $outPath ($([math]::Round((Get-Item $outPath).Length / 1MB)) MB)"
```

- **Caminhos absolutos.** O `makensis` resolve caminhos relativos a partir da pasta do arquivo `.nsi`
  (`installer\`), não da pasta atual de quem o chamou, então todo caminho é tornado absoluto antes. A pasta de saída
  é criada se necessário.
- **`-INPUTCHARSET UTF8`.** O `earshot.nsi` não tem BOM; sem isso, o `makensis` o lê como ANSI e os textos em português
  e espanhol saem com os acentos quebrados (commit `e4b361f`).
- `@defines` é **splatting**: cada elemento do array vira um argumento.
- `-V2`: verbosidade 2 (só warnings e erros).
- Um código de saída diferente de zero do `makensis` lança uma exceção; programas nativos não acionam o
  `$ErrorActionPreference`.

### O modo `-Test` usado pela CI

```powershell
# The install test writes the uninstall entry, Start menu shortcuts and a PATH entry of the current user (and
# removes them): only on CI runners, or when asked, and never where Earshot is installed with this installer.
if (-not ($Test -or $env:CI -eq 'true')) { return }
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot'
if (Test-Path $key) {
    Write-Warning 'Earshot is installed with this installer on this machine: skipping the install test.'
    return
}
```

- Roda o teste só com `-Test` ou na CI (os runners do GitHub definem `CI=true`).
- **Trava de segurança:** se o Earshot já está instalado pelo instalador nesta máquina, pula. A instalação de teste
  sobrescreveria a entrada de desinstalação real e o atalho do menu Iniciar, e a desinstalação de teste os apagaria.

```powershell
function Get-UserPath { [string][Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') }
$pathBefore = Get-UserPath
$dir = Join-Path ([IO.Path]::GetTempPath()) "earshot-setup-test-$([guid]::NewGuid().ToString('N'))"
$env:EARSHOT_HOME = "$dir-home"
$install = Start-Process $outPath -ArgumentList '/S', "/D=$dir" -Wait -PassThru
if ($install.ExitCode -ne 0) { throw "Silent install failed ($($install.ExitCode))" }
```

1. Guarda o PATH cru do usuário.
2. Uma pasta temporária única como pasta de instalação.
3. **`EARSHOT_HOME` para este processo e os seus filhos.** O `earshot stop` do setup e o `earshot --version` do teste
   passam então a se dirigir a uma "instância" separada do Earshot: os nomes do lock e dos eventos dela ganham um
   sufixo derivado daquela pasta ([`EarshotPaths.InstanceName`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)),
   então um Earshot de verdade rodando na mesma máquina nunca é parado. (A instalação silenciosa nunca chama
   `Launch`.)
4. `Start-Process ... -Wait -PassThru`: roda o setup silenciosamente em `$dir`, espera, pega o código de saída.

```powershell
$reported = (& "$dir\earshot.exe" --version).Trim()
if ($reported -ne $Version) { throw "Installed executable reports '$reported', expected '$Version'" }
if ((Get-ItemProperty $key).DisplayVersion -ne $Version) { throw 'Uninstall entry missing or wrong' }
if (-not ((Get-UserPath) -split ';' -contains $dir)) { throw 'The install folder was not added to PATH' }
if ($AppExe) {
    if (-not (Test-Path "$dir\earshot-app.exe")) { throw 'The app was not installed' }
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$([Environment]::GetFolderPath('Programs'))\Earshot\Earshot.lnk")
    if ($shortcut.TargetPath -ne "$dir\earshot-app.exe") { throw "The Start menu shortcut opens '$($shortcut.TargetPath)', not the app" }
}
```

Checagens depois da instalação: o exe instalado roda e informa a versão; a entrada de desinstalação tem o mesmo
`DisplayVersion`; o PATH contém a pasta; o app foi instalado e o atalho do menu Iniciar o abre.
O `WScript.Shell.CreateShortcut` sobre um `.lnk` existente **lê** o atalho (é um objeto
[COM](../08-concepts/com-interop.md); nada é salvo sem `.Save()`).

```powershell
# _?= runs the uninstaller in place and lets -Wait wait for it (normally it copies itself to %TEMP% and returns
# at once); it then cannot delete itself, so uninstall.exe stays behind here.
$uninstall = Start-Process "$dir\uninstall.exe" -ArgumentList '/S', "_?=$dir" -Wait -PassThru
if ($uninstall.ExitCode -ne 0) { throw "Silent uninstall failed ($($uninstall.ExitCode))" }
if ((Test-Path "$dir\earshot.exe") -or (Test-Path "$dir\earshot-app.exe") -or (Test-Path $key)) { throw 'Uninstall left files or its registry entry behind' }
$pathAfter = Get-UserPath
if ($pathAfter -cne $pathBefore) {
    Write-Host "PATH before uninstall test: [$pathBefore]"
    Write-Host "PATH after uninstall:       [$pathAfter]"
    throw 'Uninstall did not restore PATH'
}
Remove-Item -Recurse -Force $dir, $env:EARSHOT_HOME -ErrorAction SilentlyContinue
Write-Host 'Install, version, uninstall entry, PATH and uninstall checked.'
```

- **Por que `_?=`.** Um desinstalador NSIS normalmente se copia para `%TEMP%`, inicia a cópia e sai na hora (um exe
  em execução não consegue apagar a si mesmo). O `-Wait` então esperaria por nada. `_?=<pasta>` manda ele rodar no
  lugar, com `$INSTDIR` = aquela pasta, e assim o `-Wait` espera o trabalho de verdade (commit `50b685d`: "para
  esperar até ele terminar em vez de ficar consultando os arquivos").
- Depois da desinstalação: nenhum exe, nenhuma chave de desinstalação, e o **PATH idêntico byte a byte** ao de antes
  (`-cne` diferencia maiúsculas de minúsculas). Se houver diferença, os dois valores são impressos (commit
  `4a76c80`).
- Limpa as duas pastas temporárias.

---

## 🧪 Experimente (sem instalar nada)

Veja o que um Earshot instalado gravou, só lendo:

```powershell
# The uninstall entry (nothing printed if Earshot was not installed with the installer)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot' -ErrorAction SilentlyContinue |
  Select-Object DisplayName, DisplayVersion, InstallLocation, EstimatedSize, QuietUninstallString

# App Paths and the raw user PATH (unexpanded)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe' -ErrorAction SilentlyContinue
[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') -split ';'
```

> ⚠️ **Atenção.** Não rode `build.ps1 -Test` numa máquina onde o Earshot está instalado e em uso: o script pula o
> teste quando vê a entrada de desinstalação, mas uma cópia portátil não é detectada, e o teste muda o seu PATH real
> e o menu Iniciar por um instante.

---

## E se...?

| Situação | O que acontece |
|---|---|
| O Earshot está gravando quando o setup roda | O `earshot stop` termina a gravação (transcrita na próxima inicialização); o setup continua |
| O Earshot leva mais de 15 s para parar | O `stop` diz "still finishing" (saída 1): `WasRunning` fica 0. O exe é renomeado para `.old` mesmo assim; o processo antigo termina; uma atualização **silenciosa** então não reinicia o Earshot |
| A janela do app está aberta durante uma instalação | O exe dela é renomeado para `.old`; segundo o comentário do script, a janela "continua rodando a versão antiga e se reabre como a nova" |
| Instalado com `/D=D:\Tools\Earshot` | As próximas instalações também vão para lá (`InstallDirRegKey`); o `earshot update` atualiza essa pasta |
| O PATH do usuário tem 3000 caracteres | Sem problema: o `path.ps1` lida com qualquer tamanho (o NSIS cortaria em 1024) |
| O PATH contém `%USERPROFILE%\bin` | Mantido sem expandir, e o valor continua `REG_EXPAND_SZ` |
| O caminho da pasta de instalação contém um `'` (por exemplo, um nome de usuário com apóstrofo) | A string `-like '...'` do PowerShell do desinstalador quebra, então uma janela do app aberta não é fechada (e o exe dela não pode ser apagado). Registrado nas constatações |
| O usuário marca "Apagar também..." com `EARSHOT_HOME` definido no ambiente dele | Os dados sob aquela pasta são apagados em vez das pastas padrão |
| O Claude ou o Codex está conectado a outra cópia do Earshot | A entrada dela fica: o desinstalador só remove a que aponta para esta instalação |
| O iniciar com o Windows foi ligado por uma cópia com o seu próprio `EARSHOT_HOME` | O valor dessa cópia se chama `Earshot.<hash>`; o desinstalador só olha para `Earshot` |
| O SmartScreen avisa "O Windows protegeu o computador" | O setup ainda não tem assinatura de código ([Assinatura de código](../08-concepts/code-signing.md)); o README diz aos usuários para clicar em *Mais informações → Executar assim mesmo* |

---

## Autoavaliação

1. Por que o instalador nunca mostra um aviso do UAC, e o que isso o proíbe de fazer?
   <details><summary>Resposta</summary>O <code>RequestExecutionLevel user</code> não pede elevação. Sem ela, o setup só consegue escrever nas pastas do próprio usuário e no <code>HKCU</code>, então ele instala em <code>%LOCALAPPDATA%\Programs</code> e registra tudo por usuário.</details>
2. Por que o PATH é editado por um script PowerShell em vez de comandos do NSIS?
   <details><summary>Resposta</summary>As strings do NSIS são limitadas a 1024 caracteres, o que cortaria um PATH longo. O <code>path.ps1</code> também mantém as <code>%VARIÁVEIS%</code> sem expandir e o tipo do valor no registro.</details>
3. Como o instalador consegue substituir o `earshot.exe` enquanto ele está rodando?
   <details><summary>Resposta</summary>O Windows permite renomear um exe em execução. O setup o renomeia para <code>.old</code> e grava o arquivo novo; o processo antigo continua rodando, e o Earshot apaga o <code>.old</code> na sua próxima inicialização.</details>
4. Por que a entrada do PATH é removida antes dos arquivos, e por que comparar caminhos "canônicos"?
   <details><summary>Resposta</summary>O <code>GetLongPathName</code> só funciona para caminhos existentes, e a mesma pasta pode ser escrita na forma curta (8.3), longa, com <code>%VAR%</code> ou com barra invertida no final. A CI falhou quando o caminho temporário do runner estava na forma curta.</details>
5. O que o `_?=` faz no `build.ps1`, e qual é o efeito colateral?
   <details><summary>Resposta</summary>Ele roda o desinstalador no lugar em vez de a partir de uma cópia em <code>%TEMP%</code>, para que o <code>Start-Process -Wait</code> espere a desinstalação de verdade. Ele não consegue apagar a si mesmo, então o <code>uninstall.exe</code> fica na pasta de teste.</details>
6. Por que o `build.ps1` define o `EARSHOT_HOME` antes de instalar?
   <details><summary>Resposta</summary>O setup e o teste rodam <code>earshot stop</code> e <code>earshot --version</code>. Com uma home diferente, os nomes dos objetos do kernel ganham um sufixo, então o teste nunca para nem conversa com um Earshot de verdade na mesma máquina.</details>
7. Quais dados do usuário o desinstalador nunca apaga, nem com `/DELETEDATA`?
   <details><summary>Resposta</summary>As transcrições (onde quer que estejam), e modelos ou gravações movidos para fora das pastas padrão do Earshot.</details>
8. Quando o desinstalador remove a entrada de iniciar com o Windows?
   <details><summary>Resposta</summary>Só quando o valor <code>Earshot</code> da chave Run contém o caminho do <code>earshot.exe</code> desta instalação.</details>

📚 Para ir mais fundo:
[Manual do usuário do NSIS](https://nsis.sourceforge.io/Docs/) ·
[Instalações silenciosas e `/D=`, `_?=`](https://nsis.sourceforge.io/Docs/Chapter3.html#installerusage) ·
[Chave de registro Uninstall](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key) ·
[App Paths](https://learn.microsoft.com/windows/win32/shell/app-registration) ·
[`WM_SETTINGCHANGE`](https://learn.microsoft.com/windows/win32/winmsg/wm-settingchange) ·
[`GetLongPathNameW`](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-getlongpathnamew)
