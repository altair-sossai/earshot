# Endpoints y sesiones de audio

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** en Windows, un *endpoint* es un dispositivo de audio tal como lo ve el usuario (un micrófono,
> unos auriculares), y una *sesión* es el uso que hace una aplicación de ese endpoint (las filas del mezclador de
> volumen), que es como Earshot sabe que una app de reuniones está usando un micrófono en este momento.

## El problema que resuelve

Earshot necesita responder a dos preguntas sin ninguna ayuda de las apps de reuniones:

1. **¿Qué dispositivos existen y cuáles son los predeterminados?** Para grabar el micrófono correcto y los altavoces
   correctos.
2. **¿Qué aplicación está capturando de un micrófono en este momento?** Ese es el disparador de una reunión.

El modelo Core Audio de Windows responde a las dos. Los endpoints describen el hardware; las sesiones describen qué
procesos lo usan.

## Analogía

> 💡 **Analogía.** Una sala de impresoras compartida en una oficina. Cada impresora es un **endpoint** (tiene un
> nombre, un id y un ajuste de "impresora predeterminada" por función del usuario). Cada persona que ha enviado un
> trabajo a una impresora tiene una **sesión** en esa impresora: puedes ver quién es y si su trabajo se está
> imprimiendo ahora (*activa*) o está esperando (*inactiva*). Dónde se acaba la analogía: las sesiones de audio
> tienen además su propio volumen, y una persona (un proceso) puede tener sesiones en varios dispositivos a la vez.

## Cómo funciona

### Endpoints

```mermaid
flowchart TB
    H["Auriculares USB con micrófono (un dispositivo físico)"] --> R["Endpoint de render<br/>'Headphones (Jabra)'<br/>id {0.0.0.00000000}.{...}"]
    H --> C["Endpoint de captura<br/>'Headset Microphone (Jabra)'<br/>id {0.0.1.00000000}.{...}"]
    L["Chip de audio del portátil"] --> R2["Render: 'Speakers'"]
    L --> C2["Captura: 'Microphone Array'"]
```

(Nombres *ilustrativos*.) Cada endpoint tiene:

- un **flujo de datos**: *render* (reproduce) o *capture* (graba);
- un **id**: un string que se mantiene igual entre reinicios; los ids de render empiezan por `{0.0.0.`, los de
  captura por `{0.0.1.`;
- un **nombre descriptivo** (friendly name);
- un **estado**: activo, deshabilitado, no presente, desconectado.

### Endpoints predeterminados por función

Windows guarda un endpoint predeterminado por flujo **y por función** (role): *console*, *multimedia*,
*communications*. "Dispositivo predeterminado" en la configuración de Sonido define console + multimedia;
"Dispositivo de comunicación predeterminado" define communications. Las apps de llamadas suelen usar el dispositivo
de comunicaciones.

### Sesiones

Cuando una app abre un stream en un endpoint (en modo compartido), el stream se une a una **sesión de audio**;
normalmente una por proceso y por endpoint. Una sesión tiene:

| Propiedad | Valores |
|---|---|
| Estado | **Inactive**: el stream existe pero no está en marcha · **Active**: al menos un stream está en marcha · **Expired**: ya no existe |
| Id de proceso | El dueño (`IAudioSessionControl2::GetProcessId`); 0 cuando abarca varios procesos |
| Sonidos del sistema | True para la sesión especial de los sonidos de Windows |
| Nombre visible, icono, volumen | Lo que muestra el mezclador de volumen |

Las sesiones se listan a través de `IAudioSessionManager2` (activado sobre un endpoint) → `IAudioSessionEnumerator`
→ `IAudioSessionControl` / `IAudioSessionControl2`.

### Un ejemplo práctico: una llamada de Teams con auriculares

(captura *ilustrativa* de lo que ve el sondeo de Earshot)

| Endpoint de captura | Proceso de la sesión | Estado | Veredicto de Earshot |
|---|---|---|---|
| Headset Microphone (Jabra) | `ms-teams.exe` (pid 12345) | Active | **app de reuniones en este micrófono** |
| Headset Microphone (Jabra) | `earshot.exe` (pid propio) | Active | se ignora (proceso propio) |
| Microphone Array (portátil) | `chrome.exe` | Inactive | se ignora (no está capturando) |
| Microphone Array (portátil) | sonidos del sistema | — | se ignora |

Resultado: `MicUsage(Key = "C:#Program Files#WindowsApps#MSTeams_...#ms-teams.exe", AppName = "ms-teams", DeviceId =
"{0.0.1.00000000}.{jabra}")`. El motor inicia una sesión grabando **el micrófono Jabra** y, por defecto, hace loopback
de la salida predeterminada de Windows.

Con `Audio.FollowAppOutput` activado, como una app captura, también se leen los endpoints de render, con el medidor de
pico de cada sesión (¿está sonando ahora mismo?):

| Endpoint de render | Proceso de la sesión | Estado | Pico | Veredicto de Earshot |
|---|---|---|---|---|
| Headphones (Jabra) | `msedgewebview2.exe` de Teams (pid 12400) | Active | 0.21 | **Teams reproduce y suena aquí** (se describe como `ms-teams.exe`, la misma app que el proceso que captura) |
| Speakers (portátil) | `spotify.exe` | Active | 0.35 | se ignora (no es una app que capture) |

El `MicUsage` tiene entonces también `OutputDeviceIds = ["{0.0.0.00000000}.{jabra}"]` y `SoundingOutputDeviceIds =
["{0.0.0.00000000}.{jabra}"]`, y el loopback es **los auriculares Jabra**, no los altavoces del portátil que quizá son el
predeterminado de Windows.

### La otra vista: el consent store

