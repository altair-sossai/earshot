# Registro do Windows

[← Conceitos](README.md) · [Início](../README.md)

> Conferida contra o código em 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **Em uma frase:** o registro é o banco de dados hierárquico de configurações do Windows — chaves (como pastas) que
> guardam valores com nome e tipo — dividido em hives por máquina e por usuário; o Earshot o lê para ver quais apps
> usam o microfone e para seguir o tema do Windows, e só escreve nele para iniciar com o Windows (e, por meio do
> instalador, para se registrar).

## O problema que resolve

Todo programa, e o próprio Windows, precisa guardar configurações: quais apps iniciam no logon, o tema, os programas
instalados, o que cada app tem permissão de fazer. Em vez de milhares de arquivos espalhados, o Windows os mantém num
único banco de dados com estrutura fixa, acesso rápido, separação por usuário, controle de acesso e notificações de
mudança. Outros programas podem ler os mesmos dados — e é assim que o Earshot descobre o que as configurações de
privacidade do Windows sabem sobre o uso do microfone.

## Analogia

> 💡 **Analogia.** Um arquivo de aço com uma gaveta para o prédio inteiro (`HKEY_LOCAL_MACHINE`) e uma gaveta por
> funcionário (`HKEY_CURRENT_USER` é "a minha gaveta"). Dentro de cada gaveta, pastas e subpastas (**chaves**), e em
> cada pasta fichas etiquetadas (**valores**), cada ficha com um tipo: texto, número, lista. Onde a analogia falha:
> algumas "gavetas" são visões de outras (`HKEY_CLASSES_ROOT` junta duas), e um programa de 32 bits pode ver uma pasta
> diferente da que um de 64 bits vê para o mesmo caminho.

## Como funciona

### Hives e chaves

| Chave raiz | Abreviação | Conteúdo |
|---|---|---|
| `HKEY_LOCAL_MACHINE` | HKLM | Da máquina inteira: drivers, serviços, software instalado para todos os usuários. Escrever ali normalmente exige direitos de administrador. |
| `HKEY_CURRENT_USER` | HKCU | As configurações do usuário conectado (guardadas no `NTUSER.DAT` dele). O usuário pode escrever. |
| `HKEY_USERS` | HKU | Todos os hives de usuário carregados; o HKCU é um deles. |
| `HKEY_CLASSES_ROOT` | HKCR | Associações de arquivo e registros COM (uma visão que junta HKLM e HKCU). |

O caminho de uma **chave** parece um caminho de arquivo: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

### Valores e tipos

| Tipo | Significado | Exemplo |
|---|---|---|
| `REG_SZ` | String | `Run\Earshot = "C:\...\earshot.exe" run --background` |
| `REG_DWORD` | Número de 32 bits | `AppsUseLightTheme = 0` |
| `REG_QWORD` | Número de 64 bits | `LastUsedTimeStop = 0` |
| `REG_EXPAND_SZ` | String com `%VARIABLES%` | |
| `REG_MULTI_SZ` | Lista de strings | |
| `REG_BINARY` | Bytes crus | |

No .NET, `Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)` devolve uma `RegistryKey` (ou `null` se ela não
existir); `GetValue(name)` devolve um `object` cujo tipo em tempo de execução segue o tipo do valor (`string`, `int`
para DWORD, `long` para QWORD); `GetSubKeyNames()` lista os filhos; `CreateSubKey(path, writable: true)` e `SetValue`
escrevem. A `RegistryKey` embrulha um handle do sistema operacional: faça dispose dela (`using`).

### O consent store do microfone

A chave que o Earshot lê para a detecção:

```
HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone
    <PackageFamilyName>\          LastUsedTimeStart (QWORD), LastUsedTimeStop (QWORD), Value ("Allow"/"Deny")
    NonPackaged\
        C:#Program Files#Google#Chrome#Application#chrome.exe\    same values
```

Os apps de desktop são identificados pelo caminho do executável, com `\` trocado por `#` (uma barra invertida não pode
aparecer no nome de uma chave). Os horários são `FILETIME` (ticks de 100 ns desde 01/01/1601 UTC).
`LastUsedTimeStop = 0` com um início diferente de zero significa "usando o microfone agora". Outras capacidades
(`webcam`, `location`...) têm chaves irmãs com o mesmo layout.

```mermaid
flowchart LR
    A["O app abre o microfone"] --> W["O Windows escreve<br/>LastUsedTimeStart = agora<br/>LastUsedTimeStop = 0"]
    W --> I["A barra de tarefas mostra o ícone do microfone"]
    W --> E["RegistryMicUsageSource do Earshot:<br/>start > 0 && stop == 0 → em uso"]
    B["O app o libera"] --> S["LastUsedTimeStop = agora"]
```

### Cuidados

