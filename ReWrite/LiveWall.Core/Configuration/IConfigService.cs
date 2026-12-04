using System;
using LiveWall.Core.Models;

namespace LiveWall.Core.Configuration;

/// <summary>
/// Interfaz para el servicio de configuración de la aplicación.
/// Permite cargar, guardar y acceder a los ajustes de LiveWall.
/// </summary>
public interface IConfigService
{
    /// <summary>
    /// Configuración actual de la aplicación.
    /// </summary>
    AppConfig Config { get; }

    /// <summary>
    /// Carga la configuración desde el almacenamiento persistente.
    /// </summary>
    void Load();

    /// <summary>
    /// Guarda la configuración actual en el almacenamiento persistente.
    /// </summary>
    void Save();

    /// <summary>
    /// Restablece la configuración a valores por defecto.
    /// </summary>
    void ResetToDefaults();

    /// <summary>
    /// Actualiza una propiedad por nombre, guarda si cambió y dispara ConfigChanged.
    /// </summary>
    /// <typeparam name="T">Tipo de la propiedad.</typeparam>
    /// <param name="propertyName">Nombre de la propiedad (ej: "AutoPauseFeature").</param>
    /// <param name="newValue">Nuevo valor.</param>
    /// <returns>True si el valor cambió y se guardó.</returns>
    bool SetValue<T>(string propertyName, T newValue);

    /// <summary>
    /// Evento que se dispara cuando cambia la configuración.
    /// </summary>
    event EventHandler<ConfigChangedEventArgs>? ConfigChanged;
}

/// <summary>
/// Argumentos para el evento de cambio de configuración.
/// </summary>
public class ConfigChangedEventArgs : EventArgs
{
    public string Key { get; }
    public object? OldValue { get; }
    public object? NewValue { get; }

    public ConfigChangedEventArgs(string key, object? oldValue, object? newValue)
    {
        Key = key;
        OldValue = oldValue;
        NewValue = newValue;
    }
}