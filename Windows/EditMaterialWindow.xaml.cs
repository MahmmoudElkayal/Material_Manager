using System;
using System.Windows;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class EditMaterialWindow : Window
    {
        private readonly EditMaterialViewModel _viewModel;

        public EditMaterialWindow(EditMaterialViewModel viewModel)
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _viewModel;

            InitializeComponent();

            Loaded += (_, _) =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            };
        }

        public Material? UpdatedMaterial { get; private set; }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            Material? updated = _viewModel.BuildUpdatedMaterial();
            if (updated is null)
                return;

            UpdatedMaterial = updated;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
