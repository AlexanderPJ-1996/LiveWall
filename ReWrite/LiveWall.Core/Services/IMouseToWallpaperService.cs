using System;

namespace LiveWall.Core.Services;

/// <summary>
/// Interfaz para el servicio de reenvío de eventos de ratón al wallpaper.
/// Permite interacción con el wallpaper (click, hover, scroll) cuando está activo.
/// </summary>
public interface IMouseToWallpaperService : IDisposable
{
    /// <summary>
    /// Indica si el servicio está activo y reenviando eventos.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// Inicia el reenvío de eventos de ratón al wallpaper.
    /// </summary>
    void Start();

    /// <summary>
    /// Detiene el reenvío de eventos de ratón.
    /// </summary>
    void Stop();

    /// <summary>
    /// Evento que se dispara cuando cambia el estado del servicio.
    /// </summary>
    event EventHandler<MouseToWallpaperStateChangedEventArgs>? StateChanged;
}

/// <summary>
/// Argumentos para el evento de cambio de estado del reenvío de ratón.
/// </summary>
public sealed class MouseToWallpaperStateChangedEventArgs : EventArgs
{
    public bool IsActive { get; }
    public IntPtr TargetWindowHandle { get; }

    public MouseToWallpaperStateChangedEventArgs(bool isActive, IntPtr targetWindowHandle = default)
    {
        IsActive = isActive;
        TargetWindowHandle = targetWindowHandle;
    }
}
