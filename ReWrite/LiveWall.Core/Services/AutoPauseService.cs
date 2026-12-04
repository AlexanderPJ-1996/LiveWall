using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LiveWall.Core.Interop;
using LiveWall.Core.Logging;
using Timer = System.Timers.Timer;
using ElapsedEventArgs = System.Timers.ElapsedEventArgs;

namespace LiveWall.Core.Services;

/// <summary>
/// Implementación de IAutoPauseService que monitorea la ventana en primer plano
/// y detecta si está en modo pantalla completa (cubre todo el monitor).
/// </summary>
public sealed class AutoPauseService : IAutoPauseService
{
    private readonly ILogService _log;
    private readonly IWallpaperService _wallpaperService;
    private readonly Timer _monitorTimer;
    private readonly object _lock = new();
    
    private bool _disposed;
    private bool _isMonitoring;
    private IntPtr _lastFullscreenHandle = IntPtr.Zero;
    private string? _lastFullscreenAppName;

    public bool IsMonitoring
    {
        get
        {
            lock (_lock) return _isMonitoring;
        }
        private set
        {
            lock (_lock) _isMonitoring = value;
        }
    }

    public bool IsFullscreenDetected { get; private set; }

    public event EventHandler<AutoPauseStateChangedEventArgs>? StateChanged;

    public AutoPauseService(IWallpaperService wallpaperService, ILogService? log = null)
    {
        _wallpaperService = wallpaperService ?? throw new ArgumentNullException(nameof(wallpaperService));
        _log = log ?? new FileLogService();

        _monitorTimer = new Timer(1000) // Comprobar cada 1 segundo
        {
            AutoReset = true,
            Enabled = false
        };
        _monitorTimer.Elapsed += OnMonitorTick;
    }

    public void StartMonitoring()
    {
        lock (_lock)
        {
            if (_isMonitoring || _disposed) return;
            _isMonitoring = true;
        }

        _monitorTimer.Start();
        _log.Info("Auto-pausa: monitoreo iniciado (intervalo 1s).");
    }

    public void StopMonitoring()
    {
        lock (_lock)
        {
            if (!_isMonitoring) return;
            _isMonitoring = false;
        }

        _monitorTimer.Stop();
        
        // Si estaba en fullscreen al parar, reanudar wallpaper
        if (IsFullscreenDetected)
        {
            ResumeWallpaper();
        }
        
        _log.Info("Auto-pausa: monitoreo detenido.");
    }

    private void OnMonitorTick(object? sender, ElapsedEventArgs e)
    {
        if (_disposed) return;

        try
        {
            CheckFullscreenState();
        }
        catch (Exception ex)
        {
            _log.Warn("Error en comprobación de auto-pausa.", ex);
        }
    }

    private void CheckFullscreenState()
    {
        var foregroundWindow = NativeMethods.GetForegroundWindow();
        if (foregroundWindow == IntPtr.Zero)
        {
            UpdateFullscreenState(false, IntPtr.Zero, null);
            return;
        }

        // Ignorar si es nuestra propia ventana de wallpaper
        if (IsOurWallpaperWindow(foregroundWindow))
        {
            return; // Mantener estado anterior
        }

        // Ignorar ventanas del sistema conocidas (Taskbar, Start, etc.)
        if (IsSystemWindow(foregroundWindow))
        {
            UpdateFullscreenState(false, IntPtr.Zero, null);
            return;
        }

        // Comprobar si la ventana cubre todo el monitor (pantalla completa real)
        bool isFullscreen = IsWindowFullscreen(foregroundWindow);
        string? appName = isFullscreen ? GetWindowAppName(foregroundWindow) : null;

        UpdateFullscreenState(isFullscreen, foregroundWindow, appName);
    }

