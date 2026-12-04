using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LiveWall.Core.Configuration;
using LiveWall.Core.Interop;
using LiveWall.Core.Logging;

namespace LiveWall.Core.Services;

/// <summary>
/// Implementación de IMouseToWallpaperService que usa un hook global de ratón (WH_MOUSE_LL)
/// para capturar eventos de ratón y reenviarlos a la ventana del wallpaper (mpv o webview).
/// </summary>
public sealed class MouseToWallpaperService : IMouseToWallpaperService
{
    private readonly ILogService _log;
    private readonly IWallpaperService _wallpaperService;
    private readonly IDesktopIntegrationService _desktopIntegration;
    private readonly IConfigService _config;

    private bool _disposed;
    private bool _isActive;
    private IntPtr _hookHandle = IntPtr.Zero;
    private NativeMethods.HookProc? _hookProc;
    private IntPtr _lastTargetWindow = IntPtr.Zero;

    public bool IsActive => _isActive;

    public event EventHandler<MouseToWallpaperStateChangedEventArgs>? StateChanged;

    public MouseToWallpaperService(
        IWallpaperService wallpaperService,
        IDesktopIntegrationService desktopIntegration,
        IConfigService config,
        ILogService? log = null)
    {
        _wallpaperService = wallpaperService ?? throw new ArgumentNullException(nameof(wallpaperService));
        _desktopIntegration = desktopIntegration ?? throw new ArgumentNullException(nameof(desktopIntegration));
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _log = log ?? new FileLogService();

        // Mantener referencia al delegate para que no sea recolectado por GC
        _hookProc = HookCallback;
    }

    public void Start()
    {
        if (_isActive || _disposed) return;

        // Solo activar si la config lo permite y hay un wallpaper activo
        if (!_config.Config.MouseToWallpaper)
        {
            _log.Debug("MouseToWallpaper: deshabilitado por configuración.");
            return;
        }

        if (!_wallpaperService.IsActive)
        {
            _log.Debug("MouseToWallpaper: no hay wallpaper activo.");
            return;
        }

        // Obtener la ventana objetivo (mpv o webview)
        var targetWindow = GetTargetWindowHandle();
        if (targetWindow == IntPtr.Zero)
        {
            _log.Warn("MouseToWallpaper: no se encontró ventana objetivo para reenviar eventos.");
            return;
        }

        _lastTargetWindow = targetWindow;

        // Instalar hook global de ratón
        if (_hookProc == null)
        {
            _log.Error("MouseToWallpaper: hook del ratón no inicializado.");
            return;
        }

        _hookHandle = NativeMethods.SetWindowsHookEx(
            NativeMethods.WH_MOUSE_LL,
            _hookProc,
            IntPtr.Zero,
            0);

        if (_hookHandle == IntPtr.Zero)
        {
            var err = Marshal.GetLastWin32Error();
            _log.Error($"MouseToWallpaper: falló SetWindowsHookEx. Error: {err}");
            return;
        }

        _isActive = true;
        _log.Info($"MouseToWallpaper: activado, reenviando a ventana 0x{targetWindow.ToInt64():X}");
        StateChanged?.Invoke(this, new MouseToWallpaperStateChangedEventArgs(true, targetWindow));
    }

    public void Stop()
    {
        if (!_isActive) return;

        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }

