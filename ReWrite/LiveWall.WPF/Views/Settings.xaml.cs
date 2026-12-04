using System;
using System.Windows;
using LiveWall.WPF.ViewModels;
using Wpf.Ui.Controls;

namespace LiveWall.WPF.Views;

/// <summary>
/// Editor visual de configuración (Etapa 13).
/// </summary>
public partial class Settings : FluentWindow
{
    public Settings()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Guarda la configuración al cerrar la ventana.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Persistir los valores del ViewModel antes de cerrar
        if (DataContext is SettingsVM vm)
        {
            vm.ApplyToConfig();
        }
        base.OnClosing(e);
    }
}
