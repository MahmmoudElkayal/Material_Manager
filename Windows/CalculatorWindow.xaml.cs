using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    public partial class CalculatorWindow : Window
    {
        #region Fields

        private static readonly Brush ReadOnlyBackground = CreateBrush("#F5F5F5");
        private static readonly Brush NoticeInfoBackground = CreateBrush("#E3F2FD");
        private static readonly Brush NoticeInfoBorder = CreateBrush("#90CAF9");
        private static readonly Brush NoticeInfoForeground = CreateBrush("#1565C0");
        private static readonly Brush NoticeWarningBackground = CreateBrush("#FFF8E1");
        private static readonly Brush NoticeWarningBorder = CreateBrush("#FFB74D");
        private static readonly Brush NoticeWarningForeground = CreateBrush("#E65100");

        private readonly List<Material> _materials;
        private readonly List<Order> _orders;
        private readonly ISessionContext _sessionContext;
        private readonly IAuditWriter _auditWriter;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private readonly IDialogService _dialogService;
        private readonly Action? _onOrderCreated;

        // Calculated quantities to pass to the order section
        private decimal _currentQuantity = 0m;

        // Primary calculation result (before unit resolution)
        private decimal _calculatedPrimaryQuantity = 0m;
        private string _calculatedPrimaryUnit = string.Empty;
        private int? _calculatedTileCount;
        private bool _isUnitMismatch;
        private bool _orderQuantityEditedByUser;
        private string _lastCalculationNotes = string.Empty;
        private bool _suppressQuantityChange;

        // Category names matching each tab index
        private readonly string[] _tabCategories = { "Concrete", "Steel", "Paint", "Tiles" };

        #endregion

        #region Constructor

        public CalculatorWindow(
            List<Material> materials,
            List<Order> orders,
            ISessionContext sessionContext,
            IAuditWriter auditWriter,
            ICalculationService calculationService,
            IDataValidationService validationService,
            IDialogService dialogService,
            Action? onOrderCreated = null)
        {
            _materials = materials ?? new List<Material>();
            _orders = orders ?? new List<Order>();
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _calculationService = calculationService ?? throw new ArgumentNullException(nameof(calculationService));
            _validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _onOrderCreated = onOrderCreated;

            InitializeComponent();

            ConcreteElementType.SelectedIndex = 0;
            PaintSurfaceType.SelectedIndex = 0;

            FilterMaterialCombo("Concrete"); // Default to first tab
        }

        #endregion

        #region Tab Management

        /// <summary>Filters the Material ComboBox to match the selected calculator tab's category.</summary>
        private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Ignore bubbled SelectionChanged events from nested ComboBoxes.
            if (!ReferenceEquals(e.Source, CalculatorTabs))
            {
                return;
            }

            if (CalculatorTabs.SelectedIndex < 0 || CalculatorTabs.SelectedIndex >= _tabCategories.Length)
            {
                return;
            }

            FilterMaterialCombo(_tabCategories[CalculatorTabs.SelectedIndex]);
        }

        /// <summary>Populates the Material ComboBox with materials matching the given category.</summary>
        private void FilterMaterialCombo(string category)
        {
            if (MaterialComboBox == null) return;

            var filtered = _materials.Where(m => m.Category == category).ToList();
            MaterialComboBox.ItemsSource = filtered;
            MaterialComboBox.SelectedIndex = -1;

            ResetOrderSection();
        }

        private string CurrentCategory
        {
            get
            {
                if (CalculatorTabs.SelectedIndex >= 0 && CalculatorTabs.SelectedIndex < _tabCategories.Length)
                {
                    return _tabCategories[CalculatorTabs.SelectedIndex];
                }

                return "General";
            }
        }

        #endregion

        #region Order Section

        /// <summary>Auto-fills unit price and resolves the calculated quantity for the material.</summary>
        private void MaterialComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MaterialComboBox.SelectedItem is Material material)
            {
                OrderPriceBox.Text = material.UnitPrice.ToString("N2");

                if (_calculatedPrimaryQuantity > 0m &&
                    !string.IsNullOrEmpty(_calculatedPrimaryUnit))
                {
                    ResolveAndApplyOrderQuantity(material);
                }
                else
                {
                    UpdateOrderTotal();
                }
            }
            else
            {
                OrderPriceBox.Text = string.Empty;
                UpdateOrderTotal();
            }
        }

        /// <summary>
        /// Aligns the calculator result with the selected material's pricing unit.
        /// Unit mismatches unlock the quantity box so the user can adjust it.
        /// </summary>
        private void ResolveAndApplyOrderQuantity(Material material)
        {
            var resolution = _calculationService.ResolveOrderQuantityForMaterial(
                CurrentCategory,
                material,
                _calculatedPrimaryQuantity,
                _calculatedPrimaryUnit,
                _calculatedTileCount);

            _isUnitMismatch = resolution.IsUnitMismatch;
            _currentQuantity = resolution.Quantity;

            SetOrderQuantityText(resolution.Quantity);

            if (resolution.IsUnitMismatch)
            {
                _orderQuantityEditedByUser = false;
                OrderQuantityBox.IsReadOnly = false;
                OrderQuantityBox.Background = Brushes.White;
                OrderQuantityBox.ToolTip =
                    "Unit mismatch — adjust the quantity to match the material's pricing unit.";
                ShowOrderNotice(
                    resolution.Notice ??
                    "The calculated unit does not match the material's pricing unit. Verify the quantity.",
                    warning: true);
            }
            else
            {
                _orderQuantityEditedByUser = false;
                OrderQuantityBox.IsReadOnly = true;
                OrderQuantityBox.Background = ReadOnlyBackground;
                OrderQuantityBox.ToolTip = null;

                if (resolution.WasConverted && !string.IsNullOrWhiteSpace(resolution.Notice))
                {
                    ShowOrderNotice(resolution.Notice, warning: false);
                }
                else
                {
                    HideOrderNotice();
                }
            }

            UpdateOrderTotal();
        }

        /// <summary>Applies a fresh primary calculation to the order panel.</summary>
        private void ApplyCalculationToOrder(
            decimal primaryQuantity,
            string primaryUnit,
            int? tileCount,
            string notes)
        {
            _calculatedPrimaryQuantity = primaryQuantity;
            _calculatedPrimaryUnit = primaryUnit;
            _calculatedTileCount = tileCount;
            _lastCalculationNotes = notes;

            if (MaterialComboBox.SelectedItem is Material material)
            {
                ResolveAndApplyOrderQuantity(material);
                return;
            }

            _currentQuantity = primaryQuantity;
            _isUnitMismatch = false;
            _orderQuantityEditedByUser = false;

            SetOrderQuantityText(primaryQuantity);
            OrderQuantityBox.IsReadOnly = true;
            OrderQuantityBox.Background = ReadOnlyBackground;
            OrderQuantityBox.ToolTip = null;

            HideOrderNotice();
            UpdateOrderTotal();
        }

        private void OrderQuantityBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressQuantityChange || !_isUnitMismatch)
            {
                return;
            }

            _orderQuantityEditedByUser = true;

            if (_calculationService.TryParsePositiveDecimal(
                    OrderQuantityBox.Text, out decimal quantity, DataValidationService.MaxQuantity))
            {
                _currentQuantity = quantity;
            }
            else
            {
                _currentQuantity = 0m;
            }

            UpdateOrderTotal();
        }

        private void SetOrderQuantityText(decimal quantity)
        {
            _suppressQuantityChange = true;
            OrderQuantityBox.Text = quantity.ToString("0.####");
            _suppressQuantityChange = false;
        }

        /// <summary>Recalculates total cost and enables Create Order if all fields are valid.</summary>
        private void UpdateOrderTotal()
        {
            if (MaterialComboBox.SelectedItem is Material material && _currentQuantity > 0m)
            {
                var totalResult = _calculationService.CalculateOrderTotal(_currentQuantity, material.UnitPrice);
                if (totalResult.Success && totalResult.Data > 0m)
                {
                    OrderTotalBox.Text = totalResult.Data.ToString("N2");
                    CreateOrderBtn.IsEnabled = true;
                    return;
                }
            }

            OrderTotalBox.Text = string.Empty;
            CreateOrderBtn.IsEnabled = false;
        }

        /// <summary>Creates a new Order from the current calculator result and adds it to the orders list.</summary>
        private void CreateOrder_Click(object sender, RoutedEventArgs e)
        {
            if (MaterialComboBox.SelectedItem is not Material material)
            {
                _dialogService.ShowWarning("Select a material first.", "Create Order");
                return;
            }

            if (_currentQuantity <= 0m)
            {
                _dialogService.ShowWarning("Calculate a quantity before creating an order.", "Create Order");
                return;
            }

            var totalResult = _calculationService.CalculateOrderTotal(_currentQuantity, material.UnitPrice);
            if (!totalResult.Success)
            {
                _dialogService.ShowWarning(totalResult.ErrorMessage, "Cannot Create Order");
                return;
            }

            decimal total = totalResult.Data;

            if (_isUnitMismatch && !_orderQuantityEditedByUser)
            {
                if (!_dialogService.Confirm(
                        "The calculated unit does not match the material's pricing unit.\n" +
                        "Create the order anyway?",
                        "Unit Mismatch",
                        isWarning: true))
                {
                    return;
                }
            }

            int nextNumber = _orders.Count > 0 ? _orders.Max(o => o.OrderNumber) + 1 : 1;

            var order = new Order
            {
                OrderNumber = nextNumber,
                MaterialName = material.Name,
                Category = material.Category,
                Quantity = _currentQuantity,
                Unit = material.Unit,
                UnitPrice = material.UnitPrice,
                Total = total,
                Date = DateTime.Now,
                Status = "Pending",
                Notes = _lastCalculationNotes,
                CreatedBy = _sessionContext.CurrentUsername
            };

            var validation = _validationService.ValidateOrder(order);
            if (!validation.Success)
            {
                _dialogService.ShowWarning(validation.ErrorMessage, "Invalid Order");
                return;
            }

            _orders.Add(order);
            _auditWriter.Log(
                order.CreatedBy,
                "ORDER_CREATED",
                order.MaterialName,
                $"Order #{order.OrderNumber}: {order.Quantity} {order.Unit}, EGP {order.Total:N2}");

            _dialogService.ShowInfo(
                $"Order #{nextNumber} created successfully!\n\n" +
                $"Material : {material.Name}\n" +
                $"Quantity : {_currentQuantity} {material.Unit}\n" +
                $"Total    : EGP {total:N2}\n" +
                $"Status   : Pending",
                "Order Created");

            ResetOrderSection();
            _onOrderCreated?.Invoke();
        }

        /// <summary>Clears all order-section state, including stale calculated quantities.</summary>
        private void ResetOrderSection()
        {
            _currentQuantity = 0m;
            _calculatedPrimaryQuantity = 0m;
            _calculatedPrimaryUnit = string.Empty;
            _calculatedTileCount = null;
            _isUnitMismatch = false;
            _orderQuantityEditedByUser = false;
            _lastCalculationNotes = string.Empty;

            _suppressQuantityChange = true;
            OrderQuantityBox.Text = string.Empty;
            _suppressQuantityChange = false;

            OrderPriceBox.Text = string.Empty;
            OrderTotalBox.Text = string.Empty;
            OrderQuantityBox.IsReadOnly = true;
            OrderQuantityBox.Background = ReadOnlyBackground;
            OrderQuantityBox.ToolTip = null;
            HideOrderNotice();
            CreateOrderBtn.IsEnabled = false;

            MaterialComboBox.SelectedIndex = -1;
        }

        private void ShowOrderNotice(string message, bool warning)
        {
            if (OrderUnitNoticeBorder == null || OrderUnitNoticeText == null) return;

            OrderUnitNoticeText.Text = message;

            if (warning)
            {
                OrderUnitNoticeBorder.Background = NoticeWarningBackground;
                OrderUnitNoticeBorder.BorderBrush = NoticeWarningBorder;
                OrderUnitNoticeText.Foreground = NoticeWarningForeground;
            }
            else
            {
                OrderUnitNoticeBorder.Background = NoticeInfoBackground;
                OrderUnitNoticeBorder.BorderBrush = NoticeInfoBorder;
                OrderUnitNoticeText.Foreground = NoticeInfoForeground;
            }

            OrderUnitNoticeBorder.Visibility = Visibility.Visible;
        }

        private void HideOrderNotice()
        {
            if (OrderUnitNoticeBorder == null) return;
            OrderUnitNoticeBorder.Visibility = Visibility.Collapsed;
        }

        #endregion

        #region Concrete Calculator

        /// <summary>Validates concrete inputs and enables/disables Calculate button.</summary>
        private void ConcreteInput_Changed(object sender, TextChangedEventArgs e)
        {
            bool lengthOk = _calculationService.TryParsePositiveDecimal(ConcreteLengthBox.Text, out _);
            bool widthOk = _calculationService.TryParsePositiveDecimal(ConcreteWidthBox.Text, out _);
            bool depthOk = _calculationService.TryParsePositiveDecimal(ConcreteDepthBox.Text, out _);
            bool countOk = _calculationService.TryParsePositiveInt(ConcreteCountBox.Text, out _);

            SetBorderValid(ConcreteLengthBox, lengthOk, "Enter a positive number (e.g. 4.5)");
            SetBorderValid(ConcreteWidthBox, widthOk, "Enter a positive number (e.g. 0.4)");
            SetBorderValid(ConcreteDepthBox, depthOk, "Enter a positive number (e.g. 3.0)");
            SetBorderValid(ConcreteCountBox, countOk, "Enter a positive whole number");

            if (ConcreteCalcBtn != null)
            {
                ConcreteCalcBtn.IsEnabled = lengthOk && widthOk && depthOk && countOk;
            }
        }

        /// <summary>
        /// Calculates concrete volume using V = L × W × D × Count, then adds 10% waste.
        /// </summary>
        private void ConcreteCalc_Click(object sender, RoutedEventArgs e)
        {
            if (!_calculationService.TryParsePositiveDecimal(ConcreteLengthBox.Text, out decimal length) ||
                !_calculationService.TryParsePositiveDecimal(ConcreteWidthBox.Text, out decimal width) ||
                !_calculationService.TryParsePositiveDecimal(ConcreteDepthBox.Text, out decimal depth) ||
                !_calculationService.TryParsePositiveInt(ConcreteCountBox.Text, out int count))
            {
                return;
            }

            var result = _calculationService.CalculateConcrete(length, width, depth, count);
            if (!result.Success || result.Data is not CalculationService.ConcreteResult data)
            {
                ShowCalculationError(result.ErrorMessage);
                return;
            }

            ConcreteResultText.Text =
                $"Net Volume : {data.NetVolumeM3:F3} m³\n" +
                $"With {data.WastePercent:0}% waste : {data.OrderVolumeM3:F3} m³  ← Order Quantity";

            string element = (ConcreteElementType.SelectedItem as ComboBoxItem)?.Content?.ToString()
                             ?? "Concrete";
            ApplyCalculationToOrder(data.OrderVolumeM3, "m³", null, element);
        }

        #endregion

        #region Steel Calculator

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
            bool lengthOk = _calculationService.TryParsePositiveDecimal(SteelLengthBox?.Text, out _);
            bool countOk = _calculationService.TryParsePositiveInt(SteelCountBox?.Text, out _);
            bool diameterOk = SteelDiameterBox?.SelectedItem is ComboBoxItem;

            SetBorderValid(SteelLengthBox, lengthOk, "Enter a positive number (e.g. 12)");
            SetBorderValid(SteelCountBox, countOk, "Enter a positive whole number");

            if (SteelCalcBtn != null)
            {
                SteelCalcBtn.IsEnabled = lengthOk && countOk && diameterOk;
            }
        }

        /// <summary>
        /// Calculates steel weight using D²/162 × L × Count formula, adds 5% waste.
        /// </summary>
        private void SteelCalc_Click(object sender, RoutedEventArgs e)
        {
            if (SteelDiameterBox.SelectedItem is not ComboBoxItem diameterItem) return;
            if (!int.TryParse(diameterItem.Content?.ToString(), out int diameter)) return;

            if (!_calculationService.TryParsePositiveDecimal(SteelLengthBox.Text, out decimal barLength)) return;
            if (!_calculationService.TryParsePositiveInt(SteelCountBox.Text, out int barCount)) return;

            var result = _calculationService.CalculateSteel(diameter, barLength, barCount);
            if (!result.Success || result.Data is not CalculationService.SteelResult data)
            {
                ShowCalculationError(result.ErrorMessage);
                return;
            }

            SteelResultText.Text =
                $"Weight per bar : {data.WeightPerBarKg:F3} kg\n" +
                $"Total weight   : {data.TotalKg:F2} kg  =  {data.TotalTons:F4} Tons\n" +
                $"With {data.WastePercent:0}% waste  : {data.OrderTons:F4} Tons  ← Order Quantity";

            ApplyCalculationToOrder(data.OrderTons, "Ton", null, $"Bar Ø{diameter}mm");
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
            bool coverageOk = _calculationService.TryParsePositiveDecimal(PaintCoverageBox?.Text, out _);
            bool coatsOk = PaintCoatsBox?.SelectedItem is ComboBoxItem;
            bool areaOk = _calculationService.TryParsePositiveDecimal(PaintAreaBox?.Text, out _);
            bool lengthOk = _calculationService.TryParsePositiveDecimal(PaintLengthBox?.Text, out _);
            bool heightOk = _calculationService.TryParsePositiveDecimal(PaintHeightBox?.Text, out _);

            SetBorderValid(PaintCoverageBox, coverageOk, "Enter a positive coverage rate (e.g. 12)");
            SetBorderValid(PaintAreaBox, areaOk, "Enter a positive area in m²");
            SetBorderValid(PaintLengthBox, lengthOk, "Enter a positive length (e.g. 5)");
            SetBorderValid(PaintHeightBox, heightOk, "Enter a positive height (e.g. 3)");

            bool dimensionsOk = PaintDirectArea?.IsChecked == true
                ? areaOk
                : lengthOk && heightOk;

            if (PaintCalcBtn != null)
            {
                PaintCalcBtn.IsEnabled = dimensionsOk && coatsOk && coverageOk;
            }
        }

        /// <summary>
        /// Calculates paint quantity: Liters = (Area × Coats) / CoverageRate.
        /// </summary>
        private void PaintCalc_Click(object sender, RoutedEventArgs e)
        {
            if (!_calculationService.TryParsePositiveDecimal(PaintCoverageBox.Text, out decimal coverage)) return;
            if (PaintCoatsBox.SelectedItem is not ComboBoxItem coatItem) return;
            if (!int.TryParse(coatItem.Content?.ToString(), out int coats)) return;

            OperationResult<CalculationService.PaintResult> result;
            string surface = (PaintSurfaceType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Paint";

            if (PaintDirectArea.IsChecked == true)
            {
                if (!_calculationService.TryParsePositiveDecimal(PaintAreaBox.Text, out decimal area)) return;
                result = _calculationService.CalculatePaint(area, coats, coverage);
            }
            else
            {
                if (!_calculationService.TryParsePositiveDecimal(PaintLengthBox.Text, out decimal length)) return;
                if (!_calculationService.TryParsePositiveDecimal(PaintHeightBox.Text, out decimal height)) return;
                result = _calculationService.CalculatePaintFromDimensions(length, height, coats, coverage);
            }

            if (!result.Success || result.Data is not CalculationService.PaintResult data)
            {
                ShowCalculationError(result.ErrorMessage);
                return;
            }

            PaintResultText.Text =
                $"Surface Area   : {data.SurfaceAreaM2:F2} m²\n" +
                $"Coats          : {data.Coats}\n" +
                $"Coverage Rate  : {data.CoverageRate} m²/liter\n" +
                $"Paint Needed   : {data.LitersNeeded:F2} Liters  ← Order Quantity";

            ApplyCalculationToOrder(data.LitersNeeded, "Liter", null, surface);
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
            bool lengthOk = _calculationService.TryParsePositiveDecimal(TilesLengthBox?.Text, out _);
            bool widthOk = _calculationService.TryParsePositiveDecimal(TilesWidthBox?.Text, out _);
            bool sizeOk = TileSizeBox?.SelectedItem is ComboBoxItem;

            bool wasteOk = _calculationService.TryParsePositiveDecimal(
                               TilesWasteBox?.Text, out decimal waste, 20m) &&
                           waste >= 5m;

            SetBorderValid(TilesLengthBox, lengthOk, "Enter a positive number (e.g. 5.0)");
            SetBorderValid(TilesWidthBox, widthOk, "Enter a positive number (e.g. 4.0)");
            SetBorderValid(TilesWasteBox, wasteOk, "Waste must be between 5% and 20%");

            if (TilesCalcBtn != null)
            {
                TilesCalcBtn.IsEnabled = lengthOk && widthOk && sizeOk && wasteOk;
            }
        }

        /// <summary>
        /// Calculates tile count: ceil( RoomArea / TileArea × (1 + waste%) ).
        /// </summary>
        private void TilesCalc_Click(object sender, RoutedEventArgs e)
        {
            if (!_calculationService.TryParsePositiveDecimal(TilesLengthBox.Text, out decimal roomLength)) return;
            if (!_calculationService.TryParsePositiveDecimal(TilesWidthBox.Text, out decimal roomWidth)) return;

            if (TileSizeBox.SelectedItem is not ComboBoxItem sizeItem) return;
            if (!_calculationService.TryParseInvariantDecimal(sizeItem.Tag?.ToString(), out decimal tileSide)) return;

            if (!_calculationService.TryParsePositiveDecimal(TilesWasteBox.Text, out decimal waste, 20m) ||
                waste < 5m)
            {
                _dialogService.ShowWarning("Waste must be between 5% and 20%.", "Invalid Waste");
                return;
            }

            var result = _calculationService.CalculateTiles(roomLength, roomWidth, tileSide, waste);
            if (!result.Success || result.Data is not CalculationService.TilesResult data)
            {
                ShowCalculationError(result.ErrorMessage);
                return;
            }

            string sizeLabel = sizeItem.Content?.ToString() ?? "Tiles";
            TilesResultText.Text =
                $"Room Area      : {data.RoomAreaM2:F2} m²\n" +
                $"Tile Area      : {data.TileAreaM2:F4} m² ({sizeLabel})\n" +
                $"With {data.WastePercent:0}% waste : {data.TileCount} tiles  ← Order Quantity\n" +
                $"Order area     : {data.OrderAreaM2:F2} m²";

            ApplyCalculationToOrder(data.OrderAreaM2, "m²", data.TileCount, $"Tiles {sizeLabel}");
        }

        #endregion

        #region Validation Helpers

        private static Brush CreateBrush(string hex)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex)!;
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            return brush;
        }

        private void SetBorderValid(TextBox? textBox, bool valid, string errorMessage = "")
        {
            if (textBox == null) return;

            if (string.IsNullOrEmpty(textBox.Text))
            {
                textBox.BorderBrush = Brushes.Gray;
                textBox.ToolTip = null;
            }
            else if (valid)
            {
                textBox.BorderBrush = Brushes.Gray;
                textBox.ToolTip = null;
            }
            else
            {
                textBox.BorderBrush = Brushes.Red;
                textBox.ToolTip = errorMessage;
            }
        }

        private void ShowCalculationError(string? message)
        {
            _dialogService.ShowWarning(
                string.IsNullOrWhiteSpace(message) ? "The calculation could not be completed." : message,
                "Calculation Error");
        }

        #endregion
    }
}
