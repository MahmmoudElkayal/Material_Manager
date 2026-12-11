using System;
using System.IO;
using System.Text;
using System.Text.Json;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Saves and loads <see cref="AppData"/> as a password-encrypted file (AES-GCM envelope).
    /// </summary>
    public static class SecureFileService
    {
        /// <summary>
        /// Default extension for encrypted data files.
        /// </summary>
        public const string EncryptedFileExtension = ".cmm";

        private const int MaxEnvelopeDepth = 8;
        private const int MaxDataDepth = 16;

        private static readonly JsonSerializerOptions s_dataJsonOptions = new JsonSerializerOptions
        {
            MaxDepth = MaxDataDepth
        };

        private static readonly JsonSerializerOptions s_envelopeWriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            MaxDepth = MaxEnvelopeDepth
        };

        private static readonly JsonSerializerOptions s_envelopeReadOptions = new JsonSerializerOptions
        {
            MaxDepth = MaxEnvelopeDepth
        };

        /// <summary>
        /// Encrypts and atomically writes the supplied data to <paramref name="filePath"/>.
        /// </summary>
        public static OperationResult SaveEncrypted(AppData data, string filePath, string password)
        {
            if (data is null)
                return OperationResult.Fail("No data was provided to save.");
            if (string.IsNullOrWhiteSpace(filePath))
                return OperationResult.Fail("A destination file path is required.");
            if (string.IsNullOrWhiteSpace(password))
                return OperationResult.Fail("A password is required to encrypt the file.");

            var pathValidation = DataValidationService.ValidateFilePath(
                filePath,
                new[] { EncryptedFileExtension, ".json" });
            if (!pathValidation.Success)
                return OperationResult.Fail(
                    pathValidation.ErrorMessage ?? "The destination file path is invalid.",
                    pathValidation.Warnings);

            var dataValidation = DataValidationService.ValidateAndSanitizeAppData(data);
            if (!dataValidation.Success)
                return OperationResult.Fail(
                    dataValidation.ErrorMessage ?? "The data is invalid and cannot be saved.",
                    dataValidation.Warnings);

            AppData validatedData = dataValidation.Data ?? data;

            try
            {
                string json = JsonSerializer.Serialize(validatedData, s_dataJsonOptions);
                EncryptedEnvelope envelope = EncryptionService.EncryptString(json, password);
                string envelopeJson = JsonSerializer.Serialize(envelope, s_envelopeWriteOptions);

                string fullPath = Path.GetFullPath(filePath);
                string? directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    AppPaths.EnsureSecureDirectory(directory);

                string tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(tempPath, envelopeJson, new UTF8Encoding(false));
                    File.Move(tempPath, fullPath, overwrite: true);
                }
                catch
                {
                    TryDelete(tempPath);
                    throw;
                }

                return OperationResult.Ok();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SecureFileService.SaveEncrypted", ex);
                return OperationResult.Fail($"Could not save the encrypted file: {ex.Message}");
            }
        }

        /// <summary>
        /// Reads and decrypts a file written by <see cref="SaveEncrypted"/>.
        /// </summary>
        public static OperationResult<AppData> LoadEncrypted(string filePath, string password)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return OperationResult<AppData>.Fail("A file path is required.");

            var pathValidation = DataValidationService.ValidateFilePath(
                filePath,
                new[] { EncryptedFileExtension, ".json" });
            if (!pathValidation.Success)
                return OperationResult<AppData>.Fail(
                    pathValidation.ErrorMessage ?? "The file path is invalid.",
                    pathValidation.Warnings);

            if (!File.Exists(filePath))
                return OperationResult<AppData>.Fail("The encrypted file was not found.");

            if (string.IsNullOrWhiteSpace(password))
                return OperationResult<AppData>.Fail("A password is required to decrypt the file.");

            try
            {
                var fileInfo = new FileInfo(filePath);
                if (fileInfo.Length == 0)
                    return OperationResult<AppData>.Fail("The encrypted file is empty.");
                if (fileInfo.Length > FileHelper.MaxJsonFileSizeBytes)
                    return OperationResult<AppData>.Fail("The file is too large to be a valid data file.");

                string envelopeJson = File.ReadAllText(filePath, Encoding.UTF8);

                EncryptedEnvelope? envelope;
                try
                {
                    envelope = JsonSerializer.Deserialize<EncryptedEnvelope>(envelopeJson, s_envelopeReadOptions);
                }
                catch (JsonException)
                {
                    return OperationResult<AppData>.Fail("The file is not a valid encrypted data file.");
                }

                if (envelope is null)
                    return OperationResult<AppData>.Fail("The file is not a valid encrypted data file.");

                var decryptResult = EncryptionService.DecryptString(envelope, password);
                if (!decryptResult.Success)
                    return OperationResult<AppData>.Fail(
                        decryptResult.ErrorMessage ?? "Decryption failed.",
                        decryptResult.Warnings);

                string? dataJson = decryptResult.Data;
                if (string.IsNullOrWhiteSpace(dataJson))
                    return OperationResult<AppData>.Fail("The decrypted data is empty.");

                AppData? data;
                try
                {
                    data = JsonSerializer.Deserialize<AppData>(dataJson, s_dataJsonOptions);
                }
                catch (JsonException)
                {
                    return OperationResult<AppData>.Fail("The decrypted data is not valid application data.");
                }

                if (data is null)
                    return OperationResult<AppData>.Fail("The decrypted data is empty.");

                var dataValidation = DataValidationService.ValidateAndSanitizeAppData(data);
                if (!dataValidation.Success)
                    return OperationResult<AppData>.Fail(
                        dataValidation.ErrorMessage ?? "The decrypted data is invalid.",
                        dataValidation.Warnings);

                return OperationResult<AppData>.Ok(dataValidation.Data ?? data, dataValidation.Warnings);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SecureFileService.LoadEncrypted", ex);
                return OperationResult<AppData>.Fail($"Could not read the encrypted file: {ex.Message}");
            }
        }

        /// <summary>
        /// Determines whether a file should be treated as password-encrypted. Files with the
        /// .cmm extension always qualify; other files are sniffed for the envelope format
        /// marker within the first 512 bytes.
        /// </summary>
        public static bool IsEncryptedFile(string? filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return false;

            try
            {
                bool hasEncryptedExtension = string.Equals(
                    Path.GetExtension(filePath),
                    EncryptedFileExtension,
                    StringComparison.OrdinalIgnoreCase);
                if (hasEncryptedExtension)
                    return true;

                if (!File.Exists(filePath))
                    return false;

                using (var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] buffer = new byte[512];
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                        return false;

                    string header = Encoding.UTF8.GetString(buffer, 0, read);
                    return header.Contains(EncryptionService.ExpectedFormat, StringComparison.Ordinal)
                        || header.Contains(EncryptionService.LegacyFormatV1, StringComparison.Ordinal);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SecureFileService.IsEncryptedFile", ex);
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Temp file cleanup is best effort.
            }
        }
    }
}
