using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LiveWall.Core.Logging;
using LiveWall.Core.Models;

namespace LiveWall.Core.Configuration;

/// <summary>
/// Implementación de IConfigService que persiste la configuración en formato INI
/// (compatible con el config.ini original de AutoWall) y opcionalmente en JSON.
/// </summary>
public sealed class IniConfigService : IConfigService, IDisposable
{
    private readonly string _iniFilePath;
    private readonly string? _jsonFilePath;
    private readonly ILogService? _log;
    private readonly object _lock = new();
    private AppConfig _config = AppConfig.CreateDefaults();
    private bool _disposed;

    public AppConfig Config
    {
        get
        {
            lock (_lock)
            {
                return _config;
            }
        }
        private set
        {
            lock (_lock)
            {
                _config = value;
            }
        }
    }

    public event EventHandler<ConfigChangedEventArgs>? ConfigChanged;

    /// <summary>
    /// Crea el servicio de configuración INI.
    /// </summary>
    /// <param name="iniFilePath">Ruta al archivo config.ini (por defecto: AppPaths.ConfigFilePath).</param>
    /// <param name="jsonFilePath">Ruta opcional al archivo config.json para respaldo moderno.</param>
    /// <param name="log">Logger opcional.</param>
    public IniConfigService(
        string? iniFilePath = null,
        string? jsonFilePath = null,
        ILogService? log = null)
    {
        _iniFilePath = iniFilePath ?? LiveWall.Core.Helpers.AppPaths.ConfigFilePath;
        _jsonFilePath = jsonFilePath ?? LiveWall.Core.Helpers.AppPaths.ConfigJsonFilePath;
        _log = log;

        _log?.Debug($"IniConfigService inicializado. INI: {_iniFilePath}, JSON: {_jsonFilePath}");
    }

