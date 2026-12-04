using System;
using System.IO;
using System.Text;
using System.Threading;
using LiveWall.Core.Helpers;

namespace LiveWall.Core.Logging;

/// <summary>
/// Implementación de ILogService que escribe a archivo con rotación por tamaño y fecha.
/// </summary>
public sealed class FileLogService : ILogService, IDisposable
{
    private readonly string _logDirectory;
    private readonly string _logFilePrefix;
    private readonly long _maxFileSizeBytes;
    private readonly int _maxFiles;
    private readonly object _lock = new();
    private StreamWriter? _writer;
    private string _currentLogFile = string.Empty;
    private long _currentFileSize;
    private bool _disposed;

    public LogLevel MinimumLevel { get; set; } = LogLevel.Information;

    /// <summary>
    /// Crea una nueva instancia del logger de archivo.
    /// </summary>
    /// <param name="logDirectory">Directorio donde guardar los logs. Si es null, usa AppPaths.LogsDirectory.</param>
    /// <param name="logFilePrefix">Prefijo para los archivos de log (ej: "LiveWall").</param>
    /// <param name="maxFileSizeMB">Tamaño máximo por archivo en MB antes de rotar.</param>
    /// <param name="maxFiles">Número máximo de archivos de log a conservar.</param>
    public FileLogService(
        string? logDirectory = null,
        string logFilePrefix = "LiveWall",
        int maxFileSizeMB = 5,
        int maxFiles = 10)
    {
        _logDirectory = logDirectory ?? AppPaths.LogsDirectory;
        _logFilePrefix = logFilePrefix;
        _maxFileSizeBytes = maxFileSizeMB * 1024L * 1024L;
        _maxFiles = maxFiles;

        Directory.CreateDirectory(_logDirectory);
        OpenNewLogFile();
    }

    public void Log(LogLevel level, string message, Exception? exception = null)
    {
        if (level < MinimumLevel) return;

        var entry = FormatEntry(level, message, exception);
        WriteEntry(entry);
    }

    public void Log(LogLevel level, string format, params object?[] args)
    {
        if (level < MinimumLevel) return;

        var message = args.Length > 0 ? string.Format(format, args) : format;
        Log(level, message);
    }

    public void Debug(string message, Exception? exception = null) => Log(LogLevel.Debug, message, exception);
    public void Info(string message, Exception? exception = null) => Log(LogLevel.Information, message, exception);
    public void Warn(string message, Exception? exception = null) => Log(LogLevel.Warning, message, exception);
    public void Error(string message, Exception? exception = null) => Log(LogLevel.Error, message, exception);
    public void Critical(string message, Exception? exception = null) => Log(LogLevel.Critical, message, exception);

    private string FormatEntry(LogLevel level, string message, Exception? exception)
    {
        var sb = new StringBuilder();
        sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        sb.Append(' ');
        sb.Append(GetLevelPrefix(level));
        sb.Append(": ");
        sb.Append(message);

        if (exception != null)
        {
            sb.AppendLine();
            sb.Append("  Exception: ");
            sb.Append(exception.GetType().Name);
            sb.Append(": ");
            sb.Append(exception.Message);
            if (!string.IsNullOrEmpty(exception.StackTrace))
            {
                sb.AppendLine();
                sb.Append("  StackTrace: ");
                sb.Append(exception.StackTrace.Replace("\n", "\n  "));
            }
        }

        return sb.ToString();
    }

    private static string GetLevelPrefix(LogLevel level) => level switch
    {
        LogLevel.Debug => "[DBG]",
        LogLevel.Information => "[INF]",
        LogLevel.Warning => "[WRN]",
        LogLevel.Error => "[ERR]",
        LogLevel.Critical => "[CRT]",
        _ => "[---]"
    };

    private void WriteEntry(string entry)
    {
        lock (_lock)
        {
            CheckRotation();
            _writer?.WriteLine(entry);
            _writer?.Flush();
            _currentFileSize += Encoding.UTF8.GetByteCount(entry + Environment.NewLine);
        }
    }

    private void CheckRotation()
    {
        if (_currentFileSize >= _maxFileSizeBytes)
        {
            RotateLogFiles();
            OpenNewLogFile();
        }
    }

    private void OpenNewLogFile()
    {
        CloseCurrentFile();

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        _currentLogFile = Path.Combine(_logDirectory, $"{_logFilePrefix}_{timestamp}.log");
        _writer = new StreamWriter(_currentLogFile, append: true, Encoding.UTF8);
        _currentFileSize = 0;

        // Escribir cabecera
        _writer.WriteLine($"=== LiveWall Log Started: {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
        _writer.WriteLine($"=== Version: {GetType().Assembly.GetName().Version} ===");
        _writer.WriteLine($"=== OS: {Environment.OSVersion} ===");
        _writer.WriteLine($"=== .NET: {Environment.Version} ===");
        _writer.Flush();
    }

    private void CloseCurrentFile()
    {
        if (_writer != null)
        {
            _writer.WriteLine($"=== Log Closed: {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
            _writer.Flush();
            _writer.Dispose();
            _writer = null;
        }
    }

    private void RotateLogFiles()
    {
        try
        {
            var files = Directory.GetFiles(_logDirectory, $"{_logFilePrefix}_*.log")
                .Select(f => new FileInfo(f))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToArray();

            for (int i = _maxFiles; i < files.Length; i++)
            {
                try { files[i].Delete(); } catch { /* ignore */ }
            }
        }
        catch { /* ignore rotation errors */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseCurrentFile();
    }
}