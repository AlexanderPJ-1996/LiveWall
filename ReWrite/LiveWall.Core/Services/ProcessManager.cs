using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using LiveWall.Core.Logging;

namespace LiveWall.Core.Services;

/// <summary>
/// Implementación de IProcessManager basada en System.Diagnostics.Process.
/// </summary>
public sealed class ProcessManager : IProcessManager
{
    private readonly ILogService? _log;

    /// <summary>
    /// Nombres de procesos que LiveWall puede lanzar y debe limpiar.
    /// </summary>
    public static readonly string[] LiveWallProcessNames =
    {
        "mpv", "refresh", "autoPause", "mouseSender", "updater"
    };

    public ProcessManager(ILogService? log = null)
    {
        _log = log;
    }

    public int StartHidden(string fileName, string arguments, string? workingDirectory = null)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(fileName) ?? Environment.CurrentDirectory
            };

            var process = Process.Start(psi);
            if (process == null)
            {
                _log?.Error($"No se pudo iniciar el proceso: {fileName} {arguments}");
                return 0;
            }

            _log?.Debug($"Proceso iniciado: {fileName} {arguments} (PID: {process.Id})");
            return process.Id;
        }
        catch (Exception ex)
        {
            _log?.Error($"Error al iniciar proceso '{fileName} {arguments}'", ex);
            return 0;
        }
    }

    public int StartAndWait(string fileName, string arguments, string? workingDirectory = null, int timeoutMs = 30000)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(fileName) ?? Environment.CurrentDirectory
            };

            using var process = Process.Start(psi);
            if (process == null)
            {
                _log?.Error($"No se pudo iniciar el proceso: {fileName} {arguments}");
                return -1;
            }

            if (!process.WaitForExit(timeoutMs))
            {
                _log?.Warn($"Timeout esperando proceso: {fileName} {arguments}");
                try { process.Kill(); } catch { /* ignore */ }
                return -1;
            }

            _log?.Debug($"Proceso finalizado: {fileName} (ExitCode: {process.ExitCode})");
            return process.ExitCode;
        }
        catch (Exception ex)
        {
            _log?.Error($"Error al ejecutar proceso '{fileName} {arguments}'", ex);
            return -1;
        }
    }

    public bool KillByName(string processName)
    {
        var name = NormalizeName(processName);
        try
        {
            var processes = Process.GetProcessesByName(name);
            if (processes.Length == 0) return false;

            foreach (var p in processes)
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(3000);
                    _log?.Debug($"Proceso terminado: {name} (PID: {p.Id})");
                }
                catch (Exception ex)
                {
                    _log?.Warn($"No se pudo terminar proceso {name} (PID: {p.Id}): {ex.Message}");
                }
                finally
                {
                    p.Dispose();
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            _log?.Error($"Error al buscar/terminar procesos '{name}'", ex);
            return false;
        }
    }

    public bool KillById(int processId)
    {
        try
        {
            var process = Process.GetProcessById(processId);
            process.Kill();
            process.WaitForExit(3000);
            process.Dispose();
            _log?.Debug($"Proceso terminado por ID: {processId}");
            return true;
        }
        catch (ArgumentException)
        {
            // El proceso ya no existe
            return false;
        }
        catch (Exception ex)
        {
            _log?.Warn($"No se pudo terminar proceso por ID {processId}: {ex.Message}");
            return false;
        }
    }

    public bool Exists(string processName)
    {
        var name = NormalizeName(processName);
        try
        {
            var processes = Process.GetProcessesByName(name);
            var exists = processes.Length > 0;
            foreach (var p in processes) p.Dispose();
            return exists;
        }
        catch
        {
            return false;
        }
    }

    public int? GetProcessId(string processName)
    {
        var name = NormalizeName(processName);
        try
        {
            var processes = Process.GetProcessesByName(name);
            if (processes.Length == 0) return null;
            var id = processes[0].Id;
            foreach (var p in processes) p.Dispose();
            return id;
        }
        catch
        {
            return null;
        }
    }

    public void KillAllLiveWallProcesses()
    {
        _log?.Info("Terminando todos los procesos de LiveWall...");
        foreach (var name in LiveWallProcessNames)
        {
            KillByName(name);
        }
    }

    private static string NormalizeName(string processName)
    {
        return processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;
    }
}