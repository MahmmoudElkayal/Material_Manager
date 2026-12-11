using System;
using System.Windows;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Windows
{
    public partial class OrdersWindow : Window
    {
        public OrdersWindow(OrdersViewModel viewModel)
        {
            DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            InitializeComponent();
        }
    }
}
