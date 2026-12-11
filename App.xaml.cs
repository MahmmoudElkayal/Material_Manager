using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Windows;

namespace ConstructionMaterialManager
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Global crash guards: log everything, never surface a raw stack trace.
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            // The login dialog is shown before the main window exists, so keep the
            // application alive explicitly and switch modes once MainWindow is shown.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var auditService = new AuditService();
            var authService = new AuthService(auditService: auditService);

            var loginWindow = new LoginWindow(authService);
            if (loginWindow.ShowDialog() != true || authService.CurrentUser is null)
            {
                Shutdown(0);
                return;
            }

            var mainWindow = new MainWindow(authService, auditService);
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLogger.LogError("DispatcherUnhandledException", e.Exception);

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
                AppLogger.LogError("AppDomain.UnhandledException", exception);
            }
            else
            {
                AppLogger.LogInfo(
                    "AppDomain.UnhandledException",
                    e.ExceptionObject?.ToString() ?? "(no exception information)");
            }
        }

        private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            AppLogger.LogError("TaskScheduler.UnobservedTaskException", e.Exception);
            e.SetObserved();
        }
    }
}
