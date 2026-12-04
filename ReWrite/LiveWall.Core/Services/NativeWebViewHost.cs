using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using LiveWall.Core.Interop;
using LiveWall.Core.Logging;

namespace LiveWall.Core.Services;

/// <summary>
/// Host nativo de WebView2 embebido en la aplicación.
/// Crea una ventana Win32 propia en un hilo STA dedicado, hostea un CoreWebView2Controller
/// sobre ella y ejecuta su propio message loop. Se integra con el escritorio (WorkerW)
/// a través de <see cref="IDesktopIntegrationService"/>.
///
/// No depende de WinForms ni de WPF: usa directamente la API CoreWebView2.
/// </summary>
public sealed class NativeWebViewHost : IDisposable
{
    private readonly ILogService _log;

    private CoreWebView2Controller? _controller;
    private IntPtr _hwnd = IntPtr.Zero;
    private Thread? _uiThread;
    private uint _uiThreadId;
    private MessageLoopSyncContext? _uiSync;
    private NativeMethods.WndProcDelegate? _wndProcDelegate;
    private TaskCompletionSource<bool>? _readyTcs;

    private readonly object _lock = new();
    private volatile bool _disposed;
    private volatile bool _isReady;

    /// <summary>Handle de la ventana nativa que hostea el WebView2.</summary>
    public IntPtr WindowHandle
    {
        get { lock (_lock) return _hwnd; }
    }

    /// <summary>Indica si el CoreWebView2 está inicializado y listo.</summary>
    public bool IsReady => _isReady;

    /// <summary>Carpeta de datos de usuario del WebView2 (aislada, portable).</summary>
    public string UserDataFolder { get; }

    public NativeWebViewHost(ILogService log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
        UserDataFolder = System.IO.Path.Combine(
            Core.Helpers.AppPaths.ConfigDirectory,
            "WebView2UserData");
    }

    /// <summary>
    /// Inicia el WebView2 en una ventana nativa dedicada y navega a <paramref name="initialUrl"/>.
    /// Devuelve true si el control quedó inicializado correctamente.
    /// </summary>
    public async Task<bool> StartAsync(string initialUrl, CancellationToken cancellationToken = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(NativeWebViewHost));

        if (_uiThread != null || _isReady)
        {
            _log.Debug("WebView2: estado previo detectado. Limpiando antes de reiniciar.");
            Stop();
        }

        // Si ya hay un estado previo, limpiarlo antes de iniciar uno nuevo.
        // Esto permite reutilizar el host incluso si quedó en estado parcialmente inconsistente.
        if (_uiThread != null)
        {
            _log.Debug("WebView2: estado previo detectado. Limpiando antes de reiniciar.");
            Stop();
        }