        _isActive = false;
        _lastTargetWindow = IntPtr.Zero;
        _log.Info("MouseToWallpaper: desactivado.");
        StateChanged?.Invoke(this, new MouseToWallpaperStateChangedEventArgs(false));
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _isActive && _lastTargetWindow != IntPtr.Zero)
        {
            try
            {
                var ms = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                var msg = (uint)wParam;

                // Reenviar el mensaje a la ventana del wallpaper
                ForwardMouseMessage(msg, ms);
            }
            catch (Exception ex)
            {
                _log.Warn("Error en hook de ratón.", ex);
            }
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private void ForwardMouseMessage(uint msg, NativeMethods.MSLLHOOKSTRUCT ms)
    {
        if (_lastTargetWindow == IntPtr.Zero || !NativeMethods.IsWindow(_lastTargetWindow))
            return;

        // Coordenadas del cursor en pantalla
        var pt = new NativeMethods.POINT { X = ms.pt.X, Y = ms.pt.Y };

        // Convertir a coordenadas cliente de la ventana objetivo
        NativeMethods.ScreenToClient(_lastTargetWindow, ref pt);

        // Preparar lParam con coordenadas cliente (LOWORD = x, HIWORD = y)
        var lParam = (IntPtr)((pt.Y << 16) | (pt.X & 0xFFFF));

        // wParam para mensajes de ratón (botones, teclas modificadoras)
        var wParam = IntPtr.Zero;
        switch (msg)
        {
            case NativeMethods.WM_LBUTTONDOWN:
            case NativeMethods.WM_LBUTTONUP:
            case NativeMethods.WM_LBUTTONDBLCLK:
            case NativeMethods.WM_RBUTTONDOWN:
            case NativeMethods.WM_RBUTTONUP:
            case NativeMethods.WM_RBUTTONDBLCLK:
            case NativeMethods.WM_MBUTTONDOWN:
            case NativeMethods.WM_MBUTTONUP:
            case NativeMethods.WM_MBUTTONDBLCLK:
            case NativeMethods.WM_XBUTTONDOWN:
            case NativeMethods.WM_XBUTTONUP:
            case NativeMethods.WM_XBUTTONDBLCLK:
                // Para botones, wParam indica teclas modificadoras (MK_CONTROL, MK_SHIFT, etc.)
                wParam = (IntPtr)ms.mouseData;
                break;
            case NativeMethods.WM_MOUSEWHEEL:
            case NativeMethods.WM_MOUSEHWHEEL:
                // mouseData contiene el delta del scroll
                wParam = (IntPtr)ms.mouseData;
                break;
        }

        // Enviar mensaje a la ventana del wallpaper
        NativeMethods.PostMessage(_lastTargetWindow, msg, wParam, lParam);

        // Para WM_MOUSEMOVE, también enviar WM_NCHITTEST si la ventana no tiene foco
        if (msg == NativeMethods.WM_MOUSEMOVE)
        {
            // Opcional: forzar hit-test para hover effects
        }
    }

    private IntPtr GetTargetWindowHandle()
    {
        var session = _wallpaperService.CurrentSession;

        // Si es WebView2 nativo, usar su WindowHandle directamente
        if (session.Type == WallpaperType.Web && session.WebViewProcessId == 0)
        {
            // Esta es la señal de que es WebView2 nativo (sin proceso externo)
            if (_wallpaperService is WallpaperService ws)
            {
                var host = ws.NativeWebViewHost;
                if (host != null && host.IsReady)
                {
                    var hwnd = host.WindowHandle;
                    if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                        return hwnd;
                }
            }
        }

        // Si tenemos el proceso ID, buscar su ventana principal
        if (session.MpvProcessId > 0)
        {
            var hwnd = FindMainWindowByProcessId(session.MpvProcessId, "mpv");
            if (hwnd != IntPtr.Zero) return hwnd;
        }

        if (session.WebViewProcessId > 0)
        {
            var hwnd = FindMainWindowByProcessId(session.WebViewProcessId, "litewebview");
            if (hwnd != IntPtr.Zero) return hwnd;
        }

        return IntPtr.Zero;
    }

    private static IntPtr FindMainWindowByProcessId(int processId, string windowClassHint)
    {
        IntPtr result = IntPtr.Zero;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            NativeMethods.GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == (uint)processId)
            {
                var className = GetClassName(hWnd);
                // Buscar ventana que coincida o sea visible
                if (className.Contains(windowClassHint, StringComparison.OrdinalIgnoreCase) ||
                    NativeMethods.IsWindowVisible(hWnd))
                {
                    result = hWnd;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);

        return result;
    }

    private static string GetClassName(IntPtr hWnd)
    {
        var buffer = new char[256];
        var len = NativeMethods.GetClassName(hWnd, buffer, buffer.Length);
        return len > 0 ? new string(buffer, 0, len) : string.Empty;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Stop();
    }
}
