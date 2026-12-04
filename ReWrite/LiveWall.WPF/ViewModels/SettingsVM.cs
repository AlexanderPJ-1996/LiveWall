using System;
using System.Windows;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveWall.Core.Interop;

namespace LiveWall.WPF.ViewModels;

// ViewModel del editor visual de configuración (Etapa 13).
// Expone cada clave de config.ini como propiedad bindeable.
public partial class SettingsVM : ObservableObject
{
    #region Texto
    [ObservableProperty] public partial String TxTTitle { get; set; } = "LiveWall - Configuración";
    #endregion

    #region Reproducción y rendimiento
    [ObservableProperty] public partial bool AutoPauseFeature { get; set; }
    [ObservableProperty] public partial bool ForceAutoRefresh { get; set; }
    [ObservableProperty] public partial int MpvVolume { get; set; }
    [ObservableProperty] public partial bool MpvDeband { get; set; }
    [ObservableProperty] public partial int MpvHwDecIndex { get; set; }
    #endregion

    #region Interacción
    [ObservableProperty] public partial bool MouseToWallpaper { get; set; }
    [ObservableProperty] public partial bool ForceMouseToWallpaper { get; set; }
    #endregion

    #region Pantallas múltiples
    public ObservableCollection<ScreenItem> Screens { get; } = new();

    [ObservableProperty] public partial int SelectedScreenIndex { get; set; }
    #endregion

    #region Wallpaper web
    [ObservableProperty] public partial bool AutoYouTubeParse { get; set; }
    [ObservableProperty] public partial bool ForceWebView { get; set; }
    #endregion

    #region Playlist
    [ObservableProperty] public partial bool PlaylistLoop { get; set; }
    [ObservableProperty] public partial bool PlaylistShuffle { get; set; }
    #endregion

    #region Interfaz
    [ObservableProperty] public partial bool RedResetButton { get; set; }
    [ObservableProperty] public partial bool AllFilesAllowed { get; set; }
    #endregion

    public SettingsVM()
    {
        LoadFromConfig();
    }

    /// <summary>
    /// Copia los valores de AppConfig a las propiedades bindeables.
    /// </summary>
    private void LoadFromConfig()
    {
        var c = AppServices.Config.Config;

        AutoPauseFeature = c.AutoPauseFeature;
        ForceAutoRefresh = c.ForceAutoRefresh;
        MpvVolume = c.MpvVolume;
        MpvDeband = c.MpvDeband;
        MpvHwDecIndex = (c.MpvHwDec?.ToLowerInvariant() ?? "auto") switch
        {
            "no" => 1,
            "yes" => 2,
            "vdpau" => 3,
            "cuda" => 4,
            _ => 0
        };
        MouseToWallpaper = c.MouseToWallpaper;
        ForceMouseToWallpaper = c.ForceMouseToWallpaper;
        AutoYouTubeParse = c.AutoYouTubeParse;
        ForceWebView = c.ForceWebView;
        PlaylistLoop = c.PlaylistLoop;
        PlaylistShuffle = c.PlaylistShuffle;
        RedResetButton = c.RedResetButton;
        AllFilesAllowed = c.AllFilesAllowed;

        // Enumerar monitores reales (Etapa 13: selector de pantallas)
        Screens.Clear();
        var monitors = NativeMethods.GetMonitors();
        for (int i = 0; i < monitors.Count; i++)
        {
            var m = monitors[i];
            Screens.Add(new ScreenItem
            {
                Index = i,
                Label = $"Pantalla {i + 1} - {m.Device} ({m.Width}x{m.Height})" + (i == 0 ? " (principal)" : string.Empty)
            });
        }

        SelectedScreenIndex = Math.Min(c.SelectedScreenIndex, Math.Max(Screens.Count - 1, 0));
    }

    /// <summary>
    /// Aplica todos los valores del ViewModel a AppConfig y guarda.
    /// Llamado por la vista al cerrar la ventana.
    /// </summary>
    public void ApplyToConfig()
    {
        // SetValue actualiza, guarda y dispara ConfigChanged (regenera mpv.conf, etc.)
        var svc = AppServices.Config;
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.AutoPauseFeature), AutoPauseFeature);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.ForceAutoRefresh), ForceAutoRefresh);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.MpvVolume), MpvVolume);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.MpvDeband), MpvDeband);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.MpvHwDec), MpvHwDecIndex switch
        {
            1 => "no",
            2 => "yes",
            3 => "vdpau",
            4 => "cuda",
            _ => "auto"
        });
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.MouseToWallpaper), MouseToWallpaper);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.ForceMouseToWallpaper), ForceMouseToWallpaper);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.SelectedScreenIndex), SelectedScreenIndex);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.AutoYouTubeParse), AutoYouTubeParse);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.ForceWebView), ForceWebView);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.PlaylistLoop), PlaylistLoop);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.PlaylistShuffle), PlaylistShuffle);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.RedResetButton), RedResetButton);
        svc.SetValue(nameof(LiveWall.Core.Models.AppConfig.AllFilesAllowed), AllFilesAllowed);

        AppServices.Log.Info("Configuración aplicada desde el editor visual.");
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        AppServices.Config.ResetToDefaults();
        LoadFromConfig();
    }

    [RelayCommand]
    private void Close()
    {
        foreach (Object? w in Application.Current.Windows)
        {
            if (w is Views.Settings s) s.Close();
        }
    }
}

/// <summary>
/// Item para el ComboBox de pantallas.
/// </summary>
public sealed class ScreenItem
{
    public int Index { get; init; }
    public string Label { get; init; } = string.Empty;
}
