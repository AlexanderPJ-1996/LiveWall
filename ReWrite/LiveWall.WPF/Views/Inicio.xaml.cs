using System;
using System.Windows;
using LiveWall.Core.Services;
using LiveWall.WPF.ViewModels;
using Wpf.Ui.Controls;

namespace LiveWall.WPF.Views;

// Página de inicio
public partial class Inicio : FluentWindow
{
    private readonly InicioVM _vm;

    public Inicio()
    {
        InitializeComponent();
        _vm = (InicioVM)DataContext;

        // Comprobar actualizaciones al abrir la ventana (async, no bloquea la UI)
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Comprobar actualizaciones al abrir la ventana (async, no bloquea la UI)
        try
        {
            var cfg = AppServices.Config.Config;
            var update = await AppServices.Updater.CheckForUpdatesAsync(
                UpdaterService.Owner, UpdaterService.Repo, cfg.LocalVersion);

            if (update?.IsNewer == true)
            {
                _vm.ShowUpdate(update.TagName);
            }
        }
        catch (Exception ex)
        {
            AppServices.Log.Error("Error comprobando actualizaciones al abrir la ventana.", ex);
        }
    }
}
