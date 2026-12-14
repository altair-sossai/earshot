# Instalador

[← CI y release](02-ci-and-release.md) · [Inicio](../README.md) · Siguiente: [Soporte y resolución de problemas →](04-support-and-troubleshooting.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> 📖 **Desde cero:** [Instaladores por usuario](../08-concepts/per-user-installers.md),
> [Registro de Windows](../08-concepts/windows-registry.md) y [Variables de entorno](../08-concepts/environment-variables.md).

Carpeta: [`installer/`](../../../../installer)

```
installer/
├── earshot.nsi   ← el script de NSIS: lo que hacen earshot-setup.exe y uninstall.exe (301 líneas)
├── build.ps1     ← encuentra/instala NSIS, compila earshot.nsi y, en la CI, instala + comprueba + desinstala el resultado
└── path.ps1      ← agrega o quita la carpeta de instalación del PATH del usuario sin alterar nada más
```

| Fuera de la carpeta | Papel |
|---|---|
| `.github/workflows/ci.yml`, `release.yml` | Ejecutan `build.ps1` después del publish ([CI y release](02-ci-and-release.md)) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Reemplaza más tarde `earshot.exe` (y `earshot-app.exe`) **dentro de la carpeta instalada**; el instalador solo pone ahí la primera copia ([Actualizaciones](../03-modules/core-updates.md)) |
| [`StopCommand`](../../../../src/Earshot.Cli/Commands/StopCommand.cs) | `earshot stop`, que usa el instalador para cerrar un Earshot en ejecución |
| [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) | Escribe el valor de inicio con Windows que quita el desinstalador |
| [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs) | Las carpetas de datos que el desinstalador puede borrar |
| [`src/Earshot.Cli/favicon.ico`](../../../../src/Earshot.Cli/favicon.ico) | El icono del instalador |
| README "Get started", "Installing in detail", "Building from source" | El lado del usuario de la misma historia |

---

## Para qué sirve

Earshot son dos ejecutables self-contained ([Compilar y publicar](01-build-and-publish.md)). Un usuario podría
simplemente descargar `earshot-win-x64.exe` y ejecutarlo, y el README todavía ofrece esa opción. Pero la mayoría de la
gente espera un programa de instalación que:

- ponga el programa en una carpeta razonable **sin pedir contraseña de administrador**;
- agregue **accesos directos en el menú Inicio y en el escritorio**, una entrada en *Configuración → Aplicaciones →
  Aplicaciones instaladas*, y haga que `earshot` funcione en cualquier terminal nueva (PATH) y en Win+R;
- **actualice** un Earshot en ejecución sin perder la reunión que se está grabando;
- **desinstale** limpiamente, conservando los datos del usuario salvo que se pida lo contrario, y sin borrar nunca las
  transcripciones.

El instalador se agregó en el commit `c718388` (04/12/2026). Su elección clave es la carpeta:
`%LOCALAPPDATA%\Programs\Earshot`, "the folder existing users already have and that 'earshot update' keeps
updating". Como la carpeta pertenece al usuario, tanto el instalador como el autoactualizador pueden escribir ahí sin
elevación (ver [Instaladores por usuario](../08-concepts/per-user-installers.md)).

> 💡 **Analogía.** El instalador es la empresa de mudanzas: trae los muebles una vez, rotula las habitaciones
> (accesos directos, PATH) y registra la dirección (Aplicaciones instaladas). Después de eso, `earshot update` es la
> persona que cambia una silla por una nueva sin volver a llamar a la mudanza. La analogía deja de funcionar al
> desinstalar: los de la mudanza también vuelven para llevarse todo, y dejan tus diarios (las transcripciones) a
> propósito.

```mermaid
flowchart LR
    subgraph Build["momento del build (CI)"]
        PUB["publish/earshot.exe<br/>publish-app/earshot-app.exe"] --> BPS["build.ps1"]
        BPS -->|"makensis -DVERSION -DEXE -DAPPEXE -DOUTFILE"| NSI["earshot.nsi + path.ps1"]
        NSI --> SETUP["earshot-setup.exe"]
        SETUP -->|"solo en la CI"| TEST["instalación silenciosa → comprobaciones → desinstalación silenciosa → comprobaciones"]
    end
    subgraph User["máquina del usuario"]
        SETUP2["earshot-setup.exe"] --> DIR["%LOCALAPPDATA%\Programs\Earshot<br/>earshot.exe, earshot-app.exe, uninstall.exe"]
        SETUP2 --> REG["HKCU: Uninstall\Earshot, App Paths\earshot.exe, Environment\Path"]
        SETUP2 --> LNK["accesos directos del menú Inicio + escritorio"]
        DIR -.->|"después: earshot update"| DIR
    end
```

---

## NSIS en cinco minutos

[NSIS](https://nsis.sourceforge.io) (Nullsoft Scriptable Install System) es una herramienta gratuita que compila un
script (`.nsi`) en un pequeño programa de instalación para Windows. El compilador es `makensis.exe`. Lo que necesitas
para leer `earshot.nsi`:

| Idea de NSIS | Significado | Ejemplo en `earshot.nsi` |
|---|---|---|
| `!define`, `!ifdef`, `!ifndef`, `!include`, `!insertmacro` | Comandos de **tiempo de compilación** (empiezan con `!`), como el preprocesador de C. Deciden qué entra *dentro* del instalador; no se ejecutan en la máquina del usuario | `!ifdef APPEXE` incluye la aplicación solo cuando el build la pasa |
| `${NAME}` | Una constante de tiempo de compilación, reemplazada al compilar | `${VERSION}` |
| `$INSTDIR`, `$LOCALAPPDATA`, `$SMPROGRAMS`, `$DESKTOP`, `$APPDATA`, `$SYSDIR`, `$PLUGINSDIR` | Variables de **tiempo de ejecución**, evaluadas en la máquina del usuario | `$INSTDIR\earshot.exe` |
| `$0`...`$9`, `Var X` | Registros / variables declaradas de tiempo de ejecución (todas son strings) | `Var WasRunning` |
| `Section` | Un bloque de pasos de instalación. Un nombre que empieza con `-` está oculto (no es una opción del usuario); `un.` lo hace parte del **desinstalador**; `/o` significa "desmarcada por defecto" | `Section "-Install"`, `Section /o "un.$(DataSection)" SecData` |
| `Function` | Una rutina que se puede llamar; `un.onInit` es un callback que el desinstalador ejecuta al arrancar | `Function Launch` |
| `!macro` | Un bloque de código que se pega en tiempo de compilación (con parámetros) | `!macro StopEarshot UN` |
| `File` | Incrusta un archivo en el instalador en tiempo de compilación y lo extrae en tiempo de ejecución | `File "/oname=earshot.exe" "${EXE}"` |
| Plugins (`nsExec::...`) | DLLs llamadas desde el script; `nsExec` ejecuta un programa sin ventana de consola | `nsExec::ExecToStack` |
| La pila (`Push`/`Pop`) | Los plugins devuelven valores en una pila | `Pop $1` |
| `LogicLib` (`${If}`...`${EndIf}`) | Condiciones legibles en lugar de saltos | `${If} ${Silent}` |
| `LangString` / `$(Name)` | Un string por idioma; el instalador elige uno en tiempo de ejecución | `$(WelcomeText)` |
| MUI2 | "Modern User Interface 2": páginas de asistente estándar | `MUI_PAGE_WELCOME` |

📚 [Documentación de NSIS](https://nsis.sourceforge.io/Docs/) ·
[Modern UI 2](https://nsis.sourceforge.io/Docs/Modern%20UI%202/Readme.html) ·
[LogicLib](https://nsis.sourceforge.io/LogicLib)

---

## `earshot.nsi`, línea por línea

### Encabezado y ajustes globales (líneas 1–16)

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

- El encabezado documenta el comando de build y los **switches silenciosos**. `/S` (silencioso) y `/D=` (carpeta de
  instalación) vienen incorporados en todo instalador NSIS; `/D=` tiene que ir al final porque puede contener espacios
  y no va entre comillas. `/DELETEDATA` es propio de Earshot (ver `un.onInit` más abajo).
- `Unicode true`: un instalador Unicode, así funcionan los acentos del portugués y del español y cualquier nombre de carpeta.
  El propio script también tiene que leerse como UTF-8: es el `/INPUTCHARSET UTF8` del comando de compilación.
- `ManifestDPIAware true`: el instalador le dice a Windows que maneja DPI alto, así su texto no se ve borroso.
- **`RequestExecutionLevel user`**: el manifiesto del instalador **no** pide elevación. Windows nunca muestra el
  aviso de UAC (administrador). Esto es lo que lo convierte en un instalador por usuario; también significa que el
  script *no puede* escribir en `Program Files` ni en `HKLM`, y no lo intenta.
- `SetCompressor /SOLID lzma`: comprime todos los archivos incrustados como un único stream LZMA (la mejor relación;
  los archivos son bundles de .NET parecidos).

### Defines de tiempo de compilación (líneas 18–45)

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

- `/DNAME=value` en la línea de comandos de `makensis` define una constante **antes** de que se procese el script;
  `!ifndef` da valores por defecto para un build hecho a mano.
- `SHORTCUT_EXE`: desde el commit `7de571b` ("Ship the app") los accesos directos abren la aplicación WPF cuando el
  build la incluye, y la línea de comandos en caso contrario. Todos los builds reales la incluyen.
- Las cuatro rutas del registro están todas bajo `HKCU` (se usan después con `WriteRegStr HKCU ...`):

| Clave bajo `HKCU\` | Propósito |
|---|---|
| `Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot` | La entrada en *Aplicaciones instaladas* |
| `...\App Paths\earshot.exe` | Permite que Win+R y la búsqueda de Inicio ejecuten `earshot` |
| `...\Run` | Iniciar con Windows (la escribe el propio Earshot y la quita el desinstalador) |
| `Environment` | Las variables de entorno del usuario, incluida `Path` |

- `RUN_KEY` y `ENV_KEY` se pueden sobrescribir "so a test build never touches the real start-with-Windows entry or
  PATH". Fíjate que `build.ps1` **no** las pasa: su prueba sí toca el PATH real del usuario (y lo restaura). Solo las
  usa quien compila a mano con `/DENV_KEY=...`.

### Includes, nombres y recurso de versión (líneas 47–70)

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

| Include | Aporta |
|---|---|
| `MUI2.nsh` | Las páginas del asistente |
| `WinMessages.nsh` | Las constantes `WM_SETTINGCHANGE`, `HWND_BROADCAST` |
| `LogicLib.nsh` | `${If}`, `${AndIf}`, `${IfNot}` |
| `FileFunc.nsh` | `${GetSize}`, `${GetParameters}`, `${GetOptions}` |
| `StrFunc.nsh` | `${StrStr}` (buscar un substring). Las funciones de StrFunc hay que **declararlas** una vez antes de usarlas: `${StrStr}` para el instalador, `${UnStrStr}` para el desinstalador (NSIS mantiene separadas las funciones del instalador y del desinstalador) |
| `Sections.nsh` | `SelectSection` (marcar una sección desde el código) |

- `InstallDir`: la carpeta por defecto. `$LOCALAPPDATA` es `C:\Users\<you>\AppData\Local`.
- `InstallDirRegKey`: si Earshot ya se instaló antes, lee su carpeta de la entrada de desinstalación, así una
  reinstalación sobre una carpeta personalizada con `/D=` va al mismo lugar.
- `Caption`/`BrandingText` ponen la versión en la barra de título (commit `7671a95`).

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

El **recurso de versión** es lo que muestra el Explorador en *Propiedades → Detalles*. Su parte binaria
(`VIProductVersion`) tiene que ser de cuatro números (`a.b.c.d`). `!searchparse` corta `${VERSION}` en el primer `-`;
antes se le agrega un `-` para que un `0.1.36` simple (sin `-`) también coincida. Así, `0.1.36` → `0.1.36.0`, y
`0.2.0-rc.1` → `0.2.0.0`. Los campos de texto conservan la versión completa. `ProductName` = `Earshot` es lo que
comprueba la restricción `product-name` de SignPath cuando se firma el instalador ([CI y release](02-ci-and-release.md)).

### Páginas e idiomas (líneas 72–127)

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

- **Instalación:** Bienvenida → progreso (InstFiles) → Finalizar. Sin página de licencia, sin página de carpeta, sin
  componentes (commit `7671a95`: "no folder or license page (Next, Next, Finish; /D= still picks another folder)").
- La página Finalizar tiene dos casillas: **Abrir Earshot** (`MUI_FINISHPAGE_RUN`, marcada por defecto, llama a
  `Launch`) y **Leer el manual de uso** (`SHOWREADME`, desmarcada, llama a `OpenManual`). Los defines `MUI_*` colocados
  antes de la macro de una página configuran esa página.
- **Desinstalación:** Confirmar → **Componentes** (la única casilla opcional, "Borrar también la configuración, los
  modelos, las voces y las grabaciones") → progreso → Finalizar.
- Tres idiomas: inglés, portugués de Brasil y español. Cada línea `LangString` da un texto por idioma; `$(WelcomeText)`
  elige el correcto en tiempo de ejecución. El texto de bienvenida promete que "una reunión que se esté grabando se guarda
  y se transcribe después"; el final dice que "tres pasos rápidos lo preparan todo y se descarga el reconocimiento de voz
  (cerca de 1 GB, solo una vez)". Es corto a propósito: la página corta lo que no cabe encima de sus dos casillas. El
  enlace al manual apunta al manual en ese idioma.

### La macro `StopEarshot` (líneas 129–143)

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

Línea por línea:

1. `$0 = 0` (supone "no estaba en ejecución").
2. Solo si ya hay un Earshot instalado en esta carpeta.
3. Ejecuta, oculto, **`earshot.exe stop`** de la copia *instalada*. `ExecToStack` apila el código de salida y luego
   la salida capturada. `Pop $1` = código de salida, `Pop $2` = texto de salida.
4. `${${UN}StrStr}`: el parámetro `UN` de la macro es `""` para el instalador y `"Un"` para el desinstalador, así que
   esto se expande a `${StrStr}` o `${UnStrStr}`. Busca `stopped` en la salida.
5. Si lo encuentra, `$0 = 1`.

¿Por qué pedirle a Earshot que se detenga en lugar de matarlo? `earshot stop`
([StopCommand](../../../../src/Earshot.Cli/Commands/StopCommand.cs)) avisa al grabador en segundo plano, que
**termina la grabación actual** (se transcribe en el siguiente arranque) y sale:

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

Así que la macro devuelve `1` solo para "Earshot stopped.". "Earshot is not running." y "still finishing" dan `0`. La
comprobación depende del texto en inglés del CLI (los mensajes del CLI no se traducen, así que hoy se cumple).

### La macro `UserPath` (líneas 145–153)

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

- **¿Por qué PowerShell y no NSIS?** El build por defecto de NSIS limita los strings a 1024 caracteres. El PATH de un
  usuario suele ser más largo; leerlo en una variable de NSIS y volver a escribirlo lo **cortaría**, destruyendo las
  entradas de otros programas (commit `3000d3a`).
- `InitPluginsDir` crea `$PLUGINSDIR`, una carpeta temporal que NSIS borra al salir; `File` extrae ahí el `path.ps1`
  incrustado.
- `powershell.exe` por su ruta completa (`$SYSDIR\WindowsPowerShell\v1.0\`): Windows PowerShell 5.1, presente en todo
  Windows 10/11. `-NoProfile` (no ejecutar los scripts de perfil del usuario), `-NonInteractive`, `-ExecutionPolicy
  Bypass` (ejecutar este script aunque la política prohíba los scripts; solo se aplica a este proceso).
- `Pop $0` descarta el código de salida: un fallo con el PATH no hace fallar la instalación.
- **`WM_SETTINGCHANGE` con `"Environment"`** se envía a todas las ventanas de nivel superior. El Explorador lo escucha
  y recarga el entorno, así las terminales que se abren **después** desde el Explorador o el menú Inicio ven el PATH
  nuevo. `/TIMEOUT=5000`: no esperar más de 5 s a una ventana colgada. Las terminales ya abiertas conservan su PATH
  anterior.

### La sección `-Install` (líneas 155–205)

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

1. `SetOutPath` crea `$INSTDIR` (si hace falta) y lo convierte en el destino de `File`.
2. Detiene el Earshot instalado y recuerda si estaba en ejecución.
3. **El truco del renombrado.** Windows no permite sobrescribir ni borrar un `.exe` en ejecución, pero **sí** permite
   renombrarlo. Entonces: borrar un `.old` que haya quedado, renombrar el exe actual a `.old` y escribir el nuevo. Si
   Earshot todavía estaba terminando (o la ventana de la aplicación está abierta), el proceso viejo sigue
   ejecutándose desde `.old`; la nueva versión se ejecuta en el siguiente arranque, y Earshot borra los archivos
   `.old` al arrancar, como después de `earshot update` (el commit `884aa44` agregó esa limpieza). Es el mismo truco
   que usa `UpdateService.Swap`.
4. `WriteUninstaller` genera `uninstall.exe` (las secciones `un.` de este mismo script).
5. Agrega la carpeta al PATH.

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

- `$SMPROGRAMS` es la carpeta de programas del menú Inicio **del usuario**
  (`%APPDATA%\Microsoft\Windows\Start Menu\Programs`), porque el instalador no está elevado. Tres entradas: *Earshot*
  (la aplicación), el manual de uso y *Desinstalar Earshot*.
  `CreateShortcut <lnk> <target> <args> <icon file> <icon index>`.
  Las entradas viejas se borran antes: sus nombres están en el idioma del instalador, así que una actualización en otro
  idioma dejaría las dos.
- El manual de uso es un **acceso directo de Internet**: un archivo `.url` es un archivo INI con una sección
  `[InternetShortcut]` y una clave `URL=`, que `WriteINIStr` escribe directamente.
- Un acceso directo a la aplicación en el escritorio.
- **App Paths:** el valor por defecto es la ruta completa del exe, `Path` es la carpeta. Así es como Win+R `earshot`
  y la búsqueda de Inicio lo encuentran, incluso sin PATH. Apunta a `earshot.exe` (el CLI): Win+R inicia la
  configuración de la primera ejecución o el panel.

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

La **entrada de desinstalación** es una clave del registro cuyos valores lee *Aplicaciones instaladas*:

| Valor | Se muestra como / se usa para |
|---|---|
| `DisplayName`, `DisplayVersion`, `Publisher`, `DisplayIcon` | La fila en la lista |
| `InstallLocation` | Dónde está (también la vuelve a leer `InstallDirRegKey`) |
| `URLInfoAbout` | "Vínculo de soporte" |
| `UninstallString` | Lo que ejecuta *Desinstalar*. Entre comillas, porque la ruta puede contener espacios |
| `QuietUninstallString` | Lo que ejecutan las herramientas para una desinstalación silenciosa |
| `NoModify`, `NoRepair` = 1 | Ocultan los botones "Modificar"/"Reparar" (no hay nada que modificar) |
| `EstimatedSize` | Tamaño en **KB** como DWORD. `${GetSize}` con `/S=0K` devuelve en `$0` el tamaño de la carpeta en KB; `IntFmt` lo convierte en un string hexadecimal que `WriteRegDWORD` acepta |

La prueba de `build.ps1` del instalador vuelve a leer después `DisplayVersion` para comprobarla.

```nsis
  ; A silent update puts back the Earshot it closed (the finish page offers it otherwise).
  ${If} ${Silent}
  ${AndIf} $WasRunning == 1
    Exec '"$INSTDIR\earshot.exe" run --background'
  ${EndIf}
SectionEnd
```

En una instalación **silenciosa** (sin página Finalizar) que cerró un Earshot en ejecución, vuelve a iniciarlo en
segundo plano (icono junto al reloj). En una instalación interactiva, lo hace la casilla "Open Earshot" de la página
Finalizar.

### `Launch` y `OpenManual` (líneas 207–227)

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

- Con la aplicación (todos los builds reales): abre la aplicación; ella ejecuta su propia bienvenida de primera
  ejecución o muestra su ventana.
- Sin la aplicación: busca dónde estaría la configuración (`EARSHOT_HOME` o `%APPDATA%\Earshot`, la misma regla que
  [`EarshotPaths`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)). Configurado antes →
  `run --background`; nunca configurado → `earshot.exe` sin argumentos, que inicia la configuración de la primera
  ejecución en una consola.
- `!ifdef APPEXE ... Return !endif`: cuando la aplicación está incluida, el código después de `Return` igual se
  compila, pero nunca se alcanza.
- `ExecShell "open" <url>` abre el navegador predeterminado.

### La sección `-un.Program` (líneas 229–266)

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

1. Detiene Earshot (la versión de la macro para el desinstalador).
2. Quita la entrada del PATH **primero**, mientras la carpeta todavía existe: `path.ps1` convierte las rutas a su
   forma larga con `GetLongPathName`, que solo funciona con rutas existentes (commit `50b685d`: la prueba de
   desinstalación de la CI fallaba porque la ruta temporal del runner estaba escrita como `C:\Users\RUNNER~1\...`).
3. **Iniciar con Windows:** lee el valor `Earshot` de la clave Run y lo borra **solo si contiene la ruta del exe de
   esta instalación**. Una copia portable en otro lugar que se registró con el mismo nombre se deja en paz.
   ([`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) escribe
   `"<exe>" run --background` en el valor `Earshot`, o `Earshot.<hash>` para una copia con su propio
   `EARSHOT_HOME`.)

```nsis
  ; The app window of this installation, if open (closing it never stops a recording).
  nsExec::Exec `"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "Get-Process earshot-app -ErrorAction SilentlyContinue | Where-Object { $$_.Path -like '$INSTDIR\earshot-app.exe*' } | Stop-Process -Force"`
  Pop $0
```

Cierra la ventana de la aplicación de **esta** instalación: lista los procesos `earshot-app`, conserva aquellos cuya
ruta del exe empieza con esta carpeta y los mata. `$$_` es el escape de NSIS para un `$_` literal (el "elemento
actual" de PowerShell). Las comillas invertidas delimitan el string de NSIS porque contiene tanto `"` como `'`. Matar
la ventana es seguro: el grabador es un proceso aparte (`earshot.exe`), ya detenido más arriba.

```nsis
  ; Claude and Codex no longer look for the meetings here (only the entries that point to this installation).
  nsExec::Exec '"$INSTDIR\earshot.exe" connect all --remove'
  Pop $0
  ; Nor do the agents keep Earshot's skill (one the user changed stays).
  nsExec::Exec '"$INSTDIR\earshot.exe" skill remove'
  Pop $0
```

Deshace [`earshot connect`](../03-modules/agent-skill.md#conectar-claude-y-codex-earshot-connect), mientras `earshot.exe`
todavía existe: la entrada de Earshot sale de la configuración de Claude y de Codex, y todo lo demás se queda.
Después, [`earshot skill remove`](../03-modules/agent-skill.md#quitar-la-skill-earshot-skill-remove) quita la skill
`analyze-meeting` de sus carpetas, salvo que el usuario la haya cambiado. Los dos resultados se ignoran: un fallo aquí no
detiene la desinstalación.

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

- Borra todos los archivos que Earshot pueda haber dejado: los exes, `.old`, `.old2`... (el `Swap` del actualizador
  usa `.oldN` cuando `.old` está bloqueado; commit `46248a5`), el `.new` a medio descargar de la aplicación y el
  desinstalador.
- `RMDir` **sin** `/r`: quita la carpeta solo si ahora está vacía. Si un usuario puso ahí sus propios archivos, se
  quedan. (Borrar una carpeta de forma recursiva desde un desinstalador es una forma clásica de arrasar con los datos
  de un usuario cuando la carpeta de instalación se eligió mal.)
- Los accesos directos, App Paths y la entrada de desinstalación van al final.

### La sección `SecData`: borrado opcional de datos (líneas 268–287)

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

- `/o` = desmarcada por defecto. Su etiqueta es el string `DataSection` ("Also delete settings, models, voices and
  recordings"); `SecData` es el id de la sección, que se usa más abajo.
- Refleja la estructura de carpetas de Earshot ([Configuración](../03-modules/core-configuration.md)):
  - con `EARSHOT_HOME` definida, todo vive bajo esa única carpeta;
  - si no, los datos **locales** (`models`, `recordings`, `logs`, `updates` y archivos JSON como `status.json`,
    `voices.json`, `app.json`) están en `%LOCALAPPDATA%\Earshot`, y los ajustes **itinerantes** (`config.json`) en
    `%APPDATA%\Earshot`.
- `RMDir /r` solo sobre las subcarpetas con nombre propio de Earshot; `*.json` solo en el nivel superior; las
  carpetas padre solo si están vacías.
- **Las transcripciones nunca se borran** ("they may be anywhere": el usuario eligió la carpeta; por defecto
  `Documents\Earshot\Transcripts`). Los modelos o grabaciones movidos a una carpeta personalizada desde los ajustes
  tampoco se borran (README: "logs and recordings kept in the default place").

### `un.onInit` y la descripción (líneas 289–301)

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

Cuando el desinstalador arranca, lee su línea de comandos; si `/DELETEDATA` está presente (`GetOptions` activa el
indicador de error cuando no lo está), marca `SecData`. Así es como una desinstalación **silenciosa** también puede
borrar datos, ya que no tiene página de Componentes. Las tres últimas líneas asocian el texto `DataDescription` a la
casilla (se muestra al pasar el mouse por encima).

```mermaid
sequenceDiagram
    participant U as uninstall.exe
    participant E as earshot.exe (instalado)
    participant P as path.ps1
    participant R as registro HKCU
    U->>U: un.onInit: ¿/DELETEDATA? marca SecData
    U->>E: earshot stop (termina la grabación)
    U->>P: quita "$INSTDIR" de Environment\Path
    U->>R: borra Run\Earshot solo si apunta aquí
    U->>U: mata earshot-app.exe de esta carpeta
    U->>U: borra exes, .old*, .new, uninstall.exe y RMDir (si está vacía)
    U->>R: borra las claves App Paths y Uninstall
    opt SecData marcada
        U->>U: borra models, recordings, logs, updates, *.json (nunca las transcripciones)
    end
```

---

## `path.ps1`, línea por línea

```powershell
param(
    [Parameter(Mandatory)] [ValidateSet('add', 'remove')] [string] $Action,
    [Parameter(Mandatory)] [string] $Dir,
    [string] $Key = 'Environment'
)

$ErrorActionPreference = 'Stop'
```

Tres argumentos: qué hacer, qué carpeta y la clave bajo `HKCU` (normalmente `Environment`; se le pasa el define
`ENV_KEY` de NSIS). `Stop` hace que cualquier error haga fallar el script.

```powershell
Add-Type -Namespace Earshot -Name Native -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
public static extern uint GetLongPathName(string shortPath, System.Text.StringBuilder longPath, uint size);
'@
```

`Add-Type` compila al vuelo una pequeña clase C#, con una declaración [P/Invoke](../08-concepts/p-invoke.md) de la
función Win32 `GetLongPathName`, que convierte `C:\Users\RUNNER~1` (un "nombre corto" 8.3) en
`C:\Users\runneradmin`.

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

**Forma canónica**, que se usa solo para *comparar*: expande las `%VARIABLES%`, quita los espacios y una `\` final,
la hace absoluta (`GetFullPath`; un texto inválido se compara tal cual), convierte los nombres cortos en largos (32768
es la longitud máxima de una ruta en Windows) y vuelve a quitar la `\`. Dos formas de escribir la misma carpeta dan el
mismo texto.

```powershell
$target = Get-Canonical $Dir
$env = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key, $true)
try {
    $current = [string]$env.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    $kind = if ($env.GetValueNames() -contains 'Path') { $env.GetValueKind('Path') } else { [Microsoft.Win32.RegistryValueKind]::ExpandString }
```

- Abre (o crea) `HKCU\Environment` para escritura. (La variable se llama `$env`, lo cual es válido pero fácil de
  confundir con la unidad `$env:` de PowerShell; aquí es una variable común.)
- **`DoNotExpandEnvironmentNames`**: lee el texto crudo, con `%USERPROFILE%` etc. todavía sin expandir. Una lectura
  normal los expandiría, y volver a escribir eso congelaría en el PATH los valores de hoy.
- **Conserva el tipo del valor.** El `Path` de un usuario normalmente es `REG_EXPAND_SZ` (un string cuyas `%VARS%`
  expande Windows al construir el entorno). Volver a escribirlo como `REG_SZ` detendría esa expansión. Cuando todavía
  no existe ningún `Path`, lo crea como `ExpandString`.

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

- `$isTarget` es un script block (una pequeña lambda): "esta entrada no vacía es nuestra carpeta", comparada sin
  distinguir mayúsculas de minúsculas (`-ieq`) en forma canónica.
- **add:** si la carpeta ya está, escrita de cualquier forma, no hace nada (reinstalar no agrega duplicados). Si no,
  la agrega al final, respetando el estilo existente:

| PATH antes | Después de `add C:\E` |
|---|---|
| *(vacío)* | `C:\E` |
| `C:\A;C:\B` | `C:\A;C:\B;C:\E` |
| `C:\A;C:\B;` | `C:\A;C:\B;C:\E;` |

  *(Nombres de carpetas ilustrativos.)*
- **remove:** conserva todas las entradas que no son nuestras (incluidas las vacías, así `;;` y un `;` final
  sobreviven). Si no se quitó nada, no hace nada. Aplicar `remove` al "después" de cada fila devuelve exactamente el
  "antes"; esto es lo que corrigió el commit `4a76c80` ("path.ps1 dropped empty entries and a trailing ';'... CI's
  check failed on that").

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

Un resultado vacío borra el valor (un valor `Path` vacío no tiene sentido). Si no, lo escribe con el tipo original. La
clave del registro siempre se cierra.

---

## `build.ps1`, línea por línea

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

**Encontrar NSIS:** en el PATH; si no, en las carpetas de instalación por defecto; si no, lo instala con
**Chocolatey** (`choco`, un gestor de paquetes de Windows presente en los runners Windows de GitHub).
`${env:ProgramFiles(x86)}` necesita llaves por los paréntesis del nombre de la variable.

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

- **Rutas absolutas.** `makensis` resuelve las rutas relativas respecto de la carpeta del archivo `.nsi`
  (`installer\`), no de la carpeta actual de quien lo llama, así que primero se convierten todas las rutas en
  absolutas. La carpeta de salida se crea si hace falta.
- **`-INPUTCHARSET UTF8`.** `earshot.nsi` no tiene BOM; sin esto, `makensis` lo lee como ANSI y los textos en portugués
  y español salen con los acentos rotos (commit `e4b361f`).
- `@defines` es **splatting**: cada elemento del array se convierte en un argumento.
- `-V2`: nivel de detalle 2 (solo advertencias y errores).
- Un código de salida distinto de cero de `makensis` lanza una excepción; los programas nativos no activan
  `$ErrorActionPreference`.

### El modo `-Test` que usa la CI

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

- Ejecuta la prueba solo con `-Test` o en la CI (los runners de GitHub definen `CI=true`).
- **Protección:** si Earshot ya está instalado con el instalador en esta máquina, se la salta. La instalación de
  prueba sobrescribiría la entrada de desinstalación y el acceso directo del menú Inicio reales, y la desinstalación de
  prueba los borraría.

```powershell
function Get-UserPath { [string][Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') }
$pathBefore = Get-UserPath
$dir = Join-Path ([IO.Path]::GetTempPath()) "earshot-setup-test-$([guid]::NewGuid().ToString('N'))"
$env:EARSHOT_HOME = "$dir-home"
$install = Start-Process $outPath -ArgumentList '/S', "/D=$dir" -Wait -PassThru
if ($install.ExitCode -ne 0) { throw "Silent install failed ($($install.ExitCode))" }
```

1. Guarda el PATH crudo del usuario.
2. Una carpeta temporal única como carpeta de instalación.
3. **`EARSHOT_HOME` para este proceso y sus hijos.** Así, el `earshot stop` del instalador y el
   `earshot --version` de la prueba se dirigen a una "instancia" separada de Earshot: los nombres de su lock y de sus
   eventos reciben un sufijo derivado de esa carpeta
   ([`EarshotPaths.InstanceName`](../../../../src/Earshot.Core/Configuration/EarshotPaths.cs)), de modo que un
   Earshot real en ejecución en la misma máquina nunca se detiene. (La instalación silenciosa nunca llama a `Launch`.)
4. `Start-Process ... -Wait -PassThru`: ejecuta el instalador en silencio hacia `$dir`, espera y obtiene su código de
   salida.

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

Comprobaciones después de instalar: el exe instalado se ejecuta e informa la versión; la entrada de desinstalación
tiene el mismo `DisplayVersion`; el PATH contiene la carpeta; la aplicación se instaló y el acceso directo del menú
Inicio la abre. `WScript.Shell.CreateShortcut` sobre un `.lnk` existente lo **lee** (es un objeto
[COM](../08-concepts/com-interop.md); no se guarda nada sin `.Save()`).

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

- **Por qué `_?=`.** Un desinstalador NSIS normalmente se copia a sí mismo a `%TEMP%`, inicia la copia y sale de
  inmediato (un exe en ejecución no puede borrarse a sí mismo). Entonces `-Wait` no esperaría nada. `_?=<carpeta>` le
  dice que se ejecute en su lugar con `$INSTDIR` = esa carpeta, así `-Wait` espera el trabajo real (commit `50b685d`:
  "to wait until it has finished instead of polling for the files").
- Después de desinstalar: no quedan exes, ni la clave de desinstalación, y el **PATH es idéntico byte a byte** al de
  antes (`-cne` distingue mayúsculas de minúsculas). Si no coinciden, se imprimen ambos valores (commit `4a76c80`).
- Limpia las dos carpetas temporales.

---

## 🧪 Pruébalo (sin instalar nada)

Mira lo que escribió un Earshot instalado, solo leyendo:

```powershell
# The uninstall entry (nothing printed if Earshot was not installed with the installer)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot' -ErrorAction SilentlyContinue |
  Select-Object DisplayName, DisplayVersion, InstallLocation, EstimatedSize, QuietUninstallString

# App Paths and the raw user PATH (unexpanded)
Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe' -ErrorAction SilentlyContinue
[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') -split ';'
```

> ⚠️ **Cuidado.** No ejecutes `build.ps1 -Test` en una máquina donde Earshot está instalado y en uso: el script se
> salta la prueba cuando ve la entrada de desinstalación, pero una copia portable no se detecta, y la prueba cambia
> por un momento tu PATH y tu menú Inicio reales.

---

## ¿Y si...?

| Situación | Qué pasa |
|---|---|
| Earshot está grabando cuando se ejecuta el instalador | `earshot stop` termina la grabación (se transcribe en el siguiente arranque); el instalador continúa |
| Earshot tarda más de 15 s en detenerse | `stop` dice "still finishing" (exit 1): `WasRunning` queda en 0. El exe se renombra a `.old` de todos modos; el proceso viejo termina; entonces una actualización **silenciosa** no vuelve a iniciar Earshot |
| La ventana de la aplicación está abierta durante una instalación | Su exe se renombra a `.old`; según el comentario del script, la ventana "keeps running the old version and reopens itself as the new one" |
| Instalado con `/D=D:\Tools\Earshot` | Las siguientes instalaciones también van ahí (`InstallDirRegKey`); `earshot update` actualiza esa carpeta |
| El PATH del usuario tiene 3000 caracteres | Sin problema: `path.ps1` maneja cualquier longitud (NSIS cortaría en 1024) |
| El PATH contiene `%USERPROFILE%\bin` | Se conserva sin expandir, y el valor sigue siendo `REG_EXPAND_SZ` |
| La ruta de la carpeta de instalación contiene un `'` (por ejemplo, un nombre de usuario con apóstrofo) | El string `-like '...'` de PowerShell del desinstalador se rompe, así que una ventana de la aplicación abierta no se cierra (y su exe no se puede borrar). Registrado en los hallazgos |
| El usuario marca "Borrar también..." con `EARSHOT_HOME` definida en su entorno | Se borran los datos bajo esa carpeta en lugar de las carpetas por defecto |
| Claude o Codex está conectado a otra copia de Earshot | Su entrada se queda: el desinstalador solo quita la que apunta a esta instalación |
| Iniciar con Windows lo activó una copia con su propio `EARSHOT_HOME` | El valor de esa copia se llama `Earshot.<hash>`; el desinstalador solo mira `Earshot` |
| SmartScreen avisa "Windows protected your PC" ("Windows protegió su PC") | El instalador todavía no está firmado ([Firma de código](../08-concepts/code-signing.md)); el README indica a los usuarios que hagan clic en *More info → Run anyway* (*Más información → Ejecutar de todas formas*) |

---

## Autoevaluación

1. ¿Por qué el instalador nunca muestra un aviso de UAC, y qué le impide hacer eso?
   <details><summary>Respuesta</summary><code>RequestExecutionLevel user</code> no pide elevación. Sin ella, el instalador solo puede escribir en las carpetas propias del usuario y en <code>HKCU</code>, así que instala bajo <code>%LOCALAPPDATA%\Programs</code> y registra todo por usuario.</details>
2. ¿Por qué el PATH se edita con un script de PowerShell en lugar de comandos de NSIS?
   <details><summary>Respuesta</summary>Los strings de NSIS están limitados a 1024 caracteres, lo que cortaría un PATH largo. <code>path.ps1</code> además conserva las <code>%VARIABLES%</code> sin expandir y el tipo del valor del registro.</details>
3. ¿Cómo puede el instalador reemplazar `earshot.exe` mientras se está ejecutando?
   <details><summary>Respuesta</summary>Windows permite renombrar un exe en ejecución. El instalador lo renombra a <code>.old</code> y escribe el archivo nuevo; el proceso viejo sigue ejecutándose, y Earshot borra <code>.old</code> en su siguiente arranque.</details>
4. ¿Por qué la entrada del PATH se quita antes que los archivos, y por qué comparar rutas "canónicas"?
   <details><summary>Respuesta</summary><code>GetLongPathName</code> solo funciona con rutas existentes, y la misma carpeta puede escribirse en forma corta (8.3), larga, con <code>%VAR%</code> o con barra invertida final. La CI fallaba cuando la ruta temporal del runner estaba en forma corta.</details>
5. ¿Qué hace `_?=` en `build.ps1`, y cuál es el efecto secundario?
   <details><summary>Respuesta</summary>Ejecuta el desinstalador en su lugar en vez de desde una copia en <code>%TEMP%</code>, así <code>Start-Process -Wait</code> espera la desinstalación real. No puede borrarse a sí mismo, así que <code>uninstall.exe</code> queda en la carpeta de la prueba.</details>
6. ¿Por qué `build.ps1` define `EARSHOT_HOME` antes de instalar?
   <details><summary>Respuesta</summary>El instalador y la prueba ejecutan <code>earshot stop</code> y <code>earshot --version</code>. Con un home distinto, los nombres de los objetos del kernel reciben un sufijo, así la prueba nunca detiene ni habla con un Earshot real en la misma máquina.</details>
7. ¿Qué datos del usuario no borra nunca el desinstalador, ni siquiera con `/DELETEDATA`?
   <details><summary>Respuesta</summary>Las transcripciones (estén donde estén), y los modelos o grabaciones movidos fuera de las carpetas por defecto de Earshot.</details>
8. ¿Cuándo quita el desinstalador la entrada de inicio con Windows?
   <details><summary>Respuesta</summary>Solo cuando el valor <code>Earshot</code> de la clave Run contiene la ruta del <code>earshot.exe</code> de esta instalación.</details>

📚 Para profundizar:
[Manual de usuario de NSIS](https://nsis.sourceforge.io/Docs/) ·
[Instalaciones silenciosas y `/D=`, `_?=`](https://nsis.sourceforge.io/Docs/Chapter3.html#installerusage) ·
[Clave de registro de desinstalación](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key) ·
[App Paths](https://learn.microsoft.com/windows/win32/shell/app-registration) ·
[`WM_SETTINGCHANGE`](https://learn.microsoft.com/windows/win32/winmsg/wm-settingchange) ·
[`GetLongPathNameW`](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-getlongpathnamew)
