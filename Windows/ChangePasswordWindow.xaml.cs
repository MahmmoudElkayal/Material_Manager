using System;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Lets the signed-in user change their own password.
    /// </summary>
    public partial class ChangePasswordWindow : Window
    {
        private readonly AuthService _authService;

        public ChangePasswordWindow(AuthService authService)
        {
            ArgumentNullException.ThrowIfNull(authService);

            _authService = authService;
            InitializeComponent();

            Loaded += (_, _) => CurrentPasswordInput.Focus();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string currentPassword = CurrentPasswordInput.Password;
            string newPassword = NewPasswordInput.Password;
            string confirmPassword = ConfirmPasswordInput.Password;

            if (string.IsNullOrEmpty(currentPassword))
            {
                ShowError("Current password is required.");
                CurrentPasswordInput.Focus();
                return;
            }

            if (string.IsNullOrEmpty(newPassword))
            {
                ShowError("New password is required.");
                NewPasswordInput.Focus();
                return;
            }

            if (string.IsNullOrEmpty(confirmPassword))
            {
                ShowError("Please confirm the new password.");
                ConfirmPasswordInput.Focus();
                return;
            }

            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                ShowError("New password and confirmation do not match.");
                ConfirmPasswordInput.Clear();
                ConfirmPasswordInput.Focus();
                return;
            }

            OperationResult result = _authService.ChangePassword(currentPassword, newPassword);
            if (!result.Success)
            {
                ShowError(result.ErrorMessage);
                NewPasswordInput.Clear();
                ConfirmPasswordInput.Clear();
                NewPasswordInput.Focus();
                return;
            }

            ClearPasswordFields();
            DialogResult = true;
        }

        private void PasswordInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Save_Click(sender, e);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void ClearPasswordFields()
        {
            CurrentPasswordInput.Clear();
            NewPasswordInput.Clear();
            ConfirmPasswordInput.Clear();
        }

        private void ShowError(string message)
        {
            ErrorText.Text = string.IsNullOrWhiteSpace(message) ? "The operation failed." : message;
            ErrorBanner.Visibility = Visibility.Visible;
        }

        private void HideError()
        {
            ErrorBanner.Visibility = Visibility.Collapsed;
        }
    }
}
