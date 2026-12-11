using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class LoginWindow : Window
    {
        private readonly LoginViewModel _viewModel;

        public LoginWindow(LoginViewModel viewModel)
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _viewModel;

            InitializeComponent();

            Closing += LoginWindow_Closing;
            SourceInitialized += (_, _) => ShowInTaskbar = Owner is null;
            Loaded += (_, _) =>
            {
                if (_viewModel.CanInteract)
                    UsernameBox.Focus();
            };
        }

        private async void Submit_Click(object sender, RoutedEventArgs e)
        {
            bool succeeded = await _viewModel.SubmitAsync(PasswordInput.Password, ConfirmInput.Password);
            if (!succeeded)
            {
                if (_viewModel.IsSetupMode)
                {
                    PasswordInput.Clear();
                    ConfirmInput.Clear();
                }
                else
                {
                    PasswordInput.Clear();
                }

                if (_viewModel.CanInteract)
                    PasswordInput.Focus();

                return;
            }

            PasswordInput.Clear();
            ConfirmInput.Clear();
            if (IsLoaded)
                DialogResult = true;
        }

        private void LoginWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_viewModel.IsBusy)
                e.Cancel = true;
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
            if (!_viewModel.CanCancel)
                return;

            DialogResult = false;
        }
    }
}
