using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services.Export
{
    /// <summary>
    /// Exports purchase orders as RFC-4180 CSV with spreadsheet formula-injection neutralization
    /// (CWE-1236) and atomic file replacement.
    /// </summary>
    public sealed class CsvOrderExporter : IOrderExporter
    {
        private static readonly char[] s_csvCharsRequiringQuotes = { ',', '"', '\'', '\r', '\n' };
        private readonly IDataValidationService _validationService;

        public CsvOrderExporter(IDataValidationService? validationService = null)
        {
            _validationService = validationService ?? new DefaultDataValidationService();
        }

        public string FormatName => "CSV Spreadsheet";
        public string Extension => ".csv";
        public string FileFilterEntry => "CSV files (*.csv)|*.csv";

        public OperationResult Export(IReadOnlyList<Order> orders, string filePath, string? exportedBy = null)
        {
            if (orders is null)
                return OperationResult.Fail("Orders collection is required.");

            string? trimmedPath = filePath?.Trim();
            OperationResult pathValidation = _validationService.ValidateFilePath(trimmedPath, new[] { Extension });
            if (!pathValidation.Success)
                return pathValidation;

            string? tempPath = null;
            try
            {
                string fullPath = Path.GetFullPath(trimmedPath!);
                string? directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                tempPath = Path.Combine(
                    directory ?? ".",
                    $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

                using (var writer = new StreamWriter(
                    tempPath,
                    append: false,
                    encoding: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    writer.WriteLine(
                        "OrderNumber,MaterialName,Category,Quantity,Unit,UnitPrice,Total,Date,Status,CreatedBy,Notes");

                    foreach (Order order in orders)
                    {
                        if (order is null)
                            continue;

                        string row = string.Join(",",
                            order.OrderNumber.ToString(CultureInfo.InvariantCulture),
                            EscapeTextCell(order.MaterialName),
                            EscapeTextCell(order.Category),
                            order.Quantity.ToString(CultureInfo.InvariantCulture),
                            EscapeTextCell(order.Unit),
                            order.UnitPrice.ToString("F2", CultureInfo.InvariantCulture),
                            order.Total.ToString("F2", CultureInfo.InvariantCulture),
                            order.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            EscapeTextCell(order.Status),
                            EscapeTextCell(order.CreatedBy),
                            EscapeTextCell(order.Notes));

                        writer.WriteLine(row);
                    }
                }

                File.Move(tempPath, fullPath, overwrite: true);
                tempPath = null;
                return OperationResult.Ok();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return OperationResult.Fail($"Could not export CSV summary: {ex.Message}");
            }
            finally
            {
                if (tempPath is not null)
                {
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);
                    }
                    catch
                    {
                        // Best-effort cleanup.
                    }
                }
            }
        }

        internal string EscapeTextCell(string? rawValue)
        {
            string cleaned = _validationService.SanitizeForExport(rawValue);

            if (cleaned.Length > 0)
            {
                string trimmedStart = cleaned.TrimStart();
                if (trimmedStart.Length > 0 && IsFormulaPrefix(trimmedStart[0]))
                {
                    cleaned = "'" + cleaned;
                }
            }

            if (cleaned.IndexOfAny(s_csvCharsRequiringQuotes) >= 0)
            {
                return "\"" + cleaned.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
            }

            return cleaned;
        }

        private static bool IsFormulaPrefix(char ch)
        {
            return ch == '=' || ch == '+' || ch == '-' || ch == '@' || ch == '\t' || ch == '\r';
        }
    }
}
