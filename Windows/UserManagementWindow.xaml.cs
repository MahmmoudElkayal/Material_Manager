using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class UserManagementWindow : Window
    {
        private readonly UserManagementViewModel _viewModel;

        public UserManagementWindow(UserManagementViewModel viewModel)
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _viewModel;

            InitializeComponent();

            Closing += UserManagementWindow_Closing;
            Loaded += (_, _) =>
            {
                if (_viewModel.CanCreateUser)
                    UsernameBox.Focus();
            };
        }

        private async void CreateUser_Click(object sender, RoutedEventArgs e)
        {
            bool created = await _viewModel.CreateUserAsync(AddPasswordBox.Password);
            AddPasswordBox.Clear();

            if (created)
                UsernameBox.Focus();
            else
                AddPasswordBox.Focus();
        }

        private void AddPasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                CreateUser_Click(sender, e);
            }
        }

        private void UserManagementWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_viewModel.IsBusy)
                e.Cancel = true;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            if (!_viewModel.CanClose)
                return;

            DialogResult = false;
        }
    }
}
