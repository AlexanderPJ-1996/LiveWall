namespace LiveWall.Core.Services;

/// <summary>
/// Interfaz para gestionar el inicio automático con Windows.
/// </summary>
public interface IStartupService
{
    /// <summary>
    /// Indica si LiveWall está configurado para iniciar con Windows.
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Habilita el inicio con Windows (crea acceso directo en carpeta Inicio).
    /// </summary>
    /// <param name="argument">Argumento que se pasará al ejecutable al iniciar (ej: ruta del wallpaper o índice de pantalla).</param>
    void Enable(string? argument = null);

    /// <summary>
    /// Deshabilita el inicio con Windows (elimina acceso directo).
    /// </summary>
    void Disable();

    /// <summary>
    /// Actualiza el acceso directo de inicio con un nuevo argumento.
    /// </summary>
    void Update(string? argument);
}