using System;

namespace LiveWall.Core.Services;

/// <summary>
/// Interfaz para la integración con el escritorio de Windows (WorkerW).
/// Permite reparentir una ventana de aplicación detrás de los íconos del escritorio,
/// haciendo que funcione como wallpaper animado.
/// </summary>
public interface IDesktopIntegrationService : IDisposable
{
    /// <summary>
    /// Indica si la ventana está integrada al escritorio (WorkerW).
    /// </summary>
    bool IsIntegrated { get; }

    /// <summary>
    /// Reparenta una ventana al escritorio de Windows (WorkerW), ocultándola detrás de los íconos.
    /// </summary>
    /// <param name="windowHandle">Manejador de ventana (HWND) de la aplicación a integrar.</param>
    /// <param name="coverFullScreen">Si es true, cubre toda el área del escritorio.</param>
    /// <returns>True si la integración se realizó correctamente.</returns>
    bool IntegrateToDesktop(IntPtr windowHandle, bool coverFullScreen = true);

    /// <summary>
    /// Restaura la ventana de WorkerW (quita el reparenting y devuelve bordes normales).
    /// </summary>
    /// <param name="windowHandle">Manejador de ventana (HWND) a restaurar.</param>
    void RestoreFromDesktop(IntPtr windowHandle);

    /// <summary>
    /// Refresca la capa del shell de Windows para que los íconos se muestren correctamente sobre el wallpaper.
    /// </summary>
    void RefreshShell();

    /// <summary>
    /// Obtiene (o crea) el handle del WorkerW para una pantalla específica.
    /// </summary>
    /// <param name="screenIndex">Índice de la pantalla (monitor).</param>
    /// <returns>Handle del WorkerW, o IntPtr.Zero si no se pudo obtener.</returns>
    IntPtr GetOrCreateWorkerW(int screenIndex = 0);

    /// <summary>
    /// Reparenta una ventana directamente a un WorkerW específico.
    /// Útil cuando la ventana ya existe (ej. WebView2) y hay que moverla al WorkerW.
    /// </summary>
    /// <param name="windowHandle">Manejador de ventana (HWND) a reparentar.</param>
    /// <param name="workerWHandle">Manejador del WorkerW destino.</param>
    /// <returns>True si el reparenting se realizó correctamente.</returns>
    bool ReparentToWorkerW(IntPtr windowHandle, IntPtr workerWHandle);
}