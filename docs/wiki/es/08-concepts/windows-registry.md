# Registro de Windows

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** el registro es la base de datos jerárquica de ajustes de Windows (claves, como carpetas, que
> contienen valores con nombre y con tipo), dividida en ramas (hives) por máquina y por usuario; Earshot lo lee para
> ver qué apps usan el micrófono y para seguir el tema de Windows, y solo escribe en él para iniciarse con Windows (y,
> a través del instalador, para registrarse).

## El problema que resuelve

Todos los programas y el propio Windows necesitan guardar ajustes: qué apps arrancan al iniciar sesión, el tema, los
programas instalados, qué puede hacer cada app. En lugar de miles de archivos dispersos, Windows los guarda en una
única base de datos con una estructura fija, acceso rápido, separación por usuario, control de acceso y avisos de
cambios. Otros programas pueden leer los mismos datos, y así es como Earshot sabe lo que la configuración de
privacidad de Windows sabe sobre el uso del micrófono.

## Analogía

> 💡 **Analogía.** Un archivador con un cajón para todo el edificio (`HKEY_LOCAL_MACHINE`) y un cajón por empleado
> (`HKEY_CURRENT_USER` es "mi cajón"). Dentro de cada cajón, carpetas y subcarpetas (**claves**), y en cada carpeta
> fichas con etiqueta (**valores**), cada ficha con un tipo: texto, número, lista. Dónde se detiene la analogía:
> algunos "cajones" son vistas de otros (`HKEY_CLASSES_ROOT` combina dos), y a un programa de 32 bits se le puede
> mostrar una carpeta distinta que a uno de 64 bits para la misma ruta.

## Cómo funciona

### Ramas y claves

| Clave raíz | Abreviatura | Contenido |
|---|---|---|
| `HKEY_LOCAL_MACHINE` | HKLM | De toda la máquina: drivers, servicios, software instalado para todos los usuarios. Escribir suele requerir derechos de administrador. |
| `HKEY_CURRENT_USER` | HKCU | Los ajustes del usuario con sesión iniciada (guardados en su `NTUSER.DAT`). El usuario puede escribir en ella. |
| `HKEY_USERS` | HKU | Todas las ramas de usuario cargadas; HKCU es una de ellas. |
| `HKEY_CLASSES_ROOT` | HKCR | Asociaciones de archivos y registros COM (una vista combinada de HKLM y HKCU). |

La ruta de una **clave** se parece a una ruta de archivo: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

### Valores y tipos

| Tipo | Significado | Ejemplo |
|---|---|---|
| `REG_SZ` | Cadena | `Run\Earshot = "C:\...\earshot.exe" run --background` |
| `REG_DWORD` | Número de 32 bits | `AppsUseLightTheme = 0` |
| `REG_QWORD` | Número de 64 bits | `LastUsedTimeStop = 0` |
| `REG_EXPAND_SZ` | Cadena con `%VARIABLES%` | |
| `REG_MULTI_SZ` | Lista de cadenas | |
| `REG_BINARY` | Bytes crudos | |

En .NET, `Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path)` devuelve una `RegistryKey` (o `null` si no existe);
`GetValue(name)` devuelve un `object` cuyo tipo en tiempo de ejecución sigue al tipo del valor (`string`, `int` para
DWORD, `long` para QWORD); `GetSubKeyNames()` lista las subclaves; `CreateSubKey(path, writable: true)` y `SetValue`
escriben. `RegistryKey` envuelve un handle del sistema operativo: libéralo (`using`).

### El almacén de consentimiento del micrófono

La clave que Earshot lee para la detección:

```
HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone
    <PackageFamilyName>\          LastUsedTimeStart (QWORD), LastUsedTimeStop (QWORD), Value ("Allow"/"Deny")
    NonPackaged\
        C:#Program Files#Google#Chrome#Application#chrome.exe\    same values
```

Las apps de escritorio se identifican por la ruta de su ejecutable, con `\` sustituido por `#` (una barra invertida
no puede aparecer en el nombre de una clave). Las horas son `FILETIME` (ticks de 100 ns desde el 01/01/1601 UTC).
`LastUsedTimeStop = 0` con un inicio distinto de cero significa "usando el micrófono ahora". Otras capacidades
(`webcam`, `location`...) tienen claves hermanas con la misma estructura.

