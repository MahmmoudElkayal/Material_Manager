using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Lets the signed-in user change their own password.
    /// </summary>
    public partial class ChangePasswordWindow : Window
    {
        private readonly IAuthenticationService _authService;
        private bool _isBusy;

        public ChangePasswordWindow(IAuthenticationService authService)
        {
            ArgumentNullException.ThrowIfNull(authService);

            _authService = authService;
            InitializeComponent();

            Loaded += (_, _) => CurrentPasswordInput.Focus();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
                return;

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

            SetBusy(true);
            OperationResult result;
            try
            {
                result = await Task.Run(() => _authService.ChangePassword(currentPassword, newPassword));
            }
            finally
            {
                SetBusy(false);
            }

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

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            CurrentPasswordInput.IsEnabled = !busy;
            NewPasswordInput.IsEnabled = !busy;
            ConfirmPasswordInput.IsEnabled = !busy;
            SaveButton.IsEnabled = !busy;
            CancelButton.IsEnabled = !busy;
            Cursor = busy ? Cursors.Wait : null;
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
            if (_isBusy)
                return;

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
