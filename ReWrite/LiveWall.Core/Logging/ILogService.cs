using System;

namespace LiveWall.Core.Logging;

/// <summary>
/// Niveles de severidad para el log.
/// </summary>
public enum LogLevel
{
    /// <summary>Información de depuración detallada.</summary>
    Debug = 0,

    /// <summary>Información general de funcionamiento.</summary>
    Information = 1,

    /// <summary>Advertencias que no impiden el funcionamiento.</summary>
    Warning = 2,

    /// <summary>Errores que impiden una operación pero no la aplicación.</summary>
    Error = 3,

    /// <summary>Errores críticos que pueden causar cierre de la aplicación.</summary>
    Critical = 4,

    /// <summary>No registrar nada.</summary>
    None = 5
}

/// <summary>
/// Interfaz para el servicio de logging de la aplicación.
/// </summary>
public interface ILogService
{
    /// <summary>
    /// Nivel mínimo de log que se registrará.
    /// </summary>
    LogLevel MinimumLevel { get; set; }

    /// <summary>
    /// Escribe una entrada de log.
    /// </summary>
    void Log(LogLevel level, string message, Exception? exception = null);

    /// <summary>
    /// Escribe una entrada de log con formato.
    /// </summary>
    void Log(LogLevel level, string format, params object?[] args);

    /// <summary>
    /// Log nivel Debug.
    /// </summary>
    void Debug(string message, Exception? exception = null);

    /// <summary>
    /// Log nivel Information.
    /// </summary>
    void Info(string message, Exception? exception = null);

    /// <summary>
    /// Log nivel Warning.
    /// </summary>
    void Warn(string message, Exception? exception = null);

    /// <summary>
    /// Log nivel Error.
    /// </summary>
    void Error(string message, Exception? exception = null);

    /// <summary>
    /// Log nivel Critical.
    /// </summary>
    void Critical(string message, Exception? exception = null);
}