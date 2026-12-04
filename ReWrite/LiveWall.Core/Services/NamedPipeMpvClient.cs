using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using LiveWall.Core.Logging;

namespace LiveWall.Core.Services;

/// <summary>
/// Cliente IPC para comunicarse con mpv a través de su Named Pipe (\\.\pipe\mpvsocket).
/// mpv acepta comandos de texto terminados en salto de línea y devuelve respuestas JSON.
/// </summary>
public sealed class NamedPipeMpvClient : IDisposable
{
    private const string DefaultPipeName = "mpvsocket";
    private const int DefaultConnectTimeoutMs = 5000;

    private readonly ILogService? _log;
    private NamedPipeClientStream? _pipe;
    private StreamWriter? _writer;
    private StreamReader? _reader;
    private bool _disposed;
    private readonly object _sendLock = new();

    /// <summary>
    /// Indica si el cliente está conectado al pipe de mpv.
    /// </summary>
    public bool IsConnected => _pipe != null && _pipe.IsConnected;

    public NamedPipeMpvClient(ILogService? log = null)
    {
        _log = log;
    }

    /// <summary>
    /// Se conecta al Named Pipe de mpv.
    /// </summary>
    /// <param name="pipeName">Nombre del pipe (sin el prefijo \\.\pipe\). Por defecto "mpvsocket".</param>
    /// <param name="timeoutMs">Tiempo de espera para la conexión en milisegundos.</param>
    /// <returns>True si se conectó correctamente.</returns>
    public bool Connect(string pipeName = DefaultPipeName, int timeoutMs = DefaultConnectTimeoutMs)
    {
        Disconnect();

        try
        {
            _pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);
            _pipe.Connect(timeoutMs);

            _writer = new StreamWriter(_pipe, Encoding.UTF8) { AutoFlush = true };
            _reader = new StreamReader(_pipe, Encoding.UTF8);

            _log?.Debug($"Conectado al pipe de mpv: \\\\.\\pipe\\{pipeName}");
            return true;
        }
        catch (Exception ex)
        {
            _log?.Error($"No se pudo conectar al pipe de mpv '\\\\.\\pipe\\{pipeName}'", ex);
            Disconnect();
            return false;
        }
    }

    /// <summary>
    /// Envía un comando a mpv sin esperar respuesta.
    /// </summary>
    /// <param name="command">Comando de mpv (ej: "cycle pause", "quit", "set property volume 50").</param>
    public void SendCommand(string command)
    {
        if (!IsConnected || _writer == null)
        {
            _log?.Warn("Intento de enviar comando a mpv sin conexión al pipe.");
            return;
        }

        lock (_sendLock)
        {
            try
            {
                _writer.WriteLine(command);
                _writer.Flush();
                _log?.Debug($"Comando mpv enviado: {command}");
            }
            catch (Exception ex)
            {
                _log?.Error($"Error al enviar comando a mpv: {command}", ex);
            }
        }
    }

    /// <summary>
    /// Envía un comando a mpv y espera una respuesta (línea de texto).
    /// </summary>
    /// <param name="command">Comando de mpv.</param>
    /// <param name="timeoutMs">Tiempo de espera para la respuesta.</param>
    /// <returns>Respuesta de mpv, o null si falló o no hay respuesta.</returns>
    public string? SendCommandAndRead(string command, int timeoutMs = 2000)
    {
        if (!IsConnected || _writer == null || _reader == null)
        {
            _log?.Warn("Intento de enviar comando a mpv sin conexión al pipe.");
            return null;
        }

        lock (_sendLock)
        {
            try
            {
                _writer.WriteLine(command);
                _writer.Flush();

                // Leer respuesta con timeout
                var task = _reader.ReadLineAsync();
                if (task.Wait(timeoutMs))
                {
                    var response = task.Result;
                    _log?.Debug($"Respuesta mpv para '{command}': {response}");
                    return response;
                }

                _log?.Warn($"Timeout esperando respuesta de mpv para: {command}");
                return null;
            }
            catch (Exception ex)
            {
                _log?.Error($"Error al leer respuesta de mpv para: {command}", ex);
                return null;
            }
        }
    }

    /// <summary>
    /// Pausa o reanuda la reproducción en mpv.
    /// </summary>
    /// <param name="paused">true para pausar, false para reanudar.</param>
    public void SetPaused(bool paused)
    {
        // mpv no tiene un comando "pause" con argumento; usar la propiedad "pause" (set/cycle)
        SendCommand(paused ? "set pause yes" : "set pause no");
    }

    /// <summary>
    /// Alterna pausa/reanudar en mpv.
    /// </summary>
    public void TogglePause()
    {
        SendCommand("cycle pause");
    }

    /// <summary>
    /// Detiene y cierra mpv vía IPC.
    /// </summary>
    public void Quit()
    {
        SendCommand("quit");
    }

    /// <summary>
    /// Desconecta del pipe y libera recursos.
    /// </summary>
    public void Disconnect()
    {
        lock (_sendLock)
        {
            try
            {
                _writer?.Dispose();
                _writer = null;
                _reader?.Dispose();
                _reader = null;

                if (_pipe != null)
                {
                    // NamedPipeClientStream no tiene Disconnect(); usar Dispose
                    _pipe.Dispose();
                    _pipe = null;
                }
            }
            catch { /* ignore */ }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
    }
}