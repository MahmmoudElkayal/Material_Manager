using System;
using System.Collections.Generic;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services
{
    public sealed class SteelTonToKgRule : IUnitConversionRule
    {
        public CalculationService.UnitResolutionResult? TryConvert(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null)
        {
            if (!string.Equals(calculatorCategory, "Steel", StringComparison.Ordinal) ||
                !string.Equals(primaryUnit, "Ton", StringComparison.Ordinal) ||
                !string.Equals(material.Unit, "kg", StringComparison.Ordinal))
            {
                return null;
            }

            try
            {
                decimal kilograms = checked(
                    Math.Round(primaryQuantity * 1000m, 2, MidpointRounding.AwayFromZero));

                return new CalculationService.UnitResolutionResult(
                    kilograms,
                    "kg",
                    false,
                    true,
                    "Converted from Ton to kg.");
            }
            catch (OverflowException)
            {
                return null;
            }
        }
    }

    public sealed class TilesAreaToPieceRule : IUnitConversionRule
    {
        public CalculationService.UnitResolutionResult? TryConvert(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null)
        {
            if (!string.Equals(calculatorCategory, "Tiles", StringComparison.Ordinal) ||
                !string.Equals(material.Unit, "Piece", StringComparison.Ordinal) ||
                alternateTileCount is not > 0)
            {
                return null;
            }

            return new CalculationService.UnitResolutionResult(
                alternateTileCount.Value,
                "Piece",
                false,
                true,
                "Using tile piece count for Piece-priced material.");
        }
    }

    /// <summary>
    /// Evaluates extensible <see cref="IUnitConversionRule"/> strategies in registration order.
    /// </summary>
    public sealed class DefaultUnitConversionPolicy : IUnitConversionPolicy
    {
        private readonly IReadOnlyList<IUnitConversionRule> _rules;

        public DefaultUnitConversionPolicy()
            : this(new IUnitConversionRule[] { new SteelTonToKgRule(), new TilesAreaToPieceRule() })
        {
        }

        public DefaultUnitConversionPolicy(IEnumerable<IUnitConversionRule> rules)
        {
            ArgumentNullException.ThrowIfNull(rules);
            _rules = new List<IUnitConversionRule>(rules);
        }

        public CalculationService.UnitResolutionResult Resolve(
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
                return new CalculationService.UnitResolutionResult(
                    primaryQuantity, material.Unit, false, false, null);
            }

            foreach (IUnitConversionRule rule in _rules)
            {
                var converted = rule.TryConvert(
                    calculatorCategory,
                    material,
                    primaryQuantity,
                    primaryUnit,
                    alternateTileCount);

                if (converted is not null)
                    return converted;
            }

            string notice =
                $"Calculated quantity is in {primaryUnit}, but '{material.Name}' is priced per {material.Unit}. " +
                "Verify or adjust quantity before ordering.";

            return new CalculationService.UnitResolutionResult(
                primaryQuantity, primaryUnit, true, false, notice);
        }
    }
}
