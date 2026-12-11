using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed record TileSizeOption(string Label, decimal SideLengthM)
    {
        public override string ToString() => Label;
    }

    public sealed class CalculatorViewModel : ObservableObject
    {
        private static readonly string[] s_tabCategories = { "Concrete", "Steel", "Paint", "Tiles" };

        private static readonly IReadOnlyList<string> s_concreteElementTypes =
            new[] { "Foundation", "Column", "Beam", "Slab", "Footing" };

        private static readonly IReadOnlyList<int> s_steelDiameters =
            new[] { 8, 10, 12, 16, 20, 25, 32 };

        private static readonly IReadOnlyList<string> s_paintSurfaceTypes =
            new[] { "Interior Wall", "Exterior Wall", "Ceiling" };

        private static readonly IReadOnlyList<int> s_paintCoatsOptions = new[] { 1, 2, 3 };

        private static readonly IReadOnlyList<TileSizeOption> s_tileSizes = new[]
        {
            new TileSizeOption("20×20", 0.20m),
            new TileSizeOption("30×30", 0.30m),
            new TileSizeOption("40×40", 0.40m),
            new TileSizeOption("60×60", 0.60m),
            new TileSizeOption("80×80", 0.80m)
        };

        private readonly IList<Material> _materials;
        private readonly IList<Order> _orders;
        private readonly ISessionContext _sessionContext;
        private readonly IAuditWriter _auditWriter;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private readonly IDialogService _dialogService;
        private readonly Action? _onOrderCreated;
        private readonly TimeProvider _timeProvider;

        private int _selectedTabIndex;

        // Concrete
        private string _selectedConcreteElementType = s_concreteElementTypes[0];
        private string _concreteLengthText = string.Empty;
        private string _concreteWidthText = string.Empty;
        private string _concreteDepthText = string.Empty;
        private string _concreteCountText = string.Empty;
        private bool _isConcreteLengthInvalid;
        private bool _isConcreteWidthInvalid;
        private bool _isConcreteDepthInvalid;
        private bool _isConcreteCountInvalid;
        private string _concreteResultText = "Enter values and click Calculate";

        // Steel
        private int _selectedSteelDiameter = 12;
        private string _steelLengthText = "12";
        private string _steelCountText = string.Empty;
        private bool _isSteelLengthInvalid;
        private bool _isSteelCountInvalid;
        private string _steelResultText = "Enter values and click Calculate";

        // Paint
        private string _selectedPaintSurfaceType = s_paintSurfaceTypes[0];
        private int _selectedPaintCoats = 2;
        private string _paintCoverageText = "12";
        private bool _isPaintDirectAreaMode = true;
        private string _paintAreaText = string.Empty;
        private string _paintLengthText = string.Empty;
        private string _paintHeightText = string.Empty;
        private bool _isPaintCoverageInvalid;
        private bool _isPaintAreaInvalid;
        private bool _isPaintLengthInvalid;
        private bool _isPaintHeightInvalid;
        private string _paintResultText = "Enter values and click Calculate";

        // Tiles
        private string _tilesLengthText = string.Empty;
        private string _tilesWidthText = string.Empty;
        private TileSizeOption _selectedTileSize = s_tileSizes[2]; // 40×40
        private string _tilesWasteText = "10";
        private bool _isTilesLengthInvalid;
        private bool _isTilesWidthInvalid;
        private bool _isTilesWasteInvalid;
        private string _tilesResultText = "Enter values and click Calculate";

        // Order section
        private Material? _selectedMaterial;
        private decimal _currentQuantity;
        private decimal _calculatedPrimaryQuantity;
        private string _calculatedPrimaryUnit = string.Empty;
        private int? _calculatedTileCount;
        private bool _isUnitMismatch;
        private bool _orderQuantityEditedByUser;
        private bool _suppressQuantityChange;
        private string _lastCalculationNotes = string.Empty;

        private string _orderQuantityText = string.Empty;
        private bool _isOrderQuantityReadOnly = true;
        private string? _orderQuantityToolTip;
        private string _orderPriceText = string.Empty;
        private string _orderTotalText = string.Empty;
        private bool _hasOrderNotice;
        private string _orderNoticeText = string.Empty;
        private bool _isOrderNoticeWarning;

        public CalculatorViewModel(
            IList<Material> materials,
            IList<Order> orders,
            ISessionContext sessionContext,
            IAuditWriter auditWriter,
            ICalculationService calculationService,
            IDataValidationService validationService,
            IDialogService dialogService,
            Action? onOrderCreated = null,
            TimeProvider? timeProvider = null)
        {
            _materials = materials ?? throw new ArgumentNullException(nameof(materials));
            _orders = orders ?? throw new ArgumentNullException(nameof(orders));
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _calculationService = calculationService ?? throw new ArgumentNullException(nameof(calculationService));
            _validationService = validationService ?? throw new ArgumentNullException(nameof(validationService));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _onOrderCreated = onOrderCreated;
            _timeProvider = timeProvider ?? TimeProvider.System;

            CategoryMaterials = new ObservableCollection<Material>();

            CalculateConcreteCommand = new RelayCommand(CalculateConcrete, CanCalculateConcrete);
            CalculateSteelCommand = new RelayCommand(CalculateSteel, CanCalculateSteel);
            CalculatePaintCommand = new RelayCommand(CalculatePaint, CanCalculatePaint);
            CalculateTilesCommand = new RelayCommand(CalculateTiles, CanCalculateTiles);
            CreateOrderCommand = new RelayCommand(CreateOrder, CanCreateOrder);

            FilterMaterialsForTab();
        }

        public IReadOnlyList<string> ConcreteElementTypes => s_concreteElementTypes;
        public IReadOnlyList<int> SteelDiameters => s_steelDiameters;
        public IReadOnlyList<string> PaintSurfaceTypes => s_paintSurfaceTypes;
        public IReadOnlyList<int> PaintCoatsOptions => s_paintCoatsOptions;
        public IReadOnlyList<TileSizeOption> TileSizes => s_tileSizes;
        public ObservableCollection<Material> CategoryMaterials { get; }

        public RelayCommand CalculateConcreteCommand { get; }
        public RelayCommand CalculateSteelCommand { get; }
        public RelayCommand CalculatePaintCommand { get; }
        public RelayCommand CalculateTilesCommand { get; }
        public RelayCommand CreateOrderCommand { get; }

        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set
            {
                if (value < 0 || value >= s_tabCategories.Length)
                    return;

                if (SetProperty(ref _selectedTabIndex, value))
                {
                    FilterMaterialsForTab();
                }
            }
        }

        public string CurrentCategory => s_tabCategories[_selectedTabIndex];

        // ------------------------------------------------------------------ Concrete

        public string SelectedConcreteElementType
        {
            get => _selectedConcreteElementType;
            set => SetProperty(ref _selectedConcreteElementType, value);
        }

        public string ConcreteLengthText
        {
            get => _concreteLengthText;
            set
            {
                if (SetProperty(ref _concreteLengthText, value))
                    ValidateConcreteInputs();
            }
        }

        public string ConcreteWidthText
        {
            get => _concreteWidthText;
            set
            {
                if (SetProperty(ref _concreteWidthText, value))
                    ValidateConcreteInputs();
            }
        }

        public string ConcreteDepthText
        {
            get => _concreteDepthText;
            set
            {
                if (SetProperty(ref _concreteDepthText, value))
                    ValidateConcreteInputs();
            }
        }

        public string ConcreteCountText
        {
            get => _concreteCountText;
            set
            {
                if (SetProperty(ref _concreteCountText, value))
                    ValidateConcreteInputs();
            }
        }

        public bool IsConcreteLengthInvalid
        {
            get => _isConcreteLengthInvalid;
            private set => SetProperty(ref _isConcreteLengthInvalid, value);
        }

        public bool IsConcreteWidthInvalid
        {
            get => _isConcreteWidthInvalid;
            private set => SetProperty(ref _isConcreteWidthInvalid, value);
        }

        public bool IsConcreteDepthInvalid
        {
            get => _isConcreteDepthInvalid;
            private set => SetProperty(ref _isConcreteDepthInvalid, value);
        }

        public bool IsConcreteCountInvalid
        {
            get => _isConcreteCountInvalid;
            private set => SetProperty(ref _isConcreteCountInvalid, value);
        }

        public string ConcreteResultText
        {
            get => _concreteResultText;
            private set => SetProperty(ref _concreteResultText, value);
        }

        // --------------------------------------------------------------------- Steel

        public int SelectedSteelDiameter
        {
            get => _selectedSteelDiameter;
            set
            {
                if (SetProperty(ref _selectedSteelDiameter, value))
                    CalculateSteelCommand.RaiseCanExecuteChanged();
            }
        }

        public string SteelLengthText
        {
            get => _steelLengthText;
            set
            {
                if (SetProperty(ref _steelLengthText, value))
                    ValidateSteelInputs();
            }
        }

        public string SteelCountText
        {
            get => _steelCountText;
            set
            {
                if (SetProperty(ref _steelCountText, value))
                    ValidateSteelInputs();
            }
        }

        public bool IsSteelLengthInvalid
        {
            get => _isSteelLengthInvalid;
            private set => SetProperty(ref _isSteelLengthInvalid, value);
        }

        public bool IsSteelCountInvalid
        {
            get => _isSteelCountInvalid;
            private set => SetProperty(ref _isSteelCountInvalid, value);
        }

        public string SteelResultText
        {
            get => _steelResultText;
            private set => SetProperty(ref _steelResultText, value);
        }

        // --------------------------------------------------------------------- Paint

        public string SelectedPaintSurfaceType
        {
            get => _selectedPaintSurfaceType;
            set => SetProperty(ref _selectedPaintSurfaceType, value);
        }

        public int SelectedPaintCoats
        {
            get => _selectedPaintCoats;
            set
            {
                if (SetProperty(ref _selectedPaintCoats, value))
                    CalculatePaintCommand.RaiseCanExecuteChanged();
            }
        }

        public string PaintCoverageText
        {
            get => _paintCoverageText;
            set
            {
                if (SetProperty(ref _paintCoverageText, value))
                    ValidatePaintInputs();
            }
        }

        public bool IsPaintDirectAreaMode
        {
            get => _isPaintDirectAreaMode;
            set
            {
                if (SetProperty(ref _isPaintDirectAreaMode, value))
                {
                    OnPropertyChanged(nameof(IsPaintLxHMode));
                    ValidatePaintInputs();
                }
            }
        }

        public bool IsPaintLxHMode
        {
            get => !_isPaintDirectAreaMode;
            set => IsPaintDirectAreaMode = !value;
        }

        public string PaintAreaText
        {
            get => _paintAreaText;
            set
            {
                if (SetProperty(ref _paintAreaText, value))
                    ValidatePaintInputs();
            }
        }

        public string PaintLengthText
        {
            get => _paintLengthText;
            set
            {
                if (SetProperty(ref _paintLengthText, value))
                    ValidatePaintInputs();
            }
        }

        public string PaintHeightText
        {
            get => _paintHeightText;
            set
            {
                if (SetProperty(ref _paintHeightText, value))
                    ValidatePaintInputs();
            }
        }

        public bool IsPaintCoverageInvalid
        {
            get => _isPaintCoverageInvalid;
            private set => SetProperty(ref _isPaintCoverageInvalid, value);
        }

        public bool IsPaintAreaInvalid
        {
            get => _isPaintAreaInvalid;
            private set => SetProperty(ref _isPaintAreaInvalid, value);
        }

        public bool IsPaintLengthInvalid
        {
            get => _isPaintLengthInvalid;
            private set => SetProperty(ref _isPaintLengthInvalid, value);
        }

        public bool IsPaintHeightInvalid
        {
            get => _isPaintHeightInvalid;
            private set => SetProperty(ref _isPaintHeightInvalid, value);
        }

        public string PaintResultText
        {
            get => _paintResultText;
            private set => SetProperty(ref _paintResultText, value);
        }

        // --------------------------------------------------------------------- Tiles

        public string TilesLengthText
        {
            get => _tilesLengthText;
            set
            {
                if (SetProperty(ref _tilesLengthText, value))
                    ValidateTilesInputs();
            }
        }

        public string TilesWidthText
        {
            get => _tilesWidthText;
            set
            {
                if (SetProperty(ref _tilesWidthText, value))
                    ValidateTilesInputs();
            }
        }

        public TileSizeOption SelectedTileSize
        {
            get => _selectedTileSize;
            set
            {
                if (SetProperty(ref _selectedTileSize, value))
                    CalculateTilesCommand.RaiseCanExecuteChanged();
            }
        }

        public string TilesWasteText
        {
            get => _tilesWasteText;
            set
            {
                if (SetProperty(ref _tilesWasteText, value))
                    ValidateTilesInputs();
            }
        }

        public bool IsTilesLengthInvalid
        {
            get => _isTilesLengthInvalid;
            private set => SetProperty(ref _isTilesLengthInvalid, value);
        }

        public bool IsTilesWidthInvalid
        {
            get => _isTilesWidthInvalid;
            private set => SetProperty(ref _isTilesWidthInvalid, value);
        }

        public bool IsTilesWasteInvalid
        {
            get => _isTilesWasteInvalid;
            private set => SetProperty(ref _isTilesWasteInvalid, value);
        }

        public string TilesResultText
        {
            get => _tilesResultText;
            private set => SetProperty(ref _tilesResultText, value);
        }

        // ------------------------------------------------------------- Order Section

        public Material? SelectedMaterial
        {
            get => _selectedMaterial;
            set
            {
                if (SetProperty(ref _selectedMaterial, value))
                    OnSelectedMaterialChanged();
            }
        }

        public string OrderQuantityText
        {
            get => _orderQuantityText;
            set
            {
                if (!SetProperty(ref _orderQuantityText, value))
                    return;

                if (_suppressQuantityChange || !_isUnitMismatch)
                    return;

                _orderQuantityEditedByUser = true;

                if (_calculationService.TryParsePositiveDecimal(
                        value, out decimal qty, DataValidationService.MaxQuantity))
                {
                    _currentQuantity = qty;
                }
                else
                {
                    _currentQuantity = 0m;
                }

                UpdateOrderTotal();
            }
        }

        public bool IsOrderQuantityReadOnly
        {
            get => _isOrderQuantityReadOnly;
            private set => SetProperty(ref _isOrderQuantityReadOnly, value);
        }

        public string? OrderQuantityToolTip
        {
            get => _orderQuantityToolTip;
            private set => SetProperty(ref _orderQuantityToolTip, value);
        }

        public string OrderPriceText
        {
            get => _orderPriceText;
            private set => SetProperty(ref _orderPriceText, value);
        }

        public string OrderTotalText
        {
            get => _orderTotalText;
            private set => SetProperty(ref _orderTotalText, value);
        }

        public bool HasOrderNotice
        {
            get => _hasOrderNotice;
            private set => SetProperty(ref _hasOrderNotice, value);
        }

        public string OrderNoticeText
        {
            get => _orderNoticeText;
            private set => SetProperty(ref _orderNoticeText, value);
        }

        public bool IsOrderNoticeWarning
        {
            get => _isOrderNoticeWarning;
            private set => SetProperty(ref _isOrderNoticeWarning, value);
        }

        // ------------------------------------------------------------------ Logic

        private void FilterMaterialsForTab()
        {
            string category = CurrentCategory;
            CategoryMaterials.Clear();
            foreach (Material material in _materials.Where(m => m.Category == category))
            {
                CategoryMaterials.Add(material);
            }

            ResetOrderSection();
        }

        private void OnSelectedMaterialChanged()
        {
            if (SelectedMaterial is Material material)
            {
                OrderPriceText = material.UnitPrice.ToString("N2");

                if (_calculatedPrimaryQuantity > 0m && !string.IsNullOrEmpty(_calculatedPrimaryUnit))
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
                OrderPriceText = string.Empty;
                UpdateOrderTotal();
            }
        }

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
            _orderQuantityEditedByUser = false;

            SetOrderQuantityText(resolution.Quantity);

            if (resolution.IsUnitMismatch)
            {
                IsOrderQuantityReadOnly = false;
                OrderQuantityToolTip =
                    "Unit mismatch — adjust the quantity to match the material's pricing unit.";
                ShowOrderNotice(
                    resolution.Notice ??
                    "The calculated unit does not match the material's pricing unit. Verify the quantity.",
                    warning: true);
            }
            else
            {
                IsOrderQuantityReadOnly = true;
                OrderQuantityToolTip = null;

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

            if (SelectedMaterial is Material material)
            {
                ResolveAndApplyOrderQuantity(material);
                return;
            }

            _currentQuantity = primaryQuantity;
            _isUnitMismatch = false;
            _orderQuantityEditedByUser = false;

            SetOrderQuantityText(primaryQuantity);
            IsOrderQuantityReadOnly = true;
            OrderQuantityToolTip = null;
            HideOrderNotice();
            UpdateOrderTotal();
        }

        private void SetOrderQuantityText(decimal quantity)
        {
            _suppressQuantityChange = true;
            OrderQuantityText = quantity.ToString("0.####");
            _suppressQuantityChange = false;
        }

        private bool CanCreateOrder()
        {
            return SelectedMaterial is Material material
                && _currentQuantity > 0m
                && _calculationService.CalculateOrderTotal(_currentQuantity, material.UnitPrice).Success;
        }

        private void UpdateOrderTotal()
        {
            if (SelectedMaterial is Material material && _currentQuantity > 0m)
            {
                var totalResult = _calculationService.CalculateOrderTotal(_currentQuantity, material.UnitPrice);
                if (totalResult.Success && totalResult.Data > 0m)
                {
                    OrderTotalText = totalResult.Data.ToString("N2");
                    CreateOrderCommand.RaiseCanExecuteChanged();
                    return;
                }
            }

            OrderTotalText = string.Empty;
            CreateOrderCommand.RaiseCanExecuteChanged();
        }

        private void CreateOrder()
        {
            if (SelectedMaterial is not Material material)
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
                Date = _timeProvider.GetLocalNow().DateTime,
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
            OrderQuantityText = string.Empty;
            _suppressQuantityChange = false;

            OrderPriceText = string.Empty;
            OrderTotalText = string.Empty;
            IsOrderQuantityReadOnly = true;
            OrderQuantityToolTip = null;
            HideOrderNotice();
            SelectedMaterial = null;
            CreateOrderCommand.RaiseCanExecuteChanged();
        }

        private void ShowOrderNotice(string message, bool warning)
        {
            OrderNoticeText = message;
            IsOrderNoticeWarning = warning;
            HasOrderNotice = true;
        }

        private void HideOrderNotice()
        {
            OrderNoticeText = string.Empty;
            IsOrderNoticeWarning = false;
            HasOrderNotice = false;
        }

        // ------------------------------------------------------------- Tab Validators & Calc

        private void ValidateConcreteInputs()
        {
            IsConcreteLengthInvalid = !string.IsNullOrEmpty(ConcreteLengthText)
                && !_calculationService.TryParsePositiveDecimal(ConcreteLengthText, out _);
            IsConcreteWidthInvalid = !string.IsNullOrEmpty(ConcreteWidthText)
                && !_calculationService.TryParsePositiveDecimal(ConcreteWidthText, out _);
            IsConcreteDepthInvalid = !string.IsNullOrEmpty(ConcreteDepthText)
                && !_calculationService.TryParsePositiveDecimal(ConcreteDepthText, out _);
            IsConcreteCountInvalid = !string.IsNullOrEmpty(ConcreteCountText)
                && !_calculationService.TryParsePositiveInt(ConcreteCountText, out _);

            CalculateConcreteCommand.RaiseCanExecuteChanged();
        }

        private bool CanCalculateConcrete()
        {
            return _calculationService.TryParsePositiveDecimal(ConcreteLengthText, out _)
                && _calculationService.TryParsePositiveDecimal(ConcreteWidthText, out _)
                && _calculationService.TryParsePositiveDecimal(ConcreteDepthText, out _)
                && _calculationService.TryParsePositiveInt(ConcreteCountText, out _);
        }

        private void CalculateConcrete()
        {
            if (!_calculationService.TryParsePositiveDecimal(ConcreteLengthText, out decimal length) ||
                !_calculationService.TryParsePositiveDecimal(ConcreteWidthText, out decimal width) ||
                !_calculationService.TryParsePositiveDecimal(ConcreteDepthText, out decimal depth) ||
                !_calculationService.TryParsePositiveInt(ConcreteCountText, out int count))
            {
                return;
            }

            var result = _calculationService.CalculateConcrete(length, width, depth, count);
            if (!result.Success || result.Data is null)
            {
                _dialogService.ShowWarning(result.ErrorMessage, "Calculation Error");
                return;
            }

            var data = result.Data;
            ConcreteResultText =
                $"Net Volume : {data.NetVolumeM3:F3} m³\n" +
                $"With {data.WastePercent:0}% waste : {data.OrderVolumeM3:F3} m³  ← Order Quantity";

            string element = string.IsNullOrWhiteSpace(SelectedConcreteElementType)
                ? "Concrete"
                : SelectedConcreteElementType;

            ApplyCalculationToOrder(data.OrderVolumeM3, "m³", null, element);
        }

        private void ValidateSteelInputs()
        {
            IsSteelLengthInvalid = !string.IsNullOrEmpty(SteelLengthText)
                && !_calculationService.TryParsePositiveDecimal(SteelLengthText, out _);
            IsSteelCountInvalid = !string.IsNullOrEmpty(SteelCountText)
                && !_calculationService.TryParsePositiveInt(SteelCountText, out _);

            CalculateSteelCommand.RaiseCanExecuteChanged();
        }

        private bool CanCalculateSteel()
        {
            return SelectedSteelDiameter > 0
                && _calculationService.TryParsePositiveDecimal(SteelLengthText, out _)
                && _calculationService.TryParsePositiveInt(SteelCountText, out _);
        }

        private void CalculateSteel()
        {
            if (SelectedSteelDiameter <= 0 ||
                !_calculationService.TryParsePositiveDecimal(SteelLengthText, out decimal barLength) ||
                !_calculationService.TryParsePositiveInt(SteelCountText, out int barCount))
            {
                return;
            }

            var result = _calculationService.CalculateSteel(SelectedSteelDiameter, barLength, barCount);
            if (!result.Success || result.Data is null)
            {
                _dialogService.ShowWarning(result.ErrorMessage, "Calculation Error");
                return;
            }

            var data = result.Data;
            SteelResultText =
                $"Weight per bar : {data.WeightPerBarKg:F3} kg\n" +
                $"Total weight   : {data.TotalKg:F2} kg  =  {data.TotalTons:F4} Tons\n" +
                $"With {data.WastePercent:0}% waste  : {data.OrderTons:F4} Tons  ← Order Quantity";

            ApplyCalculationToOrder(data.OrderTons, "Ton", null, $"Bar Ø{SelectedSteelDiameter}mm");
        }

        private void ValidatePaintInputs()
        {
            IsPaintCoverageInvalid = !string.IsNullOrEmpty(PaintCoverageText)
                && !_calculationService.TryParsePositiveDecimal(PaintCoverageText, out _);
            IsPaintAreaInvalid = !string.IsNullOrEmpty(PaintAreaText)
                && !_calculationService.TryParsePositiveDecimal(PaintAreaText, out _);
            IsPaintLengthInvalid = !string.IsNullOrEmpty(PaintLengthText)
                && !_calculationService.TryParsePositiveDecimal(PaintLengthText, out _);
            IsPaintHeightInvalid = !string.IsNullOrEmpty(PaintHeightText)
                && !_calculationService.TryParsePositiveDecimal(PaintHeightText, out _);

            CalculatePaintCommand.RaiseCanExecuteChanged();
        }

        private bool CanCalculatePaint()
        {
            bool coverageOk = _calculationService.TryParsePositiveDecimal(PaintCoverageText, out _);
            bool coatsOk = SelectedPaintCoats > 0;
            bool dimsOk = IsPaintDirectAreaMode
                ? _calculationService.TryParsePositiveDecimal(PaintAreaText, out _)
                : _calculationService.TryParsePositiveDecimal(PaintLengthText, out _)
                    && _calculationService.TryParsePositiveDecimal(PaintHeightText, out _);

            return coverageOk && coatsOk && dimsOk;
        }

        private void CalculatePaint()
        {
            if (!_calculationService.TryParsePositiveDecimal(PaintCoverageText, out decimal coverage) ||
                SelectedPaintCoats <= 0)
            {
                return;
            }

            OperationResult<CalculationService.PaintResult> result;
            string surface = string.IsNullOrWhiteSpace(SelectedPaintSurfaceType)
                ? "Paint"
                : SelectedPaintSurfaceType;

            if (IsPaintDirectAreaMode)
            {
                if (!_calculationService.TryParsePositiveDecimal(PaintAreaText, out decimal area))
                    return;

                result = _calculationService.CalculatePaint(area, SelectedPaintCoats, coverage);
            }
            else
            {
                if (!_calculationService.TryParsePositiveDecimal(PaintLengthText, out decimal length) ||
                    !_calculationService.TryParsePositiveDecimal(PaintHeightText, out decimal height))
                {
                    return;
                }

                result = _calculationService.CalculatePaintFromDimensions(
                    length, height, SelectedPaintCoats, coverage);
            }

            if (!result.Success || result.Data is null)
            {
                _dialogService.ShowWarning(result.ErrorMessage, "Calculation Error");
                return;
            }

            var data = result.Data;
            PaintResultText =
                $"Surface Area   : {data.SurfaceAreaM2:F2} m²\n" +
                $"Coats          : {data.Coats}\n" +
                $"Coverage Rate  : {data.CoverageRate} m²/liter\n" +
                $"Paint Needed   : {data.LitersNeeded:F2} Liters  ← Order Quantity";

            ApplyCalculationToOrder(data.LitersNeeded, "Liter", null, surface);
        }

        private void ValidateTilesInputs()
        {
            IsTilesLengthInvalid = !string.IsNullOrEmpty(TilesLengthText)
                && !_calculationService.TryParsePositiveDecimal(TilesLengthText, out _);
            IsTilesWidthInvalid = !string.IsNullOrEmpty(TilesWidthText)
                && !_calculationService.TryParsePositiveDecimal(TilesWidthText, out _);
            IsTilesWasteInvalid = !string.IsNullOrEmpty(TilesWasteText)
                && !(_calculationService.TryParsePositiveDecimal(TilesWasteText, out decimal w, 20m) && w >= 5m);

            CalculateTilesCommand.RaiseCanExecuteChanged();
        }

        private bool CanCalculateTiles()
        {
            bool lengthOk = _calculationService.TryParsePositiveDecimal(TilesLengthText, out _);
            bool widthOk = _calculationService.TryParsePositiveDecimal(TilesWidthText, out _);
            bool wasteOk = _calculationService.TryParsePositiveDecimal(TilesWasteText, out decimal waste, 20m)
                && waste >= 5m;

            return lengthOk && widthOk && SelectedTileSize is not null && wasteOk;
        }

        private void CalculateTiles()
        {
            if (!_calculationService.TryParsePositiveDecimal(TilesLengthText, out decimal roomLength) ||
                !_calculationService.TryParsePositiveDecimal(TilesWidthText, out decimal roomWidth) ||
                SelectedTileSize is null)
            {
                return;
            }

            if (!_calculationService.TryParsePositiveDecimal(TilesWasteText, out decimal waste, 20m) || waste < 5m)
            {
                _dialogService.ShowWarning("Waste must be between 5% and 20%.", "Invalid Waste");
                return;
            }

            var result = _calculationService.CalculateTiles(
                roomLength, roomWidth, SelectedTileSize.SideLengthM, waste);

            if (!result.Success || result.Data is null)
            {
                _dialogService.ShowWarning(result.ErrorMessage, "Calculation Error");
                return;
            }

            var data = result.Data;
            TilesResultText =
                $"Room Area      : {data.RoomAreaM2:F2} m²\n" +
                $"Tile Area      : {data.TileAreaM2:F4} m² ({SelectedTileSize.Label})\n" +
                $"With {data.WastePercent:0}% waste : {data.TileCount} tiles  ← Order Quantity\n" +
                $"Order area     : {data.OrderAreaM2:F2} m²";

            ApplyCalculationToOrder(
                data.OrderAreaM2,
                "m²",
                data.TileCount,
                $"Tiles {SelectedTileSize.Label}");
        }
    }
}
