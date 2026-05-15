using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using Microsoft.Win32;

namespace ConstructionMaterialManager.Windows
{
    public partial class OrdersWindow : Window
    {
        #region Fields

        private List<Order> _allOrders;

        #endregion

        #region Constructor

        public OrdersWindow(List<Order> orders)
        {
            InitializeComponent();
            _allOrders = orders;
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
            // Don't run if data or UI isn't ready yet (called during InitializeComponent)
            if (_allOrders == null || OrdersDataGrid == null || SearchBox == null) return;

            try
            {
                IEnumerable<Order> filtered = _allOrders;

                // ── Search filter ──────────────────────────────────────────────
                string search = SearchBox.Text?.Trim() ?? "";
                if (!string.IsNullOrEmpty(search))
                    filtered = filtered.Where(o =>
                        o.MaterialName != null &&
                        o.MaterialName.Contains(search, StringComparison.OrdinalIgnoreCase));

                // ── Category filter ────────────────────────────────────────────
                string category = (CategoryFilter.SelectedItem as ComboBoxItem)?.Content?.ToString();
                if (!string.IsNullOrEmpty(category) && category != "All")
                    filtered = filtered.Where(o => o.Category != null && o.Category == category);

                // ── Status filter ──────────────────────────────────────────────
                string status = (StatusFilter.SelectedItem as ComboBoxItem)?.Content?.ToString();
                if (!string.IsNullOrEmpty(status) && status != "All")
                    filtered = filtered.Where(o => o.Status != null && o.Status == status);

                // ── Date range filter ──────────────────────────────────────────
                DateTime? from = FromDatePicker.SelectedDate;
                DateTime? to = ToDatePicker.SelectedDate;

                if (from.HasValue && to.HasValue && from > to)
                {
                    // Tell the user their date range is invalid instead of silently ignoring it
                    MessageBox.Show(
                        "The 'From' date cannot be after the 'To' date.\nDate filter has been ignored.",
                        "Invalid Date Range",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    // Clear the bad date so it doesn't keep showing the warning on every keystroke
                    FromDatePicker.SelectedDate = null;
                    ToDatePicker.SelectedDate = null;
                }
                else
                {
                    if (from.HasValue)
                        filtered = filtered.Where(o => o.Date.Date >= from.Value.Date);
                    if (to.HasValue)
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
            try
            {
                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Search error:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Filter error:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DateFilter_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Date filter error:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SearchBox.Clear();
                CategoryFilter.SelectedIndex = 0;
                StatusFilter.SelectedIndex = 0;
                FromDatePicker.SelectedDate = null;
                ToDatePicker.SelectedDate = null;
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
            StatTotal.Text = displayedOrders.Sum(o => o.Total).ToString("N2");
            StatPending.Text = displayedOrders.Count(o => o.Status == "Pending").ToString();
            StatDelivered.Text = displayedOrders.Count(o => o.Status == "Delivered").ToString();
        }

        #endregion

        #region Selection & Button State

        private void OrdersDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateActionButtons();
        }

        /// <summary>
        /// Enables Mark Delivered only if selected order is Pending.
        /// Enables Delete whenever any order is selected.
        /// </summary>
        private void UpdateActionButtons()
        {
            if (OrdersDataGrid.SelectedItem is Order selected)
            {
                MarkDeliveredBtn.IsEnabled = selected.Status == "Pending";
                DeleteOrderBtn.IsEnabled = true;
            }
            else
            {
                MarkDeliveredBtn.IsEnabled = false;
                DeleteOrderBtn.IsEnabled = false;
            }
        }

        #endregion

        #region Actions

        /// <summary>Changes the selected order's status from Pending to Delivered.</summary>
        private void MarkDelivered_Click(object sender, RoutedEventArgs e)
        {
            if (OrdersDataGrid.SelectedItem is not Order selected) return;

            selected.Status = "Delivered";
            ApplyFilters(); // Refresh DataGrid and stats
        }

        /// <summary>Deletes the selected order after confirming with the user.</summary>
        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (OrdersDataGrid.SelectedItem is not Order selected) return;

            var result = MessageBox.Show(
                $"Are you sure you want to delete order #{selected.OrderNumber} ({selected.MaterialName})?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                _allOrders.Remove(selected);
                ApplyFilters();
            }
        }

        /// <summary>
        /// Exports a plain-text summary of the currently displayed orders to a .txt file.
        /// </summary>
        private void ExportSummary_Click(object sender, RoutedEventArgs e)
        {
            var saveDialog = new SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                DefaultExt = ".txt",
                FileName = $"orders_summary_{DateTime.Now:yyyyMMdd}",
                Title = "Export Order Summary"
            };

            if (saveDialog.ShowDialog() == true)
            {
                var displayed = OrdersDataGrid.ItemsSource as List<Order> ?? _allOrders;
                if (FileHelper.ExportSummaryToTxt(displayed, saveDialog.FileName))
                {
                    MessageBox.Show("Summary exported successfully!", "Export Complete",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        #endregion
    }
}