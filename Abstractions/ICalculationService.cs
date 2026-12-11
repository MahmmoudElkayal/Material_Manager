using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    /// <summary>
    /// Extensible unit-conversion rule evaluated when aligning a calculator output
    /// with a catalog material's pricing unit (Open/Closed Principle).
    /// </summary>
    public interface IUnitConversionRule
    {
        CalculationService.UnitResolutionResult? TryConvert(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null);
    }

    public interface IUnitConversionPolicy
    {
        CalculationService.UnitResolutionResult Resolve(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null);
    }

    public interface ICalculationService
    {
        OperationResult<CalculationService.ConcreteResult> CalculateConcrete(
            decimal lengthM,
            decimal widthM,
            decimal depthM,
            int count,
            decimal wastePercent = 10m);

        OperationResult<CalculationService.SteelResult> CalculateSteel(
            int diameterMm,
            decimal barLengthM,
            int barCount,
            decimal wastePercent = 5m);

        OperationResult<CalculationService.PaintResult> CalculatePaint(
            decimal areaM2,
            int coats,
            decimal coverageRateM2PerLiter);

        OperationResult<CalculationService.PaintResult> CalculatePaintFromDimensions(
            decimal lengthM,
            decimal heightM,
            int coats,
            decimal coverageRateM2PerLiter);

        OperationResult<CalculationService.TilesResult> CalculateTiles(
            decimal roomLengthM,
            decimal roomWidthM,
            decimal tileSideM,
            decimal wastePercent);

        OperationResult<decimal> CalculateOrderTotal(decimal quantity, decimal unitPrice);

        bool TryParsePositiveDecimal(
            string? text,
            out decimal value,
            decimal maxValue = CalculationService.MaxDimension);

        bool TryParsePositiveInt(
            string? text,
            out int value,
            int maxValue = CalculationService.MaxCount);

        bool TryParseInvariantDecimal(string? text, out decimal value);

        CalculationService.UnitResolutionResult ResolveOrderQuantityForMaterial(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null);
    }
}
