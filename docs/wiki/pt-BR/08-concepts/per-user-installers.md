# Instaladores por usuário

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** um instalador por usuário coloca um programa só nas pastas e no registro do próprio usuário atual
> (`%LOCALAPPDATA%`, `HKCU`), então ele não precisa de direitos de administrador e o programa pode depois se atualizar
> sozinho sem pedi-los também.

## O problema que resolve

A instalação clássica do Windows vai para `C:\Program Files` e escreve em `HKEY_LOCAL_MACHINE` (`HKLM`). Os dois são
protegidos: escrever ali exige **elevação** (o aviso do UAC, "Deseja permitir que este aplicativo faça alterações no
seu dispositivo?"), e em PCs de empresa a maioria dos usuários não pode responder que sim. Pior, para um app como o
Earshot, **cada atualização** precisaria de elevação de novo, porque os arquivos vivem numa pasta protegida.

Uma instalação por usuário evita os dois problemas:

| | Por máquina | Por usuário (Earshot) |
|---|---|---|
| Arquivos do programa | `C:\Program Files\App` | `%LOCALAPPDATA%\Programs\App` |
| Registro | `HKLM\Software\...` | `HKCU\Software\...` |
| Precisa de admin para instalar | Sim | **Não** |
| Precisa de admin para se atualizar | Sim (ou um serviço) | **Não** |
| Disponível para | Todos os usuários do PC | Só o usuário que instalou |
| Menu Iniciar | O menu Iniciar de todos os usuários | O menu Iniciar do usuário |

Muitos apps modernos (o instalador de usuário do VS Code, Teams, Slack, Discord) instalam assim pelos mesmos motivos.
`%LOCALAPPDATA%\Programs` é a pasta que o próprio Windows sugere para programas por usuário
(`FOLDERID_UserProgramFiles`).

## Analogia

> 💡 **Analogia.** Uma instalação por máquina é construir uma loja na rua principal da cidade: você precisa do alvará
> da prefeitura (admin), e cada reforma precisa de outro. Uma instalação por usuário é montar uma oficina na sua
> própria garagem: sem alvará, reforma quando quiser, mas só a sua família pode usá-la. A analogia para na segurança:
> a garagem não é mais perigosa para a cidade, mas qualquer outra coisa que more na sua casa (outros programas
> rodando como você) também pode entrar nela.

## Como funciona

### As peças de uma instalação, por usuário

Uma "instalação" do Windows não é uma coisa só; é um conjunto de convenções em que o Windows e o usuário confiam. Numa
instalação por usuário, cada peça tem uma versão em `HKCU` ou numa pasta do usuário:

```mermaid
flowchart TB
    S["earshot-setup.exe<br/>RequestExecutionLevel user<br/>(sem aviso do UAC)"]
    S --> F["Arquivos<br/>%LOCALAPPDATA%\Programs\Earshot\earshot.exe ..."]
    S --> U["Entrada em Aplicativos instalados<br/>HKCU\...\Uninstall\Earshot"]
    S --> AP["Win+R / pesquisa do Iniciar<br/>HKCU\...\App Paths\earshot.exe"]
    S --> P["Terminais<br/>HKCU\Environment\Path += pasta"]
    S --> SC["Atalhos<br/>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Earshot<br/>Área de trabalho"]
    E["o próprio earshot.exe"] --> R["Iniciar com o Windows<br/>HKCU\...\Run\Earshot"]
```

| Peça | Chave / pasta | Quem a lê |
|---|---|---|
| Arquivos do programa | `%LOCALAPPDATA%\Programs\Earshot` | O usuário; o atualizador substitui arquivos aqui |
| Entrada de desinstalação | `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot` | *Configurações → Aplicativos → Aplicativos instalados* (junta as entradas de HKLM e HKCU) |
| App Paths | `HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe` | Win+R, `start earshot`, pesquisa do Iniciar |
| PATH do usuário | `HKCU\Environment`, valor `Path` | Processos novos: o Windows monta o PATH deles como PATH da máquina + PATH do usuário |
| Menu Iniciar | `%APPDATA%\Microsoft\Windows\Start Menu\Programs` | O menu Iniciar (junto com a pasta de todos os usuários) |
| Iniciar com o Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | O Explorer no logon |

### O manifesto decide a elevação

Se o Windows mostra ou não o aviso do UAC é decidido pelo **manifesto** do executável (`requestedExecutionLevel`). O
NSIS o escreve a partir de `RequestExecutionLevel`:

```nsis
RequestExecutionLevel user
```

`user` = "rodar com os direitos normais do usuário" (a alternativa `admin` pede elevação). Repare que o Windows também
*adivinha* que programas com nomes como `setup.exe` são instaladores e os eleva; um manifesto explícito desliga esse
palpite.

### O ambiente e o `WM_SETTINGCHANGE`

O PATH do usuário vive no registro, mas um processo em execução tem a sua **própria cópia** do ambiente, feita quando
ele começou. Editar o registro não muda nada para os programas que estão rodando. Para que programas **novos** o
vejam, o Explorer (que inicia a maioria deles) precisa recarregar; a convenção é fazer um broadcast:

```nsis
SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
```

Terminais já abertos mantêm o PATH antigo; é por isso que a documentação fala em "qualquer terminal **novo**". Veja
[Variáveis de ambiente](environment-variables.md).

### Substituindo um programa em execução

Um programa por usuário consegue se atualizar porque é dono da sua pasta. O Windows não permite apagar nem
sobrescrever um `.exe` que está rodando, mas **permite** renomeá-lo. Por isso tanto o instalador quanto o atualizador
do Earshot fazem:

```mermaid
sequenceDiagram
    participant I as Instalador / atualizador
    participant FS as Pasta do programa
    participant P as earshot.exe em execução
    I->>FS: renomeia earshot.exe → earshot.exe.old (permitido com ele rodando)
    I->>FS: escreve o novo earshot.exe
    Note over P: continua rodando a partir de earshot.exe.old
    P->>P: sai (ou é reiniciado)
    P->>FS: a próxima partida apaga earshot.exe.old
```

### Desinstalando de forma limpa

Um desinstalador precisa desfazer exatamente o que o instalador fez, e nada mais:

- apagar só os próprios arquivos, e remover a pasta só se estiver vazia;
- remover a sua entrada do PATH **sem** mexer nas outras entradas (o `path.ps1` do Earshot mantém o resto do valor
  byte a byte, incluindo `%VARIABLES%` e o tipo do valor);
- remover o iniciar-com-o-Windows só se ele apontar para esta instalação;
- desfazer o que foi escrito em outros programas: a entrada do Earshot sai das configurações do Claude e do Codex, de novo
  só se apontar para esta instalação;
- manter os dados do usuário, a menos que ele peça, e **nunca** apagar documentos que o usuário criou (o do Earshot nunca
  apaga transcrições).

### Limites das instalações por usuário

| Limite | Consequência |
|---|---|
| Só para um usuário | Outro usuário do PC precisa instalar de novo |
| Sem `HKLM`, sem serviços, sem drivers | O Earshot não precisa de nada disso: ele roda como um processo normal do usuário, com um ícone perto do relógio |
| A pasta pode ser escrita pelos programas do usuário | Qualquer programa rodando como o usuário pode modificar os arquivos instalados (a mesma fronteira de confiança; veja o [modelo de ameaças](../06-security-and-privacy/01-threat-model.md)) |
| Algumas políticas de empresa bloqueiam rodar programas a partir de `%LOCALAPPDATA%` | Fora do controle do programa |

## Onde aparece no Earshot

| Lugar | O que faz |
|---|---|
| [`installer/earshot.nsi`](../../../../installer/earshot.nsi) | `RequestExecutionLevel user`; `InstallDir "$LOCALAPPDATA\Programs\Earshot"`; todas as escritas no registro em `HKCU`; o truque de renomear; o desinstalador |
| [`installer/path.ps1`](../../../../installer/path.ps1) | Edita o PATH do usuário com segurança |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Testa uma instalação e uma desinstalação silenciosas por usuário na CI |
| [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) | Escreve em `HKCU\...\Run` ("current user only, no admin rights needed") |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Substitui o exe na pasta que pertence ao usuário (troca `.old` / `.new`) |
| [Instalador](../05-operations/03-installer.md) | O instalador, linha a linha |

## 🧪 Experimente

Somente leitura: liste os programas por usuário registrados na sua conta e compare com os por máquina.

```powershell
$cols = 'DisplayName', 'DisplayVersion', 'InstallLocation'
"--- per user (HKCU) ---"
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
  Where-Object DisplayName | Select-Object $cols | Sort-Object DisplayName | Format-Table -AutoSize
"--- per machine (HKLM), first 10 ---"
Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue |
  Where-Object DisplayName | Select-Object $cols -First 10 | Format-Table -AutoSize

# Where per-user programs go, as Windows defines it
[Environment]::GetFolderPath('LocalApplicationData') + '\Programs'
```

Se o Earshot foi instalado com o seu instalador, ele aparece na primeira lista com `InstallLocation` dentro de
`AppData\Local\Programs`.

## Para ir mais fundo

- 📚 [Uninstall registry key](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key)
- 📚 [Application registration (App Paths)](https://learn.microsoft.com/windows/win32/shell/app-registration)
- 📚 [`KNOWNFOLDERID` (`FOLDERID_UserProgramFiles`)](https://learn.microsoft.com/windows/win32/shell/knownfolderid)
- 📚 [UAC and `requestedExecutionLevel`](https://learn.microsoft.com/windows/security/application-security/application-control/user-account-control/how-it-works)
- 📚 [`WM_SETTINGCHANGE`](https://learn.microsoft.com/windows/win32/winmsg/wm-settingchange)
- 📚 [NSIS `RequestExecutionLevel`](https://nsis.sourceforge.io/Reference/RequestExecutionLevel)
- Nesta wiki: [Registro do Windows](windows-registry.md), [Variáveis de ambiente](environment-variables.md),
  [Instalador](../05-operations/03-installer.md).

## Autoavaliação

1. Por que uma instalação por usuário permite que o Earshot se atualize sem um aviso do UAC?
   <details><summary>Resposta</summary>Os arquivos dele vivem numa pasta que pertence ao usuário (<code>%LOCALAPPDATA%\Programs\Earshot</code>), então o programa em execução, com os direitos normais do usuário, pode renomear e escrever arquivos ali.</details>
2. Qual hive do registro guarda todas as entradas que o Earshot cria na instalação?
   <details><summary>Resposta</summary><code>HKCU</code> (HKEY_CURRENT_USER): a entrada de desinstalação, o App Paths, o PATH do usuário e o valor Run.</details>
3. Por que terminais que já estavam abertos não encontram o `earshot` depois da instalação?
   <details><summary>Resposta</summary>Cada processo copia o seu ambiente quando começa. O broadcast de <code>WM_SETTINGCHANGE</code> faz o Explorer recarregar, então só os programas iniciados depois enxergam o novo PATH.</details>
4. Como um arquivo que está rodando pode ser substituído?
   <details><summary>Resposta</summary>Renomeando-o (permitido com ele rodando), escrevendo o arquivo novo com o nome original e apagando o antigo na próxima partida.</details>
5. O que decide se o Windows mostra o aviso do UAC para o `earshot-setup.exe`?
   <details><summary>Resposta</summary>O <code>requestedExecutionLevel</code> no manifesto dele, escrito pelo NSIS a partir de <code>RequestExecutionLevel user</code>.</details>
6. Cite uma coisa que um instalador por usuário não consegue fazer.
   <details><summary>Resposta</summary>Instalar para todos os usuários, escrever em <code>HKLM</code> ou em <code>Program Files</code>, ou instalar serviços e drivers.</details>
