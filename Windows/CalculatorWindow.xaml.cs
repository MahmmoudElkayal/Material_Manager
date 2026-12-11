using System;
using System.Windows;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class CalculatorWindow : Window
    {
        public CalculatorWindow(CalculatorViewModel viewModel)
        {
            DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            InitializeComponent();
        }
    }
}
