using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using Material = ConstructionMaterialManager.Models.Material;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ConstructionMaterialManager.Windows
{
    public partial class MainWindow : Window
    {
        #region Fields

        private List<Material> _materials;
        private List<Order> _orders;
        private string _lastSavedPath = null;
        private DateTime? _lastSavedTime = null;

        #endregion

        #region Constructor

        public MainWindow()
        {
            InitializeComponent();
            _materials = new List<Material>();
            _orders = new List<Order>();

            // Pre-load default catalog
            _materials.AddRange(GetDefaultCatalog());
            RefreshAll();
        }

        #endregion

        #region Data Initialization

        /// <summary>Returns a default set of 10 catalog materials for initial load.</summary>
        private List<Material> GetDefaultCatalog()
        {
            return new List<Material>
            {
                new Material { Name = "Cement",          Category = "Concrete", Unit = "Ton",   UnitPrice = 2500 },
                new Material { Name = "Sand",             Category = "Concrete", Unit = "m³",    UnitPrice = 350  },
                new Material { Name = "Gravel",           Category = "Concrete", Unit = "m³",    UnitPrice = 450  },
                new Material { Name = "Rebar 12mm",       Category = "Steel",    Unit = "Ton",   UnitPrice = 38000 },
                new Material { Name = "Rebar 16mm",       Category = "Steel",    Unit = "Ton",   UnitPrice = 37500 },
                new Material { Name = "Emulsion Paint",   Category = "Paint",    Unit = "Liter", UnitPrice = 180  },
                new Material { Name = "Oil Paint",        Category = "Paint",    Unit = "Liter", UnitPrice = 280  },
                new Material { Name = "Ceramic 60x60",    Category = "Tiles",    Unit = "m²",    UnitPrice = 320  },
                new Material { Name = "Porcelain 80x80",  Category = "Tiles",    Unit = "m²",    UnitPrice = 550  },
                new Material { Name = "Nails 5cm",        Category = "General",  Unit = "kg",    UnitPrice = 85   },
            };
        }

        #endregion

        #region Refresh & UI Update

        /// <summary>Refreshes all UI elements: DataGrid, summary cards, status bar.</summary>
        private void RefreshAll()
        {
            MaterialsDataGrid.ItemsSource = null;
            MaterialsDataGrid.ItemsSource = _materials;
            UpdateSummaryCards();
            UpdateStatusBar();
        }

        /// <summary>Updates the 3 summary cards with current totals.</summary>
        private void UpdateSummaryCards()
        {
            CatalogCountCard.Text = _materials.Count.ToString();
            MaterialCountStatus.Text = $"Materials: {_materials.Count}";

            int pending = _orders.Count(o => o.Status == "Pending");
            OrdersCountCard.Text = _orders.Count.ToString();
            PendingCountCard.Text = $"Pending: {pending}";

            // Total spent this month
            var now = DateTime.Now;
            decimal thisMonth = _orders
                .Where(o => o.Date.Year == now.Year && o.Date.Month == now.Month)
                .Sum(o => o.Total);
            TotalSpentCard.Text = $"EGP {thisMonth:N0}";
        }

        /// <summary>Updates the status bar text.</summary>
        private void UpdateStatusBar()
        {
            if (_lastSavedTime.HasValue)
                StatusText.Text = $"Last Saved: {_lastSavedTime:MM/dd/yyyy HH:mm}";
            else
                StatusText.Text = "Not saved yet";
        }

        #endregion

        #region Add Material

        /// <summary>Validates name field on every keystroke; shows red border if invalid.</summary>
        private void NameInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidateAddForm();
        }

        /// <summary>Re-validates the Add form when price changes.</summary>
        private void PriceInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            bool priceValid = decimal.TryParse(PriceInput.Text, out decimal price) && price > 0;
            PriceInput.BorderBrush = priceValid ? Brushes.Gray : Brushes.Red;
            ValidateAddForm();
        }

        /// <summary>Re-validates when a ComboBox selection changes.</summary>
        private void AddInput_Changed(object sender, SelectionChangedEventArgs e)
        {
            ValidateAddForm();
        }

        /// <summary>
        /// Checks all Add Material fields. Enables Add button only when ALL are valid.
        /// </summary>
        private void ValidateAddForm()
        {
            if (AddMaterialBtn == null) return;

            string name = NameInput?.Text?.Trim() ?? "";
            bool nameValid = !string.IsNullOrEmpty(name) &&
                             !_materials.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            bool categoryValid = CategoryInput?.SelectedItem != null;
            bool unitValid = UnitInput?.SelectedItem != null;
            bool priceValid = decimal.TryParse(PriceInput?.Text, out decimal price) && price > 0;

            // Visual feedback for name
            if (NameInput != null)
            {
                if (string.IsNullOrEmpty(name))
                    NameInput.BorderBrush = Brushes.Gray;
                else if (!nameValid)
                {
                    NameInput.BorderBrush = Brushes.Red;
                    NameInput.ToolTip = "Name already exists in catalog";
                }
                else
                {
                    NameInput.BorderBrush = Brushes.Gray;
                    NameInput.ToolTip = null;
                }
            }

            AddMaterialBtn.IsEnabled = nameValid && categoryValid && unitValid && priceValid;
        }

        /// <summary>Adds a validated material to the catalog and refreshes the DataGrid.</summary>
        private void AddMaterial_Click(object sender, RoutedEventArgs e)
        {
            var material = new Material
            {
                Name = NameInput.Text.Trim(),
                Category = ((ComboBoxItem)CategoryInput.SelectedItem).Content.ToString(),
                Unit = ((ComboBoxItem)UnitInput.SelectedItem).Content.ToString(),
                UnitPrice = decimal.Parse(PriceInput.Text)
            };

            _materials.Add(material);

            // Clear inputs
            NameInput.Clear();
            CategoryInput.SelectedIndex = -1;
            UnitInput.SelectedIndex = -1;
            PriceInput.Clear();
            AddMaterialBtn.IsEnabled = false;

            RefreshAll();
        }

        #endregion

        #region Delete Material

        /// <summary>Removes the material associated with the clicked Delete button.</summary>
        private void DeleteMaterial_Click(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var material = (Material)button.Tag;

            var result = MessageBox.Show(
                $"Delete '{material.Name}' from catalog?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _materials.Remove(material);
                RefreshAll();
            }
        }

        #endregion

        #region Navigation

        /// <summary>Opens the CalculatorWindow, passing catalog and orders references.</summary>
        private void OpenCalculator_Click(object sender, RoutedEventArgs e)
        {
            var calcWindow = new CalculatorWindow(_materials, _orders);
            calcWindow.Owner = this;
            calcWindow.ShowDialog();
            // After closing, refresh (orders may have been added)
            RefreshAll();
        }

        /// <summary>Opens the OrdersWindow, passing orders reference.</summary>
        private void OpenOrders_Click(object sender, RoutedEventArgs e)
        {
            if (_orders == null || _orders.Count == 0)
            {
                MessageBox.Show("No orders have been placed yet.", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var ordersWindow = new OrdersWindow(_orders);
            ordersWindow.Owner = this;
            ordersWindow.ShowDialog();
            RefreshAll();
        }

        #endregion

        #region File Menu

        /// <summary>Saves all data to a JSON file using SaveFileDialog.</summary>
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            SaveData();
        }

        /// <summary>Loads data from a JSON file using OpenFileDialog and updates the UI.</summary>
        private void Load_Click(object sender, RoutedEventArgs e)
        {
            var openDialog = new OpenFileDialog
            {
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                Title = "Load Construction Data"
            };

            if (openDialog.ShowDialog() == true)
            {
                var data = FileHelper.LoadFromJson(openDialog.FileName);
                if (data != null)
                {
                    _materials.Clear();
                    _orders.Clear();
                    if (data.Materials != null) _materials.AddRange(data.Materials);
                    if (data.Orders != null) _orders.AddRange(data.Orders);

                    _lastSavedPath = openDialog.FileName;
                    _lastSavedTime = DateTime.Now;
                    RefreshAll();
                    MessageBox.Show("Data loaded successfully!", "Load Complete",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        /// <summary>Prompts for a file path and serializes AppData to JSON.</summary>
        private bool SaveData()
        {
            var saveDialog = new SaveFileDialog
            {
                Filter = "JSON files (*.json)|*.json",
                DefaultExt = ".json",
                FileName = _lastSavedPath ?? "construction_data",
                Title = "Save Construction Data"
            };

            if (saveDialog.ShowDialog() == true)
            {
                var appData = new AppData { Materials = _materials, Orders = _orders };
                if (FileHelper.SaveToJson(appData, saveDialog.FileName))
                {
                    _lastSavedPath = saveDialog.FileName;
                    _lastSavedTime = DateTime.Now;
                    UpdateStatusBar();
                    return true;
                }
            }
            return false;
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void About_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "Construction Material Calculator & Order Manager\n\n" +
                "Version: 1.0\n" +
                "ITI | AEC-Intake-46\n" +
                "WPF Final Project\n\n" +
                "Features:\n" +
                "• Material Catalog Management\n" +
                "• 4 Engineering Calculators\n" +
                "• Order Creation & Tracking\n" +
                "• JSON Save/Load",
                "About",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        #endregion

        #region Window Events

        /// <summary>Asks the user to save before closing; Cancel aborts the close.</summary>
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            var result = MessageBox.Show(
                "Do you want to save before closing?",
                "Save Before Exit",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                bool saved = SaveData();
                if (!saved) e.Cancel = true; // User cancelled the save dialog
            }
            else if (result == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
            }
        }

        #endregion
    }
}