La configuración de privacidad guarda un registro paralelo en el registro de Windows
(`HKCU\...\CapabilityAccessManager\ConsentStore\microphone`): por app, `LastUsedTimeStart` y `LastUsedTimeStop`;
`Stop = 0` significa "lo está usando ahora". Es lo que alimenta el icono de micrófono de la barra de tareas.
Identifica la app, pero no el endpoint. Consulta [Registro de Windows](windows-registry.md) y
[Audio de Windows y WASAPI § 7](../02-fundamentals/02-windows-audio-and-wasapi.md#7-el-almacén-de-consentimiento-de-privacidad).

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`AudioDevices`](../03-modules/core-audio.md#audiodevices) | Lista los endpoints activos; encuentra uno por id, por parte de su nombre descriptivo, o el predeterminado (communications para micrófonos, multimedia para salidas). |
| [`DualTrackRecorder`](../03-modules/core-audio.md#dualtrackrecorder) | Captura un endpoint de captura (`me.wav`) y hace loopback de un endpoint de render (`others.wav`): el micrófono de la app de reuniones (y, con `Audio.FollowAppOutput` activado, su salida), seguidos cuando cambian; si no (o mientras no se conocen), el predeterminado para esas funciones, seguido cuando cambia. |
| [`AudioSessionMicUsageSource`](../03-modules/core-detection.md#audiosessionmicusagesource) | Enumera las sesiones de cada endpoint de captura activo, se queda con las *Active* que no son sonidos del sistema ni Earshot, e informa de la app + el id del endpoint; con `Audio.FollowAppOutput` activado, después las sesiones de cada endpoint de render activo, para informar de dónde reproduce cada una de esas apps (`OutputDeviceIds`) y dónde suena (`SoundingOutputDeviceIds`, del medidor de pico de la sesión). |
| [`RegistryMicUsageSource`](../03-modules/core-detection.md#registrymicusagesource) | Lee el consent store como segunda opinión. |
| [`MicActivityTracker`](../03-modules/core-detection.md#micactivitytracker) | Convierte las capturas de sesiones en inicio / fin / cambio de reunión, y sigue los endpoints de la app (`CurrentDeviceId`, `CurrentOutputDeviceId`). |
| `DevicesCommand`, asistente de configuración, página Grabación de la app | Muestran los endpoints al usuario (`earshot devices`). |

## 🧪 Pruébalo

Lista cada endpoint activo y sus sesiones, como hace la detección de Earshot. Guarda esto como `sessions.cs` y
ejecuta `dotnet run sessions.cs` (.NET 10 o posterior; descarga NAudio 3.3.0, la versión que usa Earshot):

```csharp
#:package NAudio.Wasapi@3.3.0
using System.Diagnostics;
using NAudio.CoreAudioApi;

using var enumerator = new MMDeviceEnumerator();
foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
{
    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
    {
        using (device)
        {
            Console.WriteLine($"{flow} | {device.FriendlyName} | {device.ID}");
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            for (var i = 0; i < manager.Sessions.Count; i++)
            {
                using var session = manager.Sessions[i];
                var pid = (int)session.GetProcessID;
                string name;
                try { name = pid == 0 ? "-" : Process.GetProcessById(pid).ProcessName; } catch (ArgumentException) { name = "(exited)"; }
                Console.WriteLine($"    {session.State,-30} pid {pid,6} {name}{(session.IsSystemSoundsSession ? " [system sounds]" : "")}");
            }
        }
    }
}
```

Ejecútalo una vez en reposo y luego durante una llamada de prueba: la sesión de la app de reuniones en un endpoint
de captura pasa a `AudioSessionStateActive`.

## Para profundizar

- 📚 [Dispositivos de punto de conexión de audio](https://learn.microsoft.com/windows/win32/coreaudio/audio-endpoint-devices) (Microsoft Learn)
- 📚 [Funciones de dispositivo](https://learn.microsoft.com/windows/win32/coreaudio/device-roles)
- 📚 [Sesiones de audio](https://learn.microsoft.com/windows/win32/coreaudio/audio-sessions)
- 📚 [IAudioSessionControl2::GetProcessId](https://learn.microsoft.com/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessioncontrol2-getprocessid)
- 📚 [Audio de Windows y WASAPI](../02-fundamentals/02-windows-audio-and-wasapi.md): la página de fundamentos de esta wiki.

## Autoevaluación

1. ¿Cuántos endpoints suele crear unos auriculares USB con micrófono, y de qué flujos?
   <details><summary>Respuesta</summary>Dos: un endpoint de render (los auriculares) y un endpoint de captura (el
   micrófono).</details>
2. ¿Por qué Earshot mira las sesiones de **todos** los micrófonos activos y no solo las del predeterminado?
   <details><summary>Respuesta</summary>La app de reuniones puede capturar de un micrófono que no es el
   predeterminado (elegido en sus propios ajustes); Earshot tiene que notar la reunión y grabar ese
   micrófono.</details>
3. ¿Cuál es la diferencia entre una sesión *inactiva* y una *activa*?
   <details><summary>Respuesta</summary>Inactiva: la app tiene un stream en el endpoint pero no lo está ejecutando.
   Activa: un stream está en marcha, la app está capturando ahora.</details>
4. ¿Qué función (role) usa Earshot para el micrófono predeterminado, y por qué?
   <details><summary>Respuesta</summary>Communications: es el dispositivo que usan por defecto las apps de llamadas,
   así que es el micrófono de reunión más probable cuando no se conoce el dispositivo propio de la app.</details>
5. ¿Qué da el consent store que no dan las sesiones, y qué le falta?
   <details><summary>Respuesta</summary>Da la misma señal que usa el icono de micrófono de la barra de tareas,
   según la identidad de la app, en las versiones de Windows donde se mantiene; le falta el endpoint (qué
   micrófono) y el id del proceso.</details>
