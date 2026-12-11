using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class MainViewModel : ObservableObject, IDisposable
    {
        public static readonly TimeSpan DefaultIdleLockTimeout = TimeSpan.FromMinutes(15);

        private static readonly IReadOnlyList<string> s_categories =
            new[] { "Concrete", "Steel", "Paint", "Tiles", "General" };

        private static readonly IReadOnlyList<string> s_units =
            new[] { "Ton", "kg", "m³", "m²", "Liter", "Piece" };

        private readonly ISessionContext _sessionContext;
        private readonly IAuthenticationService _authenticationService;
        private readonly IAuditWriter _auditWriter;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private readonly IProjectStorageCoordinator _storageCoordinator;
        private readonly IDialogService _dialogService;
        private readonly IFileDialogService _fileDialogService;
        private readonly IApplicationLifecycleService _lifecycleService;
        private readonly TimeProvider _timeProvider;

        private string _newMaterialName = string.Empty;
        private string? _selectedNewCategory;
        private string? _selectedNewUnit;
        private string _newMaterialPriceText = string.Empty;
        private bool _isNewNameInvalid;
        private string _newNameToolTip = "Enter unique material name";
        private bool _isNewPriceInvalid;
        private string _newPriceToolTip = "Enter positive price in EGP";

        private string? _lastSavedPath;
        private DateTime? _lastSavedTime;
        private DateTime _lastActivityUtc;
        private bool _isDirty;
        private bool _showAllTimeSpend;
        private bool _isBusy;
        private bool _isLocking;
        private bool _disposed;

        private int _catalogCount;
        private int _ordersCount;
        private string _pendingCountText = "Pending: 0";
        private string _totalSpentDisplay = "EGP 0";
        private string _spendScopeLabel = "This Month";
        private string _spendScopeToggleText = "All Time";
        private string _windowTitle = "Construction Material Manager";
        private string _statusText = "Not saved yet";
        private string _materialCountStatus = "Materials: 0";
        private string _userStatusText = "User: —";

        public MainViewModel(
            ISessionContext sessionContext,
            IAuthenticationService authenticationService,
            IAuditWriter auditWriter,
            ICalculationService calculationService,
            IDataValidationService validationService,
            IProjectStorageCoordinator storageCoordinator,
            IDialogService dialogService,
            IFileDialogService fileDialogService,
            IApplicationLifecycleService lifecycleService,
            TimeProvider? timeProvider = null)
        {
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _calculationService = calculationService ?? throw new ArgumentNullException(nameof(calculationService));
            _validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
            _storageCoordinator = storageCoordinator ?? throw new ArgumentNullException(nameof(storageCoordinator));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));
            _lifecycleService = lifecycleService ?? throw new ArgumentNullException(nameof(lifecycleService));
            _timeProvider = timeProvider ?? TimeProvider.System;

            Materials = new ObservableCollection<Material>(CreateDefaultCatalog());
            Orders = new ObservableCollection<Order>();

            AddMaterialCommand = new RelayCommand(AddMaterial, CanAddMaterial);
            EditMaterialCommand = new RelayCommand<Material>(EditMaterial, m => m is not null && IsAdminUser);
            DeleteMaterialCommand = new RelayCommand<Material>(DeleteMaterial, m => m is not null && IsAdminUser);
            ToggleSpendScopeCommand = new RelayCommand(ToggleSpendScope);
            SaveCommand = new AsyncRelayCommand(SaveProjectAsync, () => !IsBusy);
            SaveAsCommand = new AsyncRelayCommand(SaveDataAsAsync, () => !IsBusy);
            SaveEncryptedCommand = new AsyncRelayCommand(SaveEncryptedAsync, () => !IsBusy);
            LoadCommand = new AsyncRelayCommand(LoadProjectAsync, () => !IsBusy);
            OpenCalculatorCommand = new RelayCommand(OpenCalculator);
            OpenOrdersCommand = new RelayCommand(OpenOrders);
            ChangePasswordCommand = new RelayCommand(ChangePassword);
            ManageUsersCommand = new RelayCommand(ManageUsers, () => IsAdminUser);
            AuditLogCommand = new RelayCommand(OpenAuditLog, () => IsAdminUser);
            LockSwitchUserCommand = new RelayCommand(() => LockCurrentSession(dueToIdle: false));
            ShowAboutCommand = new RelayCommand(ShowAbout);
            ExitCommand = new RelayCommand(RequestExit);

            _lastActivityUtc = _timeProvider.GetUtcNow().UtcDateTime;

            _sessionContext.SessionChanged += OnSessionChanged;

            RefreshSessionState();
            RefreshDashboard();
        }

        public event EventHandler? CloseRequested;

        public ObservableCollection<Material> Materials { get; }
        public ObservableCollection<Order> Orders { get; }
        public IReadOnlyList<string> Categories => s_categories;
        public IReadOnlyList<string> Units => s_units;

        public RelayCommand AddMaterialCommand { get; }
        public RelayCommand<Material> EditMaterialCommand { get; }
        public RelayCommand<Material> DeleteMaterialCommand { get; }
        public RelayCommand ToggleSpendScopeCommand { get; }
        public AsyncRelayCommand SaveCommand { get; }
        public AsyncRelayCommand SaveAsCommand { get; }
        public AsyncRelayCommand SaveEncryptedCommand { get; }
        public AsyncRelayCommand LoadCommand { get; }
        public RelayCommand OpenCalculatorCommand { get; }
        public RelayCommand OpenOrdersCommand { get; }
        public RelayCommand ChangePasswordCommand { get; }
        public RelayCommand ManageUsersCommand { get; }
        public RelayCommand AuditLogCommand { get; }
        public RelayCommand LockSwitchUserCommand { get; }
        public RelayCommand ShowAboutCommand { get; }
        public RelayCommand ExitCommand { get; }

        public bool IsAdminUser => _sessionContext.IsAdmin;
        public bool ShowAdminOnlyHint => !IsAdminUser;

        public string NewMaterialName
        {
            get => _newMaterialName;
            set
            {
                if (SetProperty(ref _newMaterialName, value))
                    ValidateAddForm();
            }
        }

        public string? SelectedNewCategory
        {
            get => _selectedNewCategory;
            set
            {
                if (SetProperty(ref _selectedNewCategory, value))
                    ValidateAddForm();
            }
        }

        public string? SelectedNewUnit
        {
            get => _selectedNewUnit;
            set
            {
                if (SetProperty(ref _selectedNewUnit, value))
                    ValidateAddForm();
            }
        }

        public string NewMaterialPriceText
        {
            get => _newMaterialPriceText;
            set
            {
                if (SetProperty(ref _newMaterialPriceText, value))
                    ValidateAddForm();
            }
        }

        public bool IsNewNameInvalid
        {
            get => _isNewNameInvalid;
            private set => SetProperty(ref _isNewNameInvalid, value);
        }

        public string NewNameToolTip
        {
            get => _newNameToolTip;
            private set => SetProperty(ref _newNameToolTip, value);
        }

        public bool IsNewPriceInvalid
        {
            get => _isNewPriceInvalid;
            private set => SetProperty(ref _isNewPriceInvalid, value);
        }

        public string NewPriceToolTip
        {
            get => _newPriceToolTip;
            private set => SetProperty(ref _newPriceToolTip, value);
        }

        public bool IsDirty
        {
            get => _isDirty;
            private set
            {
                if (SetProperty(ref _isDirty, value))
                {
                    UpdateWindowTitle();
                    UpdateStatusBar();
                }
            }
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    SaveCommand.RaiseCanExecuteChanged();
                    SaveAsCommand.RaiseCanExecuteChanged();
                    SaveEncryptedCommand.RaiseCanExecuteChanged();
                    LoadCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public int CatalogCount
        {
            get => _catalogCount;
            private set => SetProperty(ref _catalogCount, value);
        }

        public int OrdersCount
        {
            get => _ordersCount;
            private set => SetProperty(ref _ordersCount, value);
        }

        public string PendingCountText
        {
            get => _pendingCountText;
            private set => SetProperty(ref _pendingCountText, value);
        }

        public string TotalSpentDisplay
        {
            get => _totalSpentDisplay;
            private set => SetProperty(ref _totalSpentDisplay, value);
        }

        public string SpendScopeLabel
        {
            get => _spendScopeLabel;
            private set => SetProperty(ref _spendScopeLabel, value);
        }

        public string SpendScopeToggleText
        {
            get => _spendScopeToggleText;
            private set => SetProperty(ref _spendScopeToggleText, value);
        }

        public string WindowTitle
        {
            get => _windowTitle;
            private set => SetProperty(ref _windowTitle, value);
        }

        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        public string MaterialCountStatus
        {
            get => _materialCountStatus;
            private set => SetProperty(ref _materialCountStatus, value);
        }

        public string UserStatusText
        {
            get => _userStatusText;
            private set => SetProperty(ref _userStatusText, value);
        }

        public void RecordUserActivity()
        {
            _lastActivityUtc = _timeProvider.GetUtcNow().UtcDateTime;
        }

        public bool HasIdleTimedOut()
        {
            return !_isLocking
                && !IsBusy
                && _sessionContext.CurrentUser is not null
                && _timeProvider.GetUtcNow().UtcDateTime - _lastActivityUtc >= DefaultIdleLockTimeout;
        }

        public void HandleIdleTimeout()
        {
            if (HasIdleTimedOut())
            {
                LockCurrentSession(dueToIdle: true);
            }
        }

        public bool HandleWindowClosing()
        {
            if (IsBusy)
                return false;

            if (!IsDirty)
                return true;

            DialogConfirmationResult result = _dialogService.ConfirmYesNoCancel(
                "You have unsaved changes. Save before closing?",
                "Unsaved Changes");

            return result switch
            {
                DialogConfirmationResult.Yes => SaveProjectSync(),
                DialogConfirmationResult.No => true,
                _ => false
            };
        }

        public void MarkDirty()
        {
            IsDirty = true;
        }

        public void RefreshDashboard()
        {
            CatalogCount = Materials.Count;
            MaterialCountStatus = $"Materials: {Materials.Count}";

            OrdersCount = Orders.Count;
            int pending = Orders.Count(o => o.Status == "Pending");
            PendingCountText = $"Pending: {pending}";

            decimal totalSpent = 0m;
            bool overflowed = false;

            try
            {
                if (_showAllTimeSpend)
                {
                    foreach (Order order in Orders)
                    {
                        totalSpent = checked(totalSpent + order.Total);
                    }
                }
                else
                {
                    DateTime localNow = _timeProvider.GetLocalNow().DateTime;
                    foreach (Order order in Orders)
                    {
                        if (order.Date.Year == localNow.Year && order.Date.Month == localNow.Month)
                        {
                            totalSpent = checked(totalSpent + order.Total);
                        }
                    }
                }
            }
            catch (OverflowException)
            {
                overflowed = true;
            }

            TotalSpentDisplay = overflowed ? "EGP (too large)" : $"EGP {totalSpent:N0}";
            SpendScopeLabel = _showAllTimeSpend ? "All Time" : "This Month";
            SpendScopeToggleText = _showAllTimeSpend ? "This Month" : "All Time";
            UpdateStatusBar();
        }

        private void RefreshSessionState()
        {
            OnPropertyChanged(nameof(IsAdminUser));
            OnPropertyChanged(nameof(ShowAdminOnlyHint));

            var user = _sessionContext.CurrentUser;
            UserStatusText = user is null
                ? "User: —"
                : $"User: {user.Username} ({user.Role})";

            UpdateWindowTitle();
            ValidateAddForm();
            EditMaterialCommand.RaiseCanExecuteChanged();
            DeleteMaterialCommand.RaiseCanExecuteChanged();
            ManageUsersCommand.RaiseCanExecuteChanged();
            AuditLogCommand.RaiseCanExecuteChanged();
        }

        private void ValidateAddForm()
        {
            string trimmedName = NewMaterialName?.Trim() ?? string.Empty;
            bool hasName = !string.IsNullOrWhiteSpace(trimmedName);
            bool nameUnique = hasName &&
                !Materials.Any(m => m.Name.Equals(trimmedName, StringComparison.OrdinalIgnoreCase));

            IsNewNameInvalid = hasName && !nameUnique;
            NewNameToolTip = IsNewNameInvalid
                ? "Name already exists in catalog"
                : "Enter unique material name";

            bool hasPrice = !string.IsNullOrWhiteSpace(NewMaterialPriceText);
            bool priceValid = _calculationService.TryParsePositiveDecimal(
                NewMaterialPriceText, out _, DataValidationService.MaxPrice);

            IsNewPriceInvalid = hasPrice && !priceValid;
            NewPriceToolTip = IsNewPriceInvalid
                ? "Price must be greater than zero and within the allowed range"
                : "Enter positive price in EGP";

            AddMaterialCommand.RaiseCanExecuteChanged();
        }

        private bool CanAddMaterial()
        {
            if (!IsAdminUser)
                return false;

            string trimmedName = NewMaterialName?.Trim() ?? string.Empty;
            bool nameValid = !string.IsNullOrWhiteSpace(trimmedName)
                && !Materials.Any(m => m.Name.Equals(trimmedName, StringComparison.OrdinalIgnoreCase));
            bool categoryValid = !string.IsNullOrWhiteSpace(SelectedNewCategory);
            bool unitValid = !string.IsNullOrWhiteSpace(SelectedNewUnit);
            bool priceValid = _calculationService.TryParsePositiveDecimal(
                NewMaterialPriceText, out _, DataValidationService.MaxPrice);

            return nameValid && categoryValid && unitValid && priceValid;
        }

        private void AddMaterial()
        {
            if (!IsAdminUser)
            {
                ShowAdminDenied();
                return;
            }

            if (!_calculationService.TryParsePositiveDecimal(
                    NewMaterialPriceText, out decimal price, DataValidationService.MaxPrice))
            {
                _dialogService.ShowWarning("Enter a valid positive price.", "Invalid Price");
                return;
            }

            var material = new Material
            {
                Name = _validationService.SanitizeText(NewMaterialName, DataValidationService.MaxNameLength),
                Category = SelectedNewCategory ?? string.Empty,
                Unit = SelectedNewUnit ?? string.Empty,
                UnitPrice = price
            };

            OperationResult validation = _validationService.ValidateMaterial(material, Materials);
            if (!validation.Success)
            {
                _dialogService.ShowWarning(validation.ErrorMessage, "Invalid Material");
                return;
            }

            Materials.Add(material);
            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "MATERIAL_ADDED",
                material.Name,
                $"{material.Category} / {material.Unit} @ {material.UnitPrice:N2}");

            NewMaterialName = string.Empty;
            SelectedNewCategory = null;
            SelectedNewUnit = null;
            NewMaterialPriceText = string.Empty;

            IsDirty = true;
            RefreshDashboard();
        }

        private void EditMaterial(Material? material)
        {
            if (!IsAdminUser)
            {
                ShowAdminDenied();
                return;
            }

            if (material is null)
                return;

            int referencedOrders = Orders.Count(o =>
                string.Equals(o.MaterialName, material.Name, StringComparison.OrdinalIgnoreCase));

            Material? updated = _dialogService.ShowEditMaterial(material, Materials.ToList());
            if (updated is null)
                return;

            bool nameChanged = !string.Equals(material.Name, updated.Name, StringComparison.OrdinalIgnoreCase);

            if (nameChanged && referencedOrders > 0)
            {
                if (!_dialogService.Confirm(
                        $"{referencedOrders} existing order(s) reference '{material.Name}'.\n" +
                        "Existing order history will retain the original name.\n\nRename anyway?",
                        "Referenced Material",
                        isWarning: true))
                {
                    return;
                }
            }

            material.Name = updated.Name;
            material.Category = updated.Category;
            material.Unit = updated.Unit;
            material.UnitPrice = updated.UnitPrice;

            IsDirty = true;
            RefreshDashboard();
            ValidateAddForm();
            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "MATERIAL_UPDATED",
                material.Name,
                $"{material.Category} / {material.Unit} @ {material.UnitPrice:N2}");
        }

        private void DeleteMaterial(Material? material)
        {
            if (!IsAdminUser)
            {
                ShowAdminDenied();
                return;
            }

            if (material is null)
                return;

            int referencedOrders = Orders.Count(o =>
                string.Equals(o.MaterialName, material.Name, StringComparison.OrdinalIgnoreCase));

            string prompt = referencedOrders > 0
                ? $"Delete '{material.Name}' from catalog?\n\nNote: {referencedOrders} existing order(s) reference this material."
                : $"Delete '{material.Name}' from catalog?";

            if (_dialogService.Confirm(prompt, "Confirm Delete", isWarning: referencedOrders > 0))
            {
                Materials.Remove(material);
                _auditWriter.Log(_sessionContext.CurrentUsername, "MATERIAL_DELETED", material.Name);
                IsDirty = true;
                RefreshDashboard();
                ValidateAddForm();
            }
        }

        private void ToggleSpendScope()
        {
            _showAllTimeSpend = !_showAllTimeSpend;
            RefreshDashboard();
        }

        private void OpenCalculator()
        {
            _dialogService.ShowCalculator(Materials, Orders, MarkDirty);
            RefreshDashboard();
        }

        private void OpenOrders()
        {
            _dialogService.ShowOrders(Orders, MarkDirty);
            RefreshDashboard();
        }

        public Task<bool> SaveProjectAsync()
        {
            if (string.IsNullOrEmpty(_lastSavedPath))
                return SaveDataAsAsync();

            return SaveToPathAsync(_lastSavedPath, forceEncrypted: false);
        }

        private bool SaveProjectSync()
        {
            if (string.IsNullOrEmpty(_lastSavedPath))
            {
                string? path = PromptSaveAsPath();
                return !string.IsNullOrEmpty(path) && SaveToPathSync(path, forceEncrypted: false);
            }

            return SaveToPathSync(_lastSavedPath, forceEncrypted: false);
        }

        public Task<bool> SaveDataAsAsync()
        {
            string? path = PromptSaveAsPath();
            if (string.IsNullOrEmpty(path))
                return Task.FromResult(false);

            return SaveToPathAsync(path, forceEncrypted: false);
        }

        private Task<bool> SaveEncryptedAsync()
        {
            string defaultName = string.IsNullOrEmpty(_lastSavedPath)
                ? "construction_data"
                : System.IO.Path.GetFileNameWithoutExtension(_lastSavedPath);

            string? path = _fileDialogService.ShowSaveFile(
                "Encrypted Project (*.cmm)|*.cmm",
                ".cmm",
                defaultName,
                "Save Encrypted Project");

            if (string.IsNullOrEmpty(path))
                return Task.FromResult(false);

            return SaveToPathAsync(path, forceEncrypted: true);
        }

        private string? PromptSaveAsPath()
        {
            string defaultName = string.IsNullOrEmpty(_lastSavedPath)
                ? "construction_data"
                : System.IO.Path.GetFileNameWithoutExtension(_lastSavedPath);

            return _fileDialogService.ShowSaveFile(
                _storageCoordinator.BuildSaveFilter(),
                ".cmm",
                defaultName,
                "Save Construction Data As");
        }

        private async Task<bool> SaveToPathAsync(string path, bool forceEncrypted)
        {
            if (IsBusy)
                return false;

            AppData appData = CloneCurrentAppData();
            bool encrypted = _storageCoordinator.RequiresPasswordForSave(path, forceEncrypted);
            string? password = null;

            if (encrypted && !PromptSavePassword(out password))
                return false;

            IsBusy = true;
            OperationResult result;
            try
            {
                result = encrypted
                    ? await Task.Run(() => _storageCoordinator.Save(appData, path, password, forceEncrypted))
                    : _storageCoordinator.Save(appData, path, password, forceEncrypted);
            }
            finally
            {
                IsBusy = false;
            }

            return HandleSaveResult(result, path, encrypted);
        }

        private bool SaveToPathSync(string path, bool forceEncrypted)
        {
            AppData appData = CloneCurrentAppData();
            bool encrypted = _storageCoordinator.RequiresPasswordForSave(path, forceEncrypted);
            string? password = null;

            if (encrypted && !PromptSavePassword(out password))
                return false;

            OperationResult result = _storageCoordinator.Save(appData, path, password, forceEncrypted);
            return HandleSaveResult(result, path, encrypted);
        }

        private bool PromptSavePassword(out string? password)
        {
            password = _dialogService.PromptPassword(
                "Save Encrypted File",
                "Enter password to encrypt the project file:",
                requireConfirmation: true,
                enforcePolicy: true);

            return !string.IsNullOrEmpty(password);
        }

        private bool HandleSaveResult(OperationResult result, string path, bool encrypted)
        {
            if (!result.Success)
            {
                _dialogService.ShowError(result.ErrorMessage, "Save Failed");
                return false;
            }

            _lastSavedPath = path;
            _lastSavedTime = _timeProvider.GetLocalNow().DateTime;
            IsDirty = false;

            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "DATA_SAVED",
                System.IO.Path.GetFileName(path),
                encrypted ? "Encrypted (.cmm)" : "JSON");

            return true;
        }

        public async Task LoadProjectAsync()
        {
            if (IsBusy)
                return;

            if (IsDirty)
            {
                DialogConfirmationResult confirmDiscard = _dialogService.ConfirmYesNoCancel(
                    "You have unsaved changes. Save before loading another file?",
                    "Unsaved Changes");

                if (confirmDiscard == DialogConfirmationResult.Cancel)
                    return;

                if (confirmDiscard == DialogConfirmationResult.Yes && !await SaveProjectAsync())
                    return;
            }

            string? path = _fileDialogService.ShowOpenFile(
                _storageCoordinator.BuildOpenFilter(),
                "Load / Import Construction Data");

            if (string.IsNullOrEmpty(path))
                return;

            bool encrypted = _storageCoordinator.RequiresPasswordForLoad(path);
            string? password = null;

            if (encrypted)
            {
                password = _dialogService.PromptPassword(
                    "Decrypt Project File",
                    "Enter password to unlock this encrypted file:");

                if (string.IsNullOrEmpty(password))
                    return;
            }

            IsBusy = true;
            OperationResult<AppData> result;
            try
            {
                result = encrypted
                    ? await Task.Run(() => _storageCoordinator.Load(path, password))
                    : _storageCoordinator.Load(path, password);
            }
            finally
            {
                IsBusy = false;
            }

            if (!result.Success || result.Data is not AppData data)
            {
                _dialogService.ShowError(result.ErrorMessage, "Load Failed");
                return;
            }

            Materials.Clear();
            foreach (Material material in data.Materials)
            {
                Materials.Add(material);
            }

            Orders.Clear();
            foreach (Order order in data.Orders)
            {
                Orders.Add(order);
            }

            _lastSavedPath = path;
            _lastSavedTime = _timeProvider.GetLocalNow().DateTime;
            IsDirty = false;

            RefreshDashboard();
            ValidateAddForm();
            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "DATA_LOADED",
                System.IO.Path.GetFileName(path),
                encrypted ? "Encrypted (.cmm)" : "JSON");

            _dialogService.ShowInfo("Data loaded successfully!", "Load Complete");
        }

        private void ChangePassword()
        {
            if (_dialogService.ShowChangePassword())
            {
                _dialogService.ShowInfo("Your password has been changed.", "Password Changed");
            }
        }

        private void ManageUsers()
        {
            if (!IsAdminUser)
            {
                ShowAdminDenied();
                return;
            }

            _dialogService.ShowUserManagement();
            RefreshSessionState();
            RefreshDashboard();
        }

        private void OpenAuditLog()
        {
            if (!IsAdminUser)
            {
                ShowAdminDenied();
                return;
            }

            _dialogService.ShowAuditLog();
        }

        public void LockCurrentSession(bool dueToIdle)
        {
            if (_isLocking)
                return;

            _isLocking = true;
            try
            {
                if (dueToIdle)
                {
                    _auditWriter.Log(
                        _sessionContext.CurrentUsername,
                        "SESSION_IDLE_LOCK",
                        _sessionContext.CurrentUsername,
                        $"Locked after {DefaultIdleLockTimeout.TotalMinutes:0} minutes of inactivity");
                }

                _lifecycleService.SetExplicitShutdownMode(true);
                _lifecycleService.HideMainWindow();
                _authenticationService.Logout();

                while (true)
                {
                    if (_dialogService.ShowLogin())
                    {
                        RecordUserActivity();
                        _lifecycleService.SetExplicitShutdownMode(false);
                        RefreshSessionState();
                        RefreshDashboard();
                        _lifecycleService.ShowMainWindow();
                        return;
                    }

                    if (!IsDirty)
                    {
                        _lifecycleService.Shutdown(0);
                        return;
                    }

                    DialogConfirmationResult result = _dialogService.ConfirmYesNoCancel(
                        "Sign-in was cancelled. Save unsaved changes before exiting?\n\n" +
                        "Yes = Save & Exit\nNo = Discard & Exit\nCancel = Return to Sign In",
                        "Unsaved Changes");

                    if (result == DialogConfirmationResult.Cancel)
                        continue;

                    if (result == DialogConfirmationResult.Yes && !SaveProjectSync())
                        continue;

                    IsDirty = false;
                    _lifecycleService.Shutdown(0);
                    return;
                }
            }
            finally
            {
                _isLocking = false;
            }
        }

        private void ShowAbout()
        {
            _dialogService.ShowInfo(
                "Construction Material Calculator & Order Manager\n\n" +
                "Version: 3.0\n" +
                "ITI | AEC-Intake-46\n" +
                "WPF Final Project\n\n" +
                "Features:\n" +
                "• Material Catalog Management (SOLID + MVVM)\n" +
                "• 4 Engineering Calculators\n" +
                "• Order Creation, Tracking, TXT & CSV Export\n" +
                "• JSON & AES-256-GCM Encrypted (.cmm) Save/Load\n" +
                "• Local Users, RBAC & HMAC-SHA256 Audit Log",
                "About");
        }

        private void RequestExit()
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        private void ShowAdminDenied()
        {
            _dialogService.ShowWarning(
                "Administrator privileges are required for this action.",
                "Access Denied");
        }

        private void UpdateWindowTitle()
        {
            var user = _sessionContext.CurrentUser;
            string userPart = user is null ? string.Empty : $" — {user.Username} ({user.Role})";
            WindowTitle = $"Construction Material Manager{userPart}{(IsDirty ? " *" : string.Empty)}";
        }

        private void UpdateStatusBar()
        {
            string baseText = _lastSavedTime.HasValue
                ? $"Last Saved: {_lastSavedTime:MM/dd/yyyy HH:mm}"
                : "Not saved yet";

            StatusText = IsDirty ? baseText + " • Unsaved changes" : baseText;
        }

        private AppData CloneCurrentAppData()
        {
            return new AppData
            {
                Materials = Materials.Select(m => new Material
                {
                    Name = m.Name,
                    Category = m.Category,
                    Unit = m.Unit,
                    UnitPrice = m.UnitPrice
                }).ToList(),
                Orders = Orders.Select(o => new Order
                {
                    OrderNumber = o.OrderNumber,
                    MaterialName = o.MaterialName,
                    Category = o.Category,
                    Quantity = o.Quantity,
                    Unit = o.Unit,
                    UnitPrice = o.UnitPrice,
                    Total = o.Total,
                    Date = o.Date,
                    Status = o.Status,
                    Notes = o.Notes,
                    CreatedBy = o.CreatedBy
                }).ToList()
            };
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _sessionContext.SessionChanged -= OnSessionChanged;
        }

        private void OnSessionChanged(object? sender, EventArgs e)
        {
            RefreshSessionState();
        }

        private static List<Material> CreateDefaultCatalog()
        {
            return new List<Material>
            {
                new Material { Name = "Cement",          Category = "Concrete", Unit = "Ton",   UnitPrice = 2500 },
                new Material { Name = "Sand",             Category = "Concrete", Unit = "m³",    UnitPrice = 350  },
                new Material { Name = "Gravel",           Category = "Concrete", Unit = "m³",    UnitPrice = 450  },
                new Material { Name = "Rebar 12mm",       Category = "Steel",    Unit = "Ton",   UnitPrice = 38000 },
                new Material { Name = "Rebar 16mm",       Category = "Steel",    Unit = "Ton",   UnitPrice = 37500 },
                new Material { Name = "Emulsion Paint",   Category = "Paint",    Unit = "Liter", UnitPrice = 180  },
                new Material { Name = "Oil Paint",        Category = "Paint",    Unit = "Liter", UnitPrice = 280  },
                new Material { Name = "Ceramic 60x60",    Category = "Tiles",    Unit = "m²",    UnitPrice = 320  },
                new Material { Name = "Porcelain 80x80",  Category = "Tiles",    Unit = "m²",    UnitPrice = 550  },
                new Material { Name = "Nails 5cm",        Category = "General",  Unit = "kg",    UnitPrice = 85   },
            };
        }
    }
}
