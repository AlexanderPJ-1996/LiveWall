using System;
using System.IO;
using System.Runtime.InteropServices;
using LiveWall.Core.Logging;

namespace LiveWall.Core.Services;

/// <summary>
/// Implementación de IStartupService que gestiona el inicio automático con Windows
/// mediante un acceso directo (.lnk) en la carpeta Startup del usuario actual.
/// </summary>
public sealed class StartupService : IStartupService
{
    private readonly ILogService _log;
    private readonly string _shortcutPath;
    private readonly string _exePath;

    public StartupService(ILogService log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));

        // Carpeta Startup del usuario actual
        var startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        _shortcutPath = Path.Combine(startupDir, "LiveWall.lnk");

        // Ruta al ejecutable actual
        _exePath = Environment.ProcessPath
            ?? Path.Combine(AppContext.BaseDirectory, "LiveWall.exe");
    }

    /// <summary>
    /// Ruta completa del acceso directo en la carpeta Startup.
    /// </summary>
    public string ShortcutPath => _shortcutPath;

    /// <inheritdoc />
    public bool IsEnabled => File.Exists(_shortcutPath);

    /// <inheritdoc />
    public void Enable(string? argument = null)
    {
        if (IsEnabled)
        {
            _log.Info("Inicio con Windows ya está habilitado.");
            return;
        }

        try
        {
            CreateShortcut(_shortcutPath, _exePath, AppContext.BaseDirectory, argument);
            _log.Info($"Inicio con Windows habilitado: {_shortcutPath}");
        }
        catch (Exception ex)
        {
            _log.Error("No se pudo habilitar el inicio con Windows.", ex);
        }
    }

    /// <inheritdoc />
    public void Disable()
    {
        try
        {
            if (File.Exists(_shortcutPath))
            {
                File.Delete(_shortcutPath);
                _log.Info("Inicio con Windows deshabilitado.");
            }
        }
        catch (Exception ex)
        {
            _log.Error("No se pudo deshabilitar el inicio con Windows.", ex);
        }
    }

    /// <inheritdoc />
    public void Update(string? argument)
    {
        if (IsEnabled)
        {
            Disable();
            Enable(argument);
        }
    }

    /// <summary>
    /// Crea un acceso directo (.lnk) usando COM (WScript.Shell).
    /// </summary>
    private static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string? arguments)
    {
        // Usamos Type.GetTypeFromProgID para evitar referencia directa a COM
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell no está disponible en este sistema.");

        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(lnkPath);

        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.Arguments = arguments ?? string.Empty;
        shortcut.IconLocation = $"{targetPath},0";
        shortcut.Description = "LiveWall - Fondos de pantalla animados";
        shortcut.Save();
    }
}