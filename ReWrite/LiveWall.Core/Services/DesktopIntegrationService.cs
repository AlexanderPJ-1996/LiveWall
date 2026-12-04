using System;
using System.Runtime.InteropServices;
using LiveWall.Core.Interop;
using LiveWall.Core.Logging;

namespace LiveWall.Core.Services;

/// <summary>
/// Implementación de IDesktopIntegrationService que usa P/Invoke a user32.dll y shell32.dll
/// para reparentir ventanas al WorkerW de Windows (detrás de los íconos del escritorio).
/// </summary>
public sealed class DesktopIntegrationService : IDesktopIntegrationService
{
    private readonly ILogService _log;
    private bool _disposed;

    private IntPtr _workerWHandle = IntPtr.Zero;
    private IntPtr _lastParentedWindow = IntPtr.Zero;

    public bool IsIntegrated =>
        _lastParentedWindow != IntPtr.Zero && NativeMethods.IsWindow(_lastParentedWindow);

    public DesktopIntegrationService(ILogService? log = null)
    {
        _log = log ?? new FileLogService();

        // Resolución diferida: si Explorer aún no ha creado el WorkerW, se reintenta al integrar.
        if (TryResolveWorkerW(out var workerW))
        {
            _workerWHandle = workerW;
            _log.Debug($"WorkerW localizado: 0x{workerW.ToInt64():X}");
        }
        else
        {
            _log.Warn("No se pudo localizar WorkerW al iniciar. Se reintentará al aplicar el wallpaper.");
        }
    }

    #region Resolución de WorkerW

    /// <summary>
    /// Obtiene (o crea) el handle del WorkerW que queda detrás de los íconos del escritorio.
    /// </summary>
    private bool TryResolveWorkerW(out IntPtr workerW)
    {
        workerW = IntPtr.Zero;

        // Si el handle cacheado sigue siendo válido, reutilizarlo.
        if (_workerWHandle != IntPtr.Zero && NativeMethods.IsWindow(_workerWHandle))
        {
            workerW = _workerWHandle;
            return true;
        }

        // Método 1: localizar el WorkerW que acompaña a SHELLDLL_DefView.
        workerW = FindWorkerWViaDefView();
        if (workerW != IntPtr.Zero) return true;

        // Método 2: pedir a Progman que cree la capa WorkerW (mensaje 0x052C) y reintentar.
        var progman = NativeMethods.FindWindow("Progman", null);
        if (progman != IntPtr.Zero)
        {
            NativeMethods.SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _);
            workerW = FindWorkerWViaDefView();
            if (workerW != IntPtr.Zero) return true;

            // Método 3: fallback directo sobre Progman.
            workerW = NativeMethods.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            if (workerW != IntPtr.Zero) return true;
        }

