using System.Threading.Tasks;

namespace LiveWall.Core.Services;

/// <summary>
/// Información sobre una nueva versión disponible.
/// </summary>
public sealed class UpdateInfo
{
    public string TagName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string HtmlUrl { get; set; } = string.Empty;
    public bool IsNewer { get; set; }
}

/// <summary>
/// Interfaz para el servicio de actualización (comprueba releases en GitHub).
/// </summary>
public interface IUpdaterService
{
    /// <summary>
    /// Comprueba si hay una nueva versión disponible (versión síncrona).
    /// </summary>
    /// <param name="owner">Dueño del repositorio (ej: "AlexanderPJ-1996").</param>
    /// <param name="repo">Nombre del repositorio (ej: "LiveWall").</param>
    /// <param name="localVersion">Versión local actual.</param>
    /// <returns>Información de la actualización si hay una nueva, null si no.</returns>
    UpdateInfo? CheckForUpdates(string owner, string repo, string localVersion);

    /// <summary>
    /// Comprueba si hay una nueva versión disponible (versión asíncrona).
    /// </summary>
    /// <param name="owner">Dueño del repositorio (ej: "AlexanderPJ-1996").</param>
    /// <param name="repo">Nombre del repositorio (ej: "LiveWall").</param>
    /// <param name="localVersion">Versión local actual.</param>
    /// <returns>Información de la actualización si hay una nueva, null si no.</returns>
    Task<UpdateInfo?> CheckForUpdatesAsync(string owner, string repo, string localVersion);

    /// <summary>
    /// Abre la URL del release en el navegador predeterminado.
    /// </summary>
    void OpenReleaseUrl(string url);

    /// <summary>
    /// Descarga el asset del instalador del release indicado a un archivo temporal.
    /// </summary>
    /// <param name="tagName">Tag del release (ej: "v1.2.0").</param>
    /// <param name="progress">Progreso de descarga (0-100), opcional.</param>
    /// <returns>Ruta del archivo descargado, o null si falló.</returns>
    Task<string?> DownloadUpdateAsync(string tagName, IProgress<int>? progress = null);

    /// <summary>
    /// Ejecuta el instalador descargado y devuelve true si se lanzó correctamente.
    /// </summary>
    bool RunInstaller(string installerPath);
}