```mermaid
flowchart LR
    A["Una app abre el micrófono"] --> W["Windows escribe<br/>LastUsedTimeStart = ahora<br/>LastUsedTimeStop = 0"]
    W --> I["La barra de tareas muestra el icono del micrófono"]
    W --> E["RegistryMicUsageSource de Earshot:<br/>start > 0 && stop == 0 → en uso"]
    B["La app lo suelta"] --> S["LastUsedTimeStop = ahora"]
```

### Precauciones

- **HKCU es por usuario.** Earshot se ejecuta como el usuario y solo lee y escribe en HKCU: sin derechos de
  administrador, y nada afecta a otros usuarios.
- **No es una API estable.** Claves como el almacén de consentimiento son detalles de implementación de Windows;
  Earshot trata el registro como una segunda opinión y captura `SecurityException`, `UnauthorizedAccessException` e
  `IOException`.
- **Vistas del registro.** Los programas de 32 bits en Windows de 64 bits se redirigen en partes de HKLM\Software.
  Earshot es un proceso de 64 bits (win-x64) y lee HKCU, así que esto no le afecta.

## Dónde aparece en Earshot

| Clase / archivo | Clave | Lectura / escritura | Por qué |
|---|---|---|---|
| [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) | `HKCU\...\CapabilityAccessManager\ConsentStore\microphone` | Lectura | Qué apps usan el micrófono (segunda fuente de detección). |
| [`MicUsage`](../03-modules/core-detection.md#micusage-e-imicusagesource) | (solo el formato) | — | Usa el formato de clave del almacén de consentimiento (`C:#...#app.exe`, nombres de familia de paquete) como identidad de cada app. |
| `StartupRegistration` ([Plataforma](../03-modules/core-platform.md)) | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Lectura / escritura | Iniciar con Windows: valor `Earshot` = `"<path>\earshot.exe" run --background` (otro nombre para una copia con su propio `EARSHOT_HOME`). |
| `ThemeService` ([App](../03-modules/app-shell-and-services.md)) | `HKCU\...\Themes\Personalize` (`AppsUseLightTheme`), `HKCU\Software\Microsoft\Windows\DWM` (`AccentColor`, `ColorizationColor`) | Lectura | Seguir el modo oscuro y el color de énfasis de Windows. |
| Instalador NSIS ([Instalador](../05-operations/03-installer.md)) | `HKCU\...\Uninstall\Earshot`, `HKCU\...\App Paths\earshot.exe` | Escritura | Aparecer en "Aplicaciones instaladas"; permitir que el cuadro Ejecutar encuentre `earshot`. |

## 🧪 Pruébalo

Comandos de solo lectura; no cambian nada.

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

## Para profundizar

- 📚 [Registry](https://learn.microsoft.com/windows/win32/sysinfo/registry) y [Registry value types](https://learn.microsoft.com/windows/win32/sysinfo/registry-value-types) (Microsoft Learn)
- 📚 [Clase `Microsoft.Win32.Registry`](https://learn.microsoft.com/dotnet/api/microsoft.win32.registry)
- 📚 [Registry redirector (WOW64)](https://learn.microsoft.com/windows/win32/winprog64/registry-redirector)
- 📚 [Audio de Windows y WASAPI § 7](../02-fundamentals/02-windows-audio-and-wasapi.md#7-el-almacén-de-consentimiento-de-privacidad)

## Autoevaluación

1. ¿Por qué Earshot escribe su entrada de inicio con Windows en HKCU y no en HKLM?
   <details><summary>Respuesta</summary>HKCU es por usuario y se puede escribir sin derechos de administrador;
   Earshot se instala por usuario y solo debe arrancar para ese usuario.</details>
2. ¿Qué tipo de .NET devuelve `GetValue("LastUsedTimeStop")` para un QWORD, y cómo se las arregla Earshot con otros
   tipos?
   <details><summary>Respuesta</summary>Un `long`. `RegistryMicUsageSource.ToLong` acepta `long` o `int` y trata
   cualquier otra cosa como desconocida (no está en uso).</details>
3. ¿Por qué el almacén de consentimiento escribe `C:#Program Files#...` en lugar de `C:\Program Files\...`?
   <details><summary>Respuesta</summary>El nombre de una clave no puede contener una barra invertida (separa las
   claves), así que las barras invertidas de la ruta se sustituyen por `#`.</details>
4. ¿Qué pasa en Earshot si la clave del almacén de consentimiento no existe en una máquina?
   <details><summary>Respuesta</summary>`OpenSubKey` devuelve null y la fuente devuelve una lista vacía; la detección
   sigue funcionando a través de las sesiones de audio.</details>