        _readyTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _uiThread = new Thread(() => UIMain(initialUrl))
        {
            IsBackground = true,
            Name = "LiveWall.WebView2Host"
        };
        _uiThread.SetApartmentState(ApartmentState.STA);
        _uiThread.Start();

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            var ok = await _readyTcs.Task.WaitAsync(cts.Token).ConfigureAwait(false);
            return ok && _isReady;
        }
        catch (OperationCanceledException)
        {
            _log.Warn("WebView2: timeout o cancelación durante la inicialización.");
            return false;
        }
        catch (Exception ex)
        {
            _log.Error("WebView2: error durante la inicialización.", ex);
            return false;
        }
    }

    /// <summary>Navega a una nueva URL (thread-safe).</summary>
    public void Navigate(string url)
    {
        if (_disposed || !_isReady) { _log.Warn("WebView2: Navigate() llamado pero no está listo."); return; }
        if (string.IsNullOrWhiteSpace(url)) return;

        PostToUi(() =>
        {
            try { _controller?.CoreWebView2?.Navigate(url); }
            catch (Exception ex) { _log.Warn("WebView2: error al navegar.", ex); }
        });
    }

    /// <summary>Pausa todos los elementos video/audio de la página.</summary>
    public void Pause()
    {
        if (_disposed || !_isReady) return;
        ExecuteScript("document.querySelectorAll('video, audio').forEach(function(el){ try { el.pause(); } catch(e){} });");
    }

    /// <summary>Reanuda todos los elementos video/audio de la página.</summary>
    public void Resume()
    {
        if (_disposed || !_isReady) return;
        ExecuteScript("document.querySelectorAll('video, audio').forEach(function(el){ try { el.play().catch(function(){}); } catch(e){} });");
    }

    /// <summary>Ejecuta JavaScript arbitrario en la página (thread-safe).</summary>
    public void ExecuteScript(string script)
    {
        if (_disposed || !_isReady || string.IsNullOrWhiteSpace(script)) return;

        PostToUi(() =>
        {
            try { _ = _controller?.CoreWebView2?.ExecuteScriptAsync(script); }
            catch (Exception ex) { _log.Warn("WebView2: error ejecutando script.", ex); }
        });
    }

    private void PostToUi(Action action)
    {
        var sync = _uiSync;
        if (sync == null) { action(); return; }
        sync.Post(_ => action(), null);
    }

    #region Hilo UI / message loop

    private void UIMain(string initialUrl)
    {
        _uiThreadId = NativeMethods.GetCurrentThreadId();

        try
        {
            var hwnd = CreateHiddenWindow();
            if (hwnd == IntPtr.Zero)
            {
                _log.Error("WebView2: no se pudo crear la ventana nativa.");
                _readyTcs?.TrySetResult(false);
                return;
            }

            lock (_lock) _hwnd = hwnd;

            // Instalar contexto de sincronización propio para poder recibir
            // continuaciones async dentro del message loop de este hilo.
            _uiSync = new MessageLoopSyncContext(hwnd);
            SynchronizationContext.SetSynchronizationContext(_uiSync);

            // Lanzar la creación del control (continuación se postea al message loop).
            _ = CreateControllerAsync(initialUrl);

            // Loop de mensajes del hilo hasta WM_QUIT.
            MessageLoop(hwnd);
        }
        catch (Exception ex)
        {
            _log.Error("WebView2: error en el hilo UI.", ex);
            _readyTcs?.TrySetResult(false);
        }
    }

    private async Task CreateControllerAsync(string initialUrl)
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: UserDataFolder,
                options: new CoreWebView2EnvironmentOptions()).ConfigureAwait(true);

            var hwnd = WindowHandle;
            if (hwnd == IntPtr.Zero)
            {
                _log.Error("WebView2: handle de ventana no disponible al crear el control.");
                _readyTcs?.TrySetResult(false);
                return;
            }

            var controller = await env.CreateCoreWebView2ControllerAsync(hwnd).ConfigureAwait(true);
            _controller = controller;

            // Ajustar bounds al tamaño del cliente de la ventana.
            UpdateBounds();

            // Fondo transparente y configuración de reproducción.
            try
            {
                controller.DefaultBackgroundColor = System.Drawing.Color.Transparent;
                var settings = controller.CoreWebView2.Settings;
                settings.AreDefaultContextMenusEnabled = false;
                settings.AreDevToolsEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.IsZoomControlEnabled = false;
                settings.AreBrowserAcceleratorKeysEnabled = false;
            }
            catch (Exception ex)
            {
                _log.Debug($"WebView2: no se pudieron ajustar algunos settings: {ex.Message}");
            }

            controller.IsVisible = true;

            // Suscribir eventos de navegación para diagnóstico.
            controller.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                if (e.IsSuccess)
                    _log.Info("WebView2: navegación completada.");
                else
                    _log.Warn($"WebView2: navegación falló ({e.WebErrorStatus}).");
            };

            if (!string.IsNullOrWhiteSpace(initialUrl))
            {
                try { controller.CoreWebView2.Navigate(initialUrl); }
                catch (Exception ex) { _log.Warn("WebView2: error en navegación inicial.", ex); }
            }

            _isReady = true;
            _log.Info("WebView2 inicializado correctamente.");
            _readyTcs?.TrySetResult(true);
        }
        catch (Exception ex)
        {
            _log.Error("WebView2: error creando el CoreWebView2Controller.", ex);
            _readyTcs?.TrySetResult(false);
        }
    }

    private IntPtr CreateHiddenWindow()
    {
        var hInstance = NativeMethods.GetModuleHandle(null);
        if (hInstance == IntPtr.Zero)
        {
            _log.Error("WebView2: no se pudo obtener el módulo de la aplicación.");
            return IntPtr.Zero;
        }

        _wndProcDelegate = WndProc;

        _wndProcDelegate = WndProc;
        var wndClass = new NativeMethods.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInstance,
            lpszClassName = "LiveWall.WebView2Host"
        };

        var atom = NativeMethods.RegisterClassEx(ref wndClass);
        if (atom == 0)
        {
            var err = Marshal.GetLastWin32Error();
            // ERROR_CLASS_ALREADY_EXISTS (1410) es benigno: la clase ya estaba registrada.
            if (err != 1410)
            {
                _log.Error($"WebView2: no se pudo registrar la clase de ventana. Error: {err}");
                return IntPtr.Zero;
            }
        }

        var hwnd = NativeMethods.CreateWindowEx(
            NativeMethods.WS_EX_NOACTIVATE,
            "LiveWall.WebView2Host",
            "LiveWall WebView2 Host",
            NativeMethods.WS_POPUP,
            0, 0, 1, 1,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);

        if (hwnd == IntPtr.Zero)
        {
            _log.Error($"WebView2: no se pudo crear la ventana. Error: {Marshal.GetLastWin32Error()}");
            return IntPtr.Zero;
        }

        return hwnd;
    }

    private void MessageLoop(IntPtr hwnd)
    {
        while (!_disposed)
        {
            var result = NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0);
            if (result == 0 || result == -1) // WM_QUIT o error
                break;

            NativeMethods.TranslateMessage(ref msg);
            NativeMethods.DispatchMessage(ref msg);
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_SIZE:
                UpdateBounds();
                return IntPtr.Zero;

            case NativeMethods.WM_APP:
                // Drenar callbacks posteados desde otros hilos.
                _uiSync?.DrainQueue();
                return IntPtr.Zero;

            case NativeMethods.WM_DESTROY:
                NativeMethods.PostQuitMessage(0);
                return IntPtr.Zero;

            case NativeMethods.WM_CLOSE:
                // Destruir la ventana y detener el host.
                if (hWnd != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyWindow(hWnd); } catch { /* ignore */ }
                    NativeMethods.PostQuitMessage(0);
                }
                return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void UpdateBounds()
    {
        var controller = _controller;
        var hwnd = WindowHandle;
        if (controller == null || hwnd == IntPtr.Zero) return;

        if (NativeMethods.GetClientRect(hwnd, out var rect))
        {
            var w = Math.Max(1, rect.Right - rect.Left);
            var h = Math.Max(1, rect.Bottom - rect.Top);
            try { controller.Bounds = new System.Drawing.Rectangle(0, 0, w, h); }
            catch (Exception ex) { _log.Debug($"WebView2: error ajustando bounds: {ex.Message}"); }
        }
    }

    #endregion
    public void Stop()
    {
        if (_disposed) return;

        var thread = _uiThread;
        var hwnd = WindowHandle;

        try
        {
            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

            if (thread != null && thread.IsAlive)
            {
                if (!thread.Join(3000))
                {
                    _log.Warn("WebView2: el hilo UI no terminó a tiempo; forzando WM_QUIT.");
                    if (_uiThreadId != 0)
                        NativeMethods.PostThreadMessage(_uiThreadId, NativeMethods.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                    thread.Join(1000);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warn("WebView2: error deteniendo el host.", ex);
        }
        finally
        {
            try
            {
                var controller = _controller;
                if (controller != null)
                {
                    _controller = null;
                    try { controller.Close(); } catch { /* ignore */ }
                }
            }
            catch (Exception ex)
            {
                _log.Warn("WebView2: error cerrando el controlador.", ex);
            }

            _isReady = false;
            _uiThread = null;
            _uiThreadId = 0;
            _hwnd = IntPtr.Zero;
            _uiSync = null;
            _wndProcDelegate = null;
            _readyTcs?.TrySetResult(false);
            _readyTcs = null;

            _log.Debug("WebView2: host detenido y reseteado.");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;

        try { Stop(); } catch { /* ignore */ }

        _disposed = true;
        _isReady = false;
        _readyTcs?.TrySetCanceled();
    }

    #region MessageLoopSyncContext

    /// <summary>
    /// SynchronizationContext mínimo que despacha callbacks dentro del message loop
    /// del hilo que hostea el WebView2, despertándolo con WM_APP.
    /// </summary>
    private sealed class MessageLoopSyncContext : SynchronizationContext
    {
        private readonly IntPtr _hwnd;
        private readonly Queue<(SendOrPostCallback cb, object? state)> _queue = new();
        private readonly object _gate = new();

        public MessageLoopSyncContext(IntPtr hwnd) => _hwnd = hwnd;

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_gate) _queue.Enqueue((d, state));
            NativeMethods.PostMessage(_hwnd, NativeMethods.WM_APP, IntPtr.Zero, IntPtr.Zero);
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
            // Best-effort: ejecutar en línea si estamos en el hilo correcto.
            if (SynchronizationContext.Current == this) { d(state); return; }
            Post(d, state);
        }

        public void DrainQueue()
        {
            while (true)
            {
                (SendOrPostCallback cb, object? state) item;
                lock (_gate)
                {
                    if (_queue.Count == 0) return;
                    item = _queue.Dequeue();
                }

                try { item.cb(item.state); }
                catch { /* evitar tumbar el message loop */ }
            }
        }
    }

    #endregion
}
