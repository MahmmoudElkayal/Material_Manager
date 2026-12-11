using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;
using Material = ConstructionMaterialManager.Models.Material;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ConstructionMaterialManager.Windows
{
    public partial class MainWindow : Window
    {
        #region Fields

        public static readonly RoutedUICommand SaveAsCommand =
            new("Save As", nameof(SaveAsCommand), typeof(MainWindow));

        private static readonly Brush NeutralBorderBrush = CreateBrush("#BDBDBD");
        private static readonly TimeSpan IdleLockTimeout = TimeSpan.FromMinutes(15);

        private readonly ISessionContext _sessionContext;
        private readonly IAuthenticationService _authenticationService;
        private readonly IAuditWriter _auditWriter;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private readonly IProjectStorageCoordinator _storageCoordinator;
        private readonly IDialogService _dialogService;
        private readonly IFileDialogService _fileDialogService;
        private readonly List<Material> _materials;
        private readonly List<Order> _orders;
        private readonly DispatcherTimer _idleTimer;

        private string? _lastSavedPath;
        private DateTime? _lastSavedTime;
        private DateTime _lastActivityUtc;
        private bool _isDirty;
        private bool _showAllTimeSpend;
        private bool _isBusy;
        private bool _isLocking;

        #endregion

        #region Constructor

        public MainWindow(
            ISessionContext sessionContext,
            IAuthenticationService authenticationService,
            IAuditWriter auditWriter,
            ICalculationService calculationService,
            IDataValidationService validationService,
            IProjectStorageCoordinator storageCoordinator,
            IDialogService dialogService,
            IFileDialogService fileDialogService)
        {
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _calculationService = calculationService ?? throw new ArgumentNullException(nameof(calculationService));
            _validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
            _storageCoordinator = storageCoordinator ?? throw new ArgumentNullException(nameof(storageCoordinator));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));

            _materials = new List<Material>();
            _orders = new List<Order>();

            InitializeComponent();

            // Pre-load default catalog
            _materials.AddRange(GetDefaultCatalog());

            ApplyRolePermissions();
            RefreshAll();
            UpdateWindowTitle();

            _lastActivityUtc = DateTime.UtcNow;
            InputManager.Current.PreProcessInput += OnPreProcessInput;
            _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _idleTimer.Tick += IdleTimer_Tick;
            _idleTimer.Start();
            Closed += MainWindow_Closed;
        }

        #endregion

        #region Role & Identity

        /// <summary>True for administrators; bound by Edit/Delete buttons in the catalog rows.</summary>
        public bool IsAdminUser => _sessionContext.IsAdmin;

        private string CurrentUsername => _sessionContext.CurrentUsername;

        /// <summary>Applies the RBAC rules for the signed-in account.</summary>
        private void ApplyRolePermissions()
        {
            bool isAdmin = _sessionContext.IsAdmin;

            if (AddMaterialGroup != null)
            {
                AddMaterialGroup.IsEnabled = isAdmin;
            }

            if (AdminOnlyHint != null)
            {
                AdminOnlyHint.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;
            }

            if (ManageUsersMenuItem != null)
            {
                ManageUsersMenuItem.IsEnabled = isAdmin;
            }

            if (AuditLogMenuItem != null)
            {
                AuditLogMenuItem.IsEnabled = isAdmin;
            }

            if (MaterialsDataGrid?.ItemsSource != null)
            {
                MaterialsDataGrid.Items.Refresh();
            }

            ValidateAddForm();
            ValidatePriceInput();
            UpdateUserStatus();
        }

        private void UpdateUserStatus()
        {
            if (UserStatusText == null) return;

            var user = _sessionContext.CurrentUser;
            UserStatusText.Text = user is null
                ? "User: —"
                : $"User: {user.Username} ({user.Role})";
        }

        private void ShowAdminDenied()
        {
            _dialogService.ShowWarning(
                "Administrator privileges are required for this action.",
                "Access Denied");
        }

        #endregion

        #region Data Initialization

        /// <summary>Returns a default set of 10 catalog materials for initial load.</summary>
        private static List<Material> GetDefaultCatalog()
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

        #endregion

        #region Dirty State

        /// <summary>Marks the project as modified and refreshes the title bar.</summary>
        private void MarkDirty()
        {
            _isDirty = true;
            UpdateWindowTitle();
            UpdateStatusBar();
        }

        private void UpdateWindowTitle()
        {
            var user = _sessionContext.CurrentUser;
            string userPart = user is null ? string.Empty : $" — {user.Username} ({user.Role})";
            Title = $"Construction Material Manager{userPart}{(_isDirty ? " *" : string.Empty)}";
        }

        #endregion

        #region Refresh & UI Update

        /// <summary>Refreshes all UI elements: DataGrid, summary cards, status bar.</summary>
        private void RefreshAll()
        {
            MaterialsDataGrid.ItemsSource = null;
            MaterialsDataGrid.ItemsSource = _materials;
            UpdateSummaryCards();
            UpdateStatusBar();
        }

        /// <summary>Updates the 3 summary cards with current totals.</summary>
        private void UpdateSummaryCards()
        {
            CatalogCountCard.Text = _materials.Count.ToString();
            MaterialCountStatus.Text = $"Materials: {_materials.Count}";

            int pending = _orders.Count(o => o.Status == "Pending");
            OrdersCountCard.Text = _orders.Count.ToString();
            PendingCountCard.Text = $"Pending: {pending}";

            decimal totalSpent = 0m;
            bool overflowed = false;

            try
            {
                if (_showAllTimeSpend)
                {
                    foreach (var order in _orders)
                    {
                        totalSpent = checked(totalSpent + order.Total);
                    }
                }
                else
                {
                    var now = DateTime.Now;
                    foreach (var order in _orders)
                    {
                        if (order.Date.Year == now.Year && order.Date.Month == now.Month)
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

            TotalSpentCard.Text = overflowed ? "EGP (too large)" : $"EGP {totalSpent:N0}";

            if (SpendScopeLabel != null)
            {
                SpendScopeLabel.Text = _showAllTimeSpend ? "All Time" : "This Month";
            }

            if (SpendScopeToggleBtn != null)
            {
                SpendScopeToggleBtn.Content = _showAllTimeSpend ? "This Month" : "All Time";
            }
        }

        /// <summary>Updates the status bar text.</summary>
        private void UpdateStatusBar()
        {
            if (StatusText == null) return;

            if (_lastSavedTime.HasValue)
            {
                StatusText.Text = $"Last Saved: {_lastSavedTime:MM/dd/yyyy HH:mm}";
            }
            else
            {
                StatusText.Text = "Not saved yet";
            }

            if (_isDirty)
            {
                StatusText.Text += " • Unsaved changes";
            }
        }

        private void SpendScopeToggle_Click(object sender, RoutedEventArgs e)
        {
            _showAllTimeSpend = !_showAllTimeSpend;
            UpdateSummaryCards();
        }

        #endregion

        #region Add Material

        private void NameInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidateAddForm();
        }

        private void PriceInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidatePriceInput();
            ValidateAddForm();
        }

        private void AddInput_Changed(object sender, SelectionChangedEventArgs e)
        {
            ValidateAddForm();
        }

        private void ValidatePriceInput()
        {
            if (PriceInput == null) return;

            string text = PriceInput.Text;

            if (string.IsNullOrWhiteSpace(text))
            {
                PriceInput.BorderBrush = NeutralBorderBrush;
                PriceInput.ToolTip = "Enter positive price in EGP";
                return;
            }

            bool valid = _calculationService.TryParsePositiveDecimal(
                text, out _, DataValidationService.MaxPrice);

            PriceInput.BorderBrush = valid ? NeutralBorderBrush : Brushes.Red;
            PriceInput.ToolTip = valid
                ? "Enter positive price in EGP"
                : "Price must be greater than zero and within the allowed range";
        }

        private void ValidateAddForm()
        {
            if (AddMaterialBtn == null) return;

            string name = NameInput?.Text?.Trim() ?? string.Empty;
            bool nameValid = !string.IsNullOrWhiteSpace(name) &&
                             !_materials.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            bool categoryValid = CategoryInput?.SelectedItem is ComboBoxItem;
            bool unitValid = UnitInput?.SelectedItem is ComboBoxItem;
            bool priceValid = _calculationService.TryParsePositiveDecimal(
                PriceInput?.Text, out _, DataValidationService.MaxPrice);

            if (NameInput != null)
            {
                if (string.IsNullOrWhiteSpace(NameInput.Text))
                {
                    NameInput.BorderBrush = NeutralBorderBrush;
                    NameInput.ToolTip = "Enter unique material name";
                }
                else if (!nameValid)
                {
                    NameInput.BorderBrush = Brushes.Red;
                    NameInput.ToolTip = "Name already exists in catalog";
                }
                else
                {
                    NameInput.BorderBrush = NeutralBorderBrush;
                    NameInput.ToolTip = "Enter unique material name";
                }
            }

            AddMaterialBtn.IsEnabled = _sessionContext.IsAdmin
                && nameValid && categoryValid && unitValid && priceValid;
        }

        private void AddMaterial_Click(object sender, RoutedEventArgs e)
        {
            if (!_sessionContext.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            if (!_calculationService.TryParsePositiveDecimal(
                    PriceInput.Text, out decimal price, DataValidationService.MaxPrice))
            {
                _dialogService.ShowWarning("Enter a valid positive price.", "Invalid Price");
                return;
            }

            string name = _validationService.SanitizeText(
                NameInput.Text, DataValidationService.MaxNameLength);

            var material = new Material
            {
                Name = name,
                Category = (CategoryInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty,
                Unit = (UnitInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty,
                UnitPrice = price
            };

            var validation = _validationService.ValidateMaterial(material, _materials);
            if (!validation.Success)
            {
                _dialogService.ShowWarning(validation.ErrorMessage, "Invalid Material");
                return;
            }

            _materials.Add(material);
            _auditWriter.Log(CurrentUsername, "MATERIAL_ADDED", material.Name,
                $"{material.Category} / {material.Unit} @ {material.UnitPrice:N2}");

            NameInput.Clear();
            CategoryInput.SelectedIndex = -1;
            UnitInput.SelectedIndex = -1;
            PriceInput.Clear();
            AddMaterialBtn.IsEnabled = false;
            ValidatePriceInput();

            MarkDirty();
            RefreshAll();
        }

        #endregion

        #region Edit / Delete Material

        private void EditMaterial_Click(object sender, RoutedEventArgs e)
        {
            if (!_sessionContext.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            if (sender is not Button button || button.Tag is not Material material)
            {
                return;
            }

            int referencedOrders = _orders.Count(o =>
                string.Equals(o.MaterialName, material.Name, StringComparison.OrdinalIgnoreCase));

            Material? updated = _dialogService.ShowEditMaterial(material, _materials);
            if (updated is null)
            {
                return;
            }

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

            MarkDirty();
            RefreshAll();
            _auditWriter.Log(CurrentUsername, "MATERIAL_UPDATED", material.Name,
                $"{material.Category} / {material.Unit} @ {material.UnitPrice:N2}");
        }

        private void DeleteMaterial_Click(object sender, RoutedEventArgs e)
        {
            if (!_sessionContext.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            if (sender is not Button button || button.Tag is not Material material)
            {
                return;
            }

            int referencedOrders = _orders.Count(o =>
                string.Equals(o.MaterialName, material.Name, StringComparison.OrdinalIgnoreCase));

            string prompt = referencedOrders > 0
                ? $"Delete '{material.Name}' from catalog?\n\nNote: {referencedOrders} existing order(s) reference this material."
                : $"Delete '{material.Name}' from catalog?";

            if (_dialogService.Confirm(prompt, "Confirm Delete", isWarning: referencedOrders > 0))
            {
                _materials.Remove(material);
                _auditWriter.Log(CurrentUsername, "MATERIAL_DELETED", material.Name);
                MarkDirty();
                RefreshAll();
            }
        }

        #endregion

        #region Navigation

        private void OpenCalculator_Click(object sender, RoutedEventArgs e)
        {
            _dialogService.ShowCalculator(_materials, _orders, MarkDirty);
            RefreshAll();
        }

        private void OpenOrders_Click(object sender, RoutedEventArgs e)
        {
            _dialogService.ShowOrders(_orders, MarkDirty);
            RefreshAll();
        }

        #endregion

        #region File Menu & Commands

        private void SaveCommand_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = !_isBusy;
            e.Handled = true;
        }

        private async void SaveCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            await SaveProjectAsync();
        }

        private async void SaveAsCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            await SaveDataAsAsync();
        }

        private async void LoadCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            await LoadProjectAsync();
        }

        private async void SaveEncrypted_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            string defaultName = string.IsNullOrEmpty(_lastSavedPath)
                ? "construction_data"
                : System.IO.Path.GetFileNameWithoutExtension(_lastSavedPath);

            string? path = _fileDialogService.ShowSaveFile(
                "Encrypted Project (*.cmm)|*.cmm",
                ".cmm",
                defaultName,
                "Save Encrypted Project");

            if (!string.IsNullOrEmpty(path))
            {
                await SaveToPathAsync(path, forceEncrypt: true);
            }
        }

        private Task<bool> SaveProjectAsync()
        {
            if (string.IsNullOrEmpty(_lastSavedPath))
            {
                return SaveDataAsAsync();
            }

            return SaveToPathAsync(_lastSavedPath, forceEncrypt: false);
        }

        private bool SaveProjectSync()
        {
            if (string.IsNullOrEmpty(_lastSavedPath))
            {
                string? path = PromptSaveAsPath();
                return !string.IsNullOrEmpty(path) && SaveToPathSync(path, forceEncrypt: false);
            }

            return SaveToPathSync(_lastSavedPath, forceEncrypt: false);
        }

        private Task<bool> SaveDataAsAsync()
        {
            string? path = PromptSaveAsPath();
            if (string.IsNullOrEmpty(path))
            {
                return Task.FromResult(false);
            }

            return SaveToPathAsync(path, forceEncrypt: false);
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

        private async Task<bool> SaveToPathAsync(string path, bool forceEncrypt)
        {
            if (_isBusy) return false;

            var appData = CloneCurrentAppData();
            bool encrypted = _storageCoordinator.RequiresPasswordForSave(path, forceEncrypt);
            string? password = null;

            if (encrypted && !PromptSavePassword(out password))
            {
                return false;
            }

            SetBusy(true);
            OperationResult result;
            try
            {
                result = encrypted
                    ? await Task.Run(() => _storageCoordinator.Save(appData, path, password, forceEncrypt))
                    : _storageCoordinator.Save(appData, path, password, forceEncrypt);
            }
            finally
            {
                SetBusy(false);
            }

            return HandleSaveResult(result, path, encrypted);
        }

        private bool SaveToPathSync(string path, bool forceEncrypt)
        {
            var appData = CloneCurrentAppData();
            bool encrypted = _storageCoordinator.RequiresPasswordForSave(path, forceEncrypt);
            string? password = null;

            if (encrypted && !PromptSavePassword(out password))
            {
                return false;
            }

            Cursor = Cursors.Wait;
            OperationResult result;
            try
            {
                result = _storageCoordinator.Save(appData, path, password, forceEncrypt);
            }
            finally
            {
                Cursor = null;
            }

            return HandleSaveResult(result, path, encrypted);
        }

        private AppData CloneCurrentAppData()
        {
            return new AppData
            {
                Materials = _materials.Select(m => new Material
                {
                    Name = m.Name,
                    Category = m.Category,
                    Unit = m.Unit,
                    UnitPrice = m.UnitPrice
                }).ToList(),
                Orders = _orders.Select(o => new Order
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
            _lastSavedTime = DateTime.Now;
            _isDirty = false;

            _auditWriter.Log(
                CurrentUsername,
                "DATA_SAVED",
                System.IO.Path.GetFileName(path),
                encrypted ? "Encrypted (.cmm)" : "JSON");

            UpdateWindowTitle();
            UpdateStatusBar();
            return true;
        }

        private async Task LoadProjectAsync()
        {
            if (_isBusy) return;

            if (_isDirty)
            {
                DialogConfirmationResult confirmDiscard = _dialogService.ConfirmYesNoCancel(
                    "You have unsaved changes. Save before loading another file?",
                    "Unsaved Changes");

                if (confirmDiscard == DialogConfirmationResult.Cancel)
                {
                    return;
                }

                if (confirmDiscard == DialogConfirmationResult.Yes && !await SaveProjectAsync())
                {
                    return;
                }
            }

            string? path = _fileDialogService.ShowOpenFile(
                _storageCoordinator.BuildOpenFilter(),
                "Load / Import Construction Data");

            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            bool encrypted = _storageCoordinator.RequiresPasswordForLoad(path);
            string? password = null;

            if (encrypted)
            {
                password = _dialogService.PromptPassword(
                    "Decrypt Project File",
                    "Enter password to unlock this encrypted file:");

                if (string.IsNullOrEmpty(password))
                {
                    return;
                }
            }

            SetBusy(true);
            OperationResult<AppData> result;
            try
            {
                result = encrypted
                    ? await Task.Run(() => _storageCoordinator.Load(path, password))
                    : _storageCoordinator.Load(path, password);
            }
            finally
            {
                SetBusy(false);
            }

            if (!result.Success || result.Data is not AppData data)
            {
                _dialogService.ShowError(result.ErrorMessage, "Load Failed");
                return;
            }

            _materials.Clear();
            _orders.Clear();

            if (data.Materials != null) _materials.AddRange(data.Materials);
            if (data.Orders != null) _orders.AddRange(data.Orders);

            _lastSavedPath = path;
            _lastSavedTime = DateTime.Now;
            _isDirty = false;

            RefreshAll();
            UpdateWindowTitle();
            _auditWriter.Log(CurrentUsername, "DATA_LOADED", System.IO.Path.GetFileName(path),
                encrypted ? "Encrypted (.cmm)" : "JSON");

            _dialogService.ShowInfo("Data loaded successfully!", "Load Complete");
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            Cursor = busy ? Cursors.Wait : null;
            CommandManager.InvalidateRequerySuggested();
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        #endregion

        #region Security Menu

        private void ChangePassword_Click(object sender, RoutedEventArgs e)
        {
            if (_dialogService.ShowChangePassword())
            {
                _dialogService.ShowInfo("Your password has been changed.", "Password Changed");
            }
        }

        private void ManageUsers_Click(object sender, RoutedEventArgs e)
        {
            if (!_sessionContext.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            _dialogService.ShowUserManagement();

            ApplyRolePermissions();
            RefreshAll();
            UpdateWindowTitle();
        }

        private void AuditLog_Click(object sender, RoutedEventArgs e)
        {
            if (!_sessionContext.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            _dialogService.ShowAuditLog();
        }

        private void LockSwitchUser_Click(object sender, RoutedEventArgs e)
        {
            LockCurrentSession(dueToIdle: false);
        }

        private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
        {
            _lastActivityUtc = DateTime.UtcNow;
        }

        private void IdleTimer_Tick(object? sender, EventArgs e)
        {
            if (_isLocking || _isBusy || !IsVisible || _sessionContext.CurrentUser is null)
            {
                return;
            }

            if (DateTime.UtcNow - _lastActivityUtc >= IdleLockTimeout)
            {
                LockCurrentSession(dueToIdle: true);
            }
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _idleTimer.Stop();
            _idleTimer.Tick -= IdleTimer_Tick;
            InputManager.Current.PreProcessInput -= OnPreProcessInput;
        }

        private void LockCurrentSession(bool dueToIdle)
        {
            if (_isLocking)
            {
                return;
            }

            _isLocking = true;
            _idleTimer.Stop();

            try
            {
                Application app = Application.Current;
                const ShutdownMode normalMode = ShutdownMode.OnMainWindowClose;

                if (dueToIdle)
                {
                    _auditWriter.Log(CurrentUsername, "SESSION_IDLE_LOCK", CurrentUsername,
                        $"Locked after {IdleLockTimeout.TotalMinutes:0} minutes of inactivity");
                }

                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Hide();
                _authenticationService.Logout();

                while (true)
                {
                    if (_dialogService.ShowLogin())
                    {
                        _lastActivityUtc = DateTime.UtcNow;
                        app.ShutdownMode = normalMode;
                        ApplyRolePermissions();
                        RefreshAll();
                        UpdateWindowTitle();
                        Show();
                        _idleTimer.Start();
                        return;
                    }

                    if (!_isDirty)
                    {
                        app.Shutdown(0);
                        return;
                    }

                    DialogConfirmationResult result = _dialogService.ConfirmYesNoCancel(
                        "Sign-in was cancelled. Save unsaved changes before exiting?\n\n" +
                        "Yes = Save & Exit\nNo = Discard & Exit\nCancel = Return to Sign In",
                        "Unsaved Changes");

                    if (result == DialogConfirmationResult.Cancel)
                    {
                        continue;
                    }

                    if (result == DialogConfirmationResult.Yes && !SaveProjectSync())
                    {
                        continue;
                    }

                    _isDirty = false;
                    app.Shutdown(0);
                    return;
                }
            }
            finally
            {
                _isLocking = false;
            }
        }

        #endregion

        #region Window Events

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isDirty)
            {
                return;
            }

            DialogConfirmationResult result = _dialogService.ConfirmYesNoCancel(
                "You have unsaved changes. Save before closing?",
                "Unsaved Changes");

            if (result == DialogConfirmationResult.Yes)
            {
                if (!SaveProjectSync())
                {
                    e.Cancel = true;
                }
            }
            else if (result == DialogConfirmationResult.Cancel)
            {
                e.Cancel = true;
            }
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            _dialogService.ShowInfo(
                "Construction Material Calculator & Order Manager\n\n" +
                "Version: 3.0\n" +
                "ITI | AEC-Intake-46\n" +
                "WPF Final Project\n\n" +
                "Features:\n" +
                "• Material Catalog Management\n" +
                "• 4 Engineering Calculators\n" +
                "• Order Creation, Tracking, TXT & CSV Export\n" +
                "• JSON & AES-256-GCM Encrypted (.cmm) Save/Load\n" +
                "• Local Users, RBAC & HMAC-SHA256 Audit Log",
                "About");
        }

        #endregion

        #region Helpers

        private static Brush CreateBrush(string hex)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex)!;
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            return brush;
        }

        #endregion
    }
}
