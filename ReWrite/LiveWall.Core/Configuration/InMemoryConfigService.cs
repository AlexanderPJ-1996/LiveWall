using System;
using LiveWall.Core.Models;

namespace LiveWall.Core.Configuration;

/// <summary>
/// Implementación mínima de IConfigService que mantiene la configuración en memoria.
/// La persistencia real (config.ini / config.json) se implementa en la Etapa 3.
/// </summary>
public sealed class InMemoryConfigService : IConfigService
{
    public AppConfig Config { get; private set; } = AppConfig.CreateDefaults();

    public event EventHandler<ConfigChangedEventArgs>? ConfigChanged;

    public void Load()
    {
        // Etapa 3: leer desde disco.
    }

    public void Save()
    {
        // Etapa 3: escribir a disco.
    }

    public void ResetToDefaults()
    {
        var old = Config;
        Config = AppConfig.CreateDefaults();
        ConfigChanged?.Invoke(this, new ConfigChangedEventArgs("*", old, Config));
    }

    public bool SetValue<T>(string propertyName, T newValue)
    {
        var prop = typeof(AppConfig).GetProperty(propertyName);
        if (prop == null || !prop.CanWrite) return false;

        var oldValue = prop.GetValue(Config);
        if (EqualityComparer<T>.Default.Equals((T?)oldValue, newValue))
            return false;

        prop.SetValue(Config, newValue);
        ConfigChanged?.Invoke(this, new ConfigChangedEventArgs(propertyName, oldValue, newValue));
        return true;
    }
}