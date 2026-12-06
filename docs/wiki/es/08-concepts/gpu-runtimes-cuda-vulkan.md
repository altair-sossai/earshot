# Runtimes de GPU: CUDA y Vulkan

[← Conceptos](README.md) · [Inicio](../README.md)

> Revisada contra el código el 05/12/2026 (commit `f83b4a4`, publicado como `v0.1.36`).

> **En una frase:** CUDA y Vulkan son dos formas distintas de que un programa ejecute cálculos en una tarjeta
> gráfica (GPU); whisper.cpp se compila una vez por cada forma (más una vez para la CPU), y Earshot elige, una vez
> por proceso, el primer build que se carga en el equipo del usuario.

## El problema que resuelve

Whisper se ejecuta varias veces más rápido en una GPU dedicada que en una integrada (README, reunión de 8 minutos:
~9 min en una Intel UHD, 71 s en una RTX 3070 con Vulkan, 37 s con CUDA). Pero "la GPU"
no es una sola cosa:

- las GPUs son de NVIDIA, AMD e Intel, con distintos conjuntos de instrucciones y drivers;
- un programa no habla directamente con la GPU; pasa por una **API de cómputo** que ofrece el driver;
- un portátil puede tener **dos** GPUs.

Earshot tiene que funcionar en todas ellas, tan rápido como permita cada una, sin pedirle al usuario que instale
SDKs.

## Analogía

> 💡 **Analogía.** La GPU es una fábrica con miles de obreros; la API de cómputo es el idioma en el que das las
> órdenes. **CUDA** es el idioma nativo de la fábrica: solo lo hablan las fábricas de NVIDIA, y las órdenes en ese
> idioma se ejecutan con la máxima eficiencia. **Vulkan** es un idioma estándar que entiende toda fábrica moderna: un
> poco menos eficiente, pero funciona en cualquier sitio. El build de **CPU** es hacer el trabajo tú mismo en la
> oficina. Dónde deja de funcionar: tú puedes hablar varios idiomas, pero un proceso carga un solo build de
> whisper.cpp, y se queda con él.

## Cómo funciona

### Las APIs

| | CUDA | Vulkan |
|---|---|---|
| De | NVIDIA | Khronos Group (estándar abierto) |
| GPUs | Solo NVIDIA | NVIDIA, AMD, Intel (cualquier GPU moderna) |
| Necesita | Driver de NVIDIA (`nvcuda.dll`) + runtime de CUDA (`cudart`) + bibliotecas matemáticas (cuBLAS) | solo el driver de la GPU (se instala con cualquier GPU) |
| Velocidad para Whisper en NVIDIA | la más rápida (37 s en la prueba del README) | unas 2× más lenta (71 s) |
| En Earshot | descarga opcional (`earshot gpu install`, ~550 MB) | incluida en `earshot.exe` |

**cuBLAS** es la biblioteca de NVIDIA de operaciones rápidas con matrices (BLAS = Basic Linear Algebra Subprograms):
exactamente aquello de lo que está hecha la inferencia de redes neuronales
([Inferencia de redes neuronales](neural-network-inference.md)).

### Un build por backend

whisper.cpp (a través de su biblioteca de tensores ggml) tiene un **backend** por API. Whisper.net empaqueta cada
build por separado, como `runtimes/<backend>/win-x64/whisper.dll` más `ggml-*.dll`:

```
earshot.exe (extracted content)
└── runtimes/
    ├── cpu/win-x64/whisper.dll, ggml-*.dll          ← Whisper.net.Runtime
    └── vulkan/win-x64/whisper.dll, ggml-*.dll       ← Whisper.net.Runtime.Vulkan

%LOCALAPPDATA%\Earshot\models\cuda\                    ← "earshot gpu install"
└── runtimes/cuda/win-x64/
    ├── whisper.dll, ggml-*.dll (CUDA build)
    └── cudart64_13.dll, cublas64_13.dll, cublasLt64_13.dll   ← redistribuibles de NVIDIA
```

### Elegir, una vez por proceso

Una DLL nativa, una vez cargada en un proceso, no se puede cambiar por otra con el mismo nombre. Así que la elección
se hace **una sola vez**, en la primera carga del modelo:

