using System;
using System.Windows;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class AuditLogWindow : Window
    {
        public AuditLogWindow(AuditLogViewModel viewModel)
        {
            DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            InitializeComponent();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
