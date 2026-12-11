using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class OrdersViewModel : ObservableObject
    {
        private static readonly IReadOnlyList<string> s_categoryOptions =
            new[] { "All", "Concrete", "Steel", "Paint", "Tiles", "General" };

        private static readonly IReadOnlyList<string> s_statusOptions =
            new[] { "All", "Pending", "Delivered" };

        private readonly IList<Order> _allOrders;
        private readonly ISessionContext _sessionContext;
        private readonly IAuditWriter _auditWriter;
        private readonly IOrderExportCoordinator _exportCoordinator;
        private readonly IDialogService _dialogService;
        private readonly IFileDialogService _fileDialogService;
        private readonly Action? _onOrdersChanged;
        private readonly TimeProvider _timeProvider;

        private bool _isUpdatingFilters;
        private string _searchText = string.Empty;
        private string _selectedCategory = "All";
        private string _selectedStatus = "All";
        private DateTime? _fromDate;
        private DateTime? _toDate;
        private Order? _selectedOrder;
        private int _orderCount;
        private int _pendingCount;
        private int _deliveredCount;
        private string _totalDisplay = "0.00";

        public OrdersViewModel(
            IList<Order> orders,
            ISessionContext sessionContext,
            IAuditWriter auditWriter,
            IOrderExportCoordinator exportCoordinator,
            IDialogService dialogService,
            IFileDialogService fileDialogService,
            Action? onOrdersChanged = null,
            TimeProvider? timeProvider = null)
        {
            _allOrders = orders ?? throw new ArgumentNullException(nameof(orders));
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _exportCoordinator = exportCoordinator ?? throw new ArgumentNullException(nameof(exportCoordinator));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));
            _onOrdersChanged = onOrdersChanged;
            _timeProvider = timeProvider ?? TimeProvider.System;

            DisplayedOrders = new ObservableCollection<Order>();

            ClearFiltersCommand = new RelayCommand(ClearFilters);
            MarkDeliveredCommand = new RelayCommand(MarkDelivered, CanMarkDelivered);
            DeleteOrderCommand = new RelayCommand(DeleteSelectedOrder, CanDeleteSelectedOrder);
            ExportSummaryCommand = new RelayCommand(ExportSummary);

            ApplyFilters();
        }

        public IReadOnlyList<string> CategoryOptions => s_categoryOptions;
        public IReadOnlyList<string> StatusOptions => s_statusOptions;
        public ObservableCollection<Order> DisplayedOrders { get; }

        public RelayCommand ClearFiltersCommand { get; }
        public RelayCommand MarkDeliveredCommand { get; }
        public RelayCommand DeleteOrderCommand { get; }
        public RelayCommand ExportSummaryCommand { get; }

        public bool IsAdminUser => _sessionContext.IsAdmin;

        public string DeleteToolTip => IsAdminUser
            ? "Delete the selected order"
            : "Administrator privileges are required to delete orders";

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                    ApplyFilters();
            }
        }

        public string SelectedCategory
        {
            get => _selectedCategory;
            set
            {
                if (SetProperty(ref _selectedCategory, value))
                    ApplyFilters();
            }
        }

        public string SelectedStatus
        {
            get => _selectedStatus;
            set
            {
                if (SetProperty(ref _selectedStatus, value))
                    ApplyFilters();
            }
        }

        public DateTime? FromDate
        {
            get => _fromDate;
            set
            {
                if (SetProperty(ref _fromDate, value))
                    ApplyFilters();
            }
        }

        public DateTime? ToDate
        {
            get => _toDate;
            set
            {
                if (SetProperty(ref _toDate, value))
                    ApplyFilters();
            }
        }

        public Order? SelectedOrder
        {
            get => _selectedOrder;
            set
            {
                if (SetProperty(ref _selectedOrder, value))
                {
                    MarkDeliveredCommand.RaiseCanExecuteChanged();
                    DeleteOrderCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public int OrderCount
        {
            get => _orderCount;
            private set => SetProperty(ref _orderCount, value);
        }

        public int PendingCount
        {
            get => _pendingCount;
            private set => SetProperty(ref _pendingCount, value);
        }

        public int DeliveredCount
        {
            get => _deliveredCount;
            private set => SetProperty(ref _deliveredCount, value);
        }

        public string TotalDisplay
        {
            get => _totalDisplay;
            private set => SetProperty(ref _totalDisplay, value);
        }

        public void ApplyFilters()
        {
            if (_isUpdatingFilters)
                return;

            try
            {
                IEnumerable<Order> filtered = _allOrders;

                string search = SearchText?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(search))
                {
                    filtered = filtered.Where(o =>
                        o.MaterialName != null &&
                        o.MaterialName.Contains(search, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrEmpty(SelectedCategory) && SelectedCategory != "All")
                {
                    filtered = filtered.Where(o => o.Category == SelectedCategory);
                }

                if (!string.IsNullOrEmpty(SelectedStatus) && SelectedStatus != "All")
                {
                    filtered = filtered.Where(o => o.Status == SelectedStatus);
                }

                DateTime? from = FromDate;
                DateTime? to = ToDate;

                if (from.HasValue && to.HasValue && from > to)
                {
                    _dialogService.ShowWarning(
                        "The 'From' date cannot be after the 'To' date.\nDate filter has been ignored.",
                        "Invalid Date Range");

                    _isUpdatingFilters = true;
                    try
                    {
                        FromDate = null;
                        ToDate = null;
                    }
                    finally
                    {
                        _isUpdatingFilters = false;
                    }

                    from = null;
                    to = null;
                }

                if (from.HasValue)
                    filtered = filtered.Where(o => o.Date.Date >= from.Value.Date);

                if (to.HasValue)
                    filtered = filtered.Where(o => o.Date.Date <= to.Value.Date);

                List<Order> result = filtered.ToList();
                SetDisplayedOrders(result);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(
                    $"Something went wrong while filtering orders:\n\n{ex.Message}\n\nThe orders list has been reset to show all orders.",
                    "Filter Error");
                SetDisplayedOrders(_allOrders.ToList());
            }
        }

        private void ClearFilters()
        {
            _isUpdatingFilters = true;
            try
            {
                SearchText = string.Empty;
                SelectedCategory = "All";
                SelectedStatus = "All";
                FromDate = null;
                ToDate = null;
            }
            finally
            {
                _isUpdatingFilters = false;
            }

            ApplyFilters();
        }

        private bool CanMarkDelivered() =>
            SelectedOrder is not null && string.Equals(SelectedOrder.Status, "Pending", StringComparison.Ordinal);

        private void MarkDelivered()
        {
            if (SelectedOrder is not Order selected)
                return;

            selected.Status = "Delivered";
            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "ORDER_DELIVERED",
                selected.MaterialName,
                $"Order #{selected.OrderNumber}");

            _onOrdersChanged?.Invoke();
            ApplyFilters();
        }

        private bool CanDeleteSelectedOrder() =>
            IsAdminUser && SelectedOrder is not null;

        private void DeleteSelectedOrder()
        {
            if (!IsAdminUser)
            {
                _dialogService.ShowWarning(
                    "Administrator privileges are required to delete orders.",
                    "Access Denied");
                return;
            }

            if (SelectedOrder is not Order selected)
                return;

            if (_dialogService.Confirm(
                    $"Are you sure you want to delete order #{selected.OrderNumber} ({selected.MaterialName})?",
                    "Confirm Delete",
                    isWarning: true))
            {
                _allOrders.Remove(selected);
                _auditWriter.Log(
                    _sessionContext.CurrentUsername,
                    "ORDER_DELETED",
                    selected.MaterialName,
                    $"Order #{selected.OrderNumber}");

                _onOrdersChanged?.Invoke();
                ApplyFilters();
            }
        }

        private void ExportSummary()
        {
            DateTime localNow = _timeProvider.GetLocalNow().DateTime;
            string? filePath = _fileDialogService.ShowSaveFile(
                _exportCoordinator.BuildFilter(),
                ".txt",
                $"orders_summary_{localNow:yyyyMMdd}",
                "Export Order Summary");

            if (string.IsNullOrEmpty(filePath))
                return;

            List<Order> snapshot = DisplayedOrders.ToList();
            var result = _exportCoordinator.Export(
                snapshot,
                filePath,
                _sessionContext.CurrentUsername);

            if (!result.Success)
            {
                _dialogService.ShowError(result.ErrorMessage, "Export Failed");
                return;
            }

            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "ORDERS_EXPORTED",
                System.IO.Path.GetFileName(filePath),
                $"{snapshot.Count} order(s)");

            _dialogService.ShowInfo("Summary exported successfully!", "Export Complete");
        }

        private void SetDisplayedOrders(IReadOnlyList<Order> orders)
        {
            DisplayedOrders.Clear();
            foreach (Order order in orders)
            {
                DisplayedOrders.Add(order);
            }

            OrderCount = orders.Count;
            PendingCount = orders.Count(o => o.Status == "Pending");
            DeliveredCount = orders.Count(o => o.Status == "Delivered");

            try
            {
                decimal total = 0m;
                foreach (Order order in orders)
                {
                    total = checked(total + order.Total);
                }

                TotalDisplay = total.ToString("N2");
            }
            catch (OverflowException)
            {
                TotalDisplay = "Too large";
            }

            if (SelectedOrder is not null && !orders.Contains(SelectedOrder))
            {
                SelectedOrder = null;
            }
            else
            {
                MarkDeliveredCommand.RaiseCanExecuteChanged();
                DeleteOrderCommand.RaiseCanExecuteChanged();
            }
        }
    }
}
