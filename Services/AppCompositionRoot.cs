using System;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services.Export;
using ConstructionMaterialManager.Services.Storage;
using ConstructionMaterialManager.Services.Wpf;
using ConstructionMaterialManager.ViewModels;
using ConstructionMaterialManager.Windows;

namespace ConstructionMaterialManager.Services
{
    /// <summary>
    /// Single Composition Root wiring all segregated services, strategies, ViewModels, and WPF Views.
    /// </summary>
    public sealed class AppCompositionRoot
    {
        public AppCompositionRoot()
        {
            Logger = new FileAppLogger();
            DataProtector = new DpapiDataProtector();
            PasswordHasherService = new Pbkdf2PasswordHasher();
            ValidationService = new DefaultDataValidationService();
            UnitConversionPolicy = new DefaultUnitConversionPolicy();
            CalculationServiceInstance = new DefaultCalculationService(UnitConversionPolicy);

            var auditService = new AuditService(protector: DataProtector);
            AuditWriter = auditService;
            AuditReader = auditService;

            UserStore = new DpapiUserStore(protector: DataProtector, logger: Logger);
            var authService = new AuthService(UserStore, PasswordHasherService, AuditWriter, TimeProvider.System);
            AuthServiceInstance = authService;
            SessionContext = authService;
            AuthenticationService = authService;
            UserAdministrationService = authService;

            StorageCoordinator = new ProjectStorageCoordinator(new IProjectStorageProvider[]
            {
                new EncryptedProjectStorageProvider(),
                new JsonProjectStorageProvider()
            });

            ExportCoordinator = new OrderExportCoordinator(new IOrderExporter[]
            {
                new TextOrderExporter(),
                new CsvOrderExporter(ValidationService)
            });

            FileDialogService = new WpfFileDialogService();
            LifecycleService = new WpfApplicationLifecycleService();
            DialogService = new WpfDialogService(
                AuthenticationService,
                UserAdministrationService,
                SessionContext,
                AuditWriter,
                AuditReader,
                PasswordHasherService,
                CalculationServiceInstance,
                ValidationService,
                ExportCoordinator,
                FileDialogService);
        }

        public IAppLogger Logger { get; }
        public IDataProtector DataProtector { get; }
        public IPasswordHasher PasswordHasherService { get; }
        public IDataValidationService ValidationService { get; }
        public IUnitConversionPolicy UnitConversionPolicy { get; }
        public ICalculationService CalculationServiceInstance { get; }
        public IAuditWriter AuditWriter { get; }
        public IAuditReader AuditReader { get; }
        public IUserStore UserStore { get; }
        public AuthService AuthServiceInstance { get; }
        public ISessionContext SessionContext { get; }
        public IAuthenticationService AuthenticationService { get; }
        public IUserAdministrationService UserAdministrationService { get; }
        public IProjectStorageCoordinator StorageCoordinator { get; }
        public IOrderExportCoordinator ExportCoordinator { get; }
        public IFileDialogService FileDialogService { get; }
        public IApplicationLifecycleService LifecycleService { get; }
        public IDialogService DialogService { get; }

        public MainWindow CreateMainWindow()
        {
            var mainViewModel = new MainViewModel(
                SessionContext,
                AuthenticationService,
                AuditWriter,
                CalculationServiceInstance,
                ValidationService,
                StorageCoordinator,
                DialogService,
                FileDialogService,
                LifecycleService,
                TimeProvider.System);

            return new MainWindow(mainViewModel);
        }
    }
}
