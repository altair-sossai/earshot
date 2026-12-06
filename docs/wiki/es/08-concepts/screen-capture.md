# Captura de pantalla

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** capturar una ventana en Windows significa encontrar su rectángulo en **píxeles físicos** y copiar
> esos píxeles del *contexto de dispositivo* de la pantalla a un mapa de bits, que luego guardas como PNG.

## El problema que resuelve

Durante una reunión alguien comparte una diapositiva o un diagrama. La transcripción dice "como podéis ver aquí…",
pero el "aquí" se pierde. El atajo de captura de pantalla de Earshot conserva la imagen: copia la ventana que está
al frente en ese momento y la guarda junto a la transcripción, en el instante correcto.

Parece trivial, pero hay trampas:

- **¿Qué píxeles?** Las ventanas de Windows 10/11 tienen bordes de redimensionado *invisibles*, así que el
  "rectángulo de la ventana" es unos píxeles más grande que lo que ves.
- **¿Qué unidades?** Con el escalado de pantalla (125 %, 150 %…), un programa que no es DPI aware recibe coordenadas
  *escaladas* que no coinciden con los píxeles reales.
- **¿Qué monitores?** Con varios monitores, el escritorio es un único gran espacio de coordenadas, y las coordenadas
  pueden ser negativas.
- **¿Qué método?** Pedirle a una ventana que se pinte a sí misma (`PrintWindow`) da una imagen negra o vacía en
  muchas apps renderizadas por GPU, como las basadas en Chromium.
- **¿Qué momento?** Earshot dibuja un contorno alrededor de las ventanas capturadas; el contorno de la captura
  anterior no debe aparecer en la siguiente imagen.

## Analogía

> 💡 **Analogía.** La pantalla es una gran pared de fotos impresas. Capturar una ventana es colocar un marco de
> cartón sobre la pared y fotocopiar lo que hay dentro del marco. Debes medir el marco en los centímetros reales de
> la pared (píxeles físicos), no en un boceto reducido de la pared (coordenadas escaladas), y quitar tu propia nota
> adhesiva (el contorno) de la pared antes de copiar.
> Dónde deja de funcionar: una pared solo muestra lo que está encima. Si otra ventana tapa parte de la capturada, la
> copia también muestra lo que la tapa. Earshot lo acepta, porque captura la ventana **del frente**.

## Cómo funciona

### Contextos de dispositivo y BitBlt

Un **contexto de dispositivo** (DC, *device context*) es un handle de GDI a "algo en lo que puedes dibujar o de lo
que puedes leer": una ventana, una impresora, un mapa de bits en memoria o la pantalla entera (`GetDC(NULL)`).
`BitBlt` ("bit block transfer", transferencia de bloques de bits) copia un rectángulo de píxeles de un DC a otro. El
último parámetro es una *operación ráster*:

| Valor | Nombre | Significado |
|---|---|---|
| `0x00CC0020` | `SRCCOPY` | Copia los píxeles de origen tal cual. |
| `0x40000000` | `CAPTUREBLT` | Incluye también las ventanas *en capas* (menús, tooltips, superposiciones translúcidas) tal como aparecen en pantalla. |

### DPI awareness

Un proceso o un thread le dice a Windows cómo gestiona el escalado de pantalla. Si no dice nada, Windows le miente:
le da las coordenadas como si la pantalla estuviera al 100 % y estira sus ventanas. Un thread **per-monitor DPI
aware (v2)** recibe píxeles físicos reales en cada monitor, incluso cuando los monitores usan escalas distintas. El
thread de capturas de Earshot lo fija lo primero de todo:

```csharp
// Physical pixels for window bounds, screen copy and the outline, on every monitor.
SetThreadDpiAwarenessContext(PerMonitorAwareV2);
```

(`PerMonitorAwareV2` es `-4`, el valor de `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2`).

### La pantalla virtual

Todos los monitores juntos forman la **pantalla virtual**. La esquina superior izquierda del monitor principal es
(0, 0); un monitor a su izquierda tiene X negativa. `GetSystemMetrics` da la izquierda (76), la parte superior (77),
el ancho (78) y el alto (79) de la pantalla virtual.

### El marco visible

`GetWindowRect` incluye los bordes de redimensionado invisibles. El Desktop Window Manager (DWM, el compositor que
dibuja todas las ventanas) conoce el marco visible: `DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS = 9)`. Earshot
le pregunta primero al DWM y, si no, recurre a `GetWindowRect`.

### La captura de Earshot, paso a paso

