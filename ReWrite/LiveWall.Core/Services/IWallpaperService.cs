using System;
using System.Collections.Generic;

namespace LiveWall.Core.Services;

/// <summary>
/// Tipo de wallpaper que se puede aplicar.
/// </summary>
public enum WallpaperType
{
    /// <summary>Sin wallpaper activo.</summary>
    None = 0,

    /// <summary>Video o GIF local (archivo de disco).</summary>
    Video = 1,

    /// <summary>URL web (YouTube, Shadertoy, cualquier sitio web).</summary>
    Web = 2,

    /// <summary>Archivo de playlist EDL de mpv.</summary>
    Playlist = 3
}

/// <summary>
/// Información del wallpaper actualmente activo.
/// </summary>
public sealed class WallpaperSession
{
    public WallpaperType Type { get; set; } = WallpaperType.None;
    public string Source { get; set; } = string.Empty; // Ruta de archivo o URL
    public int ScreenIndex { get; set; } = 0;
    public bool IsFullscreen { get; set; } = false;
    public DateTime StartedAt { get; set; } = DateTime.MinValue;
    public int MpvProcessId { get; set; } = 0;
    public int WebViewProcessId { get; set; } = 0;
}

/// <summary>
/// Interfaz para el servicio de wallpaper (aplicar, detener, cambiar).
/// </summary>
public interface IWallpaperService
{
    /// <summary>
    /// Sesión de wallpaper actual.
    /// </summary>
    WallpaperSession CurrentSession { get; }

    /// <summary>
    /// Indica si hay un wallpaper activo en este momento.
    /// </summary>
    bool IsActive { get; }

    /// <summary>
    /// Aplica un video/GIF como wallpaper en la pantalla indicada.
    /// </summary>
    /// <param name="filePath">Ruta al archivo de video o GIF.</param>
    /// <param name="screenIndex">Índice de pantalla (0-based).</param>
    void ApplyVideo(string filePath, int screenIndex = 0);

    /// <summary>
    /// Aplica una URL web como wallpaper usando WebView2 nativo.
    /// Requiere WebView2 Runtime (incluido en Windows 10/11 o instalable).
    /// </summary>
    /// <param name="url">URL web (YouTube, Shadertoy, etc.).</param>
    /// <param name="screenIndex">Índice de pantalla (0-based).</param>
    void ApplyWeb(string url, int screenIndex = 0);

    /// <summary>
    /// Variante asíncrona de <see cref="ApplyWeb"/>.
    /// </summary>
    System.Threading.Tasks.Task ApplyWebAsync(string url, int screenIndex = 0);

    /// <summary>
    /// Aplica una playlist EDL de mpv.
    /// </summary>
    /// <param name="playlistPath">Ruta al archivo .edl.</param>
    /// <param name="screenIndex">Índice de pantalla (0-based).</param>
    void ApplyPlaylist(string playlistPath, int screenIndex = 0);

    /// <summary>
    /// Detiene el wallpaper actual y limpia procesos.
    /// </summary>
    void Stop();

    /// <summary>
    /// Pausa o reanuda el wallpaper actual.
    /// </summary>
    /// <param name="paused">true para pausar, false para reanudar.</param>
    void SetPaused(bool paused);

    /// <summary>
    /// Evento que se dispara cuando cambia el estado del wallpaper.
    /// </summary>
    event EventHandler<WallpaperStateChangedEventArgs>? StateChanged;
}

/// <summary>
/// Argumentos para el evento de cambio de estado del wallpaper.
/// </summary>
public class WallpaperStateChangedEventArgs : EventArgs
{
    public bool IsActive { get; }
    public WallpaperType? PreviousType { get; }
    public WallpaperType? NewType { get; }
    public string? Source { get; }

    public WallpaperStateChangedEventArgs(bool isActive, WallpaperType? previousType, WallpaperType? newType, string? source = null)
    {
        IsActive = isActive;
        PreviousType = previousType;
        NewType = newType;
        Source = source;
    }
}