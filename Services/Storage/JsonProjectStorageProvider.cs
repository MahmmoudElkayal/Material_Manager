using System;
using System.IO;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;

namespace ConstructionMaterialManager.Services.Storage
{
    public sealed class JsonProjectStorageProvider : IProjectStorageProvider
    {
        public string FormatName => "JSON Data";
        public string Extension => ".json";
        public string FileFilterEntry => "JSON Data (*.json)|*.json";
        public bool RequiresPassword => false;

        public bool CanLoad(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return false;

            return string.Equals(Path.GetExtension(filePath), Extension, StringComparison.OrdinalIgnoreCase)
                && !SecureFileService.IsEncryptedFile(filePath);
        }

        public OperationResult Save(AppData data, string filePath, string? password = null)
        {
            return FileHelper.SaveToJson(data, filePath);
        }

        public OperationResult<AppData> Load(string filePath, string? password = null)
        {
            return FileHelper.LoadFromJson(filePath);
        }
    }
}
