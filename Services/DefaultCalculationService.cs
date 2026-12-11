using System;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services
{
    public sealed class DefaultCalculationService : ICalculationService
    {
        private readonly IUnitConversionPolicy _unitConversionPolicy;

        public DefaultCalculationService(IUnitConversionPolicy? unitConversionPolicy = null)
        {
            _unitConversionPolicy = unitConversionPolicy ?? new DefaultUnitConversionPolicy();
        }

        public OperationResult<CalculationService.ConcreteResult> CalculateConcrete(
            decimal lengthM,
            decimal widthM,
            decimal depthM,
            int count,
            decimal wastePercent = 10m)
            => CalculationService.CalculateConcrete(lengthM, widthM, depthM, count, wastePercent);

        public OperationResult<CalculationService.SteelResult> CalculateSteel(
            int diameterMm,
            decimal barLengthM,
            int barCount,
            decimal wastePercent = 5m)
            => CalculationService.CalculateSteel(diameterMm, barLengthM, barCount, wastePercent);

        public OperationResult<CalculationService.PaintResult> CalculatePaint(
            decimal areaM2,
            int coats,
            decimal coverageRateM2PerLiter)
            => CalculationService.CalculatePaint(areaM2, coats, coverageRateM2PerLiter);

        public OperationResult<CalculationService.PaintResult> CalculatePaintFromDimensions(
            decimal lengthM,
            decimal heightM,
            int coats,
            decimal coverageRateM2PerLiter)
            => CalculationService.CalculatePaintFromDimensions(lengthM, heightM, coats, coverageRateM2PerLiter);

        public OperationResult<CalculationService.TilesResult> CalculateTiles(
            decimal roomLengthM,
            decimal roomWidthM,
            decimal tileSideM,
            decimal wastePercent)
            => CalculationService.CalculateTiles(roomLengthM, roomWidthM, tileSideM, wastePercent);

        public OperationResult<decimal> CalculateOrderTotal(decimal quantity, decimal unitPrice)
            => CalculationService.CalculateOrderTotal(quantity, unitPrice);

        public bool TryParsePositiveDecimal(
            string? text,
            out decimal value,
            decimal maxValue = CalculationService.MaxDimension)
            => CalculationService.TryParsePositiveDecimal(text, out value, maxValue);

        public bool TryParsePositiveInt(
            string? text,
            out int value,
            int maxValue = CalculationService.MaxCount)
            => CalculationService.TryParsePositiveInt(text, out value, maxValue);

        public bool TryParseInvariantDecimal(string? text, out decimal value)
            => CalculationService.TryParseInvariantDecimal(text, out value);

        public CalculationService.UnitResolutionResult ResolveOrderQuantityForMaterial(
            string calculatorCategory,
            Material material,
            decimal primaryQuantity,
            string primaryUnit,
            int? alternateTileCount = null)
            => _unitConversionPolicy.Resolve(
                calculatorCategory,
                material,
                primaryQuantity,
                primaryUnit,
                alternateTileCount);
    }
}
