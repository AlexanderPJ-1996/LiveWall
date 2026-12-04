using System;
using System.IO;
using System.Reflection;
using System.Windows;
using LiveWall.Core.Configuration;
using LiveWall.Core.Helpers;
using LiveWall.Core.Logging;
using LiveWall.Core.Services;

namespace LiveWall.WPF;

// Contenedor de servicios de la aplicación (composición manual, sin contenedor DI externo).
// Se inicializa una sola vez al arrancar App y se expone a las vistas/ViewModels.
internal static class AppServices
{
    private static Boolean _initialized;

    // Servicio de logging
    internal static ILogService Log { get; private set; } = null!;

    //Servicio de configuración (persistencia INI/JSON)
    internal static IConfigService Config { get; private set; } = null!;

    //Gestor de procesos externos (mpv)
    internal static IProcessManager Processes { get; private set; } = null!;

    // Servicio de wallpaper (Etapa 4: implementación con mpv --wid + WebView2 nativo)
    internal static IWallpaperService Wallpaper { get; private set; } = null!;

    // Servicio de integración con WorkerW (Etapa 5: reparenting de ventanas)
    internal static IDesktopIntegrationService DesktopIntegration { get; private set; } = null!;

    // Servicio de auto-pausa por pantalla completa (Etapa 6)
    internal static IAutoPauseService AutoPause { get; private set; } = null!;

    // Servicio de reenvío de ratón al wallpaper (Etapa 7)
    internal static IMouseToWallpaperService MouseToWallpaper { get; private set; } = null!;

    // Host nativo de WebView2 para wallpapers web (Etapa 8)
    internal static NativeWebViewHost WebViewHost { get; private set; } = null!;

    // Gestor de playlists EDL (Etapa 9)
    internal static PlaylistManager Playlist { get; private set; } = null!;

    // Servicio de inicio con Windows (Etapa 10)
    internal static IStartupService Startup { get; private set; } = null!;

    // Servicio de actualizaciones (Etapa 12)
    internal static IUpdaterService Updater { get; private set; } = null!;

