using System;
using System.IO;
using System.Text.Json;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Helpers
{
    /// <summary>
    /// Handles all file I/O operations for saving and loading AppData as JSON.
    /// </summary>
    public static class FileHelper
    {
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        /// <summary>
        /// Serializes AppData to a JSON file at the given path.
        /// Returns true on success, false on failure.
        /// </summary>
        public static bool SaveToJson(AppData data, string filePath)
        {
            try
            {
                string json = JsonSerializer.Serialize(data, _jsonOptions);
                File.WriteAllText(filePath, json);
                return true;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"Error saving file:\n{ex.Message}",
                    "Save Error",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
                return false;
            }
        }

        /// <summary>
        /// Deserializes AppData from a JSON file at the given path.
        /// Returns null on failure.
        /// </summary>
        public static AppData LoadFromJson(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                    return null;

                string json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<AppData>(json, _jsonOptions);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"Error loading file:\n{ex.Message}",
                    "Load Error",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
                return null;
            }
        }

        /// <summary>
        /// Exports a plain-text summary of the provided orders to the given file path.
        /// </summary>
        public static bool ExportSummaryToTxt(System.Collections.Generic.List<Order> orders, string filePath)
        {
            try
            {
                using var writer = new StreamWriter(filePath);
                writer.WriteLine("====================================================");
                writer.WriteLine("  CONSTRUCTION MATERIAL ORDER SUMMARY");
                writer.WriteLine($"  Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                writer.WriteLine("====================================================");
                writer.WriteLine();

                decimal totalSpent = 0;
                int pending = 0, delivered = 0;

                foreach (var order in orders)
                {
                    writer.WriteLine($"Order #{order.OrderNumber}");
                    writer.WriteLine($"  Material : {order.MaterialName}");
                    writer.WriteLine($"  Category : {order.Category}");
                    writer.WriteLine($"  Quantity : {order.Quantity} {order.Unit}");
                    writer.WriteLine($"  Unit Price: EGP {order.UnitPrice:N2}");
                    writer.WriteLine($"  Total    : EGP {order.Total:N2}");
                    writer.WriteLine($"  Date     : {order.Date:yyyy-MM-dd}");
                    writer.WriteLine($"  Status   : {order.Status}");
                    writer.WriteLine();
                    totalSpent += order.Total;
                    if (order.Status == "Pending") pending++;
                    else delivered++;
                }

                writer.WriteLine("====================================================");
                writer.WriteLine($"  Total Orders  : {orders.Count}");
                writer.WriteLine($"  Pending       : {pending}");
                writer.WriteLine($"  Delivered     : {delivered}");
                writer.WriteLine($"  Total Spent   : EGP {totalSpent:N2}");
                writer.WriteLine("====================================================");

                return true;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"Error exporting summary:\n{ex.Message}",
                    "Export Error",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
                return false;
            }
        }
    }
}
