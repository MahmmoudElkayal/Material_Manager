using System;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Reusable password-entry dialog with optional confirmation and policy enforcement.
    /// </summary>
    public partial class PasswordPromptWindow : Window
    {
        private readonly bool _requireConfirmation;
        private readonly bool _enforcePolicy;
        private readonly IPasswordHasher _passwordHasher;

        public PasswordPromptWindow(
            string title,
            string prompt,
            bool requireConfirmation = false,
            bool enforcePolicy = false,
            IPasswordHasher? passwordHasher = null)
        {
            InitializeComponent();

            _requireConfirmation = requireConfirmation;
            _enforcePolicy = enforcePolicy;
            _passwordHasher = passwordHasher ?? new Pbkdf2PasswordHasher();

            Title = string.IsNullOrWhiteSpace(title) ? "Password" : title;
            HeaderText.Text = string.IsNullOrWhiteSpace(title) ? "Password Required" : title;
            PromptText.Text = prompt;

            ConfirmSection.Visibility = requireConfirmation ? Visibility.Visible : Visibility.Collapsed;
            PolicyHint.Visibility = enforcePolicy ? Visibility.Visible : Visibility.Collapsed;

            Loaded += (_, _) => PasswordInput.Focus();
        }

        public string EnteredPassword { get; private set; } = string.Empty;

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            HideError();

            string password = PasswordInput.Password;

            if (string.IsNullOrEmpty(password))
            {
                ShowError("Password is required.");
                PasswordInput.Focus();
                return;
            }

            if (_requireConfirmation
                && !string.Equals(password, ConfirmInput.Password, StringComparison.Ordinal))
            {
                ShowError("Passwords do not match.");
                ConfirmInput.Clear();
                ConfirmInput.Focus();
                return;
            }

            if (_enforcePolicy)
            {
                OperationResult policyResult = _passwordHasher.ValidatePasswordPolicy(password);
                if (!policyResult.Success)
                {
                    ShowError(policyResult.ErrorMessage);
                    PasswordInput.Clear();
                    ConfirmInput.Clear();
                    PasswordInput.Focus();
                    return;
                }
            }

            EnteredPassword = password;
            PasswordInput.Clear();
            ConfirmInput.Clear();
            DialogResult = true;
        }

        private void PasswordInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Ok_Click(sender, e);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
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