```mermaid
flowchart TD
    A["Model.Runtimes = Cuda, Vulkan, Cpu"] --> B{"¿Carpeta de CUDA instalada?"}
    B -- sí --> C{"carga cudart, cublasLt, cublas<br/>por ruta completa"}
    C -- ok --> D["LibraryPath → models\cuda"]
    C -- falla --> E["aviso: 'Using the next runtime'"]
    B -- no --> E
    D --> F["Whisper.net prueba Cuda"]
    E --> F
    F -- carga --> Z[Cuda]
    F -- falla --> G[prueba Vulkan]
    G -- carga --> Y[Vulkan]
    G -- falla --> H["prueba Cpu (siempre añadido al final)"]
    H --> X[Cpu]
```

La entrada `Cpu` siempre la añade al final `WhisperTranscriber.ConfigureRuntime`, así que un equipo sin GPU
utilizable sigue transcribiendo. `Model.Runtimes` también acepta `Cuda12` (un build de CUDA más antiguo) y
`CpuNoAvx` (para procesadores sin instrucciones AVX), según la lista de `ConfigValidator`.

¿Por qué cargar primero las DLL de NVIDIA **por ruta completa** (`CudaRuntime.Prepare`)? Windows busca una DLL
pedida *por nombre* en una lista fija de carpetas (la carpeta del programa, las carpetas del sistema, el `PATH`...),
y la carpeta de modelos no está en ella. Pero una DLL ya cargada en el proceso se encuentra por nombre. Cargarlas
primero por ruta completa hace que el build CUDA de `whisper.dll` las encuentre. Consulta [P/Invoke](p-invoke.md).

### GPU integrada frente a dedicada

| | Integrada (iGPU) | Dedicada (dGPU) |
|---|---|---|
| Ejemplo | Intel UHD Graphics, AMD Radeon Vega | NVIDIA GeForce RTX 3070 |
| Memoria | comparte la RAM del sistema (**UMA**, unified memory architecture) | su propia VRAM rápida |
| Velocidad para Whisper | lenta (~9 min en la prueba del README) | rápida (71 s Vulkan, 37 s CUDA) |
| Lugar en la lista de Vulkan | a menudo la primera (dispositivo 0) | a menudo la segunda |

La lista de dispositivos de Vulkan dice `uma: 1` para las GPUs integradas. Earshot lo lee del log de whisper.cpp y,
si el dispositivo 0 es integrado y existe una GPU dedicada, vuelve a cargar el modelo en la dedicada
(`GpuDevices.PreferredIndex`, `WhisperTranscriber.ResolveGpuDevice`). CUDA solo lista GPUs de NVIDIA, así que con
CUDA el dispositivo 0 ya es dedicado.

### Flash attention