- **O HKCU é por usuário.** O Earshot roda como o usuário, lê e escreve só no HKCU: sem direitos de administrador, e
  nada afeta outros usuários.
- **Não é uma API estável.** Chaves como o consent store são detalhes de implementação do Windows; o Earshot trata o
  registro como uma segunda opinião e captura `SecurityException`, `UnauthorizedAccessException` e `IOException`.
- **Visões do registro.** Programas de 32 bits num Windows de 64 bits são redirecionados em partes de
  HKLM\Software. O Earshot é um processo de 64 bits (win-x64) e lê o HKCU, então isso não o afeta.

## Onde aparece no Earshot

| Classe / arquivo | Chave | Leitura / escrita | Por quê |
|---|---|---|---|
| [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) | `HKCU\...\CapabilityAccessManager\ConsentStore\microphone` | Leitura | Quais apps usam o microfone (segunda fonte de detecção). |
| [`MicUsage`](../03-modules/core-detection.md#micusage-e-imicusagesource) | (só o formato) | — | Usa o formato de chave do consent store (`C:#...#app.exe`, nomes de família de pacote) como a identidade de todo app. |
| `StartupRegistration` ([Platform](../03-modules/core-platform.md)) | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Leitura / escrita | Iniciar com o Windows: valor `Earshot` = `"<path>\earshot.exe" run --background` (outro nome para uma cópia com o seu próprio `EARSHOT_HOME`). |
| `ThemeService` ([App](../03-modules/app-shell-and-services.md)) | `HKCU\...\Themes\Personalize` (`AppsUseLightTheme`), `HKCU\Software\Microsoft\Windows\DWM` (`AccentColor`, `ColorizationColor`) | Leitura | Seguir o modo escuro e a cor de destaque do Windows. |
| Instalador NSIS ([Instalador](../05-operations/03-installer.md)) | `HKCU\...\Uninstall\Earshot`, `HKCU\...\App Paths\earshot.exe` | Escrita | Aparecer em "Aplicativos instalados"; deixar que o `earshot` seja encontrado pela caixa Executar. |

## 🧪 Experimente

Comandos somente de leitura; eles não mudam nada.

```powershell
# What starts with Windows for you (Earshot's entry is "Earshot" if you enabled it)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

# Apps that have used the microphone, with the last stop time as a date
$root = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone'
Get-ChildItem $root -Recurse | ForEach-Object {
    $p = Get-ItemProperty $_.PSPath
    if ($null -ne $p.LastUsedTimeStop) {
        $stop = if ($p.LastUsedTimeStop -eq 0) { 'IN USE NOW' } else { [DateTime]::FromFileTime($p.LastUsedTimeStop) }
        '{0,-60} {1}' -f $_.PSChildName, $stop
    }
}

# Is Windows in dark mode for apps? (0 = dark)
(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize').AppsUseLightTheme
```

## Para ir mais fundo

- 📚 [Registry](https://learn.microsoft.com/windows/win32/sysinfo/registry) e [Registry value types](https://learn.microsoft.com/windows/win32/sysinfo/registry-value-types) (Microsoft Learn)
- 📚 [Classe `Microsoft.Win32.Registry`](https://learn.microsoft.com/dotnet/api/microsoft.win32.registry)
- 📚 [Registry redirector (WOW64)](https://learn.microsoft.com/windows/win32/winprog64/registry-redirector)
- 📚 [Áudio no Windows e WASAPI § 7](../02-fundamentals/02-windows-audio-and-wasapi.md#7-o-repositório-de-consentimento-de-privacidade)

## Autoavaliação

1. Por que o Earshot escreve a sua entrada de iniciar com o Windows no HKCU e não no HKLM?
   <details><summary>Resposta</summary>O HKCU é por usuário e pode ser escrito sem direitos de administrador; o
   Earshot é instalado por usuário e deve iniciar só para esse usuário.</details>
2. Que tipo .NET o `GetValue("LastUsedTimeStop")` devolve para um QWORD, e como o Earshot lida com outros tipos?
   <details><summary>Resposta</summary>Um `long`. O `RegistryMicUsageSource.ToLong` aceita `long` ou `int` e trata
   qualquer outra coisa como desconhecida (fora de uso).</details>
3. Por que o consent store escreve `C:#Program Files#...` em vez de `C:\Program Files\...`?
   <details><summary>Resposta</summary>O nome de uma chave não pode conter barra invertida (ela separa as chaves),
   então as barras invertidas do caminho são trocadas por `#`.</details>
4. O que acontece no Earshot se a chave do consent store não existir numa máquina?
   <details><summary>Resposta</summary>O `OpenSubKey` devolve null e a fonte devolve uma lista vazia; a detecção
   continua funcionando pelas sessões de áudio.</details>
