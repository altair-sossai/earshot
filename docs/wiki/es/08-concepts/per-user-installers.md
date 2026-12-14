# Instaladores por usuario

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** un instalador por usuario coloca un programa solo en las carpetas y el registro propios del
> usuario actual (`%LOCALAPPDATA%`, `HKCU`), de modo que no necesita derechos de administrador y el programa puede
> después actualizarse a sí mismo sin pedirlos tampoco.

## El problema que resuelve

La instalación clásica de Windows va a `C:\Program Files` y escribe en `HKEY_LOCAL_MACHINE` (`HKLM`). Ambos están
protegidos: escribir allí requiere **elevación** (el aviso del UAC, "¿Quieres permitir que esta aplicación haga
cambios en el dispositivo?"), y en los PC de empresa la mayoría de los usuarios no pueden responder que sí. Peor aún
para una app como Earshot, **cada actualización** volvería a necesitar elevación, porque los archivos viven en una
carpeta protegida.

Una instalación por usuario evita ambos problemas:

| | Por máquina | Por usuario (Earshot) |
|---|---|---|
| Archivos del programa | `C:\Program Files\App` | `%LOCALAPPDATA%\Programs\App` |
| Registro | `HKLM\Software\...` | `HKCU\Software\...` |
| Requiere administrador para instalar | Sí | **No** |
| Requiere administrador para actualizarse sola | Sí (o un servicio) | **No** |
| Disponible para | Todos los usuarios del PC | Solo el usuario que lo instaló |
| Menú Inicio | El menú Inicio de todos los usuarios | El menú Inicio del usuario |

Muchas apps modernas (el instalador de usuario de VS Code, Teams, Slack, Discord) se instalan así por los mismos
motivos. `%LOCALAPPDATA%\Programs` es la carpeta que el propio Windows sugiere para los programas por usuario
(`FOLDERID_UserProgramFiles`).

## Analogía

> 💡 **Analogía.** Una instalación por máquina es abrir una tienda en la calle principal del pueblo: necesitas el
> permiso del ayuntamiento (administrador), y cada reforma necesita otro. Una instalación por usuario es montar un
> taller en tu propio garaje: sin permiso, reformas cuando quieras, pero solo tu familia puede usarlo. La analogía
> se detiene en la seguridad: el garaje no es más peligroso para el pueblo, pero cualquier otra cosa que viva en tu
> casa (otros programas que se ejecutan como tú) también puede entrar en él.

## Cómo funciona

### Las piezas de una instalación, por usuario

Una "instalación" de Windows no es una sola cosa; es un conjunto de convenciones en las que confían Windows y el
usuario. En una instalación por usuario cada pieza tiene una versión en `HKCU` o en una carpeta del usuario:

```mermaid
flowchart TB
    S["earshot-setup.exe<br/>RequestExecutionLevel user<br/>(sin aviso del UAC)"]
    S --> F["Archivos<br/>%LOCALAPPDATA%\Programs\Earshot\earshot.exe ..."]
    S --> U["Entrada en aplicaciones instaladas<br/>HKCU\...\Uninstall\Earshot"]
    S --> AP["Win+R / búsqueda de Inicio<br/>HKCU\...\App Paths\earshot.exe"]
    S --> P["Terminales<br/>HKCU\Environment\Path += carpeta"]
    S --> SC["Accesos directos<br/>%APPDATA%\Microsoft\Windows\Start Menu\Programs\Earshot<br/>Escritorio"]
    E["el propio earshot.exe"] --> R["Iniciar con Windows<br/>HKCU\...\Run\Earshot"]
```

| Pieza | Clave / carpeta | Quién la lee |
|---|---|---|
| Archivos del programa | `%LOCALAPPDATA%\Programs\Earshot` | El usuario; el actualizador reemplaza aquí los archivos |
| Entrada de desinstalación | `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Earshot` | *Configuración → Aplicaciones → Aplicaciones instaladas* (combina las entradas de HKLM y HKCU) |
| App Paths | `HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths\earshot.exe` | Win+R, `start earshot`, la búsqueda de Inicio |
| PATH del usuario | `HKCU\Environment`, valor `Path` | Los procesos nuevos: Windows construye su PATH como PATH de la máquina + PATH del usuario |
| Menú Inicio | `%APPDATA%\Microsoft\Windows\Start Menu\Programs` | El menú Inicio (combinado con la carpeta de todos los usuarios) |
| Iniciar con Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | El Explorador al iniciar sesión |

### El manifiesto decide la elevación

Si Windows muestra o no el aviso del UAC lo decide el **manifiesto** del ejecutable (`requestedExecutionLevel`).
NSIS lo escribe a partir de `RequestExecutionLevel`:

```nsis
RequestExecutionLevel user
```

`user` = "ejecutar con los derechos normales del usuario" (la alternativa `admin` pide elevación). Ten en cuenta que
Windows también *adivina* que los programas con nombres como `setup.exe` son instaladores y los eleva; un manifiesto
explícito desactiva esa suposición.

### El entorno y `WM_SETTINGCHANGE`

El PATH del usuario vive en el registro, pero un proceso en marcha tiene su **propia copia** del entorno, hecha
cuando arrancó. Editar el registro no cambia nada para los programas en marcha. Para que los programas **nuevos** lo
vean, el Explorador (que arranca la mayoría de ellos) debe recargarlo; la convención es difundir:

```nsis
SendMessage ${HWND_BROADCAST} ${WM_SETTINGCHANGE} 0 "STR:Environment" /TIMEOUT=5000
```

Las terminales ya abiertas conservan su PATH antiguo; por eso la documentación habla de "cualquier terminal
**nueva**". Consulta [Variables de entorno](environment-variables.md).

### Reemplazar un programa en marcha

Un programa por usuario puede actualizarse a sí mismo porque es dueño de su carpeta. Windows no permite borrar ni
sobrescribir un `.exe` que se está ejecutando, pero **sí** permite renombrarlo. Así que tanto el instalador de
Earshot como su actualizador hacen:

```mermaid
sequenceDiagram
    participant I as Instalador / actualizador
    participant FS as Carpeta del programa
    participant P as earshot.exe en marcha
    I->>FS: renombra earshot.exe → earshot.exe.old (permitido en ejecución)
    I->>FS: escribe el nuevo earshot.exe
    Note over P: sigue ejecutándose desde earshot.exe.old
    P->>P: termina (o se reinicia)
    P->>FS: el siguiente arranque borra earshot.exe.old
```

### Desinstalar limpiamente

Un desinstalador debe deshacer exactamente lo que hizo el instalador, y nada más:

- borrar solo sus propios archivos, y quitar la carpeta solo si está vacía;
- quitar su entrada del PATH **sin** tocar las demás entradas (el `path.ps1` de Earshot conserva el resto del valor
  byte a byte, incluidas las `%VARIABLES%` y el tipo del valor);
- quitar el inicio con Windows solo si apunta a esta instalación;
- deshacer lo que se escribió en otros programas: la entrada de Earshot sale de la configuración de Claude y de Codex, otra
  vez solo si apunta a esta instalación;
- conservar los datos del usuario salvo que se pida lo contrario, y **nunca** borrar documentos que haya creado el
  usuario (el de Earshot nunca borra transcripciones).

### Límites de las instalaciones por usuario

| Límite | Consecuencia |
|---|---|
| Solo para un usuario | Otro usuario del PC debe instalarlo de nuevo |
| Sin `HKLM`, sin servicios, sin drivers | Earshot no necesita nada de eso: se ejecuta como un proceso de usuario normal con un icono junto al reloj |
| Los programas del usuario pueden escribir en la carpeta | Cualquier programa que se ejecute como el usuario puede modificar los archivos instalados (la misma frontera de confianza; consulta el [modelo de amenazas](../06-security-and-privacy/01-threat-model.md)) |
| Algunas políticas de empresa bloquean la ejecución de programas desde `%LOCALAPPDATA%` | Fuera del control del programa |

## Dónde aparece en Earshot

| Lugar | Qué hace |
|---|---|
| [`installer/earshot.nsi`](../../../../installer/earshot.nsi) | `RequestExecutionLevel user`; `InstallDir "$LOCALAPPDATA\Programs\Earshot"`; todas las escrituras en el registro van a `HKCU`; el truco del renombrado; el desinstalador |
| [`installer/path.ps1`](../../../../installer/path.ps1) | Edita el PATH del usuario de forma segura |
| [`installer/build.ps1`](../../../../installer/build.ps1) | Prueba en CI una instalación y una desinstalación silenciosas por usuario |
| [`StartupRegistration`](../../../../src/Earshot.Core/Platform/StartupRegistration.cs) | Escribe `HKCU\...\Run` ("current user only, no admin rights needed", solo el usuario actual, sin derechos de administrador) |
| [`UpdateService`](../../../../src/Earshot.Core/Updates/UpdateService.cs) | Reemplaza el exe en la carpeta del usuario (intercambio `.old` / `.new`) |
| [Instalador](../05-operations/03-installer.md) | El instalador, línea a línea |

## 🧪 Pruébalo

Solo lectura: lista los programas por usuario registrados en tu cuenta y compáralos con los de la máquina.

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

Si Earshot se instaló con su instalador, aparece en la primera lista con `InstallLocation` dentro de
`AppData\Local\Programs`.

## Para profundizar

- 📚 [Uninstall registry key](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key)
- 📚 [Application registration (App Paths)](https://learn.microsoft.com/windows/win32/shell/app-registration)
- 📚 [`KNOWNFOLDERID` (`FOLDERID_UserProgramFiles`)](https://learn.microsoft.com/windows/win32/shell/knownfolderid)
- 📚 [UAC y `requestedExecutionLevel`](https://learn.microsoft.com/windows/security/application-security/application-control/user-account-control/how-it-works)
- 📚 [`WM_SETTINGCHANGE`](https://learn.microsoft.com/windows/win32/winmsg/wm-settingchange)
- 📚 [NSIS `RequestExecutionLevel`](https://nsis.sourceforge.io/Reference/RequestExecutionLevel)
- En esta wiki: [Registro de Windows](windows-registry.md), [Variables de entorno](environment-variables.md),
  [Instalador](../05-operations/03-installer.md).

## Autoevaluación

1. ¿Por qué una instalación por usuario permite que Earshot se actualice a sí mismo sin aviso del UAC?
   <details><summary>Respuesta</summary>Sus archivos viven en una carpeta de la que el usuario es dueño (<code>%LOCALAPPDATA%\Programs\Earshot</code>), así que el programa en marcha, con los derechos normales del usuario, puede renombrar y escribir archivos allí.</details>
2. ¿Qué rama (hive) del registro contiene todas las entradas de instalación de Earshot?
   <details><summary>Respuesta</summary><code>HKCU</code> (HKEY_CURRENT_USER): la entrada de desinstalación, App Paths, el PATH del usuario y el valor Run.</details>
3. ¿Por qué las terminales que ya estaban abiertas no encuentran `earshot` después de la instalación?
   <details><summary>Respuesta</summary>Cada proceso copia su entorno cuando arranca. La difusión de <code>WM_SETTINGCHANGE</code> hace que el Explorador lo recargue, así que solo los programas arrancados después ven el nuevo PATH.</details>
4. ¿Cómo se puede reemplazar un archivo que se está ejecutando?
   <details><summary>Respuesta</summary>Renombrándolo (permitido en ejecución), escribiendo el archivo nuevo con el nombre original y borrando el viejo en el siguiente arranque.</details>
5. ¿Qué decide si Windows muestra el aviso del UAC para `earshot-setup.exe`?
   <details><summary>Respuesta</summary>El <code>requestedExecutionLevel</code> de su manifiesto, que NSIS escribe a partir de <code>RequestExecutionLevel user</code>.</details>
6. Nombra una cosa que un instalador por usuario no puede hacer.
   <details><summary>Respuesta</summary>Instalar para todos los usuarios, escribir en <code>HKLM</code> o en <code>Program Files</code>, o instalar servicios y drivers.</details>
