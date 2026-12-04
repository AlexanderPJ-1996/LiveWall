using System.ComponentModel;

namespace LiveWall.Core.Models;

/// <summary>
/// Configuración de la aplicación LiveWall.
/// Corresponde a las claves del archivo config.ini original de AutoWall.
/// </summary>
public sealed class AppConfig
{
    #region Interfaz y comportamiento general

    /// <summary>
    /// Cuando es true, el botón "Reestablecer" se muestra en color rojo.
    /// </summary>
    [DefaultValue(false)]
    public bool RedResetButton { get; set; } = false;

    /// <summary>
    /// Cuando es true, permite seleccionar cualquier tipo de archivo en el diálogo de exploración.
    /// Cuando es false, filtra solo formatos de video/GIF soportados.
    /// </summary>
    [DefaultValue(false)]
    public bool AllFilesAllowed { get; set; } = false;

    #endregion

    #region Reproducción y rendimiento

    /// <summary>
    /// Cuando es true, habilita la función de auto-pausa: el video se detiene cuando el wallpaper no es visible
    /// (p.ej., hay una ventana a pantalla completa encima).
    /// </summary>
    [DefaultValue(true)]
    public bool AutoPauseFeature { get; set; } = true;

    /// <summary>
    /// Cuando es true, fuerza el uso del método interno de refresco del wallpaper (refresh.exe en el original).
    /// Útil si se experimentan errores de visualización en Windows 11.
    /// </summary>
    [DefaultValue(false)]
    public bool ForceAutoRefresh { get; set; } = false;

    /// <summary>
    /// Configuración de rendimiento de mpv (se guarda en mpv.conf).
    /// Volumen del 0 al 100. El original usa 0 por defecto.
    /// </summary>
    [DefaultValue(0)]
    public int MpvVolume { get; set; } = 0;

    /// <summary>
    /// Habilita/deshabilita el desentrelazado (deband) en mpv.
    /// </summary>
    [DefaultValue(true)]
    public bool MpvDeband { get; set; } = true;

    /// <summary>
    /// Decodificación por hardware en mpv: "auto", "no", "yes", "vdpau", "cuda", etc.
    /// </summary>
    [DefaultValue("auto")]
    public string MpvHwDec { get; set; } = "auto";

    #endregion

    #region Interacción con el wallpaper

    /// <summary>
    /// Cuando es true, permite que el mouse interactúe con el wallpaper (envía movimientos del mouse a la ventana del wallpaper).
    /// </summary>
    [DefaultValue(true)]
    public bool MouseToWallpaper { get; set; } = true;

    /// <summary>
    /// Cuando es true, fuerza el envío del mouse al wallpaper siempre que WebView esté corriendo.
    /// Cuando es false, solo se envía con enlaces de YouTube.
    /// </summary>
    [DefaultValue(false)]
    public bool ForceMouseToWallpaper { get; set; } = false;

    #endregion

    #region Pantallas múltiples

    /// <summary>
    /// Cuando es true, muestra el diálogo para configurar multi-pantalla si se detectan varios monitores.
    /// </summary>
    [DefaultValue(true)]
    public bool AskMultiScreen { get; set; } = true;

    /// <summary>
    /// Cuando es true, fuerza el modo multi-pantalla por defecto.
    /// </summary>
    [DefaultValue(false)]
    public bool MultiScreenDefault { get; set; } = false;

    /// <summary>
    /// Índice de la pantalla seleccionada para el wallpaper (0-based) en modo multi-pantalla.
    /// </summary>
    [DefaultValue(0)]
    public int SelectedScreenIndex { get; set; } = 0;

    #endregion

    #region Wallpaper web

    /// <summary>
    /// Cuando es true, fuerza el uso de WebView para renderizar siempre (no solo para URLs web).
    /// </summary>
    [DefaultValue(false)]
    public bool ForceWebView { get; set; } = false;

    /// <summary>
    /// Cuando es true, convierte automáticamente URLs de YouTube al formato embed con autoplay/loop/mute.
    /// </summary>
    [DefaultValue(true)]
    public bool AutoYouTubeParse { get; set; } = true;

    #endregion

    #region Playlist

    /// <summary>
    /// Cuando es true, la playlist se repite al llegar al final.
    /// </summary>
    [DefaultValue(true)]
    public bool PlaylistLoop { get; set; } = true;

    /// <summary>
    /// Cuando es true, la playlist se reproduce en orden aleatorio.
    /// </summary>
    [DefaultValue(false)]
    public bool PlaylistShuffle { get; set; } = false;

    #endregion

    #region Inicio con Windows

    /// <summary>
    /// Cuando es true, crea un acceso directo en la carpeta de Inicio de Windows para lanzar LiveWall al arrancar.
    /// </summary>
    [DefaultValue(false)]
    public bool StartWithWindows { get; set; } = false;

    /// <summary>
    /// Ruta del archivo de video/GIF/URL seleccionado como wallpaper actual.
    /// Se usa para restaurar el wallpaper al inicio si StartWithWindows está activo.
    /// </summary>
    [DefaultValue("")]
    public string CurrentWallpaperPath { get; set; } = string.Empty;

    #endregion

    #region Actualizaciones

    /// <summary>
    /// Versión local actual (para comparar con GitHub releases).
    /// </summary>
    [DefaultValue("1.0.0")]
    public string LocalVersion { get; set; } = "1.0.0";

    /// <summary>
    /// Última vez que se comprobó actualizaciones (ticks UTC).
    /// </summary>
    [DefaultValue(0)]
    public long LastUpdateCheckTicks { get; set; } = 0;

    #endregion

    /// <summary>
    /// Crea una configuración con valores por defecto.
    /// </summary>
    public static AppConfig CreateDefaults() => new();
}