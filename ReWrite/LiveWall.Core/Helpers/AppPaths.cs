using System;
using System.IO;
using System.Reflection;

namespace LiveWall.Core.Helpers;

/// <summary>
/// Proporciona rutas estándar para la aplicación LiveWall.
/// Compatible con modo portable (junto al ejecutable) y modo instalado (AppData).
/// </summary>
public static class AppPaths
{
    private static readonly Lazy<string> _baseDirectory = new(GetBaseDirectory);
    private static readonly Lazy<string> _configDirectory = new(GetConfigDirectory);
    private static readonly Lazy<string> _logsDirectory = new(GetLogsDirectory);
    private static readonly Lazy<string> _videosDirectory = new(GetVideosDirectory);
    private static readonly Lazy<string> _toolsDirectory = new(GetToolsDirectory);
    private static readonly Lazy<string> _mpvDirectory = new(GetMpvDirectory);

    /// <summary>
    /// Directorio base de la aplicación (donde está el ejecutable).
    /// </summary>
    public static string BaseDirectory => _baseDirectory.Value;

    /// <summary>
    /// Directorio para archivos de configuración (config.ini / config.json).
    /// </summary>
    public static string ConfigDirectory => _configDirectory.Value;

    /// <summary>
    /// Directorio para archivos de log.
    /// </summary>
    public static string LogsDirectory => _logsDirectory.Value;

    /// <summary>
    /// Directorio por defecto para videos/GIFs de wallpaper (carpeta VideosHere del original).
    /// </summary>
    public static string VideosDirectory => _videosDirectory.Value;

    /// <summary>
    /// Directorio de herramientas externas (mpv, etc.).
    /// </summary>
    public static string ToolsDirectory => _toolsDirectory.Value;

    /// <summary>
    /// Directorio de mpv (binario y mpv.conf).
    /// </summary>
    public static string MpvDirectory => _mpvDirectory.Value;

    /// <summary>
    /// Ruta al archivo de configuración principal (config.ini compatible con original).
    /// </summary>
    public static string ConfigFilePath => Path.Combine(ConfigDirectory, "config.ini");

    /// <summary>
    /// Ruta al archivo de configuración JSON (para nueva implementación).
    /// </summary>
    public static string ConfigJsonFilePath => Path.Combine(ConfigDirectory, "config.json");

    /// <summary>
    /// Ruta al archivo de versión local (version.dat del original).
    /// </summary>
    public static string VersionFilePath => Path.Combine(ConfigDirectory, "version.dat");

    /// <summary>
    /// Ruta al archivo de playlist EDL (playlist.edl del original).
    /// </summary>
    public static string PlaylistFilePath => Path.Combine(VideosDirectory, "playlist.edl");

    private static string GetBaseDirectory()
    {
        // En WPF, Assembly.GetEntryAssembly() devuelve el ensamblado de la aplicación.
        var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var location = asm.Location;
        return Path.GetDirectoryName(location) ?? AppContext.BaseDirectory;
    }

    private static string GetConfigDirectory()
    {
        // Modo portable: junto al ejecutable.
        // Si no hay permisos de escritura, fallback a AppData Local.
        var portableConfig = Path.Combine(BaseDirectory, "Config");
        try
        {
            Directory.CreateDirectory(portableConfig);
            // Test de escritura
            var testFile = Path.Combine(portableConfig, ".write_test");
            File.WriteAllText(testFile, "test");
            File.Delete(testFile);
            return portableConfig;
        }
        catch
        {
            // Fallback a AppData\Local\LiveWall
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var dir = Path.Combine(appData, "LiveWall", "Config");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static string GetLogsDirectory()
    {
        var dir = Path.Combine(ConfigDirectory, "Logs");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string GetVideosDirectory()
    {
        // Carpeta VideosHere junto al ejecutable (comportamiento original)
        var dir = Path.Combine(BaseDirectory, "VideosHere");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string GetToolsDirectory()
    {
        var dir = Path.Combine(BaseDirectory, "Tools");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string GetMpvDirectory()
    {
        var dir = Path.Combine(ToolsDirectory, "mpv");
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// Verifica que las herramientas externas necesarias existan.
    /// </summary>
    /// <returns>Tupla (existenTodas, listaDeFaltantes)</returns>
    public static (bool AllPresent, string[] Missing) CheckRequiredTools()
    {
        var missing = new List<string>();

        // mpv.exe
        if (!File.Exists(Path.Combine(MpvDirectory, "mpv.exe")))
            missing.Add("mpv.exe (en Tools/mpv/)");

        // WebView2 Runtime se verifica en tiempo de ejecución (Microsoft.Web.WebView2)
        // No requiere archivo en Tools/

        return (missing.Count == 0, missing.ToArray());
    }

    /// <summary>
    /// Obtiene la ruta completa a un ejecutable en Tools.
    /// </summary>
    public static string GetToolPath(string toolName)
    {
        return Path.Combine(ToolsDirectory, toolName);
    }

    /// <summary>
    /// Obtiene la ruta completa a un archivo en la carpeta de videos.
    /// </summary>
    public static string GetVideoPath(string fileName)
    {
        return Path.Combine(VideosDirectory, fileName);
    }
}