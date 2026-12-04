using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using LiveWall.Core.Models;

namespace LiveWall.WPF.Views;

// Ventana de vista previa de wallpapers (Etapa 13).
// Reproduce videos/GIFs locales con MediaElement y URLs web con WebView2 nativo,
// sin tocar el wallpaper activo ni los procesos de mpv.
public partial class Preview : Window
{
    public Preview()
    {
        InitializeComponent();
    }

    // Muestra una vista previa de la ruta o URL indicada
    public void Load(String source)
    {
        if (String.IsNullOrWhiteSpace(source))
        {
            LblEmpty.Visibility = Visibility.Visible;
            return;
        }

        Boolean isUrl = source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || 
            source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        try
        {
            if (isUrl)
            {
                // URL web: WebView2 (con conversión de YouTube si aplica)
                Player.Visibility = Visibility.Collapsed;
                Player.Close();
                Web.Visibility = Visibility.Visible;
                LblEmpty.Visibility = Visibility.Collapsed;

                AppConfig cfg = AppServices.Config.Config;
                String url = cfg.AutoYouTubeParse ? ParseYouTubeUrl(source) ?? source : source;
                Web.Source = new Uri(url);
                Title = $"Vista previa - {source}";
            }
            else if (File.Exists(source))
            {
                // Archivo local: MediaElement
                Web.Visibility = Visibility.Collapsed;
                Player.Visibility = Visibility.Visible;
                LblEmpty.Visibility = Visibility.Collapsed;

                Player.Source = new Uri(source);
                Player.IsMuted = true; // No molestar con audio en la previsualización
                Player.Play();
                Title = $"Vista previa - {Path.GetFileName(source)}";
            }
            else
            {
                LblEmpty.Text = "El archivo no existe.";
                LblEmpty.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            AppServices.Log.Error("Error en la vista previa.", ex);
            LblEmpty.Text = $"No se pudo mostrar la vista previa:\n{ex.Message}";
            LblEmpty.Visibility = Visibility.Visible;
        }
    }

    // Reproduce en bucle (loop) el video de la vista previa
    private void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        Player.Position = TimeSpan.Zero;
        Player.Play();
    }

    protected override void OnClosed(EventArgs e)
    {
        // Liberar recursos del reproductor y del WebView
        try { Player.Close(); } catch { /* ignore */ }
        try { Web.Dispose(); } catch { /* ignore */ }
        base.OnClosed(e);
    }

    // Convierte URLs de YouTube al formato embed (misma lógica que InicioVM)
    private static String? ParseYouTubeUrl(String url)
    {
#pragma warning disable SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        Match match = Regex.Match(url, @"[?&]v=([A-Za-z0-9_-]{5,})");
#pragma warning restore SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        if (match.Success)
            return $"https://www.youtube.com/embed/{match.Groups[1].Value}?autoplay=1&loop=1&mute=1";

#pragma warning disable SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        match = Regex.Match(url, @"youtu\.be/([A-Za-z0-9_-]{5,})");
#pragma warning restore SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        if (match.Success)
            return $"https://www.youtube.com/embed/{match.Groups[1].Value}?autoplay=1&loop=1&mute=1";

#pragma warning disable SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        match = Regex.Match(url, @"youtube\.com/shorts/([A-Za-z0-9_-]{5,})");
#pragma warning restore SYSLIB1045 // Convertir en 'GeneratedRegexAttribute'.
        if (match.Success)
            return $"https://www.youtube.com/embed/{match.Groups[1].Value}?autoplay=1&loop=1&mute=1";

        return null;
    }
}
