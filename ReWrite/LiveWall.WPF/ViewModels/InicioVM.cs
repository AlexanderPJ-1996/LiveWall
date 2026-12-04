using System;
using System.Windows;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveWall.Core.Models;
using LiveWall.Core.Services;
using LiveWall.WPF.Views;

namespace LiveWall.WPF.ViewModels;

// Página de inicio: ViewModel
public partial class InicioVM : ObservableObject
{
    #region Texto
    [ObservableProperty] public partial String TxTTitle { get; set; } = Genr.AppName();
    [ObservableProperty] public partial String TxtStart { get; set; } = "Cargar al iniciar Windows";
    [ObservableProperty] public partial String TxtApply { get; set; } = "Aplicar";
    [ObservableProperty] public partial String TxtFiles { get; set; } = "Explorar";
    [ObservableProperty] public partial String TxtReset { get; set; } = "Reestablecer";
    #endregion

    #region ToolTip
    [ObservableProperty] public partial String TipMinim { get; set; } = "Minimizar";
    [ObservableProperty] public partial String TipClose { get; set; } = "Cerrar aplicación";
    [ObservableProperty] public partial String TipApply { get; set; } = "Aplicar fondo de pantalla";
    [ObservableProperty] public partial String TipFiles { get; set; } = "Explorar y seleccionar fondo de pantalla";
    [ObservableProperty] public partial String TipReset { get; set; } = "Reestablecer todo";
    #endregion

    #region Actualizaciones
    [ObservableProperty] public partial Boolean HasUpdate { get; set; } = false;
    [ObservableProperty] public partial String TxtUpdate { get; set; } = "¡Nueva versión disponible!";
    [ObservableProperty] public partial String TipUpdate { get; set; } = "Descargar e instalar la nueva versión";
    [ObservableProperty] public partial Boolean IsUpdating { get; set; } = false;

    public void ShowUpdate(String tag)
    {
        TxtUpdate = $"¡Nueva versión disponible: {tag}!";
        HasUpdate = true;
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        if (IsUpdating || IsBusy)
            return;

        IsUpdating = true;
        HasUpdate = true;

        try
        {
            AppConfig cfg = AppServices.Config.Config;
            UpdateInfo? update = 
                await AppServices.Updater.CheckForUpdatesAsync(UpdaterService.Owner, UpdaterService.Repo, cfg.LocalVersion);

            if (update?.IsNewer != true)
            {
                HasUpdate = false;
                return;
            }

            Progress<Int32> progress = new(p => TxtUpdate = $"Descargando... {p}%");
            String? path = await AppServices.Updater.DownloadUpdateAsync(update.TagName, progress);

            if (path is null)
            {
                AppServices.Log.Warn("No se pudo descargar la actualización.");
                TxtUpdate = "Error al descargar la actualización.";
                return;
            }

            TxtUpdate = "Instalando...";
            if (!AppServices.Updater.RunInstaller(path))
            {
                TxtUpdate = "Error al ejecutar el instalador.";
                return;
            }

            // Cerrar la aplicación para que el instalador reemplace los archivos
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            AppServices.Log.Error("Error durante la actualización.", ex);
            TxtUpdate = "Error durante la actualización.";
        }
        finally
        {
            IsUpdating = false;
            if (TxtUpdate.StartsWith("Descargando") || TxtUpdate.StartsWith("Instalando"))
                TxtUpdate = "¡Nueva versión disponible!";
        }
    }
    #endregion

    #region Wallpaper
    // Ruta o URL del wallpaper (bindeada al TextBox de la UI)
    [ObservableProperty] public partial String WallpaperPath { get; set; } = String.Empty;

    // Indica si hay una operación de wallpaper en curso (deshabilita los botones)
    [ObservableProperty] public partial Boolean IsBusy { get; set; } = false;

    // "Cargar al iniciar Windows": sincronizado con config.ini y el acceso directo de Startup
    // Inicializado a false; se sincroniza en Initialize() tras AppServices.Initialize()
    [ObservableProperty] public partial Boolean StartWithWindows { get; set; } = false;

    /// <summary>
    /// Sincroniza el estado del VM con AppServices tras la inicialización de la app.
    /// Debe llamarse después de AppServices.Initialize().
    /// </summary>
    internal void Initialize()
    {
        AppConfig cfg = AppServices.Config.Config;
        StartWithWindows = cfg.StartWithWindows && AppServices.Startup.IsEnabled;
    }

