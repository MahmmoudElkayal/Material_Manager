using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Windows
{
    public partial class OrdersWindow : Window
    {
        #region Fields

        private readonly List<Order> _allOrders;
        private readonly ISessionContext _sessionContext;
        private readonly IAuditWriter _auditWriter;
        private readonly IOrderExportCoordinator _exportCoordinator;
        private readonly IDialogService _dialogService;
        private readonly IFileDialogService _fileDialogService;
        private readonly Action? _onOrdersChanged;

        private bool _isUpdatingFilters;

        #endregion

        #region Constructor

        public OrdersWindow(
            List<Order> orders,
            ISessionContext sessionContext,
            IAuditWriter auditWriter,
            IOrderExportCoordinator exportCoordinator,
            IDialogService dialogService,
            IFileDialogService fileDialogService,
            Action? onOrdersChanged = null)
        {
            _allOrders = orders ?? new List<Order>();
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
            _exportCoordinator = exportCoordinator ?? throw new ArgumentNullException(nameof(exportCoordinator));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));
            _onOrdersChanged = onOrdersChanged;

            InitializeComponent();
            ApplyFilters();
        }

        #endregion

        #region Filtering

        /// <summary>
        /// Applies all active filters (search, category, status, date range) simultaneously.
        /// Updates the DataGrid and summary statistics.
        /// </summary>
        private void ApplyFilters()
        {
            // Re-entrancy guard: programmatic filter changes must not trigger cascades.
            if (_isUpdatingFilters)
            {
                return;
            }

            // Don't run if data or UI isn't ready yet (called during InitializeComponent)
            if (_allOrders == null || OrdersDataGrid == null || SearchBox == null) return;

            try
            {
                IEnumerable<Order> filtered = _allOrders;

                // ── Search filter ──────────────────────────────────────────────
                string search = SearchBox.Text?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(search))
                {
                    filtered = filtered.Where(o =>
                        o.MaterialName != null &&
                        o.MaterialName.Contains(search, StringComparison.OrdinalIgnoreCase));
                }

                // ── Category filter ────────────────────────────────────────────
                string category = (CategoryFilter.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty;
                if (!string.IsNullOrEmpty(category) && category != "All")
                {
                    filtered = filtered.Where(o => o.Category != null && o.Category == category);
                }

                // ── Status filter ──────────────────────────────────────────────
                string status = (StatusFilter.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? string.Empty;
                if (!string.IsNullOrEmpty(status) && status != "All")
                {
                    filtered = filtered.Where(o => o.Status != null && o.Status == status);
                }

                // ── Date range filter ──────────────────────────────────────────
                DateTime? from = FromDatePicker.SelectedDate;
                DateTime? to = ToDatePicker.SelectedDate;

                if (from.HasValue && to.HasValue && from > to)
                {
                    MessageBox.Show(
                        "The 'From' date cannot be after the 'To' date.\nDate filter has been ignored.",
                        "Invalid Date Range",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    // Clear the invalid range without re-triggering ApplyFilters for each change.
                    _isUpdatingFilters = true;
                    try
                    {
                        FromDatePicker.SelectedDate = null;
                        ToDatePicker.SelectedDate = null;
                    }
                    finally
                    {
                        _isUpdatingFilters = false;
                    }

                    from = null;
                    to = null;
                }

                if (from.HasValue)
                {
                    filtered = filtered.Where(o => o.Date.Date >= from.Value.Date);
                }

                if (to.HasValue)
                {
                    filtered = filtered.Where(o => o.Date.Date <= to.Value.Date);
                }

                var result = filtered.ToList();
                OrdersDataGrid.ItemsSource = result;
                UpdateStats(result);
                UpdateActionButtons();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Something went wrong while filtering orders:\n\n{ex.Message}\n\nThe orders list has been reset to show all orders.",
                    "Filter Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                // Recover — show all orders unfiltered so the user isn't stuck with a blank screen
                try
                {
                    OrdersDataGrid.ItemsSource = _allOrders;
                    UpdateStats(_allOrders);
                    UpdateActionButtons();
                }
                catch
                {
                    // If even recovery fails, there's nothing safe we can do — just don't crash
                }
            }
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            TryApplyFilters("Search");
        }

        private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            TryApplyFilters("Filter");
        }

        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            TryApplyFilters("Date filter");
        }

        private void TryApplyFilters(string context)
        {
            try
            {
                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{context} error:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Batch the resets so filters run exactly once at the end.
                _isUpdatingFilters = true;
                try
                {
                    SearchBox.Clear();
                    CategoryFilter.SelectedIndex = 0;
                    StatusFilter.SelectedIndex = 0;
                    FromDatePicker.SelectedDate = null;
                    ToDatePicker.SelectedDate = null;
                }
                finally
                {
                    _isUpdatingFilters = false;
                }

                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not clear filters:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Statistics

        /// <summary>Updates the summary statistics row below the DataGrid.</summary>
        private void UpdateStats(List<Order> displayedOrders)
        {
            StatOrderCount.Text = displayedOrders.Count.ToString();
            StatPending.Text = displayedOrders.Count(o => o.Status == "Pending").ToString();
            StatDelivered.Text = displayedOrders.Count(o => o.Status == "Delivered").ToString();

            try
            {
                decimal total = 0m;
                foreach (var order in displayedOrders)
                {
                    total = checked(total + order.Total);
                }

                StatTotal.Text = total.ToString("N2");
            }
            catch (OverflowException)
            {
                StatTotal.Text = "Too large";
            }
        }

        #endregion

        #region Selection & Button State

        private void OrdersDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateActionButtons();
        }

        /// <summary>
        /// Enables Mark Delivered only if the selected order is Pending.
        /// Delete is enabled only for administrators with a selected order.
        /// </summary>
        private void UpdateActionButtons()
        {
            bool isAdmin = _sessionContext.IsAdmin;

            if (OrdersDataGrid.SelectedItem is Order selected)
            {
                MarkDeliveredBtn.IsEnabled = selected.Status == "Pending";
                DeleteOrderBtn.IsEnabled = isAdmin;
            }
            else
            {
                MarkDeliveredBtn.IsEnabled = false;
                DeleteOrderBtn.IsEnabled = false;
            }

            DeleteOrderBtn.ToolTip = isAdmin
                ? "Delete the selected order"
                : "Administrator privileges are required to delete orders";
        }

        #endregion

        #region Actions

        /// <summary>Changes the selected order's status from Pending to Delivered.</summary>
        private void MarkDelivered_Click(object sender, RoutedEventArgs e)
        {
            if (OrdersDataGrid.SelectedItem is not Order selected) return;

            selected.Status = "Delivered";
            _auditWriter.Log(
                _sessionContext.CurrentUsername,
                "ORDER_DELIVERED",
                selected.MaterialName,
                $"Order #{selected.OrderNumber}");

            _onOrdersChanged?.Invoke();
            ApplyFilters(); // Refresh DataGrid and stats
        }

        /// <summary>Deletes the selected order after confirming with the user (Admin only).</summary>
        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (!_sessionContext.IsAdmin)
            {
                _dialogService.ShowWarning(
                    "Administrator privileges are required to delete orders.",
                    "Access Denied");
                return;
            }

            if (OrdersDataGrid.SelectedItem is not Order selected) return;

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

        /// <summary>
        /// Exports the currently displayed orders to a supported summary format (.txt or .csv).
        /// </summary>
        private void ExportSummary_Click(object sender, RoutedEventArgs e)
        {
            string? filePath = _fileDialogService.ShowSaveFile(
                _exportCoordinator.BuildFilter(),
                ".txt",
                $"orders_summary_{DateTime.Now:yyyyMMdd}",
                "Export Order Summary");

            if (string.IsNullOrEmpty(filePath))
            {
                return;
            }

            var displayed = OrdersDataGrid.ItemsSource as List<Order> ?? _allOrders;
            var result = _exportCoordinator.Export(
                displayed,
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
                $"{displayed.Count} order(s)");

            _dialogService.ShowInfo("Summary exported successfully!", "Export Complete");
        }

        #endregion
    }
}
