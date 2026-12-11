using System;
using System.Globalization;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services
{
    /// <summary>
    /// Pure calculation helpers for construction material estimates.
    /// Every public calculation validates its input and guards against overflow.
    /// </summary>
    public static class CalculationService
    {
        public const decimal MaxDimension = 1_000_000m;
        public const int MaxCount = 1_000_000;
        public const decimal MaxTotalCost = 100_000_000_000m;

        private const string OverflowMessage =
            "The supplied values are too large to calculate safely.";

        public sealed record ConcreteResult(decimal NetVolumeM3, decimal OrderVolumeM3, decimal WastePercent);

        public sealed record SteelResult(
            decimal WeightPerBarKg,
            decimal TotalKg,
            decimal TotalTons,
            decimal OrderTons,
            decimal WastePercent);

        public sealed record PaintResult(
            decimal SurfaceAreaM2,
            int Coats,
            decimal CoverageRate,
            decimal LitersNeeded);

        public sealed record TilesResult(
            decimal RoomAreaM2,
            decimal TileAreaM2,
            decimal WastePercent,
            int TileCount,
            decimal OrderAreaM2);

        public sealed record UnitResolutionResult(
            decimal Quantity,
            string Unit,
            bool IsUnitMismatch,
            bool WasConverted,
            string? Notice);

        /// <summary>
        /// Concrete volume from slab dimensions (metres) and the number of identical pours.
        /// </summary>
        public static OperationResult<ConcreteResult> CalculateConcrete(
            decimal lengthM,
            decimal widthM,
            decimal depthM,
            int count,
            decimal wastePercent = 10m)
        {
            string? error = ValidateDimension(lengthM, "Length")
                ?? ValidateDimension(widthM, "Width")
                ?? ValidateDimension(depthM, "Depth")
                ?? ValidateCount(count, "Count", MaxCount)
                ?? ValidatePercent(wastePercent, "Waste percent");

            if (error is not null)
            {
                return OperationResult<ConcreteResult>.Fail(error);
            }

            try
            {
                decimal netVolume = checked(lengthM * widthM * depthM * count);
                decimal orderVolume = checked(
                    Math.Round(netVolume * (1m + (wastePercent / 100m)), 3, MidpointRounding.AwayFromZero));

                return OperationResult<ConcreteResult>.Ok(
                    new ConcreteResult(netVolume, orderVolume, wastePercent));
            }
            catch (OverflowException)
            {
                return OperationResult<ConcreteResult>.Fail(OverflowMessage);
            }
        }

        /// <summary>
        /// Steel bar weight using the standard d²/162 kg-per-metre approximation.
        /// </summary>
        public static OperationResult<SteelResult> CalculateSteel(
            int diameterMm,
            decimal barLengthM,
            int barCount,
            decimal wastePercent = 5m)
        {
            if (diameterMm < 1 || diameterMm > 100)
            {
                return OperationResult<SteelResult>.Fail("Diameter must be between 1 and 100 mm.");
            }

            string? error = ValidateDimension(barLengthM, "Bar length")
                ?? ValidateCount(barCount, "Bar count", MaxCount)
                ?? ValidatePercent(wastePercent, "Waste percent");

            if (error is not null)
            {
                return OperationResult<SteelResult>.Fail(error);
            }

            try
            {
                decimal weightPerBar = checked(((decimal)diameterMm * diameterMm / 162m) * barLengthM);
                decimal totalKg = checked(weightPerBar * barCount);
                decimal totalTons = totalKg / 1000m;
                decimal orderTons = checked(
                    Math.Round(totalTons * (1m + (wastePercent / 100m)), 4, MidpointRounding.AwayFromZero));

                return OperationResult<SteelResult>.Ok(
                    new SteelResult(weightPerBar, totalKg, totalTons, orderTons, wastePercent));
            }
            catch (OverflowException)
            {
                return OperationResult<SteelResult>.Fail(OverflowMessage);
            }
        }

        /// <summary>
        /// Paint volume from a prepared surface area, number of coats and coverage rate.
        /// </summary>
        public static OperationResult<PaintResult> CalculatePaint(
            decimal areaM2,
            int coats,
            decimal coverageRateM2PerLiter)
        {
            string? error = ValidateDimension(areaM2, "Area")
                ?? ValidateRange(coats, 1, 20, "Coats")
                ?? ValidateDimension(coverageRateM2PerLiter, "Coverage rate");

            if (error is not null)
            {
                return OperationResult<PaintResult>.Fail(error);
            }

            try
            {
                decimal liters = checked(
                    Math.Round(areaM2 * coats / coverageRateM2PerLiter, 2, MidpointRounding.AwayFromZero));

                return OperationResult<PaintResult>.Ok(
                    new PaintResult(areaM2, coats, coverageRateM2PerLiter, liters));
            }
            catch (OverflowException)
            {
                return OperationResult<PaintResult>.Fail(OverflowMessage);
            }
        }

        /// <summary>
        /// Paint volume from wall dimensions. The wall area is computed first and then
        /// validated by <see cref="CalculatePaint"/>.
        /// </summary>
        public static OperationResult<PaintResult> CalculatePaintFromDimensions(
            decimal lengthM,
            decimal heightM,
            int coats,
            decimal coverageRateM2PerLiter)
        {
            string? error = ValidateDimension(lengthM, "Length")
                ?? ValidateDimension(heightM, "Height");

            if (error is not null)
            {
                return OperationResult<PaintResult>.Fail(error);
            }

            decimal area;
            try
            {
                area = checked(lengthM * heightM);
            }
            catch (OverflowException)
            {
                return OperationResult<PaintResult>.Fail(OverflowMessage);
            }

            return CalculatePaint(area, coats, coverageRateM2PerLiter);
        }

        /// <summary>
        /// Tile count and order area, including a waste allowance between 5% and 20%.
        /// </summary>
        public static OperationResult<TilesResult> CalculateTiles(
            decimal roomLengthM,
            decimal roomWidthM,
            decimal tileSideM,
            decimal wastePercent)
        {
            string? error = ValidateDimension(roomLengthM, "Room length")
                ?? ValidateDimension(roomWidthM, "Room width")
                ?? ValidateDimension(tileSideM, "Tile side", 10m);

            if (error is not null)
            {
                return OperationResult<TilesResult>.Fail(error);
            }

            if (wastePercent < 5m || wastePercent > 20m)
            {
                return OperationResult<TilesResult>.Fail("Waste percent must be between 5 and 20.");
            }

            try
            {
                decimal roomArea = checked(roomLengthM * roomWidthM);
                decimal tileArea = checked(tileSideM * tileSideM);
                decimal tilesExact = checked(roomArea / tileArea * (1m + (wastePercent / 100m)));
                int tileCount = checked((int)Math.Ceiling(tilesExact));
                decimal orderArea = checked(
                    Math.Round(roomArea * (1m + (wastePercent / 100m)), 2, MidpointRounding.AwayFromZero));

                return OperationResult<TilesResult>.Ok(
                    new TilesResult(roomArea, tileArea, wastePercent, tileCount, orderArea));
            }
            catch (OverflowException)
            {
                return OperationResult<TilesResult>.Fail(OverflowMessage);
            }
        }

        /// <summary>
        /// Order total (quantity times unit price), rounded to two decimals and capped.
        /// </summary>
        public static OperationResult<decimal> CalculateOrderTotal(decimal quantity, decimal unitPrice)
        {
            if (quantity <= 0m)
            {
                return OperationResult<decimal>.Fail("Quantity must be greater than zero.");
            }

            if (unitPrice <= 0m)
            {
                return OperationResult<decimal>.Fail("Unit price must be greater than zero.");
            }

            try
            {
                decimal total = checked(
                    Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero));

                if (total <= 0m)
                {
                    return OperationResult<decimal>.Fail("Order total must be greater than zero.");
                }

                if (total > MaxTotalCost)
                {
                    return OperationResult<decimal>.Fail(
                        $"Order total must not exceed {MaxTotalCost.ToString(CultureInfo.InvariantCulture)}.");
                }

                return OperationResult<decimal>.Ok(total);
            }
            catch (OverflowException)
            {
                return OperationResult<decimal>.Fail(OverflowMessage);
            }
        }

        /// <summary>
        /// Parses a positive decimal. Thousands separators and currency symbols are rejected.
        /// The invariant culture is tried first, then the current culture.
        /// </summary>
        public static bool TryParsePositiveDecimal(
            string? text,
            out decimal value,
            decimal maxValue = MaxDimension)
        {
            value = 0m;

            if (string.IsNullOrWhiteSpace(text) || maxValue <= 0m)
            {
                return false;
            }

            const NumberStyles styles =
                NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowLeadingWhite |
                NumberStyles.AllowTrailingWhite;

            if (!decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out decimal parsed) &&
                !decimal.TryParse(text, styles, CultureInfo.CurrentCulture, out parsed))
            {
                return false;
            }

            if (parsed <= 0m || parsed > maxValue)
            {
                return false;
            }

            value = parsed;
            return true;
        }

        /// <summary>
        /// Parses a positive integer (invariant culture) within the supplied bounds.
        /// </summary>
        public static bool TryParsePositiveInt(string? text, out int value, int maxValue = MaxCount)
        {
            value = 0;

            if (string.IsNullOrWhiteSpace(text) || maxValue < 1)
            {
                return false;
            }

            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                return false;
            }

            if (parsed <= 0 || parsed > maxValue)
            {
                return false;
            }

            value = parsed;
            return true;
        }

        /// <summary>
        /// Parses a decimal using strict invariant rules (no thousands separators, no currency).
        /// Used when reading data that must be culture-independent.
        /// </summary>
        public static bool TryParseInvariantDecimal(string? text, out decimal value)
        {
            value = 0m;

            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            const NumberStyles styles =
                NumberStyles.AllowLeadingSign |
                NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowLeadingWhite |
                NumberStyles.AllowTrailingWhite;

            return decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>
        /// Aligns a calculator's quantity/unit with the unit a catalogue material is priced in.
        /// </summary>
        public static UnitResolutionResult ResolveOrderQuantityForMaterial(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null)
        {
            ArgumentNullException.ThrowIfNull(material);
            ArgumentNullException.ThrowIfNull(calculatorCategory);
            ArgumentNullException.ThrowIfNull(primaryUnit);

            if (string.Equals(material.Unit, primaryUnit, StringComparison.Ordinal))
            {
                return new UnitResolutionResult(primaryQuantity, material.Unit, false, false, null);
            }

            if (string.Equals(calculatorCategory, "Steel", StringComparison.Ordinal) &&
                string.Equals(primaryUnit, "Ton", StringComparison.Ordinal) &&
                string.Equals(material.Unit, "kg", StringComparison.Ordinal))
            {
                try
                {
                    decimal kilograms = checked(
                        Math.Round(primaryQuantity * 1000m, 2, MidpointRounding.AwayFromZero));

                    return new UnitResolutionResult(
                        kilograms,
                        "kg",
                        false,
                        true,
                        "Converted from Ton to kg.");
                }
                catch (OverflowException)
                {
                    // Fall through to the mismatch result below.
                }
            }

            if (string.Equals(calculatorCategory, "Tiles", StringComparison.Ordinal) &&
                string.Equals(material.Unit, "Piece", StringComparison.Ordinal) &&
                alternateTileCount is > 0)
            {
                int pieceCount = alternateTileCount.Value;

                return new UnitResolutionResult(
                    pieceCount,
                    "Piece",
                    false,
                    true,
                    "Using tile piece count for Piece-priced material.");
            }

            string notice =
                $"Calculated quantity is in {primaryUnit}, but '{material.Name}' is priced per {material.Unit}. " +
                "Verify or adjust quantity before ordering.";

            return new UnitResolutionResult(primaryQuantity, primaryUnit, true, false, notice);
        }

        private static string? ValidateDimension(decimal value, string name, decimal maxValue = MaxDimension)
        {
            if (value <= 0m)
            {
                return $"{name} must be greater than zero.";
            }

            if (value > maxValue)
            {
                return $"{name} must not exceed {maxValue.ToString(CultureInfo.InvariantCulture)}.";
            }

            return null;
        }

        private static string? ValidateCount(int value, string name, int maxValue)
        {
            if (value < 1)
            {
                return $"{name} must be at least 1.";
            }

            if (value > maxValue)
            {
                return $"{name} must not exceed {maxValue.ToString(CultureInfo.InvariantCulture)}.";
            }

            return null;
        }

        private static string? ValidatePercent(decimal value, string name)
        {
            if (value < 0m || value > 100m)
            {
                return $"{name} must be between 0 and 100.";
            }

            return null;
        }

        private static string? ValidateRange(int value, int min, int max, string name)
        {
            if (value < min || value > max)
            {
                return $"{name} must be between {min.ToString(CultureInfo.InvariantCulture)} and {max.ToString(CultureInfo.InvariantCulture)}.";
            }

            return null;
        }
    }
}
