using System;

namespace LiveWall.Core.Services;

/// <summary>
/// Interfaz para el servicio de auto-pausa: detecta aplicaciones en pantalla completa
/// (juegos, reproductores, etc.) y pausa/reanuda el wallpaper automáticamente.
/// </summary>
public interface IAutoPauseService : IDisposable
{
    /// <summary>
    /// Indica si el servicio está activo y monitoreando.
    /// </summary>
    bool IsMonitoring { get; }

    /// <summary>
    /// Indica si actualmente hay una aplicación en pantalla completa detectada.
    /// </summary>
    bool IsFullscreenDetected { get; }

    /// <summary>
    /// Inicia el monitoreo de pantalla completa.
    /// </summary>
    void StartMonitoring();

    /// <summary>
    /// Detiene el monitoreo.
    /// </summary>
    void StopMonitoring();

    /// <summary>
    /// Evento que se dispara cuando cambia el estado de pantalla completa.
    /// </summary>
    event EventHandler<AutoPauseStateChangedEventArgs>? StateChanged;
}

/// <summary>
/// Argumentos para el evento de cambio de estado de auto-pausa.
/// </summary>
public sealed class AutoPauseStateChangedEventArgs : EventArgs
{
    public bool IsFullscreen { get; }
    public string? FullscreenAppName { get; }
    public IntPtr FullscreenWindowHandle { get; }

    public AutoPauseStateChangedEventArgs(bool isFullscreen, string? appName = null, IntPtr windowHandle = default)
    {
        IsFullscreen = isFullscreen;
        FullscreenAppName = appName;
        FullscreenWindowHandle = windowHandle;
    }
}
