using System.Globalization;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class CalculationServiceTests
    {
        // ---------------------------------------------------------------- concrete

        [Fact]
        public void CalculateConcrete_ComputesVolumeWithTenPercentWaste()
        {
            var result = CalculationService.CalculateConcrete(2m, 3m, 0.5m, 4);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.ConcreteResult data = result.Data!;
            Assert.Equal(12m, data.NetVolumeM3);
            Assert.Equal(13.2m, data.OrderVolumeM3);
            Assert.Equal(10m, data.WastePercent);
        }

        [Fact]
        public void CalculateConcrete_RoundsOrderVolumeToThreeDecimals()
        {
            var result = CalculationService.CalculateConcrete(1.111m, 2.222m, 0.333m, 1, 10m);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.ConcreteResult data = result.Data!;
            decimal expected = Math.Round(data.NetVolumeM3 * 1.10m, 3, MidpointRounding.AwayFromZero);
            Assert.Equal(expected, data.OrderVolumeM3);
            Assert.Equal(
                data.OrderVolumeM3,
                decimal.Round(data.OrderVolumeM3, 3, MidpointRounding.AwayFromZero));
        }

        [Theory]
        [InlineData(0.0, 3.0, 0.5, 1)]
        [InlineData(-1.0, 3.0, 0.5, 1)]
        [InlineData(2.0, 0.0, 0.5, 1)]
        [InlineData(2.0, 3.0, -0.5, 1)]
        [InlineData(2.0, 3.0, 0.5, 0)]
        public void CalculateConcrete_RejectsNonPositiveInputs(
            double length,
            double width,
            double depth,
            int count)
        {
            var result = CalculationService.CalculateConcrete(
                (decimal)length,
                (decimal)width,
                (decimal)depth,
                count);

            Assert.False(result.Success);
            Assert.NotEmpty(result.ErrorMessage);
        }

        [Fact]
        public void CalculateConcrete_RejectsValuesAboveMaximums()
        {
            var aboveDimension = CalculationService.CalculateConcrete(
                CalculationService.MaxDimension + 1m, 1m, 1m, 1);
            var extremeDimension = CalculationService.CalculateConcrete(
                decimal.MaxValue, 1m, 1m, 1);
            var aboveCount = CalculationService.CalculateConcrete(
                1m, 1m, 1m, CalculationService.MaxCount + 1);

            Assert.False(aboveDimension.Success);
            Assert.False(extremeDimension.Success);
            Assert.False(aboveCount.Success);
        }

        [Fact]
        public void CalculateConcrete_AcceptsLargestValidBoundsWithoutOverflow()
        {
            var result = CalculationService.CalculateConcrete(
                CalculationService.MaxDimension,
                CalculationService.MaxDimension,
                CalculationService.MaxDimension,
                CalculationService.MaxCount);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
        }

        [Theory]
        [InlineData(-1.0)]
        [InlineData(100.5)]
        public void CalculateConcrete_RejectsWasteOutsideRange(double waste)
        {
            var result = CalculationService.CalculateConcrete(1m, 1m, 1m, 1, (decimal)waste);

            Assert.False(result.Success);
        }

        // ------------------------------------------------------------------- steel

        [Fact]
        public void CalculateSteel_UsesD2Over162FormulaWithFivePercentWaste()
        {
            var result = CalculationService.CalculateSteel(12, 12m, 10);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.SteelResult data = result.Data!;

            decimal expectedPerBar = (12m * 12m / 162m) * 12m;
            decimal expectedTotalKg = expectedPerBar * 10m;
            decimal expectedTotalTons = expectedTotalKg / 1000m;
            decimal expectedOrderTons = Math.Round(
                expectedTotalTons * 1.05m, 4, MidpointRounding.AwayFromZero);

            Assert.Equal(expectedPerBar, data.WeightPerBarKg);
            Assert.Equal(expectedTotalKg, data.TotalKg);
            Assert.Equal(expectedTotalTons, data.TotalTons);
            Assert.Equal(expectedOrderTons, data.OrderTons);
            Assert.Equal(5m, data.WastePercent);
            Assert.Equal(
                data.OrderTons,
                decimal.Round(data.OrderTons, 4, MidpointRounding.AwayFromZero));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(101)]
        [InlineData(1000)]
        public void CalculateSteel_RejectsDiameterOutOfBounds(int diameter)
        {
            var result = CalculationService.CalculateSteel(diameter, 12m, 1);

            Assert.False(result.Success);
        }

        [Fact]
        public void CalculateSteel_AcceptsBoundaryDiameters()
        {
            var smallest = CalculationService.CalculateSteel(1, 1m, 1);
            var largest = CalculationService.CalculateSteel(100, 1m, 1);

            Assert.True(smallest.Success, smallest.ErrorMessage);
            Assert.True(largest.Success, largest.ErrorMessage);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-3.0)]
        public void CalculateSteel_RejectsNonPositiveBarLength(double length)
        {
            var result = CalculationService.CalculateSteel(12, (decimal)length, 1);

            Assert.False(result.Success);
        }

        [Fact]
        public void CalculateSteel_RejectsInvalidCountAndWaste()
        {
            Assert.False(CalculationService.CalculateSteel(12, 12m, 0).Success);
            Assert.False(CalculationService.CalculateSteel(
                12, 12m, CalculationService.MaxCount + 1).Success);
            Assert.False(CalculationService.CalculateSteel(12, 12m, 1, -1m).Success);
            Assert.False(CalculationService.CalculateSteel(12, 12m, 1, 101m).Success);
        }

        [Fact]
        public void CalculateSteel_HandlesVeryLargeButValidBoundsWithoutThrowing()
        {
            var result = CalculationService.CalculateSteel(
                100,
                CalculationService.MaxDimension,
                CalculationService.MaxCount);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
        }

        [Fact]
        public void CalculateSteel_RejectsExtremeLengthInsteadOfThrowing()
        {
            var result = CalculationService.CalculateSteel(12, decimal.MaxValue, 1);

            Assert.False(result.Success);
            Assert.NotEmpty(result.ErrorMessage);
        }

        // ------------------------------------------------------------------- paint

        [Fact]
        public void CalculatePaint_ComputesLitersFromAreaCoatsAndCoverage()
        {
            var result = CalculationService.CalculatePaint(100m, 2, 10m);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.PaintResult data = result.Data!;
            Assert.Equal(100m, data.SurfaceAreaM2);
            Assert.Equal(2, data.Coats);
            Assert.Equal(10m, data.CoverageRate);
            Assert.Equal(20m, data.LitersNeeded);
        }

        [Fact]
        public void CalculatePaintFromDimensions_UsesLengthTimesHeight()
        {
            var result = CalculationService.CalculatePaintFromDimensions(10m, 5m, 2, 10m);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.PaintResult data = result.Data!;
            Assert.Equal(50m, data.SurfaceAreaM2);
            Assert.Equal(10m, data.LitersNeeded);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-2)]
        [InlineData(21)]
        [InlineData(100)]
        public void CalculatePaint_RejectsCoatsOutOfBounds(int coats)
        {
            var result = CalculationService.CalculatePaint(10m, coats, 10m);

            Assert.False(result.Success);
        }

        [Fact]
        public void CalculatePaint_AcceptsBoundaryCoatCounts()
        {
            Assert.True(CalculationService.CalculatePaint(10m, 1, 10m).Success);
            Assert.True(CalculationService.CalculatePaint(10m, 20, 10m).Success);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-1.0)]
        public void CalculatePaint_RejectsInvalidCoverage(double coverage)
        {
            var result = CalculationService.CalculatePaint(10m, 1, (decimal)coverage);

            Assert.False(result.Success);
        }

        [Fact]
        public void CalculatePaint_RejectsOverflowingCoverageDivision()
        {
            const decimal tinyCoverage = 0.0000000000000000000000000001m;

            var result = CalculationService.CalculatePaint(
                CalculationService.MaxDimension, 20, tinyCoverage);

            Assert.False(result.Success);
            Assert.Contains("too large", result.ErrorMessage);
        }

        [Fact]
        public void CalculatePaintFromDimensions_RejectsInvalidDimensions()
        {
            Assert.False(CalculationService.CalculatePaintFromDimensions(0m, 5m, 1, 10m).Success);
            Assert.False(CalculationService.CalculatePaintFromDimensions(5m, -1m, 1, 10m).Success);
            Assert.False(CalculationService.CalculatePaintFromDimensions(
                CalculationService.MaxDimension + 1m, 5m, 1, 10m).Success);
        }

        // ------------------------------------------------------------------- tiles

        [Fact]
        public void CalculateTiles_RoundsTileCountUpAndOrderAreaToTwoDecimals()
        {
            var result = CalculationService.CalculateTiles(5m, 4m, 0.6m, 10m);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.TilesResult data = result.Data!;
            Assert.Equal(20m, data.RoomAreaM2);
            Assert.Equal(0.36m, data.TileAreaM2);
            Assert.Equal(62, data.TileCount);
            Assert.Equal(22m, data.OrderAreaM2);
        }

        [Fact]
        public void CalculateTiles_CeilingNeverTruncates()
        {
            var result = CalculationService.CalculateTiles(3.333m, 2.222m, 0.5m, 7.5m);

            Assert.True(result.Success, result.ErrorMessage);
            CalculationService.TilesResult data = result.Data!;
            Assert.Equal(32, data.TileCount);
            Assert.Equal(
                Math.Round(data.RoomAreaM2 * 1.075m, 2, MidpointRounding.AwayFromZero),
                data.OrderAreaM2);
            Assert.Equal(
                data.OrderAreaM2,
                decimal.Round(data.OrderAreaM2, 2, MidpointRounding.AwayFromZero));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(4.99)]
        [InlineData(20.01)]
        [InlineData(-5.0)]
        public void CalculateTiles_RejectsWasteOutsideFiveToTwenty(double waste)
        {
            var result = CalculationService.CalculateTiles(5m, 4m, 0.6m, (decimal)waste);

            Assert.False(result.Success);
        }

        [Fact]
        public void CalculateTiles_AcceptsBoundaryWasteValues()
        {
            Assert.True(CalculationService.CalculateTiles(5m, 4m, 0.6m, 5m).Success);
            Assert.True(CalculationService.CalculateTiles(5m, 4m, 0.6m, 20m).Success);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-0.1)]
        [InlineData(10.1)]
        public void CalculateTiles_RejectsInvalidTileSide(double tileSide)
        {
            var result = CalculationService.CalculateTiles(5m, 4m, (decimal)tileSide, 10m);

            Assert.False(result.Success);
        }

        [Fact]
        public void TryParseInvariantDecimal_ParsesDotDecimalUnderCommaCulture()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");

                bool parsed = CalculationService.TryParseInvariantDecimal("0.40", out decimal value);

                Assert.True(parsed);
                Assert.Equal(0.40m, value);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Fact]
        public void TryParseInvariantDecimal_RejectsCommaDecimal()
        {
            bool parsed = CalculationService.TryParseInvariantDecimal("0,40", out decimal value);

            Assert.False(parsed);
            Assert.Equal(0m, value);
        }

        // -------------------------------------------------------------- order total

        [Fact]
        public void CalculateOrderTotal_RoundsHalfAwayFromZeroToTwoDecimals()
        {
            var result = CalculationService.CalculateOrderTotal(3m, 1.005m);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(3.02m, result.Data);
        }

        [Fact]
        public void CalculateOrderTotal_EnforcesMaximumCost()
        {
            var result = CalculationService.CalculateOrderTotal(2m, 60_000_000_000m);

            Assert.False(result.Success);
            Assert.Contains("must not exceed", result.ErrorMessage);
        }

        [Fact]
        public void CalculateOrderTotal_RejectsOverflowWithoutThrowing()
        {
            var result = CalculationService.CalculateOrderTotal(decimal.MaxValue, 2m);

            Assert.False(result.Success);
            Assert.Contains("too large", result.ErrorMessage);
        }

        [Theory]
        [InlineData(0.0, 10.0)]
        [InlineData(-2.0, 10.0)]
        [InlineData(2.0, 0.0)]
        [InlineData(2.0, -10.0)]
        public void CalculateOrderTotal_RejectsNonPositiveInputs(double quantity, double price)
        {
            var result = CalculationService.CalculateOrderTotal((decimal)quantity, (decimal)price);

            Assert.False(result.Success);
        }

        // ---------------------------------------------- unit resolution for orders

        [Fact]
        public void ResolveOrderQuantity_ExactUnitMatchIsUnchanged()
        {
            var material = new Material { Name = "Gravel", Unit = "m³" };

            CalculationService.UnitResolutionResult result = CalculationService.ResolveOrderQuantityForMaterial(
                "Concrete", material, 5m, "m³");

            Assert.Equal(5m, result.Quantity);
            Assert.Equal("m³", result.Unit);
            Assert.False(result.IsUnitMismatch);
            Assert.False(result.WasConverted);
            Assert.Null(result.Notice);
        }

        [Fact]
        public void ResolveOrderQuantity_ConvertsSteelTonsToKilograms()
        {
            var material = new Material { Name = "Rebar 12mm", Unit = "kg" };

            CalculationService.UnitResolutionResult result = CalculationService.ResolveOrderQuantityForMaterial(
                "Steel", material, 0.224m, "Ton");

            Assert.Equal(224m, result.Quantity);
            Assert.Equal("kg", result.Unit);
            Assert.True(result.WasConverted);
            Assert.False(result.IsUnitMismatch);
            Assert.NotNull(result.Notice);
        }

        [Fact]
        public void ResolveOrderQuantity_UsesAlternateTileCountForPiecePricing()
        {
            var material = new Material { Name = "Ceramic 60x60", Unit = "Piece" };

            CalculationService.UnitResolutionResult result = CalculationService.ResolveOrderQuantityForMaterial(
                "Tiles", material, 52.8m, "m²", alternateTileCount: 62);

            Assert.Equal(62m, result.Quantity);
            Assert.Equal("Piece", result.Unit);
            Assert.True(result.WasConverted);
            Assert.False(result.IsUnitMismatch);
            Assert.NotNull(result.Notice);
        }

        [Fact]
        public void ResolveOrderQuantity_FlagsUnitMismatchWithHelpfulNotice()
        {
            var cement = new Material { Name = "Cement", Unit = "Ton" };

            CalculationService.UnitResolutionResult result = CalculationService.ResolveOrderQuantityForMaterial(
                "Concrete", cement, 12m, "m³");

            Assert.Equal(12m, result.Quantity);
            Assert.Equal("m³", result.Unit);
            Assert.True(result.IsUnitMismatch);
            Assert.False(result.WasConverted);
            Assert.NotNull(result.Notice);
            Assert.Contains("priced per Ton", result.Notice);
            Assert.Contains("Cement", result.Notice);
        }

        [Fact]
        public void ResolveOrderQuantity_RejectsNullArguments()
        {
            var material = new Material { Name = "Cement", Unit = "Ton" };

            Assert.Throws<ArgumentNullException>(() =>
                CalculationService.ResolveOrderQuantityForMaterial(null!, material, 1m, "Ton"));
            Assert.Throws<ArgumentNullException>(() =>
                CalculationService.ResolveOrderQuantityForMaterial("Concrete", null!, 1m, "Ton"));
            Assert.Throws<ArgumentNullException>(() =>
                CalculationService.ResolveOrderQuantityForMaterial("Concrete", material, 1m, null!));
        }

        // ----------------------------------------------------------- numeric parsing

        [Theory]
        [InlineData("12.5", 12.5)]
        [InlineData("0.40", 0.40)]
        [InlineData("  7  ", 7.0)]
        [InlineData("1000000", 1000000.0)]
        public void TryParsePositiveDecimal_AcceptsValidValues(string text, double expected)
        {
            bool parsed = CalculationService.TryParsePositiveDecimal(text, out decimal value);

            Assert.True(parsed);
            Assert.Equal((decimal)expected, value);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-5")]
        [InlineData("-0.01")]
        [InlineData("$100")]
        [InlineData("1,000")]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("abc")]
        [InlineData("1000001")]
        public void TryParsePositiveDecimal_RejectsInvalidValues(string text)
        {
            bool parsed = CalculationService.TryParsePositiveDecimal(text, out decimal value);

            Assert.False(parsed);
            Assert.Equal(0m, value);
        }

        [Fact]
        public void TryParsePositiveDecimal_HonoursCustomMaximum()
        {
            Assert.False(CalculationService.TryParsePositiveDecimal("11", out _, 10m));
            Assert.True(CalculationService.TryParsePositiveDecimal("10", out _, 10m));
            Assert.False(CalculationService.TryParsePositiveDecimal("5", out _, 0m));
        }

        [Theory]
        [InlineData("5", 5)]
        [InlineData("1000000", 1000000)]
        public void TryParsePositiveInt_AcceptsValidValues(string text, int expected)
        {
            bool parsed = CalculationService.TryParsePositiveInt(text, out int value);

            Assert.True(parsed);
            Assert.Equal(expected, value);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-3")]
        [InlineData("1,000")]
        [InlineData("1.5")]
        [InlineData("1000001")]
        [InlineData("")]
        [InlineData("abc")]
        public void TryParsePositiveInt_RejectsInvalidValues(string text)
        {
            bool parsed = CalculationService.TryParsePositiveInt(text, out int value);

            Assert.False(parsed);
            Assert.Equal(0, value);
        }

        [Fact]
        public void TryParsePositiveInt_HonoursCustomMaximum()
        {
            Assert.False(CalculationService.TryParsePositiveInt("11", out _, 10));
            Assert.True(CalculationService.TryParsePositiveInt("10", out _, 10));
            Assert.False(CalculationService.TryParsePositiveInt("5", out _, 0));
        }
    }
}