```mermaid
flowchart TD
    A[GetForegroundWindow] --> B{"¿ventana válida?<br/>no minimizada (IsIconic)<br/>no es el escritorio ni la barra de tareas<br/>límites encontrados"}
    B -- sí --> C[bounds = límites del marco extendido del DWM<br/>title = texto de la ventana]
    B -- no --> D[bounds = monitor bajo el ratón<br/>GetCursorPos + MonitorFromPoint]
    C --> E[intersección con la pantalla virtual]
    D --> E
    E --> F{¿vacío?}
    F -- sí --> X[InvalidOperationException:<br/>no está en pantalla]
    F -- no --> G[nuevo Bitmap de 24 bits<br/>BitBlt desde GetDC NULL<br/>SRCCOPY + CAPTUREBLT]
    G --> H[CapturedImage: bitmap, bounds, title]
    H --> I[en el thread pool: bytes PNG, guardados con la reunión]
```

El corazón del proceso, de [`WindowCapture.cs`](../../../../src/Earshot.Cli/Screenshots/WindowCapture.cs):

```csharp
var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
try
{
    using (var graphics = Graphics.FromImage(bitmap))
    {
        var target = graphics.GetHdc();
        var screen = GetDC(IntPtr.Zero);
        try
        {
            // CAPTUREBLT includes layered windows (menus, tooltips, overlays) as they are shown.
            // (Graphics.CopyFromScreen rejects that flag combination.)
            if (!BitBlt(target, 0, 0, bounds.Width, bounds.Height, screen, bounds.X, bounds.Y, SrcCopy | CaptureBlt))
            {
                throw new Win32Exception();
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screen);
            graphics.ReleaseHdc(target);
        }
    }

    return new CapturedImage(bitmap, bounds, title);
}
catch
{
    bitmap.Dispose();
    throw;
}
```

Puntos en los que fijarse:

- Los dos DC se liberan en el `finally`. Un DC es un recurso limitado de GDI; perder uno por captura acabaría
  rompiendo poco a poco el dibujo en todo el proceso.
- `bounds.X` y `bounds.Y` son coordenadas de **origen** en la pantalla virtual, así que pueden ser negativas.
- RGB de 24 bits: las capturas no necesitan transparencia, y el PNG es más pequeño sin canal alfa.
- El bitmap se libera si algo falla; si no, su propiedad pasa a `CapturedImage`.

### Ejemplo completo

*Números ilustrativos.* Dos monitores: uno principal de 2560×1440 al 150 % y uno secundario de 1920×1080 colocado a
su izquierda.

| Valor | |
|---|---|
| Pantalla virtual | X = -1920, Y = 0, ancho = 4480, alto = 1440 |
| Ventana de Teams en el secundario, `GetWindowRect` | (-1607, 93) – (-293, 1007) |
| Límites del marco extendido del DWM | (-1600, 100) – (-300, 1000) → 1300×900 |
| `BitBlt` | copia 1300×900 píxeles empezando en (-1600, 100) de la pantalla al (0, 0) del bitmap |

Sin per-monitor awareness, la misma ventana podría venir en unidades escaladas, y la copia cortaría parte de la
ventana o incluiría parte de la vecina.

### ¿Por qué copiar la pantalla y no pedírselo a la ventana?

`PrintWindow` le pide a una ventana que se pinte en tu DC. Muchas apps que dibujan con la GPU (Chromium, Electron,
WebView2: Teams, WhatsApp, navegadores) devuelven así una imagen negra o en blanco. Copiar lo que hay **en pantalla**
funciona con todas las apps, porque el DWM ya ha compuesto los píxeles finales. El comentario de la clase lo dice:
"Copying the screen (instead of asking the window to paint itself) works with every kind of app, including
GPU-rendered Chromium/WebView2 windows such as Teams, WhatsApp and browsers." (Copiar la pantalla, en lugar de
pedirle a la ventana que se pinte, funciona con cualquier tipo de app, incluidas las ventanas Chromium/WebView2
renderizadas por GPU como Teams, WhatsApp y los navegadores).

La contrapartida: las partes tapadas se copian tal como se ven (tapadas), y la ventana debe estar en pantalla.

### Mantener el contorno fuera de la imagen

Después de una captura, Earshot dibuja un breve contorno de color alrededor del área (azul `RGB(0,120,212)` =
guardada, rojo `RGB(214,40,40)` = fallida). Es una ventana siempre encima, que deja pasar los clics y no se activa.
Antes de la siguiente captura, `CaptureFeedback.Dismiss` la cierra y espera al DWM:

```csharp
_flash.Dispose();
_flash = null;
DwmFlush(); // wait until the screen no longer shows it
```

`DwmFlush` vuelve después de la siguiente pasada de composición del DWM, así que la pantalla ya no muestra el
contorno cuando se ejecuta `BitBlt`.

## Dónde aparece en Earshot