    partial void OnStartWithWindowsChanged(Boolean value)
    {
        AppConfig cfg = AppServices.Config.Config;

        try
        {
            if (value)
            {
                // Argumento = último wallpaper aplicado (para restaurarlo al arrancar)
                String last = cfg.CurrentWallpaperPath;
                AppServices.Startup.Enable(String.IsNullOrWhiteSpace(last) ? null : last);
            }
            else
            {
                AppServices.Startup.Disable();
            }

            cfg.StartWithWindows = value;
            AppServices.Config.Save();
            AppServices.Log.Info($"Inicio con Windows {(value ? "activado" : "desactivado")} desde la UI.");
        }
        catch (Exception ex)
        {
            AppServices.Log.Error("Error configurando el inicio con Windows.", ex);
            MessageBox.Show(
                $"No se pudo configurar el inicio con Windows:\n\n{ex.Message}",
                Genr.AppName(), MessageBoxButton.OK, MessageBoxImage.Error);
            // Revertir el estado visual
            StartWithWindows = !value;
        }
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (IsBusy)
            return;

        String? input = WallpaperPath?.Trim();
        if (String.IsNullOrEmpty(input))
        {
            MessageBox.Show(
                "Escriba una ruta de archivo o URL, o use el botón Explorar.",
                Genr.AppName(), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        IsBusy = true;
        try
        {
            AppConfig cfg = AppServices.Config.Config;
            Boolean isUrl = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        input.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

            if (isUrl)
            {
                // URL web: convertir YouTube si está habilitado y aplicar con WebView
                String? url = cfg.AutoYouTubeParse ? ParseYouTubeUrl(input) ?? input : input;
                await AppServices.Wallpaper.ApplyWebAsync(url, cfg.SelectedScreenIndex);
            }
            else if (input.EndsWith(".edl", StringComparison.OrdinalIgnoreCase))
            {
                // Playlist EDL de mpv
                AppServices.Wallpaper.ApplyPlaylist(input, cfg.SelectedScreenIndex);
            }
            else
            {
                // Archivo de video/GIF local
                AppServices.Wallpaper.ApplyVideo(input, cfg.SelectedScreenIndex);
            }

            // Persistir la ruta aplicada
            AppServices.Config.Save();

            // Actualizar el acceso directo de inicio con el nuevo wallpaper
            if (cfg.StartWithWindows)
                AppServices.Startup.Update(input);

            // Sincronizar el checkbox de la UI con el estado real del acceso directo
            StartWithWindows = cfg.StartWithWindows && AppServices.Startup.IsEnabled;

            AppServices.Log.Info($"Wallpaper aplicado desde la UI: {input}");
        }
        catch (Exception ex)
        {
            AppServices.Log.Error("Error al aplicar el wallpaper.", ex);
            MessageBox.Show(
                $"No se pudo aplicar el wallpaper:\n\n{ex.Message}",
                Genr.AppName(), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Browse()
    {
        AppConfig cfg = AppServices.Config.Config;

        OpenFileDialog dialog = new() 
        {
            Title = "Seleccionar fondo de pantalla",
            CheckFileExists = true
        };

        if (cfg.AllFilesAllowed)
        {
            dialog.Filter = "Todos los archivos|*.*";
        }
        else
        {
            dialog.Filter = "Videos e imágenes|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.wmv;*.m4v;*.flv;*.ts;*.m2ts;*.ogv;*.mpg;*.mpeg;*.vob;*.3gp;*.3g2;*.gif;*.webp;*.png;*.jpg;*.jpeg;*.bmp;*.apng;*.mjpeg|" +
                            "Playlists EDL|*.edl|" +
                            "Todos los archivos|*.*";
            dialog.InitialDirectory = Core.Helpers.AppPaths.VideosDirectory;
        }

        if (dialog.ShowDialog() == true)
        {
            WallpaperPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private void Reset()
    {
        try
        {
            // Detener el wallpaper y el reenvío de ratón
            AppServices.Wallpaper.Stop();
            AppServices.MouseToWallpaper.Stop();

            // Desactivar el inicio con Windows
            AppServices.Startup.Disable();

            // Restablecer la configuración a valores por defecto (y guardar)
            AppServices.Config.ResetToDefaults();

            WallpaperPath = String.Empty;
            AppServices.Log.Info("Configuración restablecida desde la UI.");
        }
        catch (Exception ex)
        {
            AppServices.Log.Error("Error al reestablecer la configuración.", ex);
            MessageBox.Show(
                $"No se pudo reestablecer la configuración:\n\n{ex.Message}",
                Genr.AppName(), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // Abre la vista previa del wallpaper indicado (Etapa 13).
    [RelayCommand]
    private void Preview()
    {
        String? input = WallpaperPath?.Trim();
        if (String.IsNullOrEmpty(input))
        {
            MessageBox.Show(
                "Escriba una ruta de archivo o URL para previsualizar.",
                Genr.AppName(), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Preview preview = new() { Owner = Application.Current.MainWindow };
        preview.Show();
        preview.Load(input);
    }

    // Abre la ventana de ajustes (editor visual de configuración, Etapa 13).
    [RelayCommand]
    private void OpenSettings()
    {
        // Evitar múltiples instancias de la ventana de ajustes
        foreach (Object? w in Application.Current.Windows)
        {
            if (w is Settings existing)
            {
                existing.Activate();
                return;
            }
        }

        Settings settings = new() { Owner = Application.Current.MainWindow };
        settings.Show();
    }

    // Convierte URLs de YouTube (watch?v=, youtu.be/, shorts/) al formato embed
    // con autoplay/loop/mute, como hacía el AutoWall original.
    private static String? ParseYouTubeUrl(String url)
    {
        // youtube.com/watch?v=ID (también con parámetros adicionales)
#pragma warning disable SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        Match match = Regex.Match(url, @"[?&]v=([A-Za-z0-9_-]{5,})");
#pragma warning restore SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        if (match.Success)
            return $"https://www.youtube.com/embed/{match.Groups[1].Value}?autoplay=1&loop=1&mute=1";

        // youtu.be/ID
#pragma warning disable SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        match = Regex.Match(url, @"youtu\.be/([A-Za-z0-9_-]{5,})");
#pragma warning restore SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        if (match.Success)
            return $"https://www.youtube.com/embed/{match.Groups[1].Value}?autoplay=1&loop=1&mute=1";

        // youtube.com/shorts/ID
#pragma warning disable SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        match = Regex.Match(url, @"youtube\.com/shorts/([A-Za-z0-9_-]{5,})");
#pragma warning restore SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        if (match.Success)
            return $"https://www.youtube.com/embed/{match.Groups[1].Value}?autoplay=1&loop=1&mute=1";

        return null;
    }
    #endregion
}