    private void UpdateFullscreenState(bool isFullscreen, IntPtr windowHandle, string? appName)
    {
        bool stateChanged = false;

        lock (_lock)
        {
            if (isFullscreen != IsFullscreenDetected)
            {
                IsFullscreenDetected = isFullscreen;
                stateChanged = true;

                if (isFullscreen)
                {
                    _lastFullscreenHandle = windowHandle;
                    _lastFullscreenAppName = appName;
                    _log.Info($"Auto-pausa: pantalla completa detectada - {appName} (0x{windowHandle.ToInt64():X})");
                    PauseWallpaper();
                }
                else
                {
                    _log.Info($"Auto-pausa: pantalla completa finalizada - {_lastFullscreenAppName ?? "desconocida"}");
                    ResumeWallpaper();
                    _lastFullscreenHandle = IntPtr.Zero;
                    _lastFullscreenAppName = null;
                }
            }
            else if (isFullscreen && windowHandle != _lastFullscreenHandle)
            {
                // Cambió la app en fullscreen (ej: Alt+Tab entre juegos)
                _lastFullscreenHandle = windowHandle;
                _lastFullscreenAppName = appName;
                _log.Debug($"Auto-pausa: cambió app en fullscreen a {appName}");
            }
        }

        if (stateChanged)
        {
            StateChanged?.Invoke(this, new AutoPauseStateChangedEventArgs(isFullscreen, appName, windowHandle));
        }
    }

    private bool IsOurWallpaperWindow(IntPtr hWnd)
    {
        // Obtener el proceso dueño de la ventana
        NativeMethods.GetWindowThreadProcessId(hWnd, out var processId);
        var currentProcess = Process.GetCurrentProcess().Id;
        
        if (processId == currentProcess)
            return true;

        // También comprobar si es una ventana de mpv o webview que nosotros lanzamos
        var session = _wallpaperService.CurrentSession;
        if (session.MpvProcessId > 0 && processId == session.MpvProcessId)
            return true;
        if (session.WebViewProcessId > 0 && processId == session.WebViewProcessId)
            return true;

        return false;
    }

    private bool IsSystemWindow(IntPtr hWnd)
    {
        var className = GetClassName(hWnd);
        var knownSystemClasses = new[]
        {
            "Shell_TrayWnd",        // Taskbar
            "Shell_SecondaryTrayWnd",
            "DV2ControlHost",       // Centro de notificaciones Win10/11
            "Windows.UI.Core.CoreWindow", // Start menu, etc.
            "ApplicationFrameWindow",     // Apps UWP
            "WorkerW",              // WorkerW del escritorio
            "Progman"               // Program Manager
        };

        return knownSystemClasses.Any(c => c.Equals(className, StringComparison.OrdinalIgnoreCase));
    }

    private bool IsWindowFullscreen(IntPtr hWnd)
    {
        if (!NativeMethods.IsWindow(hWnd))
            return false;

        // Obtener rectángulo de la ventana
        if (!NativeMethods.GetWindowRect(hWnd, out var windowRect))
            return false;

        // Obtener rectángulo del monitor donde está la ventana
        var monitor = NativeMethods.MonitorFromWindow(hWnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return false;

        var monitorInfo = new NativeMethods.MONITORINFOEX
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>()
        };
        if (!NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
            return false;

        var monitorRect = monitorInfo.rcMonitor;

        // La ventana cubre todo el monitor (con pequeño margen de 2px para bordes invisibles)
        const int margin = 2;
        return windowRect.Left <= monitorRect.Left + margin &&
               windowRect.Top <= monitorRect.Top + margin &&
               windowRect.Right >= monitorRect.Right - margin &&
               windowRect.Bottom >= monitorRect.Bottom - margin;
    }

    private string? GetWindowAppName(IntPtr hWnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hWnd, out var processId);
            if (processId == 0) return "Desconocido";

            var process = Process.GetProcessById((int)processId);
            return process.ProcessName;
        }
        catch
        {
            return "Desconocido";
        }
    }

    private string GetClassName(IntPtr hWnd)
    {
        var buffer = new char[256];
        var len = NativeMethods.GetClassName(hWnd, buffer, buffer.Length);
        return len > 0 ? new string(buffer, 0, len) : string.Empty;
    }

    private void PauseWallpaper()
    {
        try
        {
            _wallpaperService.SetPaused(true);
        }
        catch (Exception ex)
        {
            _log.Error("Error pausando wallpaper por auto-pausa.", ex);
        }
    }

    private void ResumeWallpaper()
    {
        try
        {
            _wallpaperService.SetPaused(false);
        }
        catch (Exception ex)
        {
            _log.Error("Error reanudando wallpaper por auto-pausa.", ex);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopMonitoring();
        _monitorTimer.Dispose();
    }
}