| Clase | Qué hace |
|---|---|
| [`WindowCapture`](../03-modules/cli-screenshots.md#windowcapture-y-capturedimage) | Elige el área, la intersecta con la pantalla virtual, hace `BitBlt` a un bitmap. |
| [`CapturedImage`](../03-modules/cli-screenshots.md#windowcapture-y-capturedimage) | El bitmap, sus límites y el título de la ventana; `ToPng()` codifica con `ImageFormat.Png`. |
| [`ScreenshotHotkey`](../03-modules/cli-screenshots.md#screenshothotkey) | Fija per-monitor DPI awareness en su thread; captura en ese thread, codifica y guarda en el pool. |
| [`CaptureFeedback`](../03-modules/cli-screenshots.md#capturefeedback-y-flashform) | El contorno (`FlashForm`) y el tono; `Dismiss` + `DwmFlush` antes de cada captura. |
| `SessionStore.AddScreenshot` ([core-pipeline.md](../03-modules/core-pipeline.md)) | Guarda el PNG con la reunión; se copia junto a la transcripción (por ejemplo `1400-teams/00-12-34.png`, desde el commit `6799fa8`). |

## 🧪 Pruébalo

Este fragmento de PowerShell captura la pantalla principal con el `CopyFromScreen` de .NET (más simple que el
`BitBlt` de Earshot, sin `CAPTUREBLT`) en una carpeta temporal. No toca Earshot.

```powershell
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
"Primary screen as this process sees it: $($b.Width) x $($b.Height)"
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
$out = Join-Path $env:TEMP "earshot-capture-test.png"
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
"Saved $out"
```

Si tu escalado de pantalla es superior al 100 %, compara el tamaño indicado con tu resolución real: puede que
PowerShell no sea per-monitor DPI aware, así que los números (y la imagen) pueden salir escalados o cortados.
Exactamente por eso Earshot llama primero a `SetThreadDpiAwarenessContext`.

## Para profundizar

- 📚 [`BitBlt` (Microsoft Learn)](https://learn.microsoft.com/windows/win32/api/wingdi/nf-wingdi-bitblt)
- 📚 [Device contexts](https://learn.microsoft.com/windows/win32/gdi/device-contexts)
- 📚 [High DPI desktop application development](https://learn.microsoft.com/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows)
- 📚 [The virtual screen](https://learn.microsoft.com/windows/win32/gdi/the-virtual-screen)
- 📚 [`DwmGetWindowAttribute` y `DWMWA_EXTENDED_FRAME_BOUNDS`](https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute)
- 📚 [`DwmFlush`](https://learn.microsoft.com/windows/win32/api/dwmapi/nf-dwmapi-dwmflush)
- 📚 [Windows Graphics Capture](https://learn.microsoft.com/windows/uwp/audio-video-camera/screen-capture), la API moderna que Earshot no usa

## Autoevaluación

1. ¿Por qué Earshot usa `DWMWA_EXTENDED_FRAME_BOUNDS` antes que `GetWindowRect`?
   <details><summary>Respuesta</summary><code>GetWindowRect</code> incluye los bordes de redimensionado invisibles de Windows 10/11; los límites del marco extendido del DWM son el marco visible, así que la imagen no tiene una franja de fondo alrededor.</details>
2. ¿Qué sale mal sin per-monitor DPI awareness con un escalado del 150 %?
   <details><summary>Respuesta</summary>Windows da coordenadas escaladas, que no coinciden con los píxeles físicos que copia <code>BitBlt</code>, así que la imagen sale cortada o desplazada.</details>
3. ¿Cuándo captura Earshot un monitor entero en lugar de una ventana?
   <details><summary>Respuesta</summary>Cuando no hay ventana en primer plano, está minimizada, es el escritorio o la barra de tareas (Progman, WorkerW, Shell_TrayWnd, Shell_SecondaryTrayWnd), o no se pueden leer sus límites. Toma el monitor que está bajo el ratón.</details>
4. ¿Por qué copiar la pantalla en lugar de usar `PrintWindow`?
   <details><summary>Respuesta</summary>Las apps renderizadas por GPU (Chromium, WebView2) a menudo no pintan nada a través de <code>PrintWindow</code>; la pantalla compuesta siempre tiene sus píxeles.</details>
5. ¿Qué aparecería en la imagen sin `DwmFlush` en `Dismiss`?
   <details><summary>Respuesta</summary>Posiblemente el contorno de color de la captura anterior, porque puede que la pantalla aún no se haya redibujado cuando se ejecuta <code>BitBlt</code>.</details>
6. ¿Por qué `bounds.X` puede ser negativo?
   <details><summary>Respuesta</summary>Las coordenadas de la pantalla virtual empiezan en la esquina superior izquierda del monitor principal; un monitor colocado a su izquierda o por encima tiene coordenadas negativas.</details>
