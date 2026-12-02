using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace LiveWall.WPF.Views;

// Página de inicio
public partial class Inicio : Window
{
    public Inicio()
    {
        InitializeComponent();
    }

    #region Barra de título
    // Mover ventana
    void MoverWin(Object sender, MouseButtonEventArgs e)
    {
        if (sender is null)
            return;

        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    // Minimizar ventana
    void WinMinim(Object sender, RoutedEventArgs e)
    {
        if (sender is null || sender is not Button)
            return;

        WindowState = WindowState.Minimized;
    }

    // Cerrar ventana
    void WinClose(Object sender, RoutedEventArgs e)
    {
        if (sender is null || sender is not Button)
            return;

        Close();
    }
    #endregion
}
