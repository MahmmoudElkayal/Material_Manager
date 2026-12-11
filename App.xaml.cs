using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager
{
    public partial class App : Application
    {
        private IAppLogger? _logger;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var root = new AppCompositionRoot();
            _logger = root.Logger;

            // Global crash guards: log everything, never surface a raw stack trace.
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            // The login dialog is shown before the main window exists, so keep the
            // application alive explicitly and switch modes once MainWindow is shown.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            if (!root.DialogService.ShowLogin())
            {
                Shutdown(0);
                return;
            }

            var mainWindow = root.CreateMainWindow();
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            _logger?.LogError("DispatcherUnhandledException", e.Exception);

            MessageBox.Show(
                "An unexpected error occurred. The application will try to continue.\n\n" +
                "Details have been written to the application log.",
                "Unexpected Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            e.Handled = true;
        }

        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception exception)
            {
                _logger?.LogError("AppDomain.UnhandledException", exception);
            }
            else
            {
                _logger?.LogInfo(
                    "AppDomain.UnhandledException",
                    e.ExceptionObject?.ToString() ?? "(no exception information)");
            }
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            _logger?.LogError("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        }
    }
}