        return false;
    }

    /// <summary>
    /// Recorre las ventanas de nivel superior buscando la que contiene SHELLDLL_DefView
    /// y devuelve la WorkerW hermana que queda justo detrás (donde se pinta el wallpaper).
    /// </summary>
    private static IntPtr FindWorkerWViaDefView()
    {
        IntPtr result = IntPtr.Zero;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            var shellView = NativeMethods.FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero)
                return true;

            var workerW = NativeMethods.FindWindowEx(IntPtr.Zero, hWnd, "WorkerW", null);
            if (workerW != IntPtr.Zero)
            {
                result = workerW;
                return false; // detener la enumeración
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

    /// <summary>
    /// Indica si la ventana ya está reparentida a una capa de escritorio (WorkerW/Progman).
    /// </summary>
    private static bool IsParentedToDesktop(IntPtr hWnd)
    {
        var parent = NativeMethods.GetParent(hWnd);
        if (parent == IntPtr.Zero) return false;

        var className = GetClassName(parent);
        return className.Equals("WorkerW", StringComparison.OrdinalIgnoreCase)
            || className.Equals("Progman", StringComparison.OrdinalIgnoreCase);
    }

    #endregion

    #region IDesktopIntegrationService

    /// <summary>
    /// Integra una ventana al escritorio (detrás de los íconos) y la ajusta al área visible.
    /// </summary>
    public bool IntegrateToDesktop(IntPtr windowHandle, bool coverFullScreen = true)
    {
        if (windowHandle == IntPtr.Zero || !NativeMethods.IsWindow(windowHandle))
        {
            _log.Warn("IntegrateToDesktop: handle de ventana inválido.");
            return false;
        }

        // PROTECCIÓN: nunca operar sobre ventanas del shell (WorkerW, Progman, SHELLDLL_DefView).
        // Modificar el WorkerW corrompe Explorer/barra de tareas.
        if (IsDesktopShellWindow(windowHandle))
        {
            _log.Error($"IntegrateToDesktop: RECHAZADO - la ventana 0x{windowHandle.ToInt64():X} es una ventana del shell (WorkerW/Progman/SHELLDLL_DefView). No se debe reparentear/estilizar.");
            return false;
        }

        try
        {
            var alreadyParented = IsParentedToDesktop(windowHandle);

            if (!alreadyParented)
            {
                if (!TryResolveWorkerW(out var workerW))
                {
                    _log.Warn("WorkerW no disponible. No se puede integrar al escritorio.");
                    return false;
                }

                _workerWHandle = workerW;

                var previousParent = NativeMethods.SetParent(windowHandle, workerW);
                if (previousParent == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
                {
                    _log.Error(
                        $"SetParent falló para ventana 0x{windowHandle.ToInt64():X} a WorkerW 0x{workerW.ToInt64():X}. " +
                        $"Error: {Marshal.GetLastWin32Error()}");
                    return false;
                }

                _log.Debug($"Ventana 0x{windowHandle.ToInt64():X} reparentida a WorkerW 0x{workerW.ToInt64():X}");
            }
            else
            {
                _log.Debug($"Ventana 0x{windowHandle.ToInt64():X} ya estaba integrada al escritorio.");
            }

            // Quitar bordes/estilos de ventana normal.
            RemoveWindowBorders(windowHandle);

            // Cubrir el área del escritorio virtual (todos los monitores).
            if (coverFullScreen)
            {
                var bounds = GetDesktopBounds();
                NativeMethods.SetWindowPos(
                    windowHandle,
                    IntPtr.Zero,
                    bounds.Left,
                    bounds.Top,
                    bounds.Width,
                    bounds.Height,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);
            }

            _lastParentedWindow = windowHandle;

            // Refrescar la capa del shell para que los íconos queden por encima.
            RefreshShell();

            _log.Info($"Ventana 0x{windowHandle.ToInt64():X} integrada al escritorio (WorkerW) correctamente.");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error($"Error integrando ventana 0x{windowHandle.ToInt64():X} al escritorio.", ex);
            return false;
        }
    }

    /// <summary>
    /// Restaura una ventana quitando el reparenting a WorkerW.
    /// </summary>
    public void RestoreFromDesktop(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero || IsDesktopShellWindow(windowHandle)) return;

        try
        {
            if (_lastParentedWindow == windowHandle)
            {
                NativeMethods.SetParent(windowHandle, IntPtr.Zero);
                _lastParentedWindow = IntPtr.Zero;
                _log.Debug($"Ventana 0x{windowHandle.ToInt64():X} restaurada desde WorkerW.");
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"No se pudo restaurar ventana 0x{windowHandle.ToInt64():X} desde WorkerW.", ex);
        }
    }

    /// <summary>
    /// Refresca la capa del shell de Windows (SHChangeNotify).
    /// </summary>
    public void RefreshShell()
    {
        try
        {
            NativeMethods.SHChangeNotify(
                NativeMethods.SHCNE_ASSOCCHANGED,
                0x0,
                IntPtr.Zero,
                IntPtr.Zero);
            _log.Debug("Shell refrescado (SHChangeNotify).");
        }
        catch (Exception ex)
        {
            _log.Warn("No se pudo refrescar el shell.", ex);
        }
    }

    /// <summary>
    /// Obtiene (o crea) el handle del WorkerW para una pantalla específica.
    /// </summary>
    public IntPtr GetOrCreateWorkerW(int screenIndex = 0)
    {
        // Por ahora usamos el WorkerW principal (multi-monitor real requiere WorkerW por pantalla)
        // Si screenIndex > 0, se podría buscar WorkerW específico, pero el WorkerW principal cubre el escritorio virtual.
        if (_workerWHandle != IntPtr.Zero && NativeMethods.IsWindow(_workerWHandle))
            return _workerWHandle;

        if (TryResolveWorkerW(out var workerW))
        {
            _workerWHandle = workerW;
            _log.Debug($"WorkerW localizado para pantalla {screenIndex}: 0x{workerW.ToInt64():X}");
            return workerW;
        }

        _log.Error($"No se pudo obtener WorkerW para pantalla {screenIndex}");
        return IntPtr.Zero;
    }

    /// <summary>
    /// Reparenta una ventana directamente a un WorkerW específico.
    /// Útil cuando la ventana ya existe (ej. WebView2) y hay que moverla al WorkerW.
    /// </summary>
    public bool ReparentToWorkerW(IntPtr windowHandle, IntPtr workerWHandle)
    {
        if (windowHandle == IntPtr.Zero || !NativeMethods.IsWindow(windowHandle))
        {
            _log.Warn("ReparentToWorkerW: handle de ventana inválido.");
            return false;
        }

        if (workerWHandle == IntPtr.Zero || !NativeMethods.IsWindow(workerWHandle))
        {
            _log.Warn("ReparentToWorkerW: handle de WorkerW inválido.");
            return false;
        }

        if (IsDesktopShellWindow(windowHandle) || IsDesktopShellWindow(workerWHandle))
        {
            _log.Error("ReparentToWorkerW: RECHAZADO - handle del shell.");
            return false;
        }

        try
        {
            var alreadyParented = IsParentedToDesktop(windowHandle);

            if (!alreadyParented)
            {
                var previousParent = NativeMethods.SetParent(windowHandle, workerWHandle);
                if (previousParent == IntPtr.Zero && Marshal.GetLastWin32Error() != 0)
                {
                    _log.Error(
                        $"SetParent falló para ventana 0x{windowHandle.ToInt64():X} a WorkerW 0x{workerWHandle.ToInt64():X}. " +
                        $"Error: {Marshal.GetLastWin32Error()}");
                    return false;
                }

                _log.Debug($"Ventana 0x{windowHandle.ToInt64():X} reparentida a WorkerW 0x{workerWHandle.ToInt64():X}");
            }
            else
            {
                _log.Debug($"Ventana 0x{windowHandle.ToInt64():X} ya estaba integrada al escritorio.");
            }

            // Quitar bordes/estilos de ventana normal.
            RemoveWindowBorders(windowHandle);

            // Cubrir el área del escritorio virtual.
            var bounds = GetDesktopBounds();
            NativeMethods.SetWindowPos(
                windowHandle,
                IntPtr.Zero,
                bounds.Left,
                bounds.Top,
                bounds.Width,
                bounds.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);

            _lastParentedWindow = windowHandle;

            // Refrescar la capa del shell para que los íconos queden por encima.
            RefreshShell();

            _log.Info($"Ventana 0x{windowHandle.ToInt64():X} reparentada a WorkerW 0x{workerWHandle.ToInt64():X} correctamente.");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error($"Error reparentando ventana 0x{windowHandle.ToInt64():X} a WorkerW.", ex);
            return false;
        }
    }

    #endregion

    #region Helpers privados
    /// <summary>
    /// Determina si un HWND pertenece al shell de Windows (WorkerW, Progman o SHELLDLL_DefView).
    /// Operar sobre estas ventanas corrompe Explorer/barra de tareas, así que se rechazan.
    /// </summary>
    private static Boolean IsDesktopShellWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
            return false;

        Char[] buffer = new Char[256];
        Int32 len = NativeMethods.GetClassName(hWnd, buffer, buffer.Length);
        if (len <= 0)
            return false;

        String className = new(buffer, 0, len);

        return className.Equals("WorkerW", StringComparison.OrdinalIgnoreCase) || 
            className.Equals("Progman", StringComparison.OrdinalIgnoreCase) || 
            className.Equals("SHELLDLL_DefView", StringComparison.OrdinalIgnoreCase);
    }

    private static void RemoveWindowBorders(IntPtr hWnd)
    {
        // Quitar WS_CAPTION y WS_THICKFRAME.
        var style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
        style &= ~((int)(NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME));
        NativeMethods.SetWindowLong(hWnd, NativeMethods.GWL_STYLE, style);

        // Quitar WS_EX_APPWINDOW, agregar WS_EX_TOOLWINDOW (no aparece en Alt+Tab).
        var exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
        exStyle &= ~(int)NativeMethods.WS_EX_APPWINDOW;
        exStyle |= (int)NativeMethods.WS_EX_TOOLWINDOW;
        NativeMethods.SetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE, exStyle);

        // Aplicar los cambios de frame.
        NativeMethods.SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED);
    }

    /// <summary>
    /// Devuelve el rectángulo que abarca todos los monitores (escritorio virtual).
    /// </summary>
    private NativeMethods.RECT GetDesktopBounds()
    {
        var x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        var y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        var width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        var height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

        if (width <= 0 || height <= 0)
        {
            // Fallback: rectángulo del WorkerW o de la pantalla primaria.
            if (_workerWHandle != IntPtr.Zero && NativeMethods.GetWindowRect(_workerWHandle, out var workerRect))
                return workerRect;

            return new NativeMethods.RECT
            {
                Left = 0,
                Top = 0,
                Right = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN),
                Bottom = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN)
            };
        }

        return new NativeMethods.RECT { Left = x, Top = y, Right = x + width, Bottom = y + height };
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_lastParentedWindow != IntPtr.Zero)
        {
            try
            {
                RestoreFromDesktop(_lastParentedWindow);
            } 
            catch { /* ignore */ }
        }
    }
}
