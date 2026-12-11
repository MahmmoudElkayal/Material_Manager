using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Sign-in dialog. Automatically switches to first-run administrator setup when
    /// the supplied authentication service has no users yet, and fails closed if the
    /// local user store is corrupted.
    /// </summary>
    public partial class LoginWindow : Window
    {
        private readonly IAuthenticationService _authService;
        private readonly bool _isSetupMode;
        private bool _isBusy;

        public LoginWindow(IAuthenticationService authService)
        {
            ArgumentNullException.ThrowIfNull(authService);

            _authService = authService;
            _isSetupMode = !authService.IsStoreCorrupted && !authService.HasAnyUsers;

            InitializeComponent();
            ConfigureMode();

            SourceInitialized += (_, _) => ShowInTaskbar = Owner is null;
            Loaded += (_, _) =>
            {
                if (!_authService.IsStoreCorrupted)
                {
                    UsernameBox.Focus();
                }
            };
        }

        private void ConfigureMode()
        {
            if (_authService.IsStoreCorrupted)
            {
                Title = "Sign In Blocked";
                HeaderTitle.Text = "User Store Error";
                HeaderSubtitle.Text = "Authentication cannot continue safely.";
                SubmitButton.Content = "Sign In";
                ConfirmSection.Visibility = Visibility.Collapsed;
                UsernameBox.IsEnabled = false;
                PasswordInput.IsEnabled = false;
                SubmitButton.IsEnabled = false;
                ShowError(_authService.StoreErrorMessage);
                return;
            }

            if (_isSetupMode)
            {
                Title = "First-Run Setup";
                HeaderTitle.Text = "Create Administrator Account";
                HeaderSubtitle.Text = "No users exist yet. Create the initial Administrator account to secure this application.";
                SubmitButton.Content = "Create Admin";
                ConfirmSection.Visibility = Visibility.Visible;
            }
            else
            {
                Title = "Sign In";
                HeaderTitle.Text = "Sign In";
                HeaderSubtitle.Text = "Enter your credentials to continue.";
                SubmitButton.Content = "Sign In";
                ConfirmSection.Visibility = Visibility.Collapsed;
            }
        }

        private async void Submit_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _authService.IsStoreCorrupted)
                return;

            HideError();

            string username = UsernameBox.Text.Trim();
            string password = PasswordInput.Password;

            if (string.IsNullOrWhiteSpace(username))
            {
                ShowError("Username is required.");
                UsernameBox.Focus();
                return;
            }

            if (string.IsNullOrEmpty(password))
            {
                ShowError("Password is required.");
                PasswordInput.Focus();
                return;
            }

            if (_isSetupMode && !string.Equals(password, ConfirmInput.Password, StringComparison.Ordinal))
            {
                ShowError("Passwords do not match.");
                ClearPasswordFields();
                PasswordInput.Focus();
                return;
            }

            SetBusy(true);
            IOperationResult result;
            try
            {
                result = _isSetupMode
                    ? await Task.Run(() => _authService.CreateInitialAdmin(username, password))
                    : await Task.Run(() => _authService.Login(username, password));
            }
            finally
            {
                SetBusy(false);
            }

            if (!result.Success)
            {
                ShowError(result.ErrorMessage);
                if (_isSetupMode)
                {
                    ClearPasswordFields();
                }
                else
                {
                    PasswordInput.Clear();
                }
                PasswordInput.Focus();
                return;
            }

            ClearPasswordFields();
            DialogResult = true;
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            UsernameBox.IsEnabled = !busy && !_authService.IsStoreCorrupted;
            PasswordInput.IsEnabled = !busy && !_authService.IsStoreCorrupted;
            ConfirmInput.IsEnabled = !busy && !_authService.IsStoreCorrupted;
            SubmitButton.IsEnabled = !busy && !_authService.IsStoreCorrupted;
            CancelButton.IsEnabled = !busy;
            Cursor = busy ? Cursors.Wait : null;
        }

        private void PasswordInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Submit_Click(sender, e);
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
            PasswordInput.Clear();
            ConfirmInput.Clear();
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
