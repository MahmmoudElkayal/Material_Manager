using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Helpers
{
    /// <summary>
    /// Handles all file I/O operations: JSON persistence of <see cref="AppData"/>
    /// and plain-text order summaries. No UI dialogs are shown here; callers receive
    /// an <see cref="OperationResult"/> and decide how to present it.
    /// </summary>
    public static class FileHelper
    {
        public const long MaxJsonFileSizeBytes = 10L * 1024 * 1024;

        private const string JsonExtension = ".json";
        private const string TxtExtension = ".txt";

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            MaxDepth = 16
        };

        /// <summary>
        /// Validates and atomically saves <paramref name="data"/> as JSON.
        /// A sanitised copy of the data is written, never the raw input.
        /// </summary>
        public static OperationResult SaveToJson(AppData data, string filePath)
        {
            string? trimmedPath = filePath?.Trim();

            OperationResult pathResult =
                DataValidationService.ValidateFilePath(trimmedPath, new[] { JsonExtension });
            if (!pathResult.Success)
            {
                return pathResult;
            }

            OperationResult<AppData> dataResult =
                DataValidationService.ValidateAndSanitizeAppData(data);

            if (!dataResult.Success || dataResult.Data is null)
            {
                return OperationResult.Fail(dataResult.ErrorMessage, dataResult.Warnings);
            }

            string? tempFilePath = null;

            try
            {
                string fullPath = Path.GetFullPath(trimmedPath!);
                string? directory = Path.GetDirectoryName(fullPath);

                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonSerializer.Serialize(dataResult.Data, _jsonOptions);
                tempFilePath = BuildTempFilePath(fullPath);

                File.WriteAllText(
                    tempFilePath,
                    json,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                File.Move(tempFilePath, fullPath, overwrite: true);
                tempFilePath = null;

                return OperationResult.Ok(dataResult.Warnings);
            }
            catch (Exception ex) when (IsFileIoException(ex))
            {
                return OperationResult.Fail($"Could not save the file: {ex.Message}", dataResult.Warnings);
            }
            finally
            {
                TryDeleteTempFile(tempFilePath);
            }
        }

        /// <summary>
        /// Loads, deserialises, validates and sanitises application data from JSON.
        /// </summary>
        public static OperationResult<AppData> LoadFromJson(string filePath)
        {
            string? trimmedPath = filePath?.Trim();

            OperationResult pathResult =
                DataValidationService.ValidateFilePath(trimmedPath, new[] { JsonExtension });
            if (!pathResult.Success)
            {
                return OperationResult<AppData>.Fail(pathResult.ErrorMessage, pathResult.Warnings);
            }

            try
            {
                string fullPath = Path.GetFullPath(trimmedPath!);

                if (!File.Exists(fullPath))
                {
                    return OperationResult<AppData>.Fail("The selected file does not exist.");
                }

                var fileInfo = new FileInfo(fullPath);

                if (fileInfo.Length > MaxJsonFileSizeBytes)
                {
                    return OperationResult<AppData>.Fail(
                        $"The selected file is larger than the {MaxJsonFileSizeBytes / (1024 * 1024)} MB limit.");
                }

                if (fileInfo.Length == 0)
                {
                    return OperationResult<AppData>.Fail("The selected file is empty.");
                }

                string json = File.ReadAllText(fullPath, Encoding.UTF8);
                AppData? data = JsonSerializer.Deserialize<AppData>(json, _jsonOptions);

                if (data is null)
                {
                    return OperationResult<AppData>.Fail("The file does not contain application data.");
                }

                return DataValidationService.ValidateAndSanitizeAppData(data);
            }
            catch (JsonException ex)
            {
                return OperationResult<AppData>.Fail($"The file is not valid JSON: {ex.Message}");
            }
            catch (Exception ex) when (IsFileIoException(ex))
            {
                return OperationResult<AppData>.Fail($"Could not load the file: {ex.Message}");
            }
        }

        /// <summary>
        /// Writes a one-line-per-field plain-text summary of the supplied orders.
        /// </summary>
        public static OperationResult ExportSummaryToTxt(
            IReadOnlyList<Order> orders,
            string filePath,
            string? exportedBy = null)
        {
            string? trimmedPath = filePath?.Trim();

            OperationResult pathResult =
                DataValidationService.ValidateFilePath(trimmedPath, new[] { TxtExtension });
            if (!pathResult.Success)
            {
                return pathResult;
            }

            if (orders is null)
            {
                return OperationResult.Fail("No orders were supplied to export.");
            }

            decimal totalSpent = 0m;
            int pending = 0;
            int delivered = 0;
            int other = 0;

            try
            {
                foreach (Order order in orders)
                {
                    if (order is null)
                    {
                        continue;
                    }

                    totalSpent = checked(totalSpent + order.Total);

                    if (order.Status == "Pending")
                    {
                        pending++;
                    }
                    else if (order.Status == "Delivered")
                    {
                        delivered++;
                    }
                    else
                    {
                        other++;
                    }
                }
            }
            catch (OverflowException)
            {
                return OperationResult.Fail("The combined order total is too large to export.");
            }

            string? tempFilePath = null;

            try
            {
                string fullPath = Path.GetFullPath(trimmedPath!);
                string? directory = Path.GetDirectoryName(fullPath);

                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                tempFilePath = BuildTempFilePath(fullPath);

                using (var writer = new StreamWriter(
                    tempFilePath,
                    append: false,
                    encoding: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    WriteSummary(writer, orders, totalSpent, pending, delivered, other, exportedBy);
                }

                File.Move(tempFilePath, fullPath, overwrite: true);
                tempFilePath = null;

                return OperationResult.Ok();
            }
            catch (Exception ex) when (IsFileIoException(ex))
            {
                return OperationResult.Fail($"Could not export the summary: {ex.Message}");
            }
            finally
            {
                TryDeleteTempFile(tempFilePath);
            }
        }

        private static void WriteSummary(
            TextWriter writer,
            IReadOnlyList<Order> orders,
            decimal totalSpent,
            int pending,
            int delivered,
            int other,
            string? exportedBy)
        {
            writer.WriteLine("====================================================");
            writer.WriteLine("  CONSTRUCTION MATERIAL ORDER SUMMARY");
            writer.WriteLine($"  Generated: {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");

            string exporter = DataValidationService.SanitizeForExport(exportedBy);
            if (exporter.Length > 0)
            {
                writer.WriteLine($"  Exported by: {exporter}");
            }

            writer.WriteLine("====================================================");
            writer.WriteLine();

            int validOrders = 0;

            foreach (Order order in orders)
            {
                if (order is null)
                {
                    continue;
                }

                validOrders++;

                string materialName = DataValidationService.SanitizeForExport(order.MaterialName);
                string category = DataValidationService.SanitizeForExport(order.Category);
                string unit = DataValidationService.SanitizeForExport(order.Unit);
                string status = DataValidationService.SanitizeForExport(order.Status);
                string notes = DataValidationService.SanitizeForExport(order.Notes);
                string createdBy = DataValidationService.SanitizeForExport(order.CreatedBy);

                writer.WriteLine($"Order #{order.OrderNumber}");
                writer.WriteLine($"  Material : {materialName}");
                writer.WriteLine($"  Category : {category}");
                writer.WriteLine(
                    $"  Quantity : {order.Quantity.ToString(CultureInfo.InvariantCulture)} {unit}");
                writer.WriteLine(
                    $"  Unit Price: EGP {order.UnitPrice.ToString("N2", CultureInfo.InvariantCulture)}");
                writer.WriteLine(
                    $"  Total    : EGP {order.Total.ToString("N2", CultureInfo.InvariantCulture)}");
                writer.WriteLine(
                    $"  Date     : {order.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
                writer.WriteLine($"  Status   : {status}");

                if (notes.Length > 0)
                {
                    writer.WriteLine($"  Notes    : {notes}");
                }

                if (createdBy.Length > 0)
                {
                    writer.WriteLine($"  Created By: {createdBy}");
                }

                writer.WriteLine();
            }

            writer.WriteLine("====================================================");
            writer.WriteLine($"  Total Orders  : {validOrders}");
            writer.WriteLine($"  Pending       : {pending}");
            writer.WriteLine($"  Delivered     : {delivered}");
            writer.WriteLine($"  Other         : {other}");
            writer.WriteLine(
                $"  Total Spent   : EGP {totalSpent.ToString("N2", CultureInfo.InvariantCulture)}");
            writer.WriteLine("====================================================");
        }

        private static string BuildTempFilePath(string fullPath)
        {
            string? directory = Path.GetDirectoryName(fullPath);
            string fileName = Path.GetFileName(fullPath);
            string tempName = $".{fileName}.{Guid.NewGuid():N}.tmp";

            return string.IsNullOrEmpty(directory) ? tempName : Path.Combine(directory, tempName);
        }

        private static void TryDeleteTempFile(string? tempFilePath)
        {
            if (string.IsNullOrEmpty(tempFilePath))
            {
                return;
            }

            try
            {
                if (File.Exists(tempFilePath))
                {
                    File.Delete(tempFilePath);
                }
            }
            catch (IOException)
            {
                // Best-effort cleanup only.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cleanup only.
            }
        }

        private static bool IsFileIoException(Exception exception)
        {
            return exception is IOException
                or UnauthorizedAccessException
                or NotSupportedException
                or ArgumentException
                or JsonException
                or System.Security.SecurityException;
        }
    }
}
