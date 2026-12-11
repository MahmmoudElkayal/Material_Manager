using System.IO;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class DataValidationServiceTests
    {
        // --------------------------------------------------------- material validation

        [Fact]
        public void ValidateMaterial_AcceptsValidMaterial()
        {
            var material = new Material
            {
                Name = "Cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2500m
            };

            OperationResult result = DataValidationService.ValidateMaterial(material);

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Fact]
        public void ValidateMaterial_RejectsNull()
        {
            OperationResult result = DataValidationService.ValidateMaterial(null);

            Assert.False(result.Success);
            Assert.Contains("required", result.ErrorMessage);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t\t")]
        public void ValidateMaterial_RejectsEmptyName(string name)
        {
            var material = new Material
            {
                Name = name,
                Category = "General",
                Unit = "Piece",
                UnitPrice = 1m
            };

            Assert.False(DataValidationService.ValidateMaterial(material).Success);
        }

        [Fact]
        public void ValidateMaterial_RejectsOverlongName()
        {
            var material = new Material
            {
                Name = new string('A', DataValidationService.MaxNameLength + 1),
                Category = "General",
                Unit = "Piece",
                UnitPrice = 1m
            };

            OperationResult result = DataValidationService.ValidateMaterial(material);

            Assert.False(result.Success);
            Assert.Contains("at most", result.ErrorMessage);
        }

        [Fact]
        public void ValidateMaterial_StripsControlCharactersBeforeLengthCheck()
        {
            var material = new Material
            {
                Name = "Cem\u0001ent",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2500m
            };

            OperationResult result = DataValidationService.ValidateMaterial(material);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Contains("\u0001", material.Name);
        }

        [Fact]
        public void ValidateMaterial_RejectsUnknownCategoryAndUnit()
        {
            var badCategory = new Material
            {
                Name = "Wood",
                Category = "Wood",
                Unit = "Piece",
                UnitPrice = 10m
            };
            var badUnit = new Material
            {
                Name = "Cement Bag",
                Category = "General",
                Unit = "Bag",
                UnitPrice = 10m
            };

            Assert.False(DataValidationService.ValidateMaterial(badCategory).Success);
            Assert.False(DataValidationService.ValidateMaterial(badUnit).Success);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-1.0)]
        [InlineData(100000001.0)]
        public void ValidateMaterial_RejectsPriceOutsideAllowedRange(double price)
        {
            var material = new Material
            {
                Name = "Valid Name",
                Category = "General",
                Unit = "Piece",
                UnitPrice = (decimal)price
            };

            Assert.False(DataValidationService.ValidateMaterial(material).Success);
        }

        [Fact]
        public void ValidateMaterial_RejectsCaseInsensitiveDuplicateName()
        {
            var existing = new Material
            {
                Name = "Cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2500m
            };
            var candidate = new Material
            {
                Name = "cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2600m
            };

            OperationResult result = DataValidationService.ValidateMaterial(
                candidate, new[] { existing });

            Assert.False(result.Success);
            Assert.Contains("already exists", result.ErrorMessage);
        }

        [Fact]
        public void ValidateMaterial_ExcludeSelfAllowsUpdatingSameMaterial()
        {
            var existing = new Material
            {
                Name = "Cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2500m
            };

            OperationResult result = DataValidationService.ValidateMaterial(
                existing, new[] { existing }, excludeSelf: existing);

            Assert.True(result.Success, result.ErrorMessage);
        }

        // ------------------------------------------------------------ order validation

        [Fact]
        public void ValidateOrder_AcceptsValidOrder()
        {
            Assert.True(DataValidationService.ValidateOrder(CreateOrder()).Success);
        }

        [Fact]
        public void ValidateOrder_RejectsNull()
        {
            OperationResult result = DataValidationService.ValidateOrder(null);

            Assert.False(result.Success);
            Assert.Contains("required", result.ErrorMessage);
        }

        [Fact]
        public void ValidateOrder_RejectsTamperedTotal()
        {
            Order order = CreateOrder();
            order.Total = 9999m;

            OperationResult result = DataValidationService.ValidateOrder(order);

            Assert.False(result.Success);
            Assert.Contains("does not match", result.ErrorMessage);
        }

        [Theory]
        [InlineData("Cancelled")]
        [InlineData("")]
        [InlineData("pending")]
        public void ValidateOrder_RejectsInvalidStatus(string status)
        {
            Order order = CreateOrder();
            order.Status = status;

            Assert.False(DataValidationService.ValidateOrder(order).Success);
        }

        [Theory]
        [InlineData("Wood", "Ton")]
        [InlineData("Concrete", "Bag")]
        public void ValidateOrder_RejectsInvalidCategoryOrUnit(string category, string unit)
        {
            Order order = CreateOrder();
            order.Category = category;
            order.Unit = unit;

            Assert.False(DataValidationService.ValidateOrder(order).Success);
        }

        [Theory]
        [InlineData("0", "2500")]
        [InlineData("-2", "2500")]
        [InlineData("2", "0")]
        [InlineData("2", "-2500")]
        [InlineData("10000001", "2500")]
        [InlineData("2", "100000001")]
        public void ValidateOrder_RejectsInvalidQuantitiesAndPrices(string quantity, string price)
        {
            Order order = CreateOrder();
            order.Quantity = decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture);
            order.UnitPrice = decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture);
            order.Total = order.Quantity * order.UnitPrice;

            Assert.False(DataValidationService.ValidateOrder(order).Success);
        }

        [Fact]
        public void ValidateOrder_RejectsTamperedHugeTotal()
        {
            Order order = CreateOrder();
            order.Total = decimal.MaxValue;

            OperationResult result = DataValidationService.ValidateOrder(order);

            Assert.False(result.Success);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void ValidateOrder_RejectsNonPositiveOrderNumber(int orderNumber)
        {
            Order order = CreateOrder();
            order.OrderNumber = orderNumber;

            Assert.False(DataValidationService.ValidateOrder(order).Success);
        }

        // ------------------------------------------------------ whole data set validation

        [Fact]
        public void ValidateAndSanitizeAppData_AcceptsValidDataSet()
        {
            AppData data = CreateAppData();

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data!.Materials);
            Assert.Single(result.Data.Orders);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_RejectsNullData()
        {
            Assert.False(DataValidationService.ValidateAndSanitizeAppData(null).Success);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_RejectsDuplicateMaterialNames()
        {
            AppData data = CreateAppData();
            data.Materials.Add(new Material
            {
                Name = "cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2600m
            });

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.False(result.Success);
            Assert.Contains("Duplicate material name", result.ErrorMessage);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_RejectsDuplicateOrderNumbers()
        {
            AppData data = CreateAppData();
            Order duplicate = CreateOrder();
            duplicate.OrderNumber = 1;
            data.Orders.Add(duplicate);

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.False(result.Success);
            Assert.Contains("Duplicate order number", result.ErrorMessage);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(11)]
        [InlineData(99)]
        public void ValidateAndSanitizeAppData_RejectsUnsupportedSchemaVersion(int schemaVersion)
        {
            AppData data = CreateAppData();
            data.SchemaVersion = schemaVersion;

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.False(result.Success);
            Assert.Contains("Unsupported schema version", result.ErrorMessage);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_RejectsExcessiveMaterialCount()
        {
            var data = new AppData { SchemaVersion = 1 };
            for (int i = 0; i <= DataValidationService.MaxMaterialsCount; i++)
            {
                data.Materials.Add(new Material
                {
                    Name = "Material " + i,
                    Category = "General",
                    Unit = "Piece",
                    UnitPrice = 1m
                });
            }

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.False(result.Success);
            Assert.Contains("Material count", result.ErrorMessage);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_RejectsExcessiveOrderCount()
        {
            var data = new AppData { SchemaVersion = 1 };
            for (int i = 0; i <= DataValidationService.MaxOrdersCount; i++)
            {
                data.Orders.Add(new Order { OrderNumber = i + 1 });
            }

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.False(result.Success);
            Assert.Contains("Order count", result.ErrorMessage);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_RejectsTamperedOrderTotal()
        {
            AppData data = CreateAppData();
            data.Orders[0].Total = 1m;

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.False(result.Success);
            Assert.Contains("does not match", result.ErrorMessage);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_SanitizesClonedOutput()
        {
            AppData data = CreateAppData();
            data.Materials[0].Name = " Cement\u0001 ";
            data.Orders[0].Notes = "Note\nOne";
            data.Orders[0].CreatedBy = "User\tOne";

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.True(result.Success, result.ErrorMessage);
            AppData clean = result.Data!;
            Assert.Equal("Cement", clean.Materials[0].Name);
            Assert.Equal("NoteOne", clean.Orders[0].Notes);
            Assert.Equal("UserOne", clean.Orders[0].CreatedBy);
            Assert.Contains("\u0001", data.Materials[0].Name);
            Assert.Contains("\n", data.Orders[0].Notes);
        }

        [Fact]
        public void ValidateAndSanitizeAppData_ReturnsDeepCopy()
        {
            AppData data = CreateAppData();

            OperationResult<AppData> result =
                DataValidationService.ValidateAndSanitizeAppData(data);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotSame(data.Materials[0], result.Data!.Materials[0]);
            Assert.NotSame(data.Orders[0], result.Data.Orders[0]);
        }

        // ---------------------------------------------------------------- file paths

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ValidateFilePath_RejectsMissingPath(string? path)
        {
            OperationResult result = DataValidationService.ValidateFilePath(path);

            Assert.False(result.Success);
            Assert.Contains("required", result.ErrorMessage);
        }

        [Theory]
        [InlineData("CON")]
        [InlineData("NUL")]
        [InlineData("COM1")]
        [InlineData("LPT9")]
        [InlineData("con")]
        [InlineData("nul")]
        public void ValidateFilePath_RejectsReservedDeviceNames(string name)
        {
            string path = Path.Combine("C:\\temp", name + ".json");

            OperationResult result =
                DataValidationService.ValidateFilePath(path, new[] { ".json" });

            Assert.False(result.Success);
            Assert.Contains("reserved", result.ErrorMessage);
        }

        [Fact]
        public void ValidateFilePath_RejectsInvalidCharacters()
        {
            OperationResult result =
                DataValidationService.ValidateFilePath("C:\\temp\\bad<name>.json", new[] { ".json" });

            Assert.False(result.Success);
            Assert.Contains("invalid characters", result.ErrorMessage);
        }

        [Fact]
        public void ValidateFilePath_RejectsPathWithoutFileName()
        {
            OperationResult result = DataValidationService.ValidateFilePath("C:\\temp\\");

            Assert.False(result.Success);
            Assert.Contains("file name", result.ErrorMessage);
        }

        [Fact]
        public void ValidateFilePath_EnforcesExtensionAllowList()
        {
            OperationResult allowed = DataValidationService.ValidateFilePath(
                "C:\\temp\\data.json", new[] { "json" });
            OperationResult rejected = DataValidationService.ValidateFilePath(
                "C:\\temp\\data.txt", new[] { ".json" });
            OperationResult noExtension = DataValidationService.ValidateFilePath(
                "C:\\temp\\data", new[] { ".json" });

            Assert.True(allowed.Success, allowed.ErrorMessage);
            Assert.False(rejected.Success);
            Assert.Contains(".json", rejected.ErrorMessage);
            Assert.False(noExtension.Success);
        }

        [Fact]
        public void ValidateFilePath_AllowsMultipleExtensionsCaseInsensitively()
        {
            OperationResult result = DataValidationService.ValidateFilePath(
                "C:\\temp\\data.CMM", new[] { ".json", ".cmm" });

            Assert.True(result.Success, result.ErrorMessage);
        }

        // ------------------------------------------------------------- export safety

        [Fact]
        public void SanitizeForExport_ReplacesLineBreaksAndTabsWithSpaces()
        {
            string sanitized = DataValidationService.SanitizeForExport("a\r\nb\tc\u0001d");

            Assert.Equal("a  b cd", sanitized);
        }

        [Fact]
        public void SanitizeForExport_DropsRemainingControlCharactersButKeepsUnicode()
        {
            string sanitized = DataValidationService.SanitizeForExport("\u0001A\u001Fب\u007F");

            Assert.Equal("Aب", sanitized);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void SanitizeForExport_ReturnsEmptyForMissingInput(string? input)
        {
            Assert.Equal(string.Empty, DataValidationService.SanitizeForExport(input));
        }

        // ------------------------------------------------------- real sample data file

        [Fact]
        public void SampleDataFile_LoadsWithExpectedCountsAndValidTotals()
        {
            string? samplePath = FindSampleDataFile();
            Assert.NotNull(samplePath);

            OperationResult<AppData> result = FileHelper.LoadFromJson(samplePath!);

            Assert.True(result.Success, result.ErrorMessage);
            AppData data = result.Data!;
            Assert.Equal(10, data.Materials.Count);
            Assert.Equal(5, data.Orders.Count);

            decimal total = 0m;
            foreach (Order order in data.Orders)
            {
                decimal expected = Math.Round(
                    order.Quantity * order.UnitPrice, 2, MidpointRounding.AwayFromZero);
                Assert.Equal(expected, order.Total);
                total += order.Total;
            }

            Assert.Equal(40233m, total);
        }

        private static string? FindSampleDataFile()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null)
            {
                string candidate = Path.Combine(directory.FullName, "sample_data.json");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            return null;
        }

        private static AppData CreateAppData()
        {
            var data = new AppData { SchemaVersion = 1 };
            data.Materials.Add(new Material
            {
                Name = "Cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2500m
            });
            data.Orders.Add(CreateOrder());
            return data;
        }

        private static Order CreateOrder()
        {
            return new Order
            {
                OrderNumber = 1,
                MaterialName = "Cement",
                Category = "Concrete",
                Quantity = 2m,
                Unit = "Ton",
                UnitPrice = 2500m,
                Total = 5000m,
                Date = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Status = "Pending",
                Notes = "First delivery",
                CreatedBy = "admin"
            };
        }
    }
}