Las capas de atención de un transformer calculan una gran matriz de "cuánto mira cada posición a cada otra". Una
implementación directa escribe esa matriz en la memoria de la GPU y la vuelve a leer. **Flash attention** la calcula
en pequeños bloques que se quedan en la memoria rápida del propio chip de la GPU: el mismo resultado, menos tráfico
de memoria, más rapidez. Earshot la activa por defecto en la GPU (`Model.FlashAttention`, *"más rápido, el mismo
texto"*).

## Dónde aparece en Earshot

| Clase | Qué hace con ello |
|---|---|
| [`WhisperTranscriber.ConfigureRuntime`](../03-modules/core-transcription.md#configureruntime-orden-de-runtimes-una-vez-por-proceso) | Define el orden de los runtimes (una vez por proceso), añade la CPU, se engancha al log de whisper.cpp. |
| [`WhisperTranscriber.ResolveGpuDevice`](../03-modules/core-transcription.md#resolvegpudevice-gpu-dedicada-vs-integrada) | Mueve el modelo a la GPU dedicada. |
| [`GpuDevices`](../03-modules/core-transcription.md#gpudevice-y-gpudevices) | Analiza las líneas de log `ggml_vulkan: ... uma:` y las de CUDA `Device N:`. |
| [`CudaRuntime`](../03-modules/core-transcription.md#cudaruntime-y-package) | Descarga (SHA-256 fijado), instala, prepara y elimina el runtime de CUDA. |
| [`ModelLoadLog`](../03-modules/core-transcription.md#modelloadlog) | Escribe en el log `Loaded model ... on runtime Vulkan (NVIDIA ...)`; lo lee `earshot gpu`. |
| `GpuCommands` ([CLI](../03-modules/cli-program-and-commands.md)) | `earshot gpu`, `gpu install`, `gpu remove`. |
| `Earshot.Cli.csproj` | Incluye los runtimes de CPU y Vulkan; CUDA solo con `-p:EarshotCuda=true`. |
| [Diarización](../03-modules/core-diarization.md) | Se ejecuta solo en la CPU (`Provider = "cpu"`), dejando la GPU para Whisper. |

## 🧪 Pruébalo

> 🧪 **Pruébalo.** Mira lo que sabe Windows de tus GPUs, y si está presente el driver de NVIDIA (necesario para
> CUDA):
>
> ```powershell
> Get-CimInstance Win32_VideoController | Select-Object Name, AdapterRAM, DriverVersion
> Test-Path "$env:WINDIR\System32\nvcuda.dll"      # True = NVIDIA driver with CUDA support
> ```
>
> (`AdapterRAM` es un campo de 32 bits y se queda en 4 GB como máximo; es solo orientativo.) El orden en que Windows
> lista los adaptadores suele ser también el orden que usa Vulkan: si la GPU integrada aparece primero, ese es el
> caso que maneja `GpuDevices.PreferredIndex`. `earshot gpu` muestra el runtime y la GPU que usó Earshot la última
> vez (lee la línea de log `Loaded model ... on runtime ...`).

## Para profundizar

- 📚 [Documentación de NVIDIA CUDA](https://docs.nvidia.com/cuda/)
- 📚 [cuBLAS](https://docs.nvidia.com/cuda/cublas/)
- 📚 [Vulkan (Khronos)](https://www.vulkan.org/)
- 📚 [whisper.cpp: soporte de GPU](https://github.com/ggml-org/whisper.cpp)
- 📚 [Runtimes de Whisper.net](https://github.com/sandrohanea/whisper.net)
- 📚 [Microsoft Learn: orden de búsqueda de bibliotecas de vínculos dinámicos](https://learn.microsoft.com/en-us/windows/win32/dlls/dynamic-link-library-search-order)
- 📚 [Artículo de FlashAttention](https://arxiv.org/abs/2205.14135)

## Autoevaluación

1. ¿Por qué Earshot incluye Vulkan pero no CUDA?
   <details><summary>Respuesta</summary>Vulkan funciona en cualquier GPU moderna con solo el driver. CUDA solo ayuda a las GPUs de NVIDIA y necesita ~550 MB de bibliotecas de NVIDIA, demasiado para enviárselo a todo el mundo; es una descarga opcional.</details>
2. ¿Por qué cambiar `Model.Runtimes` necesita un reinicio?
   <details><summary>Respuesta</summary>La biblioteca nativa de whisper se carga una vez por proceso; el orden de los runtimes solo se aplica antes de esa primera carga.</details>
3. ¿Qué significa `uma: 1` en el log de Vulkan de whisper.cpp, y qué hace Earshot con ello?
   <details><summary>Respuesta</summary>Memoria unificada: una GPU integrada que comparte la RAM del sistema. Si el dispositivo 0 es integrado y existe una GPU dedicada, Earshot vuelve a cargar el modelo en la dedicada.</details>
4. ¿Por qué `CudaRuntime.Prepare` carga `cudart64_13.dll` por ruta completa?
   <details><summary>Respuesta</summary>El build CUDA de whisper.dll la pide por nombre, y la carpeta de modelos no está en la ruta de búsqueda de DLL de Windows. Una DLL ya cargada en el proceso se encuentra por nombre.</details>
5. ¿Qué pasa en un PC sin ninguna GPU?
   <details><summary>Respuesta</summary>CUDA y Vulkan no consiguen cargarse y se usa el build de CPU (que siempre se añade al final).</details>
