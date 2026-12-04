# Documentación técnica de LiveWall

Arquitectura, servicios y flujo de ejecución del rewrite en C#/.NET.

## Visión general

LiveWall es una aplicación WPF (net11.0-windows) dividida en dos proyectos:

| Proyecto | Responsabilidad |
|---|---|
| `LiveWall.Core` | Lógica pura: servicios, interop Win32, configuración, logging. Sin dependencias de UI (salvo WebView2). |
| `LiveWall.WPF` | Interfaz de usuario (WPF + WPF-UI), ViewModels (CommunityToolkit.Mvvm). |
| `LiveWall.Core.Tests` | Pruebas unitarias xUnit de la capa Core. |

La composición de servicios es manual en `LiveWall.WPF/AppServices.cs` (sin contenedor DI externo), inicializada en `App.OnStartup`.

## Flujo de aplicación de un wallpaper

### Video local (mpv + weebp)
1. `WallpaperService.ApplyVideo(path, screen)`:
   - Detiene el wallpaper anterior (`Stop()`).
   - Ejecuta `wp.exe run mpv "<archivo>" --input-ipc-server=\\.\pipe\mpvsocket --screen=N`.
   - Ejecuta `wp.exe add --wait --fullscreen --class mpv`.
   - Detecta el PID de mpv y conecta `NamedPipeMpvClient` al pipe IPC.
   - Obtiene el `ViewId` con `wp.exe ls` y reparenta la ventana al **WorkerW** (`DesktopIntegrationService.IntegrateToDesktop`) para que quede detrás de los iconos del escritorio.
   - Persiste la ruta en `CurrentWallpaperPath` y dispara `StateChanged`.

### URL web (WebView2 nativo con fallback)
1. `WallpaperService.ApplyWebAsync(url, screen)`:
   - Intenta `NativeWebViewHost` (ventana Win32 STA dedicada + `CoreWebView2Controller`).
   - Si WebView2 Runtime no está disponible, hace fallback a `LiteWebview.exe` vía weebp.
   - En ambos casos reparenta al WorkerW.

### Playlist EDL
- `ApplyPlaylist(path)` delega en `ApplyVideo`: mpv reproduce el `.edl` directamente.

## Servicios principales

### DesktopIntegrationService (Etapa 5)
- Busca `WorkerW`/`Progman` con `FindWindowEx`, envía `0x052C` a Progman para generar el WorkerW detrás de los iconos y hace `SetParent` de la ventana del wallpaper.
- `RestoreFromDesktop` deshace el reparenting.

### AutoPauseService (Etapa 6)
- `System.Timers.Timer` de 1 s que comprueba la ventana en primer plano (`GetForegroundWindow` + `GetWindowPlacement`/rect del monitor).
- Si hay fullscreen y la config lo permite → `Wallpaper.SetPaused(true)`; al salir → `false`.

### MouseToWallpaperService (Etapa 7)
- Hook global de ratón de bajo nivel (`WH_MOUSE_LL`) instalado en un hilo con bombeo de mensajes.
- Convierte coordenadas de pantalla a cliente de la ventana objetivo y le reenvía `WM_MOUSEMOVE`/botones con `PostMessage`.

### NativeWebViewHost (Etapa 8)
- Crea su propia ventana Win32 (RegisterClassEx/CreateWindowEx) en un hilo STA, hostea `CoreWebView2Controller` y ejecuta su propio message loop.
- Datos de usuario aislados en `Config/WebView2UserData`.

### PlaylistManager (Etapa 9)
- Parser de EDL v0 de mpv (`archivo,start,end`) y formato legacy (`--start=`, `--end=`, `--length=`).
- Navegación con modos loop/shuffle; eventos `ItemChanged`.

### StartupService (Etapa 10)
- Crea/borra `LiveWall.lnk` en la carpeta Startup del usuario con `IShellLink` (COM).
- El argumento del acceso directo es la ruta del último wallpaper para restaurarlo al arrancar.

### UpdaterService (Etapa 12)
- GitHub API `releases/latest`; compara versiones semánticas (`IsNewerVersion`, tolera prefijo `v`).
- Descarga el asset `.exe/.msi` con progreso y ejecuta el instalador.
- Comprobación automática cada 24 h desde `AppServices.Initialize` (fire-and-forget).

## Configuración

- `AppConfig` (PONO con defaults) ↔ `config.ini` (compatible con AutoWall original) + espejo `config.json`.
- `IniConfigService.SetValue<T>(name, value)` actualiza, guarda y dispara `ConfigChanged`.
- `AppServices.OnConfigChanged` reacciona en vivo a `AutoPauseFeature`, `PlaylistLoop`, `PlaylistShuffle` y `StartWithWindows`.
- `Tools/mpv/mpv.conf` se regenera desde la config al arrancar (`loop-file=inf` es imprescindible).

## Rutas (AppPaths)

- Modo portable: todo junto al ejecutable (`Config/`, `Logs/`, `VideosHere/`, `Tools/mpv/`, `Tools/weebp/`).
- Si no hay permisos de escritura, la configuración cae a `%LOCALAPPDATA%\LiveWall\Config`.

## Manejo de errores

- `App` registra handlers para `DispatcherUnhandledException`, `AppDomain.UnhandledException` y `UnobservedTaskException`; todo queda en `Config/Logs/`.

## Pruebas

```powershell
dotnet test ReWrite\LiveWall.Core.Tests\LiveWall.Core.Tests.csproj
```

Cobertura actual: `PlaylistManager` (navegación, loop/shuffle, reindexado), parser/guardado EDL round-trip, `IniConfigService` (load/save/SetValue/ResetToDefaults/eventos) y comparación de versiones del updater.

## Empaquetado

```powershell
# Portable (self-contained, carpeta zip-ready)
dotnet publish ReWrite\LiveWall.WPF\LiveWall.WPF.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=false -o publish\portable
```

El output debe llevar junto `Tools/mpv/mpv.exe`, `Tools/weebp/wp.exe` y opcionalmente `Tools/LiteWebview.exe`.

## Arquitectura final

- **Vídeo**: `mpv.exe --wid=<WorkerW>` se embebe como hijo del WorkerW. LiveWall NO
  reparenta ni estiliza el WorkerW (hacerlo corrompe Explorer/barra de tareas);
  solo `RefreshShell()` para que los iconos queden por encima.
- **Web**: `NativeWebViewHost` crea una ventana Win32 en un hilo STA dedicado con su
  propio message loop; se reparenta esa ventana (nunca el WorkerW) al WorkerW.
- **Ciclo de vida WebView2**: `WM_CLOSE` → `DestroyWindow` + `PostQuitMessage`;
  `Stop()` resetea todo el estado (hilo, hwnd, controller, sync context, TCS) para
  que el host sea reutilizable.
- **Protección del shell**: `DesktopIntegrationService` rechaza operar sobre
  `WorkerW` / `Progman` / `SHELLDLL_DefView`.
- **Config**: INI + JSON; restauración del último wallpaper al arrancar.
- **Límite conocido**: WorkerW único compartido (multi-monitor pendiente).