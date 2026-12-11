using System.IO;
using System.Text.Json;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class FileHelperAndSecureFileTests : IDisposable
    {
        private const string Password = "FilePass123!";

        private readonly string _directory;

        public FileHelperAndSecureFileTests()
        {
            _directory = TestSupport.CreateTempDirectory();
        }

        public void Dispose()
        {
            TestSupport.DeleteTempDirectory(_directory);
        }

        // ------------------------------------------------------------------ JSON I/O

        [Fact]
        public void SaveToJson_AndLoadFromJson_RoundtripsEveryField()
        {
            string path = Path.Combine(_directory, "data.json");

            OperationResult<AppData> loaded = SaveThenLoad(path);

            Assert.True(loaded.Success, loaded.ErrorMessage);
            AppData data = loaded.Data!;
            Assert.Equal(2, data.SchemaVersion);
            Assert.Equal(2, data.Materials.Count);
            Assert.Single(data.Orders);

            Order order = data.Orders[0];
            Assert.Equal("First delivery", order.Notes);
            Assert.Equal("admin", order.CreatedBy);
            Assert.Equal("Pending", order.Status);
            Assert.Equal(6250m, order.Total);
        }

        [Fact]
        public void SaveToJson_LeavesNoTemporaryFilesBehind()
        {
            string path = Path.Combine(_directory, "data.json");

            OperationResult<AppData> loaded = SaveThenLoad(path);

            Assert.True(loaded.Success, loaded.ErrorMessage);
            Assert.Empty(Directory.GetFiles(_directory, "*.tmp", SearchOption.AllDirectories));
        }

        [Fact]
        public void LoadFromJson_RejectsOversizedFile()
        {
            string path = Path.Combine(_directory, "oversized.json");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(FileHelper.MaxJsonFileSizeBytes + 1);
            }

            OperationResult<AppData> result = FileHelper.LoadFromJson(path);

            Assert.False(result.Success);
            Assert.Contains("10 MB", result.ErrorMessage);
        }

        [Fact]
        public void LoadFromJson_RejectsMalformedJson()
        {
            string path = Path.Combine(_directory, "broken.json");
            File.WriteAllText(path, "this is definitely not { valid json ]]]");

            OperationResult<AppData> result = FileHelper.LoadFromJson(path);

            Assert.False(result.Success);
            Assert.Contains("not valid JSON", result.ErrorMessage);
        }

        [Fact]
        public void LoadFromJson_RejectsTamperedOrderTotal()
        {
            string path = Path.Combine(_directory, "tampered.json");
            File.WriteAllText(path, TamperedDataJson);

            OperationResult<AppData> result = FileHelper.LoadFromJson(path);

            Assert.False(result.Success);
            Assert.Contains("does not match", result.ErrorMessage);
        }

        [Fact]
        public void LoadFromJson_RejectsMissingFile()
        {
            OperationResult<AppData> result =
                FileHelper.LoadFromJson(Path.Combine(_directory, "missing.json"));

            Assert.False(result.Success);
            Assert.Contains("does not exist", result.ErrorMessage);
        }

        // ------------------------------------------------------------- encrypted files

        [Fact]
        public void SaveEncrypted_AndLoadEncrypted_Roundtrip()
        {
            AppData data = CreateSampleData();
            string path = Path.Combine(_directory, "project.cmm");

            OperationResult save = SecureFileService.SaveEncrypted(data, path, Password);
            OperationResult<AppData> load = SecureFileService.LoadEncrypted(path, Password);

            Assert.True(save.Success, save.ErrorMessage);
            Assert.True(File.Exists(path));
            Assert.True(load.Success, load.ErrorMessage);
            Assert.Equal(2, load.Data!.Materials.Count);
            Assert.Equal("First delivery", load.Data.Orders[0].Notes);
        }

        [Fact]
        public void IsEncryptedFile_DetectsExtensionAndEnvelopeMarker()
        {
            string plainJson = Path.Combine(_directory, "plain.json");
            File.WriteAllText(plainJson, "{\"SchemaVersion\":1,\"Materials\":[],\"Orders\":[]}");

            string markedV1Json = Path.Combine(_directory, "marked_v1.json");
            File.WriteAllText(markedV1Json, "{\"Format\":\"CMM-ENC-V1\",\"Kdf\":\"PBKDF2-SHA256\"}");

            string markedV2Json = Path.Combine(_directory, "marked_v2.json");
            File.WriteAllText(markedV2Json, "{\"Format\":\"CMM-ENC-V2\",\"Kdf\":\"PBKDF2-SHA256\"}");

            Assert.True(SecureFileService.IsEncryptedFile(
                Path.Combine(_directory, "not-yet-created.cmm")));
            Assert.True(SecureFileService.IsEncryptedFile(markedV1Json));
            Assert.True(SecureFileService.IsEncryptedFile(markedV2Json));
            Assert.False(SecureFileService.IsEncryptedFile(plainJson));
            Assert.False(SecureFileService.IsEncryptedFile(null));
        }

        [Fact]
        public void LoadEncrypted_RejectsWrongPassword()
        {
            string path = Path.Combine(_directory, "project.cmm");
            Assert.True(SecureFileService.SaveEncrypted(CreateSampleData(), path, Password).Success);

            OperationResult<AppData> result = SecureFileService.LoadEncrypted(path, "Wrong123!");

            Assert.False(result.Success);
            Assert.Contains("Decryption failed", result.ErrorMessage);
        }

        [Fact]
        public void LoadEncrypted_RejectsTamperedCiphertext()
        {
            string path = Path.Combine(_directory, "project.cmm");
            Assert.True(SecureFileService.SaveEncrypted(CreateSampleData(), path, Password).Success);

            EncryptedEnvelope envelope =
                JsonSerializer.Deserialize<EncryptedEnvelope>(File.ReadAllText(path))!;
            byte[] ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            ciphertext[0] ^= 0xFF;
            envelope.Ciphertext = Convert.ToBase64String(ciphertext);
            File.WriteAllText(path, JsonSerializer.Serialize(envelope));

            OperationResult<AppData> result = SecureFileService.LoadEncrypted(path, Password);

            Assert.False(result.Success);
            Assert.Contains("Decryption failed", result.ErrorMessage);
        }

        [Fact]
        public void LoadEncrypted_RejectsOversizedFile()
        {
            string path = Path.Combine(_directory, "oversized.cmm");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                stream.SetLength(FileHelper.MaxJsonFileSizeBytes + 1);
            }

            OperationResult<AppData> result = SecureFileService.LoadEncrypted(path, Password);

            Assert.False(result.Success);
            Assert.Contains("too large", result.ErrorMessage);
        }

        // ---------------------------------------------------------------- text export

        [Fact]
        public void ExportSummaryToTxt_ReportsPendingDeliveredAndOtherCounts()
        {
            var orders = new List<Order>
            {
                CreateExportOrder(1, "Cement", "Pending", 5000m, string.Empty),
                CreateExportOrder(2, "Rebar 12mm", "Delivered", 100m, string.Empty),
                CreateExportOrder(3, "Unknown item", "Cancelled", 50m, string.Empty)
            };
            string path = Path.Combine(_directory, "summary.txt");

            OperationResult result = FileHelper.ExportSummaryToTxt(orders, path, "admin");

            Assert.True(result.Success, result.ErrorMessage);
            string[] lines = File.ReadAllLines(path);
            Assert.Contains(lines, line => line.Contains("Pending") && line.TrimEnd().EndsWith(": 1"));
            Assert.Contains(lines, line => line.Contains("Delivered") && line.TrimEnd().EndsWith(": 1"));
            Assert.Contains(lines, line => line.Contains("Other") && line.TrimEnd().EndsWith(": 1"));
            Assert.Contains(lines, line => line.Trim() == "Total Orders  : 3");
        }

        [Fact]
        public void ExportSummaryToTxt_SanitizesNewlineInjection()
        {
            var orders = new List<Order>
            {
                CreateExportOrder(
                    1,
                    "Bad\r\nInjected : 1",
                    "Pending",
                    5000m,
                    "line1\nline2\ttab"),
                CreateExportOrder(2, "Rebar 12mm", "Delivered", 100m, string.Empty),
                CreateExportOrder(3, "Unknown item", "Cancelled", 50m, string.Empty)
            };
            string path = Path.Combine(_directory, "summary.txt");

            OperationResult result = FileHelper.ExportSummaryToTxt(orders, path, "admin\nInjected");

            Assert.True(result.Success, result.ErrorMessage);
            string text = File.ReadAllText(path);
            string[] lines = File.ReadAllLines(path);

            Assert.All(lines, line => Assert.DoesNotContain("\r", line));
            Assert.All(lines, line => Assert.DoesNotContain("\n", line));
            Assert.Contains(lines, line => line.Contains("Material") && line.Contains("Injected : 1"));
            Assert.Contains("Notes    : line1 line2 tab", text);
            Assert.Contains("Exported by: admin Injected", text);
            Assert.All(lines, line => Assert.False(line.TrimStart().StartsWith("Injected", StringComparison.Ordinal)));
            Assert.DoesNotContain("Pending       : 2", text);
        }

        // -------------------------------------------------------------------- helpers

        private OperationResult<AppData> SaveThenLoad(string path)
        {
            AppData data = CreateSampleData();

            OperationResult save = FileHelper.SaveToJson(data, path);
            Assert.True(save.Success, save.ErrorMessage);

            return FileHelper.LoadFromJson(path);
        }

        private static AppData CreateSampleData()
        {
            var data = new AppData { SchemaVersion = 2 };

            data.Materials.Add(new Material
            {
                Name = "Cement",
                Category = "Concrete",
                Unit = "Ton",
                UnitPrice = 2500m
            });
            data.Materials.Add(new Material
            {
                Name = "Rebar 12mm",
                Category = "Steel",
                Unit = "Ton",
                UnitPrice = 38000m
            });

            data.Orders.Add(new Order
            {
                OrderNumber = 1,
                MaterialName = "Cement",
                Category = "Concrete",
                Quantity = 2.5m,
                Unit = "Ton",
                UnitPrice = 2500m,
                Total = 6250m,
                Date = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                Status = "Pending",
                Notes = "First delivery",
                CreatedBy = "admin"
            });

            return data;
        }

        private static Order CreateExportOrder(
            int orderNumber,
            string materialName,
            string status,
            decimal total,
            string notes)
        {
            return new Order
            {
                OrderNumber = orderNumber,
                MaterialName = materialName,
                Category = "General",
                Quantity = 1m,
                Unit = "Piece",
                UnitPrice = total,
                Total = total,
                Date = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Status = status,
                Notes = notes,
                CreatedBy = "admin"
            };
        }

        private const string TamperedDataJson = """
            {
              "SchemaVersion": 1,
              "Materials": [
                {
                  "Name": "Cement",
                  "Category": "Concrete",
                  "Unit": "Ton",
                  "UnitPrice": 2500
                }
              ],
              "Orders": [
                {
                  "OrderNumber": 1,
                  "MaterialName": "Cement",
                  "Category": "Concrete",
                  "Quantity": 2,
                  "Unit": "Ton",
                  "UnitPrice": 2500,
                  "Total": 9999,
                  "Date": "2026-01-01T00:00:00",
                  "Status": "Pending",
                  "Notes": "",
                  "CreatedBy": ""
                }
              ]
            }
            """;
    }
}
