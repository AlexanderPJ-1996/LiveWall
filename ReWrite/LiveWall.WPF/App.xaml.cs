using System;
using System.Windows;
using System.Windows.Threading;
using LiveWall.WPF.Views;

namespace LiveWall.WPF;

// Interaction logic for App.xaml
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Inicializar servicios base (logger, configuración, gestor de procesos).
        AppServices.Initialize();

        // Sincronizar ViewModel de la ventana principal (ya creada por App.xaml)
        if (MainWindow is Views.Inicio inicio && inicio.DataContext is ViewModels.InicioVM vm)
        {
            vm.Initialize();
        }

        // Enganchar manejadores globales de excepciones.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        AppServices.Log.Info("Aplicación iniciada correctamente.");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppServices.Shutdown();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppServices.Log.Critical("Excepción no controlada en el hilo de UI.", e.Exception);
        MessageBox.Show(
            $"Se produjo un error inesperado:\n\n{e.Exception.Message}\n\nSe ha registrado en el log.",
            "LiveWall - Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        AppServices.Log.Critical($"Excepción no controlada en el dominio de aplicación (IsTerminating={e.IsTerminating}).", ex);
    }

    private void OnUnobservedTaskException(object? sender, System.Threading.Tasks.UnobservedTaskExceptionEventArgs e)
    {
        AppServices.Log.Error("Excepción no observada en una Task.", e.Exception);
        e.SetObserved();
    }
}