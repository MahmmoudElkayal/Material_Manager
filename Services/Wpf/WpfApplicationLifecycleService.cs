using System.Windows;
using ConstructionMaterialManager.Abstractions;

namespace ConstructionMaterialManager.Services.Wpf
{
    public sealed class WpfApplicationLifecycleService : IApplicationLifecycleService
    {
        public void HideMainWindow()
        {
            if (Application.Current?.MainWindow is Window main)
            {
                main.Hide();
            }
        }

        public void ShowMainWindow()
        {
            if (Application.Current?.MainWindow is Window main)
            {
                main.Show();
                main.Activate();
            }
        }

        public void SetExplicitShutdownMode(bool explicitShutdown)
        {
            if (Application.Current is Application app)
            {
                app.ShutdownMode = explicitShutdown
                    ? ShutdownMode.OnExplicitShutdown
                    : ShutdownMode.OnMainWindowClose;
            }
        }

        public void Shutdown(int exitCode = 0)
        {
            Application.Current?.Shutdown(exitCode);
        }
    }
}
