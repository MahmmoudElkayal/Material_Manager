using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services
{
    /// <summary>
    /// Central validation and sanitisation rules shared by the UI and the file layer.
    /// </summary>
    public static class DataValidationService
    {
        public static readonly IReadOnlySet<string> ValidCategories =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Concrete",
                "Steel",
                "Paint",
                "Tiles",
                "General"
            };

        public static readonly IReadOnlySet<string> ValidUnits =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Ton",
                "kg",
                "m³",
                "m²",
                "Liter",
                "Piece"
            };

        public static readonly IReadOnlySet<string> ValidStatuses =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "Pending",
                "Delivered"
            };

        public const int MaxNameLength = 100;
        public const int MaxNotesLength = 500;
        public const decimal MaxPrice = 100_000_000m;
        public const decimal MaxQuantity = 10_000_000m;
        public const int MaxMaterialsCount = 10_000;
        public const int MaxOrdersCount = 100_000;

        private const int MinSchemaVersion = 1;
        private const int MaxSchemaVersion = 10;

        private static readonly HashSet<string> ReservedDeviceNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "CON", "PRN", "AUX", "NUL",
                "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
                "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
            };

        /// <summary>
        /// Removes control characters, trims and caps the result at <paramref name="maxLength"/>.
        /// </summary>
        public static string SanitizeText(string? input, int maxLength = MaxNameLength)
        {
            string cleaned = CleanText(input);

            if (maxLength <= 0)
            {
                return string.Empty;
            }

            if (cleaned.Length > maxLength)
            {
                cleaned = cleaned.Substring(0, maxLength).TrimEnd();
            }

            return cleaned;
        }

        /// <summary>
        /// Makes a value safe for a single line of plain-text export.
        /// Line breaks and tabs become spaces; other control characters are dropped.
        /// </summary>
        public static string SanitizeForExport(string? input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(input.Length);

            foreach (char c in input)
            {
                if (c == '\r' || c == '\n' || c == '\t')
                {
                    builder.Append(' ');
                    continue;
                }

                if (c < ' ' || c == '\x7F')
                {
                    continue;
                }

                builder.Append(c);
            }

            return builder.ToString().Trim();
        }

        /// <summary>
        /// Checks that a path is non-empty, well formed, not a reserved device name
        /// and (optionally) has one of the allowed extensions.
        /// </summary>
        public static OperationResult ValidateFilePath(
            string? filePath,
            IEnumerable<string>? allowedExtensions = null)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return OperationResult.Fail("File path is required.");
            }

            string trimmed = filePath.Trim();

            try
            {
                if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    return OperationResult.Fail("File path contains invalid characters.");
                }

                string fileName = Path.GetFileName(trimmed);

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    return OperationResult.Fail("File path must include a file name.");
                }

                if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    return OperationResult.Fail("File name contains invalid characters.");
                }

                string deviceCandidate = Path.GetFileNameWithoutExtension(trimmed).TrimEnd(' ', '.');
                if (ReservedDeviceNames.Contains(deviceCandidate))
                {
                    return OperationResult.Fail(
                        $"'{deviceCandidate}' is a reserved Windows device name and cannot be used.");
                }

                if (allowedExtensions is not null)
                {
                    string extension = Path.GetExtension(trimmed);
                    var normalizedExtensions = new List<string>();
                    bool matched = false;

                    foreach (string allowed in allowedExtensions)
                    {
                        if (string.IsNullOrWhiteSpace(allowed))
                        {
                            continue;
                        }

                        string normalized = allowed.StartsWith(".", StringComparison.Ordinal)
                            ? allowed
                            : "." + allowed;

                        normalizedExtensions.Add(normalized);

                        if (string.Equals(extension, normalized, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                        }
                    }

                    if (!matched)
                    {
                        string allowedList = normalizedExtensions.Count > 0
                            ? string.Join(", ", normalizedExtensions)
                            : "none";

                        return OperationResult.Fail(
                            "File type is not supported. Allowed extensions: " + allowedList + ".");
                    }
                }
            }
            catch (ArgumentException)
            {
                return OperationResult.Fail("File path contains invalid characters.");
            }
            catch (PathTooLongException)
            {
                return OperationResult.Fail("File path is too long.");
            }
            catch (NotSupportedException)
            {
                return OperationResult.Fail("File path is not supported.");
            }

            return OperationResult.Ok();
        }

        /// <summary>
        /// Validates a catalogue entry, including a case-insensitive duplicate-name check.
        /// </summary>
        public static OperationResult ValidateMaterial(
            Material? material,
            IEnumerable<Material>? existingCatalog = null,
            Material? excludeSelf = null)
        {
            if (material is null)
            {
                return OperationResult.Fail("Material is required.");
            }

            string name = CleanText(material.Name);
            if (name.Length == 0)
            {
                return OperationResult.Fail("Material name is required.");
            }

            if (name.Length > MaxNameLength)
            {
                return OperationResult.Fail($"Material name must be at most {MaxNameLength} characters.");
            }

            if (!ValidCategories.Contains(material.Category))
            {
                return OperationResult.Fail(
                    "Material category must be one of: " + string.Join(", ", ValidCategories) + ".");
            }

            if (!ValidUnits.Contains(material.Unit))
            {
                return OperationResult.Fail(
                    "Material unit must be one of: " + string.Join(", ", ValidUnits) + ".");
            }

            if (material.UnitPrice <= 0m || material.UnitPrice > MaxPrice)
            {
                return OperationResult.Fail(
                    $"Unit price must be greater than zero and at most {MaxPrice.ToString(CultureInfo.InvariantCulture)}.");
            }

            if (existingCatalog is not null)
            {
                foreach (Material existing in existingCatalog)
                {
                    if (existing is null || ReferenceEquals(existing, excludeSelf))
                    {
                        continue;
                    }

                    if (string.Equals(CleanText(existing.Name), name, StringComparison.OrdinalIgnoreCase))
                    {
                        return OperationResult.Fail($"A material named '{name}' already exists.");
                    }
                }
            }

            return OperationResult.Ok();
        }

        /// <summary>
        /// Validates a single order, including that the stored total matches quantity times price.
        /// </summary>
        public static OperationResult ValidateOrder(Order? order)
        {
            if (order is null)
            {
                return OperationResult.Fail("Order is required.");
            }

            if (order.OrderNumber <= 0)
            {
                return OperationResult.Fail("Order number must be greater than zero.");
            }

            string materialName = CleanText(order.MaterialName);
            if (materialName.Length == 0)
            {
                return OperationResult.Fail("Order material name is required.");
            }

            if (materialName.Length > MaxNameLength)
            {
                return OperationResult.Fail($"Order material name must be at most {MaxNameLength} characters.");
            }

            if (!ValidCategories.Contains(order.Category))
            {
                return OperationResult.Fail(
                    "Order category must be one of: " + string.Join(", ", ValidCategories) + ".");
            }

            if (!ValidUnits.Contains(order.Unit))
            {
                return OperationResult.Fail(
                    "Order unit must be one of: " + string.Join(", ", ValidUnits) + ".");
            }

            if (!ValidStatuses.Contains(order.Status))
            {
                return OperationResult.Fail(
                    "Order status must be one of: " + string.Join(", ", ValidStatuses) + ".");
            }

            if (order.Quantity <= 0m || order.Quantity > MaxQuantity)
            {
                return OperationResult.Fail(
                    $"Order quantity must be greater than zero and at most {MaxQuantity.ToString(CultureInfo.InvariantCulture)}.");
            }

            if (order.UnitPrice <= 0m || order.UnitPrice > MaxPrice)
            {
                return OperationResult.Fail(
                    $"Order unit price must be greater than zero and at most {MaxPrice.ToString(CultureInfo.InvariantCulture)}.");
            }

            if (order.Total <= 0m)
            {
                return OperationResult.Fail("Order total must be greater than zero.");
            }

            try
            {
                decimal expected = checked(
                    Math.Round(order.Quantity * order.UnitPrice, 2, MidpointRounding.AwayFromZero));

                if (Math.Abs(order.Total - expected) > 0.01m)
                {
                    return OperationResult.Fail(
                        "Order total does not match quantity times unit price (expected " +
                        expected.ToString(CultureInfo.InvariantCulture) + ").");
                }
            }
            catch (OverflowException)
            {
                return OperationResult.Fail("Order total is outside the supported range.");
            }

            return OperationResult.Ok();
        }

        /// <summary>
        /// Validates an entire data set and returns a sanitised deep copy that is safe to persist.
        /// </summary>
        public static OperationResult<AppData> ValidateAndSanitizeAppData(AppData? data)
        {
            if (data is null)
            {
                return OperationResult<AppData>.Fail("Application data is required.");
            }

            if (data.Materials is null)
            {
                return OperationResult<AppData>.Fail("Materials collection is missing.");
            }

            if (data.Orders is null)
            {
                return OperationResult<AppData>.Fail("Orders collection is missing.");
            }

            if (data.Materials.Count > MaxMaterialsCount)
            {
                return OperationResult<AppData>.Fail(
                    $"Material count must not exceed {MaxMaterialsCount}.");
            }

            if (data.Orders.Count > MaxOrdersCount)
            {
                return OperationResult<AppData>.Fail(
                    $"Order count must not exceed {MaxOrdersCount}.");
            }

            if (data.SchemaVersion < MinSchemaVersion || data.SchemaVersion > MaxSchemaVersion)
            {
                return OperationResult<AppData>.Fail(
                    $"Unsupported schema version {data.SchemaVersion}. Supported range: " +
                    $"{MinSchemaVersion}-{MaxSchemaVersion}.");
            }

            var cleanData = new AppData { SchemaVersion = data.SchemaVersion };
            var seenMaterialNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenOrderNumbers = new HashSet<int>();

            for (int i = 0; i < data.Materials.Count; i++)
            {
                Material material = data.Materials[i];
                OperationResult result = ValidateMaterial(material);

                if (!result.Success)
                {
                    return OperationResult<AppData>.Fail(
                        $"Material #{i + 1}: {result.ErrorMessage}", result.Warnings);
                }

                string name = CleanText(material.Name);

                if (!seenMaterialNames.Add(name))
                {
                    return OperationResult<AppData>.Fail(
                        $"Duplicate material name '{name}' at material #{i + 1}.");
                }

                cleanData.Materials.Add(new Material
                {
                    Name = SanitizeText(material.Name, MaxNameLength),
                    Category = material.Category,
                    Unit = material.Unit,
                    UnitPrice = material.UnitPrice
                });
            }

            for (int i = 0; i < data.Orders.Count; i++)
            {
                Order order = data.Orders[i];
                OperationResult result = ValidateOrder(order);

                if (!result.Success)
                {
                    return OperationResult<AppData>.Fail(
                        $"Order #{i + 1}: {result.ErrorMessage}", result.Warnings);
                }

                if (!seenOrderNumbers.Add(order.OrderNumber))
                {
                    return OperationResult<AppData>.Fail(
                        $"Duplicate order number {order.OrderNumber} at order #{i + 1}.");
                }

                cleanData.Orders.Add(new Order
                {
                    OrderNumber = order.OrderNumber,
                    MaterialName = SanitizeText(order.MaterialName, MaxNameLength),
                    Category = order.Category,
                    Quantity = order.Quantity,
                    Unit = order.Unit,
                    UnitPrice = order.UnitPrice,
                    Total = order.Total,
                    Date = order.Date,
                    Status = order.Status,
                    Notes = SanitizeText(order.Notes, MaxNotesLength),
                    CreatedBy = SanitizeText(order.CreatedBy, MaxNameLength)
                });
            }

            try
            {
                decimal combinedTotal = 0m;

                foreach (Order order in cleanData.Orders)
                {
                    combinedTotal = checked(combinedTotal + order.Total);
                }
            }
            catch (OverflowException)
            {
                return OperationResult<AppData>.Fail(
                    "The combined order total is outside the supported range.");
            }

            return OperationResult<AppData>.Ok(cleanData);
        }

        private static string CleanText(string? input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(input.Length);

            foreach (char c in input)
            {
                if (c < ' ' || c == '\x7F')
                {
                    continue;
                }

                builder.Append(c);
            }

            return builder.ToString().Trim();
        }
    }
}
