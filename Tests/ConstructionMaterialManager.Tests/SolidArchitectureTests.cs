using System.IO;
using System.Text;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;
using ConstructionMaterialManager.Services.Export;
using ConstructionMaterialManager.Services.Storage;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class SolidArchitectureTests : IDisposable
    {
        private readonly string _directory;

        public SolidArchitectureTests()
        {
            _directory = TestSupport.CreateTempDirectory();
        }

        public void Dispose()
        {
            TestSupport.DeleteTempDirectory(_directory);
        }

        // ----------------------------------------------------------- LSP OperationResult

        [Fact]
        public void OperationResult_EnforcesLspContractAndNonNullPayload()
        {
            IOperationResult ok = OperationResult.Ok(new[] { "Heads up" });
            IOperationResult<string> typedOk = OperationResult<string>.Ok("hello");
            IOperationResult typedFail = OperationResult<string>.Fail("boom");

            Assert.True(ok.Success);
            Assert.Single(ok.Warnings);
            Assert.True(typedOk.Success);
            Assert.Equal("hello", typedOk.Data);
            Assert.False(typedFail.Success);
            Assert.Equal("boom", typedFail.ErrorMessage);
            Assert.Throws<ArgumentNullException>(() => OperationResult<string>.Ok(null!));
        }

        // ------------------------------------------------------------------ DomainEnums

        [Theory]
        [InlineData(MaterialCategory.Concrete, "Concrete")]
        [InlineData(MaterialCategory.Steel, "Steel")]
        [InlineData(MaterialCategory.Paint, "Paint")]
        [InlineData(MaterialCategory.Tiles, "Tiles")]
        [InlineData(MaterialCategory.General, "General")]
        public void MaterialCategory_RoundtripsDisplayName(MaterialCategory category, string text)
        {
            Assert.Equal(text, category.ToDisplayName());
            Assert.True(DomainEnumExtensions.TryParseCategory(text, out var parsed));
            Assert.Equal(category, parsed);
        }

        [Theory]
        [InlineData(MeasurementUnit.Ton, "Ton")]
        [InlineData(MeasurementUnit.Kilogram, "kg")]
        [InlineData(MeasurementUnit.CubicMeter, "m³")]
        [InlineData(MeasurementUnit.SquareMeter, "m²")]
        [InlineData(MeasurementUnit.Liter, "Liter")]
        [InlineData(MeasurementUnit.Piece, "Piece")]
        public void MeasurementUnit_RoundtripsDisplayName(MeasurementUnit unit, string text)
        {
            Assert.Equal(text, unit.ToDisplayName());
            Assert.True(DomainEnumExtensions.TryParseUnit(text, out var parsed));
            Assert.Equal(unit, parsed);
        }

        [Theory]
        [InlineData(OrderStatus.Pending, "Pending")]
        [InlineData(OrderStatus.Delivered, "Delivered")]
        public void OrderStatus_RoundtripsDisplayName(OrderStatus status, string text)
        {
            Assert.Equal(text, status.ToDisplayName());
            Assert.True(DomainEnumExtensions.TryParseStatus(text, out var parsed));
            Assert.Equal(status, parsed);
        }

        // --------------------------------------------------------------- DpapiUserStore

        [Fact]
        public void DpapiUserStore_MissingFileIsCleanWhileCorruptedFileFailsClosed()
        {
            string storePath = Path.Combine(_directory, "users.dat");
            var store = new DpapiUserStore(storePath, new DpapiDataProtector());

            OperationResult<List<UserAccount>> missingLoad = store.Load(out bool missingCorrupted);
            Assert.True(missingLoad.Success);
            Assert.False(missingCorrupted);
            Assert.Empty(missingLoad.Data!);

            var users = new List<UserAccount>
            {
                new() { Username = "admin", Role = UserRole.Admin, IsActive = true, Iterations = 310_000 }
            };
            Assert.True(store.Save(users).Success);

            OperationResult<List<UserAccount>> validLoad = store.Load(out bool validCorrupted);
            Assert.True(validLoad.Success);
            Assert.False(validCorrupted);
            Assert.Single(validLoad.Data!);

            File.WriteAllBytes(storePath, new byte[] { 1, 2, 3, 4, 5 });
            OperationResult<List<UserAccount>> corruptLoad = store.Load(out bool isCorrupted);
            Assert.False(corruptLoad.Success);
            Assert.True(isCorrupted);
        }

        // ---------------------------------------------------- OCP UnitConversionPolicy

        [Fact]
        public void DefaultUnitConversionPolicy_SupportsCustomExtensionRule()
        {
            var customRule = new PaintLiterToCanRule();
            var policy = new DefaultUnitConversionPolicy(new IUnitConversionRule[]
            {
                new SteelTonToKgRule(),
                new TilesAreaToPieceRule(),
                customRule
            });
            var calc = new DefaultCalculationService(policy);

            var paintCan = new Material { Name = "Bucket", Category = "Paint", Unit = "Piece", UnitPrice = 900m };
            var res = calc.ResolveOrderQuantityForMaterial("Paint", paintCan, 18.5m, "Liter");

            Assert.False(res.IsUnitMismatch);
            Assert.True(res.WasConverted);
            Assert.Equal("Piece", res.Unit);
            Assert.Equal(2m, res.Quantity);
        }

        // -------------------------------------------------- ProjectStorageCoordinator

        [Fact]
        public void ProjectStorageCoordinator_ResolvesJsonAndEncryptedAndSupportsExtensibility()
        {
            var coordinator = new ProjectStorageCoordinator(new IProjectStorageProvider[]
            {
                new EncryptedProjectStorageProvider(),
                new JsonProjectStorageProvider()
            });

            string jsonPath = Path.Combine(_directory, "proj.json");
            string cmmPath = Path.Combine(_directory, "proj.cmm");

            Assert.False(coordinator.RequiresPasswordForSave(jsonPath));
            Assert.True(coordinator.RequiresPasswordForSave(cmmPath));
            Assert.Contains("*.cmm", coordinator.BuildOpenFilter());
            Assert.Contains("*.json", coordinator.BuildOpenFilter());

            var data = new AppData();
            data.Materials.Add(new Material { Name = "Sand", Category = "Concrete", Unit = "m³", UnitPrice = 350m });

            Assert.True(coordinator.Save(data, jsonPath).Success);
            Assert.False(coordinator.RequiresPasswordForLoad(jsonPath));
            Assert.True(coordinator.Load(jsonPath).Success);

            Assert.True(coordinator.Save(data, cmmPath, "Strong123!").Success);
            Assert.True(coordinator.RequiresPasswordForLoad(cmmPath));
            Assert.True(coordinator.Load(cmmPath, "Strong123!").Success);

            // Extensibility check: adding a custom provider requires zero changes to coordinator.
            var extended = new ProjectStorageCoordinator(new IProjectStorageProvider[]
            {
                new StubXmlStorageProvider(),
                new JsonProjectStorageProvider()
            });
            Assert.Equal(".xml", extended.ResolveForSave("test.xml")?.Extension);
        }

        [Fact]
        public void ProjectStorageCoordinator_ResolveForSave_PreservesEncryptionForExistingEncryptedJsonFile()
        {
            string encryptedJsonPath = Path.Combine(_directory, "secret-project.json");
            var initial = new AppData
            {
                Materials = { new Material { Name = "Cement", Category = "Concrete", Unit = "Ton", UnitPrice = 2500m } }
            };

            Assert.True(SecureFileService.SaveEncrypted(initial, encryptedJsonPath, "StrongPass1").Success);
            Assert.True(SecureFileService.IsEncryptedFile(encryptedJsonPath));

            var coordinator = new ProjectStorageCoordinator(new IProjectStorageProvider[]
            {
                new JsonProjectStorageProvider(),
                new EncryptedProjectStorageProvider()
            });

            // Even with forceEncrypted == false and surrounding whitespace, saving back over an encrypted .json file
            // must preserve encryption rather than overwriting as plaintext JSON.
            string paddedPath = $"  {encryptedJsonPath}  ";
            Assert.True(coordinator.RequiresPasswordForSave(paddedPath, forceEncrypted: false));

            var updated = new AppData
            {
                Materials = { new Material { Name = "Rebar 12mm", Category = "Steel", Unit = "Ton", UnitPrice = 38000m } }
            };
            OperationResult saveResult = coordinator.Save(updated, paddedPath, "StrongPass1", forceEncrypted: false);
            Assert.True(saveResult.Success, saveResult.ErrorMessage);
            Assert.True(SecureFileService.IsEncryptedFile(encryptedJsonPath));

            OperationResult<AppData> loadResult = coordinator.Load(paddedPath, "StrongPass1");
            Assert.True(loadResult.Success, loadResult.ErrorMessage);
            Assert.Single(loadResult.Data!.Materials);
            Assert.Equal("Rebar 12mm", loadResult.Data.Materials[0].Name);
        }

        // -------------------------------------------- CSV Exporter & Formula Injection

        [Fact]
        public void CsvOrderExporter_EscapesRfc4180AndNeutralizesFormulaInjection()
        {
            var orders = new List<Order>
            {
                new()
                {
                    OrderNumber = 1,
                    MaterialName = "=SUM(A1:A2)",
                    Category = "General",
                    Quantity = 2m,
                    Unit = "Piece",
                    UnitPrice = 100m,
                    Total = 200m,
                    Date = new DateTime(2026, 6, 1),
                    Status = "Pending",
                    CreatedBy = "+cmd|' /C calc'!A0",
                    Notes = "Line1\nLine2, \"quoted\" @formula -1+1"
                },
                new()
                {
                    OrderNumber = 2,
                    MaterialName = "  -2+3",
                    Category = "Steel",
                    Quantity = 1.5m,
                    Unit = "Ton",
                    UnitPrice = 38000m,
                    Total = 57000m,
                    Date = new DateTime(2026, 6, 2),
                    Status = "Delivered",
                    CreatedBy = "@ADMIN",
                    Notes = "Clean note"
                }
            };

            string csvPath = Path.Combine(_directory, "orders.csv");
            var coordinator = new OrderExportCoordinator(new IOrderExporter[]
            {
                new TextOrderExporter(),
                new CsvOrderExporter()
            });

            OperationResult result = coordinator.Export(orders, csvPath, "admin");
            Assert.True(result.Success, result.ErrorMessage);

            string[] lines = File.ReadAllLines(csvPath, Encoding.UTF8);
            Assert.Equal(3, lines.Length); // header + 2 rows (no newline row injection!)
            Assert.Contains("\"'=SUM(A1:A2)\"", lines[1]);
            Assert.Contains("\"'+cmd|' /C calc'!A0\"", lines[1]);
            Assert.Contains("Line1 Line2, \"\"quoted\"\" @formula -1+1", lines[1]);
            Assert.Contains("\"'-2+3\"", lines[2]);
            Assert.Contains("\"'@ADMIN\"", lines[2]);
            Assert.Contains(".csv", coordinator.BuildFilter());
        }

        private sealed class PaintLiterToCanRule : IUnitConversionRule
        {
            public CalculationService.UnitResolutionResult? TryConvert(
                string calculatorCategory,
                Material material,
                decimal primaryQuantity,
                string primaryUnit,
                int? alternateTileCount = null)
            {
                if (calculatorCategory == "Paint" && primaryUnit == "Liter" && material.Unit == "Piece")
                {
                    decimal cans = Math.Ceiling(primaryQuantity / 10m);
                    return new CalculationService.UnitResolutionResult(
                        cans, "Piece", false, true, "Converted Liters to 10L buckets.");
                }
                return null;
            }
        }

        [Fact]
        public void CsvOrderExporter_QuotesEmbeddedNewlinesWhenValidationPreservesThem()
        {
            string csvPath = Path.Combine(_directory, "newline-orders.csv");
            var exporter = new CsvOrderExporter(new RawNewlinePreservingValidationService());
            var coordinator = new OrderExportCoordinator(new IOrderExporter[] { exporter });

            Assert.NotNull(coordinator.ResolveByPath($"  {csvPath}  "));

            var orders = new List<Order>
            {
                new()
                {
                    OrderNumber = 10,
                    MaterialName = "Cement",
                    Category = "Concrete",
                    Quantity = 1m,
                    Unit = "Ton",
                    UnitPrice = 2500m,
                    Total = 2500m,
                    Date = new DateTime(2026, 6, 3),
                    Status = "Pending",
                    CreatedBy = "admin",
                    Notes = "LineA\nLineB"
                }
            };

            OperationResult result = coordinator.Export(orders, $"  {csvPath}  ", "admin");
            Assert.True(result.Success, result.ErrorMessage);

            string rawCsv = File.ReadAllText(csvPath, Encoding.UTF8);
            Assert.Contains("\"LineA\nLineB\"", rawCsv);
        }

        private sealed class RawNewlinePreservingValidationService : IDataValidationService
        {
            private readonly DefaultDataValidationService _inner = new();

            public string SanitizeText(string? input, int maxLength = DataValidationService.MaxNameLength)
                => _inner.SanitizeText(input, maxLength);

            public string SanitizeForExport(string? input) => input ?? string.Empty;

            public OperationResult ValidateFilePath(string? filePath, IEnumerable<string>? allowedExtensions = null)
                => _inner.ValidateFilePath(filePath, allowedExtensions);

            public OperationResult ValidateMaterial(
                Material? material,
                IEnumerable<Material>? existingCatalog = null,
                Material? excludeSelf = null)
                => _inner.ValidateMaterial(material, existingCatalog, excludeSelf);

            public OperationResult ValidateOrder(Order? order)
                => _inner.ValidateOrder(order);

            public OperationResult<AppData> ValidateAndSanitizeAppData(AppData? data)
                => _inner.ValidateAndSanitizeAppData(data);
        }

        private sealed class StubXmlStorageProvider : IProjectStorageProvider
        {
            public string FormatName => "XML";
            public string Extension => ".xml";
            public string FileFilterEntry => "XML (*.xml)|*.xml";
            public bool RequiresPassword => false;
            public bool CanLoad(string filePath) => filePath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
            public OperationResult Save(AppData data, string filePath, string? password = null) => OperationResult.Ok();
            public OperationResult<AppData> Load(string filePath, string? password = null) => OperationResult<AppData>.Ok(new AppData());
        }
    }
}
