# LiveWall

Fondos de pantalla animados para Windows (Fork de AutoWall)

Fork de [AutoWall](https://github.com/SegoCode/AutoWall) reescrito en C#/.NET 11 (WPF) de AutoWall: fondos de pantalla animados en el escritorio de Windows, con vídeo (mpv embebido) y web (WebView2 nativo).

### Características

- 🎬 **Videos y GIFs** locales con mpv (loop infinito, decodificación por hardware, deband) — embed directo en WorkerW vía `--wid`.
- 🌐 **Wallpapers web**: cualquier URL con WebView2 nativo (sin fallbacks externos; WebView2 viene en Windows 10/11).
- ▶️ **YouTube**: pega una URL de YouTube y se convierte automáticamente a embed con autoplay/loop/mute.
- 📃 **Playlists EDL** de mpv con loop y shuffle.
- 🖥️ **Multi-monitor**: elige la pantalla donde aplicar el wallpaper.
- ⏸️ **Auto-pausa**: pausa el wallpaper cuando hay una ventana a pantalla completa (juegos, videos).
- 🖱️ **Mouse-to-wallpaper**: reenvía los eventos del ratón al wallpaper (interactivo).
- 🚀 **Inicio con Windows**: restaura el último wallpaper al arrancar.
- ⬇️ **Actualizador automático**: comprueba GitHub Releases cada 24 h e instala con un clic.
- ⚙️ **Editor visual de configuración**: ajusta volumen, hwdec, auto-pausa, pantallas, playlist loop/shuffle, etc.
- 👁 **Vista previa**: previsualiza un wallpaper antes de aplicarlo.

### Requisitos

- Windows 10/11 x64.
- .NET 11 Desktop Runtime (o usar la publicación self-contained).
- WebView2 Runtime (incluido en Windows 10/11; si falta, la app muestra el enlace de descarga).
- `mpv.exe` en `Tools/mpv/`.

### Instalación (portable, sin configuración)
1. Descarga el .7z de la release.
2. Descomprímelo en cualquier carpeta.
3. Ejecuta `LiveWall.exe`.

El .7z ya incluye `Tools/mpv/mpv.exe`, así que no hay que instalar nada manualmente.

### Opción A: Compilar desde código (desarrolladores)

```powershell

# Clonar repositorio:
git clone https://github.com/AlexanderPJ-1996/LiveWall.git
cd C:\<carpetas>...\LiveWall\ReWrite

# Restaurar nugets
dotnet restore

# Compilación (carpeta con LiveWall.slnx):

## Opición 1: Compilar y ejecutar | requiere runtime .NET 11
dotnet run --project ReWrite\LiveWall.WPF

## Opición 2: Publicar | requiere runtime .NET 11
dotnet publish -c Release -r win-x64

## Opición 3: Publicar self-contained | .NET auto-contenido, ejecución sin necesidad de runtime .NET 11
dotnet publish -c Release -r win-x64 --self-contained true

# Pruebas unitarias
dotnet test ReWrite\LiveWall.Core.Tests\LiveWall.Core.Tests.csproj

```

### Opción B: Usar binarios publicados

1. Descarga el ejecutable portable comprimido en .7z desde [Releases] (https://github.com/AlexanderPJ-1996/LiveWall/releases).
2. Descomprime el archivo (se recomienda 7-Zip) 
3. Ejecuta `LiveWall.exe`.
4. Copia tus videos a la carpeta `VideosHere/` (opcional) o escribe una ruta/URL directamente.

### Uso
- **Explorar**: elige un vídeo local (`.mp4`, `.webm`, `.gif`, …) o pega una URL.
- **Aplicar**: fija el fondo animado en el escritorio.
- **Reestablecer**: detiene el wallpaper y vuelve al fondo estático.
- Las URLs de YouTube (`watch?v=`, `youtu.be`, `shorts/`) se convierten al formato
  embed con autoplay/loop/mute.
- Extras: auto-pausa con apps a pantalla completa, mouse hacia el wallpaper,
  arranque con Windows y restauración del último fondo.

### Estructura del proyecto

```
ReWrite/
├── LiveWall.Core/            # Lógica (sin UI): servicios, interop, configuración
│   ├── Configuration/        # IConfigService, IniConfigService
│   ├── Helpers/              # AppPaths (rutas portable/AppData)
│   ├── Interop/              # NativeMethods (WorkerW, hooks, monitores)
│   ├── Logging/              # ILogService, FileLogService
│   ├── Models/               # AppConfig, PlaylistItem
│   └── Services/             # Wallpaper, Desktop, AutoPause, Mouse, Updater, ...
├── LiveWall.WPF/             # Interfaz (WPF + WPF-UI)
│   ├── ViewModels/           # InicioVM, SettingsVM (MVVM Toolkit)
│   └── Views/                # Inicio, Settings, Preview
└── LiveWall.Core.Tests/      # Pruebas unitarias (xUnit)
```

### Licencia

GPL-3.0. Ver [LICENSE](LICENSE).