    /// <summary>
    /// Carga la configuración desde disco (INI principal, JSON como fallback).
    /// </summary>
    public void Load()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(_iniFilePath))
                {
                    _config = LoadFromIni(_iniFilePath);
                    _log?.Info($"Configuración cargada desde INI: {_iniFilePath}");
                }
                else if (File.Exists(_jsonFilePath))
                {
                    _config = LoadFromJson(_jsonFilePath);
                    _log?.Info($"Configuración cargada desde JSON (fallback): {_jsonFilePath}");
                    // Migrar a INI para compatibilidad con herramientas externas
                    SaveToIni(_iniFilePath, _config);
                }
                else
                {
                    _config = AppConfig.CreateDefaults();
                    _log?.Info("No se encontró archivo de configuración. Usando valores por defecto.");
                    Save(); // Crear archivo inicial
                }
            }
            catch (Exception ex)
            {
                _log?.Error($"Error al cargar configuración: {ex.Message}", ex);
                _config = AppConfig.CreateDefaults();
            }
        }
    }

    /// <summary>
    /// Guarda la configuración actual en ambos formatos (INI y JSON).
    /// </summary>
    public void Save()
    {
        lock (_lock)
        {
            try
            {
                // Guardar INI (principal, compatible con AutoWall original)
                SaveToIni(_iniFilePath, _config);
                _log?.Debug($"Configuración guardada en INI: {_iniFilePath}");

                // Guardar JSON (moderno, para herramientas propias)
                if (!string.IsNullOrEmpty(_jsonFilePath))
                    SaveToJson(_jsonFilePath, _config);
                _log?.Debug($"Configuración guardada en JSON: {_jsonFilePath}");
            }
            catch (Exception ex)
            {
                _log?.Error($"Error al guardar configuración: {ex.Message}", ex);
            }
        }
    }

    /// <summary>
    /// Restablece a valores por defecto y guarda.
    /// </summary>
    public void ResetToDefaults()
    {
        var oldConfig = _config;
        _config = AppConfig.CreateDefaults();
        Save();
        _log?.Info("Configuración restablecida a valores por defecto.");
        ConfigChanged?.Invoke(this, new ConfigChangedEventArgs("*", oldConfig, _config));
    }

    /// <summary>
    /// Actualiza una propiedad específica y guarda si cambió.
    /// </summary>
    /// <typeparam name="T">Tipo de la propiedad.</typeparam>
    /// <param name="propertyName">Nombre de la propiedad (ej: "AutoPauseFeature").</param>
    /// <param name="newValue">Nuevo valor.</param>
    /// <returns>True si el valor cambió y se guardó.</returns>
    public bool SetValue<T>(string propertyName, T newValue)
    {
        var prop = typeof(AppConfig).GetProperty(propertyName);
        if (prop == null || !prop.CanWrite)
        {
            _log?.Warn($"Propiedad de configuración no encontrada o no escribible: {propertyName}");
            return false;
        }

        var oldValue = prop.GetValue(_config);
        if (EqualityComparer<T>.Default.Equals((T?)oldValue, newValue))
            return false; // Sin cambios

        prop.SetValue(_config, newValue);
        Save();
        _log?.Debug($"Configuración actualizada: {propertyName} = {newValue}");
        ConfigChanged?.Invoke(this, new ConfigChangedEventArgs(propertyName, oldValue, newValue));
        return true;
    }

    /// <summary>
    /// Obtiene el valor de una propiedad por nombre.
    /// </summary>
    public T? GetValue<T>(string propertyName)
    {
        var prop = typeof(AppConfig).GetProperty(propertyName);
        if (prop == null) return default;
        return (T?)prop.GetValue(_config);
    }

    #region Carga INI

    private static AppConfig LoadFromIni(string path)
    {
        var config = AppConfig.CreateDefaults();
        var lines = File.ReadAllLines(path, Encoding.UTF8);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith(';') || line.StartsWith('#') || line.StartsWith('['))
                continue;

            var eqIndex = line.IndexOf('=');
            if (eqIndex <= 0) continue;

            var key = line.Substring(0, eqIndex).Trim();
            var value = line.Substring(eqIndex + 1).Trim();

            // Eliminar comillas si las hay
            if ((value.StartsWith('"') && value.EndsWith('"')) ||
                (value.StartsWith("'") && value.EndsWith("'")))
            {
                value = value[1..^1];
            }

            SetProperty(config, key, value);
        }

        return config;
    }

    private static void SetProperty(AppConfig config, string key, string value)
    {
        var prop = typeof(AppConfig).GetProperties()
            .FirstOrDefault(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase));

        if (prop == null || !prop.CanWrite) return;

        try
        {
            object? converted = ConvertValue(value, prop.PropertyType);
            if (converted != null)
                prop.SetValue(config, converted);
        }
        catch { /* Ignorar errores de conversión */ }
    }

    private static object? ConvertValue(string value, Type targetType)
    {
        // Nullable<T>
        var underlying = Nullable.GetUnderlyingType(targetType);
        if (underlying != null)
        {
            if (string.IsNullOrEmpty(value)) return null;
            targetType = underlying;
        }

        if (targetType == typeof(bool))
        {
            // Aceptar true/false, 1/0, yes/no, on/off
            var v = value.Trim().ToLowerInvariant();
            return v is "true" or "1" or "yes" or "on" or "si" or "sí";
        }
        if (targetType == typeof(int))
            return int.TryParse(value, out var i) ? i : null;
        if (targetType == typeof(long))
            return long.TryParse(value, out var l) ? l : null;
        if (targetType == typeof(string))
            return value;
        if (targetType.IsEnum)
            return Enum.TryParse(targetType, value, true, out var e) ? e : null;

        return null;
    }

    #endregion

    #region Guardado INI

    private static void SaveToIni(string path, AppConfig config)
    {
        var sb = new StringBuilder();
        sb.AppendLine("; LiveWall - Configuración (compatible con AutoWall)");
        sb.AppendLine("; Generado automáticamente - No editar manualmente a menos que sepas lo que haces");
        sb.AppendLine();
        sb.AppendLine("[configurations]");

        var props = typeof(AppConfig).GetProperties()
            .Where(p => p.CanRead && p.CanWrite)
            .OrderBy(p => p.Name);

        foreach (var prop in props)
        {
            var value = prop.GetValue(config);
            var strValue = FormatValueForIni(value, prop.PropertyType);
            sb.AppendLine($"{prop.Name}={strValue}");
        }

        // Asegurar directorio
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    private static string FormatValueForIni(object? value, Type type)
    {
        if (value == null) return string.Empty;

        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying != null) type = underlying;

        if (type == typeof(bool))
            return ((bool)value) ? "true" : "false";
        if (type == typeof(string))
            return value.ToString() ?? string.Empty;
        if (type.IsEnum)
            return value.ToString() ?? string.Empty;

        return value.ToString() ?? string.Empty;
    }

    #endregion

    #region JSON

    private static AppConfig LoadFromJson(string path)
    {
        var json = File.ReadAllText(path, Encoding.UTF8);
        return System.Text.Json.JsonSerializer.Deserialize<AppConfig>(json, JsonOptions.Default)
            ?? AppConfig.CreateDefaults();
    }

    private static void SaveToJson(string path, AppConfig config)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = System.Text.Json.JsonSerializer.Serialize(config, JsonOptions.Default);
        File.WriteAllText(path, json, Encoding.UTF8);
    }

    private static class JsonOptions
    {
        public static readonly System.Text.Json.JsonSerializerOptions Default = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Save(); // Guardar al cerrar
    }
}