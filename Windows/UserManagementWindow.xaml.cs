using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Administrator-only account management dialog: create users, toggle active state,
    /// switch roles, reset passwords, and clear lockouts.
    /// </summary>
    public partial class UserManagementWindow : Window
    {
        private static readonly SolidColorBrush SuccessBackground = CreateFrozenBrush(0xE8, 0xF5, 0xE9);
        private static readonly SolidColorBrush SuccessBorder = CreateFrozenBrush(0x81, 0xC7, 0x84);
        private static readonly SolidColorBrush SuccessTextColor = CreateFrozenBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush ErrorBackground = CreateFrozenBrush(0xFF, 0xEB, 0xEE);
        private static readonly SolidColorBrush ErrorBorder = CreateFrozenBrush(0xE5, 0x73, 0x73);
        private static readonly SolidColorBrush ErrorTextColor = CreateFrozenBrush(0xB7, 0x1C, 0x1C);

        private readonly IUserAdministrationService _userAdminService;
        private readonly ISessionContext _sessionContext;
        private readonly IDialogService _dialogService;
        private bool _isBusy;

        public UserManagementWindow(
            IUserAdministrationService userAdminService,
            ISessionContext sessionContext,
            IDialogService dialogService)
        {
            ArgumentNullException.ThrowIfNull(userAdminService);
            ArgumentNullException.ThrowIfNull(sessionContext);
            ArgumentNullException.ThrowIfNull(dialogService);

            _userAdminService = userAdminService;
            _sessionContext = sessionContext;
            _dialogService = dialogService;
            InitializeComponent();

            bool isAdmin = _sessionContext.IsAdmin;
            UsernameBox.IsEnabled = isAdmin;
            AddPasswordBox.IsEnabled = isAdmin;
            RoleCombo.IsEnabled = isAdmin;
            CreateUserButton.IsEnabled = isAdmin;

            RefreshGrid();

            if (!isAdmin)
                ShowError("Administrator privileges are required to manage users.");

            Loaded += (_, _) =>
            {
                if (isAdmin)
                    UsernameBox.Focus();
            };
        }

        private UserAccount? SelectedUser => UsersDataGrid.SelectedItem as UserAccount;

        private void RefreshGrid(string? selectUsername = null)
        {
            IReadOnlyList<UserAccount> users = _userAdminService.GetUsers();
            UsersDataGrid.ItemsSource = users;

            if (!string.IsNullOrWhiteSpace(selectUsername))
            {
                UserAccount? match = users.FirstOrDefault(u =>
                    string.Equals(u.Username, selectUsername, StringComparison.OrdinalIgnoreCase));

                if (match is not null)
                    UsersDataGrid.SelectedItem = match;
            }

            UpdateActionButtons();
        }

        private void UpdateActionButtons()
        {
            UserAccount? selected = SelectedUser;
            bool hasSelection = selected is not null;

            ToggleActiveButton.IsEnabled = hasSelection;
            ToggleRoleButton.IsEnabled = hasSelection;
            ResetPasswordButton.IsEnabled = hasSelection;
            UnlockAccountButton.IsEnabled = hasSelection
                && selected is not null
                && (selected.FailedLoginAttempts > 0 || selected.LockoutUntilUtc is not null);
        }

        private void UsersDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateActionButtons();
        }

        private async void CreateUser_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
                return;

            string username = UsernameBox.Text.Trim();
            string password = AddPasswordBox.Password;

            string roleText = (RoleCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "User";
            UserRole role = string.Equals(roleText, "Admin", StringComparison.OrdinalIgnoreCase)
                ? UserRole.Admin
                : UserRole.User;

            SetBusy(true);
            OperationResult<UserAccount> result;
            try
            {
                result = await Task.Run(() => _userAdminService.CreateUser(username, password, role));
            }
            finally
            {
                SetBusy(false);
            }

            if (result.Success)
            {
                UsernameBox.Clear();
                AddPasswordBox.Clear();
                RoleCombo.SelectedIndex = 0;
                ShowSuccess($"User '{username.Trim()}' was created.");
                RefreshGrid(username.Trim());
                UsernameBox.Focus();
            }
            else
            {
                ShowError(result.ErrorMessage);
                AddPasswordBox.Clear();
                AddPasswordBox.Focus();
                RefreshGrid();
            }
        }

        private void ToggleActive_Click(object sender, RoutedEventArgs e)
        {
            UserAccount? selected = SelectedUser;
            if (selected is null)
                return;

            bool makeActive = !selected.IsActive;
            OperationResult result = _userAdminService.SetUserActive(selected.Username, makeActive);

            HandleResult(
                result,
                $"User '{selected.Username}' was {(makeActive ? "activated" : "deactivated")}.",
                selected.Username);
        }

        private void ToggleRole_Click(object sender, RoutedEventArgs e)
        {
            UserAccount? selected = SelectedUser;
            if (selected is null)
                return;

            UserRole newRole = selected.Role == UserRole.Admin ? UserRole.User : UserRole.Admin;
            OperationResult result = _userAdminService.SetUserRole(selected.Username, newRole);

            HandleResult(
                result,
                $"User '{selected.Username}' is now {(newRole == UserRole.Admin ? "an Administrator" : "a standard User")}.",
                selected.Username);
        }

        private async void ResetPassword_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
                return;

            UserAccount? selected = SelectedUser;
            if (selected is null)
                return;

            string? newPassword = _dialogService.PromptPassword(
                $"Reset Password: {selected.Username}",
                "Enter a new password for this account:",
                requireConfirmation: true,
                enforcePolicy: true);

            if (newPassword is null)
                return;

            string targetUsername = selected.Username;

            SetBusy(true);
            OperationResult result;
            try
            {
                result = await Task.Run(() => _userAdminService.ResetUserPassword(targetUsername, newPassword));
            }
            finally
            {
                SetBusy(false);
            }

            HandleResult(result, $"Password for '{targetUsername}' was reset.", targetUsername);
        }

        private void UnlockAccount_Click(object sender, RoutedEventArgs e)
        {
            UserAccount? selected = SelectedUser;
            if (selected is null)
                return;

            OperationResult result = _userAdminService.UnlockUser(selected.Username);
            HandleResult(result, $"Account '{selected.Username}' was unlocked.", selected.Username);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void AddPasswordBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                e.Handled = true;
                CreateUser_Click(sender, e);
            }
        }

        private void HandleResult(OperationResult result, string successMessage, string selectUsername)
        {
            if (result.Success)
                ShowSuccess(successMessage);
            else
                ShowError(result.ErrorMessage);

            RefreshGrid(selectUsername);
        }

        private void ShowSuccess(string message)
        {
            ShowBanner(message, SuccessBackground, SuccessBorder, SuccessTextColor);
        }

        private void ShowError(string message)
        {
            ShowBanner(message, ErrorBackground, ErrorBorder, ErrorTextColor);
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            bool allowAdmin = !busy && _sessionContext.IsAdmin;
            UsernameBox.IsEnabled = allowAdmin;
            AddPasswordBox.IsEnabled = allowAdmin;
            RoleCombo.IsEnabled = allowAdmin;
            CreateUserButton.IsEnabled = allowAdmin;
            CloseButton.IsEnabled = !busy;
            if (busy)
            {
                ToggleActiveButton.IsEnabled = false;
                ToggleRoleButton.IsEnabled = false;
                ResetPasswordButton.IsEnabled = false;
                UnlockAccountButton.IsEnabled = false;
            }
            else
            {
                UpdateActionButtons();
            }

            Cursor = busy ? Cursors.Wait : null;
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void ShowBanner(string message, Brush background, Brush borderBrush, Brush foreground)
        {
            StatusText.Text = string.IsNullOrWhiteSpace(message) ? "The operation failed." : message;
            StatusText.Foreground = foreground;
            StatusBanner.Background = background;
            StatusBanner.BorderBrush = borderBrush;
            StatusBanner.Visibility = Visibility.Visible;
        }
    }
}
