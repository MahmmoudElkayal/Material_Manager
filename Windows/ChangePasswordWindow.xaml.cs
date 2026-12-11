using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class ChangePasswordWindow : Window
    {
        private readonly ChangePasswordViewModel _viewModel;

        public ChangePasswordWindow(ChangePasswordViewModel viewModel)
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _viewModel;

            InitializeComponent();
            Closing += ChangePasswordWindow_Closing;
            Loaded += (_, _) => CurrentPasswordInput.Focus();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            bool succeeded = await _viewModel.SubmitAsync(
                CurrentPasswordInput.Password,
                NewPasswordInput.Password,
                ConfirmPasswordInput.Password);

            if (!succeeded)
            {
                NewPasswordInput.Clear();
                ConfirmPasswordInput.Clear();
                NewPasswordInput.Focus();
                return;
            }

            CurrentPasswordInput.Clear();
            NewPasswordInput.Clear();
            ConfirmPasswordInput.Clear();
            if (IsLoaded)
                DialogResult = true;
        }

        private void ChangePasswordWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_viewModel.IsBusy)
                e.Cancel = true;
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
            if (!_viewModel.CanInteract)
                return;

            DialogResult = false;
        }
    }
}
