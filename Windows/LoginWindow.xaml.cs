using System;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Sign-in dialog. Automatically switches to first-run administrator setup when
    /// the supplied <see cref="AuthService"/> has no users yet.
    /// </summary>
    public partial class LoginWindow : Window
    {
        private readonly AuthService _authService;
        private readonly bool _isSetupMode;

        public LoginWindow(AuthService authService)
        {
            ArgumentNullException.ThrowIfNull(authService);

            _authService = authService;
            _isSetupMode = !authService.HasAnyUsers;

            InitializeComponent();
            ConfigureMode();
            Loaded += (_, _) => UsernameBox.Focus();
        }

        private void ConfigureMode()
        {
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

        private void Submit_Click(object sender, RoutedEventArgs e)
        {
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

            if (_isSetupMode)
            {
                if (!string.Equals(password, ConfirmInput.Password, StringComparison.Ordinal))
                {
                    ShowError("Passwords do not match.");
                    ClearPasswordFields();
                    PasswordInput.Focus();
                    return;
                }

                OperationResult result = _authService.CreateInitialAdmin(username, password);
                if (!result.Success)
                {
                    ShowError(result.ErrorMessage);
                    ClearPasswordFields();
                    PasswordInput.Focus();
                    return;
                }
            }
            else
            {
                OperationResult result = _authService.Login(username, password);
                if (!result.Success)
                {
                    ShowError(result.ErrorMessage);
                    PasswordInput.Clear();
                    PasswordInput.Focus();
                    return;
                }
            }

            ClearPasswordFields();
            DialogResult = true;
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
