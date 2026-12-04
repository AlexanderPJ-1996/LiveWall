using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using LiveWall.Core.Configuration;
using LiveWall.Core.Logging;
using LiveWall.Core.Models;
using LiveWall.Core.Interop;

namespace LiveWall.Core.Services;

/// <summary>
/// Implementación de IWallpaperService que coordina mpv (vía --wid) y WebView2 nativo
/// para aplicar fondos de pantalla animados en el escritorio de Windows.
/// </summary>
public sealed class WallpaperService : IWallpaperService
{
    private readonly IProcessManager _processManager;
    private readonly ILogService _log;
    private readonly IConfigService _config;
    private readonly IDesktopIntegrationService _desktopIntegration;

    private WallpaperSession _session = new();
    private NamedPipeMpvClient? _pipeClient;
    private Process? _mpvProcess;
    private NativeWebViewHost? _nativeWebViewHost;
    private IntPtr _workerwHandle = IntPtr.Zero;
    private IntPtr _lastWindowHandle = IntPtr.Zero;

    public WallpaperSession CurrentSession => _session;
    public bool IsActive => _session.Type != WallpaperType.None;

    /// <summary>
    /// Host de WebView2 nativo (disponible cuando se usa wallpaper web).
    /// </summary>
    public NativeWebViewHost? NativeWebViewHost => _nativeWebViewHost;

    public event EventHandler<WallpaperStateChangedEventArgs>? StateChanged;

    public WallpaperService(
        IProcessManager processManager,
        ILogService log,
        IConfigService config,
        IDesktopIntegrationService desktopIntegration,
        NativeWebViewHost? nativeWebViewHost = null)
    {
        _processManager = processManager;
        _log = log;
        _config = config;
        _desktopIntegration = desktopIntegration;
        _nativeWebViewHost = nativeWebViewHost;
    }

    #region IWallpaperService

    /// <summary>
    /// Aplica un video/GIF como wallpaper en la pantalla indicada.
    /// Flujo:
    ///   1. Obtener handle del WorkerW para la pantalla (DesktopIntegrationService)
    ///   2. Lanzar mpv.exe con --wid=<WorkerW_HWND> --input-ipc-server=...
    ///   3. Conectar al pipe IPC para control (pausa, volumen, seek)
    /// </summary>
    public void ApplyVideo(string filePath, int screenIndex = 0)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("La ruta del archivo no puede estar vacía.", nameof(filePath));

        if (!File.Exists(filePath))
            throw new FileNotFoundException("El archivo de video no fue encontrado.", filePath);

        Stop(); // Limpiar wallpaper anterior

        _log.Info($"Aplicando video como wallpaper: {filePath} (pantalla {screenIndex})");

        var mpvDir = LiveWall.Core.Helpers.AppPaths.MpvDirectory;
        var mpvExe = Path.Combine(mpvDir, "mpv.exe");

        if (!File.Exists(mpvExe))
        {
            var msg = "No se encontró mpv.exe.\n\n" +
                      "Descargue mpv desde: https://github.com/mpv-player/mpv-build/releases\n" +
                      "Extraiga mpv.exe en: " + mpvDir;
            throw new FileNotFoundException(msg, mpvExe);
        }

        // 1. Obtener/crear WorkerW para la pantalla objetivo
        _workerwHandle = _desktopIntegration.GetOrCreateWorkerW(screenIndex);
        if (_workerwHandle == IntPtr.Zero)
        {
            _log.Error("No se pudo obtener WorkerW para la pantalla " + screenIndex);
            throw new InvalidOperationException("No se pudo acceder al WorkerW del escritorio.");
        }
        _log.Debug($"WorkerW handle para pantalla {screenIndex}: 0x{_workerwHandle.ToInt64():X}");