    // Inicializa los servicios base. Debe llamarse una sola vez desde App.OnStartup.
    internal static void Initialize()
    {
        if (_initialized)
            return;

        _initialized = true;

        Log = new FileLogService();
        Log.Info("=== LiveWall iniciado ===");

        Config = new IniConfigService(log: Log);
        Config.Load();

        // Verificar herramientas externas requeridas (mpv.exe)
        CheckRequiredTools();

        // Sincronizar la versión local con la del ensamblado (para el updater)
        Version? asmVersion = Assembly.GetEntryAssembly()?.GetName().Version;
        if (asmVersion is not null)
        {
            String version = $"{asmVersion.Major}.{asmVersion.Minor}.{asmVersion.Build}";
            if (Config.Config.LocalVersion != version)
            {
                Config.Config.LocalVersion = version;
                Config.Save();
                Log.Info($"Versión local sincronizada con el ensamblado: {version}");
            }
        }

        Processes = new ProcessManager(Log);

        // Etapa 5: Integración con WorkerW (reparenting al escritorio)
        DesktopIntegration = new DesktopIntegrationService(Log);

        // Etapa 8: Host nativo de WebView2 (para wallpapers web; el video sigue con mpv)
        WebViewHost = new NativeWebViewHost(Log);

        // Etapa 4: Servicio de wallpaper con mpv --wid + WebView2 nativo
        Wallpaper = new WallpaperService(Processes, Log, Config, DesktopIntegration, WebViewHost);

        // Etapa 6: Auto-pausa por pantalla completa
        AutoPause = new AutoPauseService(Wallpaper, Log);
        
        // Iniciar auto-pausa si está habilitada en configuración
        if (Config.Config.AutoPauseFeature)
            AutoPause.StartMonitoring();

        // Etapa 7: Reenvío de ratón al wallpaper
        MouseToWallpaper = new MouseToWallpaperService(Wallpaper, DesktopIntegration, Config, Log);

        // Etapa 9: Gestor de playlists EDL
        Playlist = new PlaylistManager(Log)
        {
            Loop = Config.Config.PlaylistLoop,
            Shuffle = Config.Config.PlaylistShuffle
        };

        // Etapa 10: Inicio con Windows
        Startup = new StartupService(Log);

        // Activar/desactivar el reenvío de ratón cuando cambia el estado del wallpaper
        Wallpaper.StateChanged += OnWallpaperStateChanged;

        // Restaurar último wallpaper si StartWithWindows está activo
        if (Config.Config.StartWithWindows && !String.IsNullOrWhiteSpace(Config.Config.CurrentWallpaperPath))
        {
            String last = Config.Config.CurrentWallpaperPath;

            if (File.Exists(last))
                Wallpaper.ApplyVideo(last, Config.Config.SelectedScreenIndex);
            else if (last.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                _ = Wallpaper.ApplyWebAsync(last, Config.Config.SelectedScreenIndex); // Web wallpaper: usar ApplyWebAsync
            Log.Info($"Wallpaper restaurado al inicio: {last}");
        }

        // Sincronizar estado de StartWithWindows
        if (Config.Config.StartWithWindows)
            Startup.Enable();
        else
            Startup.Disable();

        // Etapa 12: Actualizador automático
        Updater = new UpdaterService(Log);

        // Generar mpv.conf con la configuración actual (loop=inf es imprescindible)
        WriteMpvConfig();

        // Comprobar actualizaciones si ha pasado tiempo suficiente (24h)
        Int64 lastCheck = Config.Config.LastUpdateCheckTicks;
        Int64 nowTicks = DateTime.UtcNow.Ticks;
        Int64 twentyFourHours = TimeSpan.FromHours(24).Ticks;
        
        if (nowTicks - lastCheck > twentyFourHours)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    UpdateInfo? update = await Updater.CheckForUpdatesAsync("AlexanderPJ-1996", "LiveWall", Config.Config.LocalVersion);
                    Config.Config.LastUpdateCheckTicks = nowTicks;
                    Config.Save();

                    if (update?.IsNewer == true)
                    {
                        Log.Info($"Actualización disponible: {update.TagName}");
                        // Notificar a UI si está suscrita (evento opcional)
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Error en comprobación automática de actualizaciones.", ex);
                }
            });
        }

        // Responder a cambios de configuración en tiempo real
        Config.ConfigChanged += OnConfigChanged;

        Log.Info($"Directorio base: {Core.Helpers.AppPaths.BaseDirectory}");
        Log.Info($"Directorio de configuración: {Core.Helpers.AppPaths.ConfigDirectory}");
        Log.Info($"Archivo INI: {Core.Helpers.AppPaths.ConfigFilePath}");
        Log.Info($"Archivo JSON: {Core.Helpers.AppPaths.ConfigJsonFilePath}");
    }

    // Libera los servicios que implementan IDisposable.
    internal static void Shutdown()
    {
        Log?.Info("=== LiveWall cerrado ===");
        (Wallpaper as IDisposable)?.Dispose();
        (DesktopIntegration as IDisposable)?.Dispose();
        (AutoPause as IDisposable)?.Dispose();
        (MouseToWallpaper as IDisposable)?.Dispose();
        WebViewHost?.Dispose();
        Playlist?.Dispose();
        (Startup as IDisposable)?.Dispose();
        (Updater as IDisposable)?.Dispose();
        (Config as IDisposable)?.Dispose();
        (Log as IDisposable)?.Dispose();
    }

    // Reacciona a cambios de estado del wallpaper para iniciar/detener el reenvío de ratón
    private static void OnWallpaperStateChanged(object? sender, WallpaperStateChangedEventArgs e)
    {
        try
        {
            if (e.IsActive && Config.Config.MouseToWallpaper)
            {
                // El hook necesita un hilo con bombeo de mensajes; usar uno dedicado
                Thread startThread = new(() => 
                {
                    try { MouseToWallpaper.Start(); }
                    catch (Exception ex) { Log.Error("Error iniciando MouseToWallpaper.", ex); }
                    System.Windows.Threading.Dispatcher.Run();
                })
                {
                    IsBackground = true,
                    Name = "MouseToWallpaper"
                };
                startThread.Start();
            }
            else if (!e.IsActive)
            {
                MouseToWallpaper.Stop();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Error procesando cambio de estado del wallpaper.", ex);
        }
    }

    // Escribe Tools/mpv/mpv.conf con la configuración actual.
    // loop=inf es imprescindible: sin él el video termina y el wallpaper muere
    private static void WriteMpvConfig()
    {
        try
        {
            String confPath = Path.Combine(Core.Helpers.AppPaths.MpvDirectory, "mpv.conf");
            String content = 
                $"loop-file=inf{Environment.NewLine}" + 
                $"volume={Config.Config.MpvVolume}{Environment.NewLine}" + 
                $"{(Config.Config.MpvDeband ? "deband=yes" : "deband=no")}{Environment.NewLine}" + 
                $"hwdec={Config.Config.MpvHwDec}{Environment.NewLine}" + 
                $"keep-open=no{Environment.NewLine}" + 
                $"no-border{Environment.NewLine}" + 
                $"no-osd{Environment.NewLine}" + 
                $"mute=no{Environment.NewLine}";

            // Solo reescribir si el contenido difiere (evita escrituras innecesarias)
            if (!File.Exists(confPath) || File.ReadAllText(confPath) != content)
            {
                File.WriteAllText(confPath, content);
                Log.Info($"mpv.conf generado en: {confPath}");
            }
        }
        catch (Exception ex)
        {
            Log.Error("No se pudo generar mpv.conf.", ex);
        }
    }

    private static void OnConfigChanged(Object? sender, ConfigChangedEventArgs e)
    {
        if (e.Key.Equals("AutoPauseFeature", StringComparison.OrdinalIgnoreCase))
        {
            Boolean enabled = e.NewValue is Boolean b && b;
            Log.Info($"Configuración AutoPauseFeature cambiada a: {enabled}");
            if (enabled)
                AutoPause.StartMonitoring();
            else
                AutoPause.StopMonitoring();
        }
        else if (e.Key.Equals("PlaylistLoop", StringComparison.OrdinalIgnoreCase))
        {
            Boolean enabled = e.NewValue is Boolean b && b;
            Playlist.Loop = enabled;
            Log.Info($"Configuración PlaylistLoop cambiada a: {enabled}");
        }
        else if (e.Key.Equals("PlaylistShuffle", StringComparison.OrdinalIgnoreCase))
        {
            Boolean enabled = e.NewValue is Boolean b && b;
            Playlist.Shuffle = enabled;
            Log.Info($"Configuración PlaylistShuffle cambiada a: {enabled}");
        }
        else if (e.Key.Equals("StartWithWindows", StringComparison.OrdinalIgnoreCase))
        {
            Boolean enabled = e.NewValue is Boolean b && b;
            if (enabled)
                Startup.Enable();
            else
                Startup.Disable();
            Log.Info($"Configuración StartWithWindows cambiada a: {enabled}");
        }
        else if (e.Key is "MpvVolume" or "MpvDeband" or "MpvHwDec")
        {
            // Regenerar mpv.conf para que mpv tome los nuevos valores en la próxima ejecución
            WriteMpvConfig();
            Log.Info($"Configuración mpv actualizada ({e.Key}); mpv.conf regenerado.");
        }
    }

    /// <summary>
    /// Verifica que las herramientas externas requeridas estén presentes.
    /// Si faltan, muestra un diálogo informativo con URLs de descarga.
    /// </summary>
    private static void CheckRequiredTools()
    {
        var (allPresent, missing) = AppPaths.CheckRequiredTools();
        if (missing.Length == 0)
        {
            Log.Info("Todas las herramientas externas están presentes.");
            return;
        }

        var msg = "Faltan herramientas externas necesarias para LiveWall:\n\n";
        foreach (var m in missing)
            msg += "• " + m + "\n";

        msg += "\nDescargue las herramientas y colóquelas en la carpeta Tools/:\n" +
               "• mpv.exe: https://github.com/mpv-player/mpv-build/releases\n\n" +
               "WebView2 Runtime ya viene en Windows 10/11. Si falla, instale desde:\n" +
               "https://go.microsoft.com/fwlink/p/?LinkId=2124703\n\n" +
               "Después de colocar mpv.exe, reinicie LiveWall.";

        Log.Warn("Faltan herramientas externas: " + String.Join(", ", missing));

        // Mostrar diálogo solo si hay una ventana principal (UI lista)
        try
        {
            if (Application.Current?.MainWindow != null)
            {
                MessageBox.Show(
                    msg,
                    "LiveWall - Herramientas requeridas",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        catch { /* UI aún no disponible, se ignora */ }
    }
}