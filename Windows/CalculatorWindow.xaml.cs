using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Windows
{
    public partial class CalculatorWindow : Window
    {
        #region Fields

        private List<Material> _materials;
        private List<Order> _orders;

        // Calculated quantities to pass to order section
        private decimal _currentQuantity = 0;
        private string _currentUnit = "";

        // Category names matching each tab index
        private readonly string[] _tabCategories = { "Concrete", "Steel", "Paint", "Tiles" };

        #endregion

        #region Constructor

        public CalculatorWindow(List<Material> materials, List<Order> orders)
        {
            InitializeComponent();
            _materials = materials;
            _orders = orders;
            FilterMaterialCombo("Concrete"); // Default to first tab
        }

        #endregion

        #region Tab Management

        /// <summary>Filters the Material ComboBox to match the selected calculator tab's category.</summary>
        private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CalculatorTabs.SelectedIndex < 0 || CalculatorTabs.SelectedIndex >= _tabCategories.Length)
                return;

            string category = _tabCategories[CalculatorTabs.SelectedIndex];
            FilterMaterialCombo(category);

            // Clear order section when switching tabs
            _currentQuantity = 0;
            OrderQuantityBox.Text = "";
            UpdateOrderTotal();
        }

        /// <summary>Populates the Material ComboBox with materials matching the given category.</summary>
        private void FilterMaterialCombo(string category)
        {
            if (MaterialComboBox == null) return;
            var filtered = _materials.Where(m => m.Category == category).ToList();
            MaterialComboBox.ItemsSource = filtered;
            MaterialComboBox.SelectedIndex = -1;
            OrderQuantityBox.Text = "";
            OrderPriceBox.Text = "";
            OrderTotalBox.Text = "";
            CreateOrderBtn.IsEnabled = false;
        }

        #endregion

        #region Order Section

        /// <summary>Auto-fills unit price and unit when a material is selected from the ComboBox.</summary>
        private void MaterialComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MaterialComboBox.SelectedItem is Material mat)
            {
                OrderPriceBox.Text = mat.UnitPrice.ToString("N2");
                _currentUnit = mat.Unit;
            }
            else
            {
                OrderPriceBox.Text = "";
            }
            UpdateOrderTotal();
        }

        /// <summary>Recalculates total cost and enables Create Order if all fields are valid.</summary>
        private void UpdateOrderTotal()
        {
            if (_currentQuantity > 0 && MaterialComboBox.SelectedItem is Material mat)
            {
                decimal total = _currentQuantity * mat.UnitPrice;
                OrderTotalBox.Text = total.ToString("N2");
                CreateOrderBtn.IsEnabled = true;
            }
            else
            {
                OrderTotalBox.Text = "";
                CreateOrderBtn.IsEnabled = false;
            }
        }

        /// <summary>Creates a new Order from the current calculator result and adds it to the orders list.</summary>
        private void CreateOrder_Click(object sender, RoutedEventArgs e)
        {
            if (MaterialComboBox.SelectedItem is not Material mat) return;

            int nextNumber = _orders.Count > 0 ? _orders.Max(o => o.OrderNumber) + 1 : 1;
            decimal total = _currentQuantity * mat.UnitPrice;

            var order = new Order
            {
                OrderNumber = nextNumber,
                MaterialName = mat.Name,
                Category = mat.Category,
                Quantity = _currentQuantity,
                Unit = mat.Unit,
                UnitPrice = mat.UnitPrice,
                Total = total,
                Date = DateTime.Now,
                Status = "Pending"
            };

            _orders.Add(order);

            MessageBox.Show(
                $"Order #{nextNumber} created successfully!\n\n" +
                $"Material : {mat.Name}\n" +
                $"Quantity : {_currentQuantity} {mat.Unit}\n" +
                $"Total    : EGP {total:N2}\n" +
                $"Status   : Pending",
                "Order Created",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            // Reset order section
            MaterialComboBox.SelectedIndex = -1;
            OrderQuantityBox.Text = "";
            OrderPriceBox.Text = "";
            OrderTotalBox.Text = "";
            CreateOrderBtn.IsEnabled = false;
        }

        #endregion

        #region Concrete Calculator

        /// <summary>Validates concrete inputs and enables/disables Calculate button.</summary>
        private void ConcreteInput_Changed(object sender, TextChangedEventArgs e)
        {
            bool valid = TryParsePositiveDecimal(ConcreteLengthBox.Text, out _) &&
                         TryParsePositiveDecimal(ConcreteWidthBox.Text, out _) &&
                         TryParsePositiveDecimal(ConcreteDepthBox.Text, out _) &&
                         TryParsePositiveInt(ConcreteCountBox.Text, out _);

            SetBorderValid(ConcreteLengthBox, TryParsePositiveDecimal(ConcreteLengthBox.Text, out _), "Enter a positive number (e.g. 4.5)");
            SetBorderValid(ConcreteWidthBox, TryParsePositiveDecimal(ConcreteWidthBox.Text, out _), "Enter a positive number (e.g. 0.4)");
            SetBorderValid(ConcreteDepthBox, TryParsePositiveDecimal(ConcreteDepthBox.Text, out _), "Enter a positive number (e.g. 3.0)");
            SetBorderValid(ConcreteCountBox, TryParsePositiveInt(ConcreteCountBox.Text, out _), "Enter a positive whole number");

            if (ConcreteCalcBtn != null) ConcreteCalcBtn.IsEnabled = valid;
        }

        /// <summary>
        /// Calculates concrete volume using V = L × W × D × Count, then adds 10% waste.
        /// </summary>
        private void ConcreteCalc_Click(object sender, RoutedEventArgs e)
        {
            if (!TryParsePositiveDecimal(ConcreteLengthBox.Text, out decimal L) ||
                !TryParsePositiveDecimal(ConcreteWidthBox.Text, out decimal W) ||
                !TryParsePositiveDecimal(ConcreteDepthBox.Text, out decimal D) ||
                !TryParsePositiveInt(ConcreteCountBox.Text, out int count)) return;

            decimal volume = L * W * D * count;
            decimal withWaste = Math.Round(volume * 1.10m, 2);

            ConcreteResultText.Text =
                $"Net Volume : {volume:F3} m³\n" +
                $"With 10% waste : {withWaste:F3} m³  ← Order Quantity";

            _currentQuantity = withWaste;
            _currentUnit = "m³";
            OrderQuantityBox.Text = withWaste.ToString("F3");
            UpdateOrderTotal();
        }

        #endregion

        #region Steel Calculator

        /// <summary>Validates steel inputs and enables/disables Calculate button.</summary>
        private void SteelInput_Changed(object sender, SelectionChangedEventArgs e)
        {
            ValidateSteel();
        }

        private void SteelInput_Changed(object sender, TextChangedEventArgs e)
        {
            ValidateSteel();
        }

        private void ValidateSteel()
        {
            bool lengthOk = TryParsePositiveDecimal(SteelLengthBox?.Text, out _);
            bool countOk = TryParsePositiveInt(SteelCountBox?.Text, out _);
            bool diamOk = SteelDiameterBox?.SelectedItem != null;

            SetBorderValid(SteelLengthBox, lengthOk, "Enter a positive number (e.g. 12)");
            SetBorderValid(SteelCountBox, countOk, "Enter a positive whole number");

            if (SteelCalcBtn != null) SteelCalcBtn.IsEnabled = lengthOk && countOk && diamOk;
        }

        /// <summary>
        /// Calculates steel weight using D²/162 × L × Count formula, adds 5% waste.
        /// </summary>
        private void SteelCalc_Click(object sender, RoutedEventArgs e)
        {
            if (SteelDiameterBox.SelectedItem is not ComboBoxItem diamItem) return;
            if (!int.TryParse(diamItem.Content.ToString(), out int d)) return;
            if (!TryParsePositiveDecimal(SteelLengthBox.Text, out decimal L)) return;
            if (!TryParsePositiveInt(SteelCountBox.Text, out int count)) return;

            decimal weightPerBar = ((decimal)(d * d) / 162m) * L;
            decimal totalKg = weightPerBar * count;
            decimal totalTons = totalKg / 1000m;
            decimal withWaste = Math.Round(totalTons * 1.05m, 4);

            SteelResultText.Text =
                $"Weight per bar : {weightPerBar:F3} kg\n" +
                $"Total weight   : {totalKg:F2} kg  =  {totalTons:F4} Tons\n" +
                $"With 5% waste  : {withWaste:F4} Tons  ← Order Quantity";

            _currentQuantity = withWaste;
            _currentUnit = "Ton";
            OrderQuantityBox.Text = withWaste.ToString("F4");
            UpdateOrderTotal();
        }

        #endregion

        #region Paint Calculator

        /// <summary>Switches between Direct Area and L×H input panels.</summary>
        private void PaintMode_Changed(object sender, RoutedEventArgs e)
        {
            if (DirectAreaPanel == null || LxHPanel == null) return;
            if (PaintDirectArea.IsChecked == true)
            {
                DirectAreaPanel.Visibility = Visibility.Visible;
                LxHPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                DirectAreaPanel.Visibility = Visibility.Collapsed;
                LxHPanel.Visibility = Visibility.Visible;
            }
            ValidatePaint();
        }

        private void PaintInput_Changed(object sender, TextChangedEventArgs e)
        {
            ValidatePaint();
        }

        private void PaintInput_Changed(object sender, SelectionChangedEventArgs e)
        {
            ValidatePaint();
        }

        private void ValidatePaint()
        {
            bool coverageOk = TryParsePositiveDecimal(PaintCoverageBox?.Text, out _);
            bool coatsOk = PaintCoatsBox?.SelectedItem != null;
            bool areaOk;

            if (PaintDirectArea?.IsChecked == true)
                areaOk = TryParsePositiveDecimal(PaintAreaBox?.Text, out _);
            else
                areaOk = TryParsePositiveDecimal(PaintLengthBox?.Text, out _) &&
                          TryParsePositiveDecimal(PaintHeightBox?.Text, out _);

            SetBorderValid(PaintCoverageBox, coverageOk, "Enter a positive coverage rate (e.g. 12)");

            if (PaintCalcBtn != null) PaintCalcBtn.IsEnabled = areaOk && coatsOk && coverageOk;
        }

        /// <summary>
        /// Calculates paint quantity: Liters = (Area × Coats) / CoverageRate.
        /// </summary>
        private void PaintCalc_Click(object sender, RoutedEventArgs e)
        {
            if (!TryParsePositiveDecimal(PaintCoverageBox.Text, out decimal coverage)) return;
            if (PaintCoatsBox.SelectedItem is not ComboBoxItem coatItem) return;
            if (!int.TryParse(coatItem.Content.ToString(), out int coats)) return;

            decimal area;
            if (PaintDirectArea.IsChecked == true)
            {
                if (!TryParsePositiveDecimal(PaintAreaBox.Text, out area)) return;
            }
            else
            {
                if (!TryParsePositiveDecimal(PaintLengthBox.Text, out decimal pL) ||
                    !TryParsePositiveDecimal(PaintHeightBox.Text, out decimal pH)) return;
                area = pL * pH;
            }

            decimal liters = Math.Round((area * coats) / coverage, 2);

            PaintResultText.Text =
                $"Surface Area   : {area:F2} m²\n" +
                $"Coats          : {coats}\n" +
                $"Coverage Rate  : {coverage} m²/liter\n" +
                $"Paint Needed   : {liters:F2} Liters  ← Order Quantity";

            _currentQuantity = liters;
            _currentUnit = "Liter";
            OrderQuantityBox.Text = liters.ToString("F2");
            UpdateOrderTotal();
        }

        #endregion

        #region Tiles Calculator

        private void TilesInput_Changed(object sender, TextChangedEventArgs e)
        {
            ValidateTiles();
        }

        private void TilesInput_Changed(object sender, SelectionChangedEventArgs e)
        {
            ValidateTiles();
        }

        private void ValidateTiles()
        {
            bool lOk = TryParsePositiveDecimal(TilesLengthBox?.Text, out _);
            bool wOk = TryParsePositiveDecimal(TilesWidthBox?.Text, out _);
            bool sizeOk = TileSizeBox?.SelectedItem != null;

            bool wasteOk = false;
            if (decimal.TryParse(TilesWasteBox?.Text, out decimal waste) && waste >= 5 && waste <= 20)
                wasteOk = true;

            SetBorderValid(TilesLengthBox, lOk, "Enter a positive number (e.g. 5.0)");
            SetBorderValid(TilesWidthBox, wOk, "Enter a positive number (e.g. 4.0)");
            if (TilesWasteBox != null)
            {
                bool wasteValid = decimal.TryParse(TilesWasteBox.Text, out decimal w) && w >= 5 && w <= 20;
                TilesWasteBox.BorderBrush = wasteValid ? Brushes.Gray : Brushes.Red;
                TilesWasteBox.ToolTip = wasteValid ? null : "Waste must be between 5% and 20%";
            }

            if (TilesCalcBtn != null) TilesCalcBtn.IsEnabled = lOk && wOk && sizeOk && wasteOk;
        }

        /// <summary>
        /// Calculates tile count: ceil( RoomArea / TileArea × (1 + waste%) ).
        /// </summary>
        private void TilesCalc_Click(object sender, RoutedEventArgs e)
        {
            if (!TryParsePositiveDecimal(TilesLengthBox.Text, out decimal tL) ||
                !TryParsePositiveDecimal(TilesWidthBox.Text, out decimal tW)) return;

            if (TileSizeBox.SelectedItem is not ComboBoxItem sizeItem) return;
            if (!decimal.TryParse(sizeItem.Tag.ToString(), out decimal tileSideM)) return;

            if (!decimal.TryParse(TilesWasteBox.Text, out decimal waste)) return;
            if (waste < 5 || waste > 20)
            {
                waste = Math.Max(5, Math.Min(20, waste));
                TilesWasteBox.Text = waste.ToString("F0");
            }

            decimal roomArea = tL * tW;
            decimal tileArea = tileSideM * tileSideM;
            decimal tilesExact = roomArea / tileArea * (1 + waste / 100m);
            int tilesCount = (int)Math.Ceiling(tilesExact);
            decimal orderArea = Math.Round(roomArea * (1 + waste / 100m), 2);

            TilesResultText.Text =
                $"Room Area      : {roomArea:F2} m²\n" +
                $"Tile Area      : {tileArea:F4} m² ({sizeItem.Content})\n" +
                $"With {waste}% waste : {tilesCount} tiles  ← Order Quantity\n" +
                $"Room area in m²: {orderArea:F2} m²  ← Order Quantity (m²)";

            _currentQuantity = orderArea;
            _currentUnit = "m²";
            OrderQuantityBox.Text = orderArea.ToString("F2");
            UpdateOrderTotal();
        }

        #endregion

        #region Validation Helpers

        private bool TryParsePositiveDecimal(string text, out decimal value)
        {
            return decimal.TryParse(text, out value) && value > 0;
        }

        private bool TryParsePositiveInt(string text, out int value)
        {
            return int.TryParse(text, out value) && value > 0;
        }

        private void SetBorderValid(TextBox tb, bool valid, string errorMsg = "")
        {
            if (tb == null) return;
            if (string.IsNullOrEmpty(tb.Text))
            {
                tb.BorderBrush = Brushes.Gray;
                tb.ToolTip = null;
            }
            else if (valid)
            {
                tb.BorderBrush = Brushes.Gray;
                tb.ToolTip = null;
            }
            else
            {
                tb.BorderBrush = Brushes.Red;
                tb.ToolTip = errorMsg;
            }
        }

        #endregion
    }
}
