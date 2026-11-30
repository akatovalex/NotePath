using System;
using System.Windows;
using System.Windows.Threading;

namespace NotePath;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Ошибка запуска NotePath:\n\n{e.Exception.Message}\n\n{e.Exception.InnerException?.Message}",
            "NotePath — Ошибка",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
        Shutdown(1);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            MessageBox.Show(
                $"Критическая ошибка NotePath:\n\n{ex.Message}",
                "NotePath — Ошибка",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}