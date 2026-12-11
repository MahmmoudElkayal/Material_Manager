namespace ConstructionMaterialManager.Abstractions
{
    /// <summary>
    /// Abstracts application window lifecycle (hide/show/shutdown) so session locking
    /// and exit handling in ViewModels can be unit-tested without a WPF Application instance.
    /// </summary>
    public interface IApplicationLifecycleService
    {
        void HideMainWindow();
        void ShowMainWindow();
        void SetExplicitShutdownMode(bool explicitShutdown);
        void Shutdown(int exitCode = 0);
    }
}
