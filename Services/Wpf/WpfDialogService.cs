using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.ViewModels;
using ConstructionMaterialManager.Windows;

namespace ConstructionMaterialManager.Services.Wpf
{
    public sealed class WpfDialogService : IDialogService
    {
        private readonly IAuthenticationService _authenticationService;
        private readonly IUserAdministrationService _userAdminService;
        private readonly ISessionContext _sessionContext;
        private readonly IAuditWriter _auditWriter;
        private readonly IAuditReader _auditReader;
        private readonly IPasswordHasher _passwordHasher;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private readonly IOrderExportCoordinator _exportCoordinator;
        private readonly IFileDialogService _fileDialogService;

        public WpfDialogService(
            IAuthenticationService authenticationService,
            IUserAdministrationService userAdminService,
            ISessionContext sessionContext,
            IAuditWriter auditWriter,
            IAuditReader auditReader,
            IPasswordHasher passwordHasher,
            ICalculationService calculationService,
            IDataValidationService validationService,
            IOrderExportCoordinator exportCoordinator,
            IFileDialogService fileDialogService)
        {
            _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
            _userAdminService = userAdminService ?? throw new ArgumentNullException(nameof(userAdminService));
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _auditReader = auditReader ?? throw new ArgumentNullException(nameof(auditReader));
            _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
            _calculationService = calculationService ?? throw new ArgumentNullException(nameof(calculationService));
            _validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
            _exportCoordinator = exportCoordinator ?? throw new ArgumentNullException(nameof(exportCoordinator));
            _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));
        }

        public void ShowInfo(string message, string title)
            => ShowMessage(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

        public void ShowWarning(string message, string title)
            => ShowMessage(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

        public void ShowError(string message, string title)
            => ShowMessage(message, title, MessageBoxButton.OK, MessageBoxImage.Error);

        public bool Confirm(string message, string title, bool isWarning = false)
            => ShowMessage(
                message,
                title,
                MessageBoxButton.YesNo,
                isWarning ? MessageBoxImage.Warning : MessageBoxImage.Question) == MessageBoxResult.Yes;

        public DialogConfirmationResult ConfirmYesNoCancel(string message, string title, bool isWarning = true)
        {
            MessageBoxResult result = ShowMessage(
                message,
                title,
                MessageBoxButton.YesNoCancel,
                isWarning ? MessageBoxImage.Warning : MessageBoxImage.Question);

            return result switch
            {
                MessageBoxResult.Yes => DialogConfirmationResult.Yes,
                MessageBoxResult.No => DialogConfirmationResult.No,
                _ => DialogConfirmationResult.Cancel
            };
        }

        public string? PromptPassword(
            string title,
            string prompt,
            bool requireConfirmation = false,
            bool enforcePolicy = false)
        {
            var window = new PasswordPromptWindow(
                title, prompt, requireConfirmation, enforcePolicy, _passwordHasher);
            AssignOwnerIfVisible(window);

            return window.ShowDialog() == true ? window.EnteredPassword : null;
        }

        public bool ShowLogin()
        {
            var vm = new LoginViewModel(_authenticationService);
            var window = new LoginWindow(vm);
            return window.ShowDialog() == true && _sessionContext.CurrentUser is not null;
        }

        public Material? ShowEditMaterial(Material material, IReadOnlyList<Material> catalog)
        {
            var vm = new EditMaterialViewModel(material, catalog, _calculationService, _validationService);
            var window = new EditMaterialWindow(vm);
            AssignOwnerIfVisible(window);

            return window.ShowDialog() == true ? window.UpdatedMaterial : null;
        }

        public void ShowCalculator(IList<Material> materials, IList<Order> orders, Action? onOrderCreated = null)
        {
            var vm = new CalculatorViewModel(
                materials,
                orders,
                _sessionContext,
                _auditWriter,
                _calculationService,
                _validationService,
                this,
                onOrderCreated);
            var window = new CalculatorWindow(vm);
            AssignOwnerIfVisible(window);
            window.ShowDialog();
        }

        public void ShowOrders(IList<Order> orders, Action? onOrdersChanged = null)
        {
            var vm = new OrdersViewModel(
                orders,
                _sessionContext,
                _auditWriter,
                _exportCoordinator,
                this,
                _fileDialogService,
                onOrdersChanged);
            var window = new OrdersWindow(vm);
            AssignOwnerIfVisible(window);
            window.ShowDialog();
        }

        public bool ShowChangePassword()
        {
            var vm = new ChangePasswordViewModel(_authenticationService);
            var window = new ChangePasswordWindow(vm);
            AssignOwnerIfVisible(window);
            return window.ShowDialog() == true;
        }

        public void ShowUserManagement()
        {
            var vm = new UserManagementViewModel(_userAdminService, _sessionContext, this);
            var window = new UserManagementWindow(vm);
            AssignOwnerIfVisible(window);
            window.ShowDialog();
        }

        public void ShowAuditLog()
        {
            var vm = new AuditLogViewModel(_auditReader);
            var window = new AuditLogWindow(vm);
            AssignOwnerIfVisible(window);
            window.ShowDialog();
        }

        private static MessageBoxResult ShowMessage(
            string message,
            string title,
            MessageBoxButton buttons,
            MessageBoxImage icon)
        {
            Window? owner = GetActiveOwner();
            return owner is null
                ? MessageBox.Show(message, title, buttons, icon)
                : MessageBox.Show(owner, message, title, buttons, icon);
        }

        private static void AssignOwnerIfVisible(Window dialog)
        {
            Window? owner = GetActiveOwner();
            if (owner is not null && !ReferenceEquals(owner, dialog))
            {
                dialog.Owner = owner;
            }
        }

        private static Window? GetActiveOwner()
        {
            if (Application.Current is null)
                return null;

            Window? active = Application.Current.Windows
                .OfType<Window>()
                .FirstOrDefault(w => w.IsActive && w.IsVisible);

            if (active is not null)
                return active;

            if (Application.Current.MainWindow is Window main && main.IsVisible)
                return main;

            return null;
        }
    }
}
