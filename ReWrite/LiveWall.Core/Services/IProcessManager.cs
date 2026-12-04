using System;

namespace LiveWall.Core.Services;

/// <summary>
/// Interfaz para gestionar procesos externos (mpv, etc.).
/// </summary>
public interface IProcessManager
{
    /// <summary>
    /// Inicia un proceso oculto (sin ventana) y devuelve su ID.
    /// </summary>
    /// <param name="fileName">Ruta al ejecutable.</param>
    /// <param name="arguments">Argumentos de línea de comandos.</param>
    /// <param name="workingDirectory">Directorio de trabajo (opcional).</param>
    /// <returns>ID del proceso iniciado, o 0 si falla.</returns>
    int StartHidden(string fileName, string arguments, string? workingDirectory = null);

    /// <summary>
    /// Inicia un proceso y espera a que termine.
    /// </summary>
    /// <returns>Código de salida del proceso.</returns>
    int StartAndWait(string fileName, string arguments, string? workingDirectory = null, int timeoutMs = 30000);

    /// <summary>
    /// Mata un proceso por nombre de ejecutable (ej: "mpv.exe").
    /// </summary>
    /// <returns>True si se encontró y mató al menos uno.</returns>
    bool KillByName(string processName);

    /// <summary>
    /// Mata un proceso por su ID.
    /// </summary>
    bool KillById(int processId);

    /// <summary>
    /// Verifica si existe un proceso con el nombre dado.
    /// </summary>
    bool Exists(string processName);

    /// <summary>
    /// Obtiene el ID del primer proceso con el nombre dado.
    /// </summary>
    int? GetProcessId(string processName);

    /// <summary>
    /// Mata todos los procesos relacionados con LiveWall (mpv, wp, webview, etc.).
    /// </summary>
    void KillAllLiveWallProcesses();
}