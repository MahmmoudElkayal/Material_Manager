using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;
using Material = ConstructionMaterialManager.Models.Material;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ConstructionMaterialManager.Windows
{
    public partial class MainWindow : Window
    {
        #region Fields

        public static readonly RoutedUICommand SaveAsCommand =
            new("Save As", nameof(SaveAsCommand), typeof(MainWindow));

        private static readonly Brush NeutralBorderBrush = CreateBrush("#BDBDBD");

        private readonly AuthService _authService;
        private readonly AuditService _auditService;
        private readonly List<Material> _materials;
        private readonly List<Order> _orders;

        private string? _lastSavedPath;
        private DateTime? _lastSavedTime;
        private bool _isDirty;
        private bool _showAllTimeSpend;

        #endregion

        #region Constructor

        public MainWindow(AuthService authService, AuditService auditService)
        {
            _authService = authService ?? throw new ArgumentNullException(nameof(authService));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));

            _materials = new List<Material>();
            _orders = new List<Order>();

            InitializeComponent();

            // Pre-load default catalog
            _materials.AddRange(GetDefaultCatalog());

            ApplyRolePermissions();
            RefreshAll();
            UpdateWindowTitle();
        }

        #endregion

        #region Role & Identity

        /// <summary>True for administrators; bound by Edit/Delete buttons in the catalog rows.</summary>
        public bool IsAdminUser => _authService.IsAdmin;

        private string CurrentUsername => _authService.CurrentUser?.Username ?? string.Empty;

        /// <summary>Applies the RBAC rules for the signed-in account.</summary>
        private void ApplyRolePermissions()
        {
            bool isAdmin = _authService.IsAdmin;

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

            // Re-evaluate the IsAdminUser binding used by the row buttons.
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

            var user = _authService.CurrentUser;
            UserStatusText.Text = user is null
                ? "User: —"
                : $"User: {user.Username} ({user.Role})";
        }

        private void ShowAdminDenied()
        {
            MessageBox.Show(
                "Administrator privileges are required for this action.",
                "Access Denied",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        #endregion

        #region Data Initialization

        /// <summary>Returns a default set of 10 catalog materials for initial load.</summary>
        private List<Material> GetDefaultCatalog()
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
            var user = _authService.CurrentUser;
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

        /// <summary>Validates name field on every keystroke; shows red border if invalid.</summary>
        private void NameInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidateAddForm();
        }

        /// <summary>Re-validates the Add form when the price changes.</summary>
        private void PriceInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidatePriceInput();
            ValidateAddForm();
        }

        /// <summary>Re-validates when a ComboBox selection changes.</summary>
        private void AddInput_Changed(object sender, SelectionChangedEventArgs e)
        {
            ValidateAddForm();
        }

        /// <summary>
        /// Restores the neutral border/tooltip for an empty price box and only shows
        /// red when the text is present but invalid.
        /// </summary>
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

            bool valid = CalculationService.TryParsePositiveDecimal(
                text, out _, DataValidationService.MaxPrice);

            PriceInput.BorderBrush = valid ? NeutralBorderBrush : Brushes.Red;
            PriceInput.ToolTip = valid
                ? "Enter positive price in EGP"
                : "Price must be greater than zero and within the allowed range";
        }

        /// <summary>
        /// Checks all Add Material fields. Enables Add button only when ALL are valid
        /// and the signed-in account is an administrator.
        /// </summary>
        private void ValidateAddForm()
        {
            if (AddMaterialBtn == null) return;

            string name = NameInput?.Text?.Trim() ?? string.Empty;
            bool nameValid = !string.IsNullOrWhiteSpace(name) &&
                             !_materials.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            bool categoryValid = CategoryInput?.SelectedItem is ComboBoxItem;
            bool unitValid = UnitInput?.SelectedItem is ComboBoxItem;
            bool priceValid = CalculationService.TryParsePositiveDecimal(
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

            AddMaterialBtn.IsEnabled = _authService.IsAdmin
                && nameValid && categoryValid && unitValid && priceValid;
        }

        /// <summary>Adds a validated material to the catalog and refreshes the DataGrid.</summary>
        private void AddMaterial_Click(object sender, RoutedEventArgs e)
        {
            if (!_authService.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            if (!CalculationService.TryParsePositiveDecimal(
                    PriceInput.Text, out decimal price, DataValidationService.MaxPrice))
            {
                MessageBox.Show("Enter a valid positive price.", "Invalid Price",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string name = DataValidationService.SanitizeText(
                NameInput.Text, DataValidationService.MaxNameLength);

            var material = new Material
            {
                Name = name,
                Category = (CategoryInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty,
                Unit = (UnitInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty,
                UnitPrice = price
            };

            var validation = DataValidationService.ValidateMaterial(material, _materials);
            if (!validation.Success)
            {
                MessageBox.Show(validation.ErrorMessage, "Invalid Material",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _materials.Add(material);
            _auditService.Log(CurrentUsername, "MATERIAL_ADDED", material.Name,
                $"{material.Category} / {material.Unit} @ {material.UnitPrice:N2}");

            // Clear inputs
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

        /// <summary>Opens the edit dialog for the clicked material (Admin only).</summary>
        private void EditMaterial_Click(object sender, RoutedEventArgs e)
        {
            if (!_authService.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            if (sender is not Button button || button.Tag is not Material material)
            {
                return;
            }

            var dialog = new EditMaterialWindow(material, _materials) { Owner = this };
            if (dialog.ShowDialog() == true && dialog.UpdatedMaterial is not null)
            {
                var updated = dialog.UpdatedMaterial;

                material.Name = updated.Name;
                material.Category = updated.Category;
                material.Unit = updated.Unit;
                material.UnitPrice = updated.UnitPrice;

                MarkDirty();
                RefreshAll();
                _auditService.Log(CurrentUsername, "MATERIAL_UPDATED", material.Name,
                    $"{material.Category} / {material.Unit} @ {material.UnitPrice:N2}");
            }
        }

        /// <summary>Removes the material associated with the clicked Delete button (Admin only).</summary>
        private void DeleteMaterial_Click(object sender, RoutedEventArgs e)
        {
            if (!_authService.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            if (sender is not Button button || button.Tag is not Material material)
            {
                return;
            }

            var result = MessageBox.Show(
                $"Delete '{material.Name}' from catalog?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _materials.Remove(material);
                _auditService.Log(CurrentUsername, "MATERIAL_DELETED", material.Name);
                MarkDirty();
                RefreshAll();
            }
        }

        #endregion

        #region Navigation

        /// <summary>Opens the CalculatorWindow, passing catalog, orders and services.</summary>
        private void OpenCalculator_Click(object sender, RoutedEventArgs e)
        {
            var calcWindow = new CalculatorWindow(
                _materials, _orders, _authService, _auditService, MarkDirty)
            {
                Owner = this
            };

            calcWindow.ShowDialog();
            RefreshAll();
        }

        /// <summary>Opens the OrdersWindow, passing orders and services.</summary>
        private void OpenOrders_Click(object sender, RoutedEventArgs e)
        {
            if (_orders.Count == 0)
            {
                MessageBox.Show("No orders have been placed yet.", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var ordersWindow = new OrdersWindow(
                _orders, _authService, _auditService, MarkDirty)
            {
                Owner = this
            };

            ordersWindow.ShowDialog();
            RefreshAll();
        }

        #endregion

        #region File Menu & Commands

        private void SaveCommand_CanExecute(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = true;
            e.Handled = true;
        }

        private void SaveCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            SaveProject();
        }

        private void SaveAsCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            SaveDataAs();
        }

        private void LoadCommand_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            LoadProject();
        }

        private void SaveEncrypted_Click(object sender, RoutedEventArgs e)
        {
            var saveDialog = new SaveFileDialog
            {
                Filter = "Encrypted Project (*.cmm)|*.cmm",
                DefaultExt = ".cmm",
                FileName = string.IsNullOrEmpty(_lastSavedPath)
                    ? "construction_data"
                    : System.IO.Path.GetFileNameWithoutExtension(_lastSavedPath),
                Title = "Save Encrypted Project"
            };

            if (saveDialog.ShowDialog() == true)
            {
                SaveToPath(saveDialog.FileName, forceEncrypt: true);
            }
        }

        private bool SaveProject()
        {
            if (string.IsNullOrEmpty(_lastSavedPath))
            {
                return SaveDataAs();
            }

            return SaveToPath(_lastSavedPath, forceEncrypt: false);
        }

        private bool SaveDataAs()
        {
            var saveDialog = new SaveFileDialog
            {
                Filter = "Encrypted Project (*.cmm)|*.cmm|JSON Data (*.json)|*.json",
                DefaultExt = ".cmm",
                FileName = string.IsNullOrEmpty(_lastSavedPath)
                    ? "construction_data"
                    : System.IO.Path.GetFileNameWithoutExtension(_lastSavedPath),
                Title = "Save Construction Data As"
            };

            if (saveDialog.ShowDialog() != true)
            {
                return false;
            }

            string extension = System.IO.Path.GetExtension(saveDialog.FileName);
            bool encrypt = string.Equals(extension, SecureFileService.EncryptedFileExtension,
                StringComparison.OrdinalIgnoreCase);

            return SaveToPath(saveDialog.FileName, encrypt);
        }

        private bool SaveToPath(string path, bool forceEncrypt)
        {
            var appData = new AppData { Materials = _materials, Orders = _orders };
            OperationResult result;

            if (forceEncrypt || SecureFileService.IsEncryptedFile(path))
            {
                var prompt = new PasswordPromptWindow(
                    "Save Encrypted File",
                    "Enter password to encrypt the project file:",
                    requireConfirmation: true,
                    enforcePolicy: true)
                {
                    Owner = this
                };

                if (prompt.ShowDialog() != true)
                {
                    return false;
                }

                string? password = prompt.EnteredPassword;
                if (string.IsNullOrEmpty(password))
                {
                    MessageBox.Show("A password is required to encrypt the file.",
                        "Password Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }

                result = SecureFileService.SaveEncrypted(appData, path, password);
            }
            else
            {
                result = FileHelper.SaveToJson(appData, path);
            }

            if (!result.Success)
            {
                MessageBox.Show(result.ErrorMessage, "Save Failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            _lastSavedPath = path;
            _lastSavedTime = DateTime.Now;
            _isDirty = false;

            UpdateWindowTitle();
            UpdateStatusBar();
            return true;
        }

        private void LoadProject()
        {
            var openDialog = new OpenFileDialog
            {
                Filter = "Supported Files (*.cmm;*.json)|*.cmm;*.json|" +
                         "Encrypted Project (*.cmm)|*.cmm|JSON Data (*.json)|*.json",
                Title = "Load / Import Construction Data"
            };

            if (openDialog.ShowDialog() != true)
            {
                return;
            }

            string path = openDialog.FileName;
            OperationResult<AppData> result;

            if (SecureFileService.IsEncryptedFile(path))
            {
                var prompt = new PasswordPromptWindow(
                    "Decrypt Project File",
                    "Enter password to unlock this encrypted file:")
                {
                    Owner = this
                };

                if (prompt.ShowDialog() != true)
                {
                    return;
                }

                string? password = prompt.EnteredPassword;
                if (string.IsNullOrEmpty(password))
                {
                    MessageBox.Show("A password is required to decrypt the file.",
                        "Password Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                result = SecureFileService.LoadEncrypted(path, password);
            }
            else
            {
                result = FileHelper.LoadFromJson(path);
            }

            if (!result.Success || result.Data is not AppData data)
            {
                MessageBox.Show(result.ErrorMessage, "Load Failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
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
            _auditService.Log(CurrentUsername, "DATA_LOADED", System.IO.Path.GetFileName(path));

            MessageBox.Show("Data loaded successfully!", "Load Complete",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        #endregion

        #region Security Menu

        private void ChangePassword_Click(object sender, RoutedEventArgs e)
        {
            var window = new ChangePasswordWindow(_authService) { Owner = this };
            if (window.ShowDialog() == true)
            {
                MessageBox.Show("Your password has been changed.", "Password Changed",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void ManageUsers_Click(object sender, RoutedEventArgs e)
        {
            if (!_authService.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            var window = new UserManagementWindow(_authService) { Owner = this };
            window.ShowDialog();

            // A role change may affect this session; refresh everything.
            ApplyRolePermissions();
            RefreshAll();
            UpdateWindowTitle();
        }

        private void AuditLog_Click(object sender, RoutedEventArgs e)
        {
            if (!_authService.IsAdmin)
            {
                ShowAdminDenied();
                return;
            }

            var window = new AuditLogWindow(_auditService) { Owner = this };
            window.ShowDialog();
        }

        private void LockSwitchUser_Click(object sender, RoutedEventArgs e)
        {
            Application app = Application.Current;
            const ShutdownMode normalMode = ShutdownMode.OnMainWindowClose;

            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Hide();
            _authService.Logout();

            var loginWindow = new LoginWindow(_authService);
            bool signedIn = loginWindow.ShowDialog() == true && _authService.CurrentUser is not null;

            if (signedIn)
            {
                app.ShutdownMode = normalMode;
                ApplyRolePermissions();
                RefreshAll();
                UpdateWindowTitle();
                Show();
                return;
            }

            // Login cancelled: offer to save any pending changes, then exit.
            if (_isDirty)
            {
                var result = MessageBox.Show(
                    "You have unsaved changes. Save before closing?",
                    "Unsaved Changes",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Cancel ||
                    (result == MessageBoxResult.Yes && !SaveProject()))
                {
                    app.ShutdownMode = normalMode;
                    Show();
                    return;
                }
            }

            // The user has already resolved the unsaved-changes prompt (or chose to
            // discard); avoid prompting again when Shutdown closes the main window.
            _isDirty = false;
            app.Shutdown(0);
        }

        #endregion

        #region Window Events

        /// <summary>Asks to save only when there are unsaved changes; Cancel aborts the close.</summary>
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isDirty)
            {
                return;
            }

            var result = MessageBox.Show(
                "You have unsaved changes. Save before closing?",
                "Unsaved Changes",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                if (!SaveProject())
                {
                    e.Cancel = true;
                }
            }
            else if (result == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
            }
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "Construction Material Calculator & Order Manager\n\n" +
                "Version: 2.0\n" +
                "ITI | AEC-Intake-46\n" +
                "WPF Final Project\n\n" +
                "Features:\n" +
                "• Material Catalog Management\n" +
                "• 4 Engineering Calculators\n" +
                "• Order Creation & Tracking\n" +
                "• JSON & Encrypted (.cmm) Save/Load\n" +
                "• Local Users, Roles & Audit Log",
                "About",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        #endregion

        #region Helpers

        private static Brush CreateBrush(string hex)
        {
            return (Brush)new BrushConverter().ConvertFromString(hex)!;
        }

        #endregion
    }
}