        // 2. Preparar argumentos de mpv con --wid (embed en WorkerW)
        var pipeName = @"\\.\pipe\mpvsocket";
        var pipeArg = $"--input-ipc-server={pipeName}";
        var widArg = $"--wid={_workerwHandle.ToInt64()}";
        var screenArg = screenIndex > 0 ? $" --screen={screenIndex}" : string.Empty;
        var loopArg = "--loop-file=inf";
        var hwdecArg = GetHwDecArg();
        var debandArg = _config.Config.MpvDeband ? "--deband=yes" : "--deband=no";
        var volumeArg = $"--volume={_config.Config.MpvVolume}";
        var noConfigArg = "--no-config"; // Usamos args programáticos, no mpv.conf

        var args = $"{noConfigArg} {widArg} {pipeArg} {loopArg} {hwdecArg} {debandArg} {volumeArg}{screenArg} \"{filePath}\"";

        // Cambiar al directorio de mpv (para que encuentre shaders, scripts, etc.)
        var originalDir = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = mpvDir;

            _log.Debug($"Ejecutando: {mpvExe} {args}");
            _mpvProcess = StartTrackedProcess(mpvExe, args, mpvDir);

            // Pequeña espera para que mpv inicie y cree el pipe
            Thread.Sleep(800);
        }
        finally
        {
            Environment.CurrentDirectory = originalDir;
        }

        // Obtener el PID real de mpv
        var mpvPid = _mpvProcess?.Id ?? 0;
        if (mpvPid > 0)
            _log.Debug($"PID de mpv detectado: {mpvPid}");
        else
            _log.Warn("No se pudo detectar el PID de mpv (auto-pausa y mouse-to-wallpaper pueden no funcionar).");

        // 3. Conectar al pipe de mpv para control IPC
        _pipeClient = new NamedPipeMpvClient(_log);
        if (!_pipeClient.Connect())
        {
            _log.Warn("No se pudo conectar al pipe IPC de mpv. El wallpaper se aplicará pero no se podrá controlar (pausa/volumen).");
        }

        // 4. mpv con --wid ya crea su ventana como hijo del WorkerW automáticamente.
        // NO llamar a IntegrateToDesktop(_workerwHandle) porque eso modificaría el WorkerW del shell
        // y corrompería Explorer/barra de tareas.
        // Solo refrescar el shell para asegurar que los iconos queden por encima del video.
        _desktopIntegration.RefreshShell();
        
        // IMPORTANTE: _lastWindowHandle NO debe ser el WorkerW (es ventana del shell).
        // Para video, no hay una ventana nuestra que restaurar; mpv gestiona su propia ventana.
        // Lo dejamos en Zero para que Stop() no intente restaurar nada del WorkerW.
        _lastWindowHandle = IntPtr.Zero;

        _session = new WallpaperSession
        {
            Type = WallpaperType.Video,
            Source = filePath,
            ScreenIndex = screenIndex,
            IsFullscreen = true,
            StartedAt = DateTime.Now,
            MpvProcessId = mpvPid,
            WebViewProcessId = 0
        };

        StateChanged?.Invoke(this, new WallpaperStateChangedEventArgs(true, null, WallpaperType.Video, filePath));
        _log.Info("Video aplicado como wallpaper correctamente.");

        // Persistir ruta para restauración al inicio
        _config.Config.CurrentWallpaperPath = filePath;
        _config.Save();
    }

    /// <summary>
    /// Aplica una URL web como wallpaper (YouTube, Shadertoy, etc.).
    /// Usa WebView2 nativo exclusivamente. Requiere WebView2 Runtime (incluido en Windows 10/11 o instalable).
    /// Flujo:
    ///   1. Crear ventana oculta nativa y hostear WebView2 en thread UI dedicado (NativeWebViewHost)
    ///   2. Reparentar al WorkerW (detrás de los íconos del escritorio)
    /// </summary>
    public void ApplyWeb(string url, int screenIndex = 0)
    {
        ApplyWebAsync(url, screenIndex).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Variante asíncrona de <see cref="ApplyWeb"/>.
    /// </summary>
    public async Task ApplyWebAsync(string url, int screenIndex = 0)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("La URL no puede estar vacía.", nameof(url));

        Stop();

        _log.Info($"Aplicando web como wallpaper: {url} (pantalla {screenIndex})");

        if (_nativeWebViewHost == null)
        {
            throw new InvalidOperationException(
                "WebView2 host no está disponible. " +
                "Asegúrese de que Microsoft.Web.WebView2 esté instalado y la aplicación se inicializó correctamente.");
        }

        try
        {
            var success = await _nativeWebViewHost.StartAsync(url).ConfigureAwait(false);
            if (!success || !_nativeWebViewHost.IsReady)
            {
                throw new InvalidOperationException("WebView2 no se pudo inicializar. Verifique que WebView2 Runtime esté instalado.");
            }

            // Esperar breve a que la página cargue
            await Task.Delay(1500).ConfigureAwait(false);

            // Obtener el handle de la ventana nativa para integrar al WorkerW
            var hwnd = _nativeWebViewHost.WindowHandle;
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                throw new InvalidOperationException("WebView2 no creó una ventana válida.");
            }

            // Obtener/crear WorkerW para la pantalla objetivo
            _workerwHandle = _desktopIntegration.GetOrCreateWorkerW(screenIndex);
            if (_workerwHandle == IntPtr.Zero)
            {
                throw new InvalidOperationException("No se pudo acceder al WorkerW del escritorio.");
            }

            // Reparentar la ventana WebView2 al WorkerW
            if (!_desktopIntegration.ReparentToWorkerW(hwnd, _workerwHandle))
            {
                throw new InvalidOperationException("No se pudo reparentar WebView2 al WorkerW.");
            }

            _lastWindowHandle = hwnd;
            _log.Info($"Ventana WebView2 0x{hwnd.ToInt64():X} reparentada a WorkerW 0x{_workerwHandle.ToInt64():X} correctamente.");

            _session = new WallpaperSession
            {
                Type = WallpaperType.Web,
                Source = url,
                ScreenIndex = screenIndex,
                IsFullscreen = true,
                StartedAt = DateTime.Now,
                MpvProcessId = 0,
                WebViewProcessId = 0 // WebView2 corre dentro del proceso de LiveWall
            };

            StateChanged?.Invoke(this, new WallpaperStateChangedEventArgs(true, null, WallpaperType.Web, url));
            _log.Info("WebView2 aplicado como wallpaper correctamente.");
        }
        catch (Exception ex)
        {
            _log.Error("Error aplicando web wallpaper", ex);
            try { _nativeWebViewHost?.Stop(); } catch { /* ignore */ }
            throw;
        }

        // Persistir URL para restauración al inicio
        _config.Config.CurrentWallpaperPath = url;
        _config.Save();
    }

    /// <summary>
    /// Aplica una playlist EDL de mpv.
    /// El archivo .edl lo reproduce mpv directamente.
    /// </summary>
    public void ApplyPlaylist(string playlistPath, int screenIndex = 0)
    {
        if (string.IsNullOrWhiteSpace(playlistPath))
            throw new ArgumentException("La ruta del playlist no puede estar vacía.", nameof(playlistPath));

        if (!File.Exists(playlistPath))
            throw new FileNotFoundException("El archivo de playlist .edl no fue encontrado.", playlistPath);

        // mpv reproduce el EDL directamente.
        ApplyVideo(playlistPath, screenIndex);

        // ApplyVideo dejó la sesión como Video; la reclasificamos como Playlist.
        _session.Type = WallpaperType.Playlist;
        _log.Info($"Playlist EDL aplicada: {playlistPath}");
    }

    /// <summary>
    /// Aplica una playlist en memoria, guardándola primero en el .edl configurado.
    /// </summary>
    public void ApplyPlaylist(PlaylistManager playlist, int screenIndex = 0)
    {
        if (playlist == null) throw new ArgumentNullException(nameof(playlist));
        if (playlist.Count == 0) throw new InvalidOperationException("La playlist está vacía.");

        var target = LiveWall.Core.Helpers.AppPaths.PlaylistFilePath;
        if (!playlist.Save(target))
            throw new IOException($"No se pudo guardar la playlist en {target}.");

        ApplyPlaylist(target, screenIndex);
    }

    /// <summary>
    /// Detiene el wallpaper actual, mata procesos relacionados y limpia la sesión.
    /// </summary>
    public void Stop()
    {
        // Restaurar la ventana desde WorkerW aunque la sesión ya esté inactiva.
        if (_lastWindowHandle != IntPtr.Zero)
        {
            try { _desktopIntegration.RestoreFromDesktop(_lastWindowHandle); } catch { /* ignore */ }
            _lastWindowHandle = IntPtr.Zero;
        }

        if (!IsActive)
            return;

        _log.Info("Deteniendo wallpaper actual...");

        // Enviar quit a mpv vía pipe si está conectado
        if (_pipeClient != null && _pipeClient.IsConnected)
        {
            try { _pipeClient.Quit(); } catch { /* ignore */ }
            _pipeClient.Disconnect();
            _pipeClient.Dispose();
            _pipeClient = null;
        }

        // Matar procesos relacionados (mpv, etc.)
        _processManager.KillAllLiveWallProcesses();

        // Detener el host de WebView2 nativo (si estaba en uso)
        try { _nativeWebViewHost?.Stop(); } catch { /* ignore */ }

        // Limpiar referencias de procesos
        _mpvProcess?.Dispose();
        _mpvProcess = null;

        var previousType = _session.Type;
        var previousSource = _session.Source;

        _session = new WallpaperSession
        {
            Type = WallpaperType.None,
            Source = string.Empty,
            ScreenIndex = 0,
            IsFullscreen = false,
            StartedAt = DateTime.MinValue
        };

        StateChanged?.Invoke(this, new WallpaperStateChangedEventArgs(false, previousType, WallpaperType.None, previousSource));
        _log.Info("Wallpaper detenido.");
    }

    /// <summary>
    /// Pausa o reanuda el wallpaper actual.
    /// Video/EDL: vía mpv IPC. Web: vía WebView2 (pausa/reanuda video/audio de la página).
    /// </summary>
    public void SetPaused(bool paused)
    {
        // Web con WebView2 nativo
        if (_session.Type == WallpaperType.Web && _nativeWebViewHost != null && _nativeWebViewHost.IsReady)
        {
            if (paused) _nativeWebViewHost.Pause();
            else _nativeWebViewHost.Resume();
            _log.Info($"WebView2 {(paused ? "pausado" : "reanudado")}");
            return;
        }

        // Video/EDL vía mpv IPC
        if (_pipeClient != null && _pipeClient.IsConnected)
        {
            _pipeClient.SetPaused(paused);
            _log.Info($"mpv {(paused ? "pausado" : "reanudado")}");
        }
        else
        {
            _log.Warn("No hay conexión IPC con mpv para pausar/reanudar.");
        }
    }

    #endregion

    #region Helpers privados

    private string GetHwDecArg()
    {
        return _config.Config.MpvHwDec switch
        {
            "auto" => "--hwdec=auto",
            "d3d11" => "--hwdec=d3d11",
            "dxva2" => "--hwdec=dxva2",
            "none" => "--hwdec=no",
            _ => "--hwdec=auto"
        };
    }

    /// <summary>
    /// Inicia un proceso y lo registra para seguimiento (mpv).
    /// </summary>
    private Process? StartTrackedProcess(string fileName, string arguments, string workingDirectory)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            var process = Process.Start(psi);
            if (process == null) return null;

            _log.Debug($"Proceso iniciado: {fileName} (PID: {process.Id})");

            // Leer salida de forma asíncrona para no bloquear
            _ = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();

            return process;
        }
        catch (Exception ex)
        {
            _log.Error($"Error al iniciar proceso: {fileName} {arguments}", ex);
            return null;
        }
    }

    #endregion
}