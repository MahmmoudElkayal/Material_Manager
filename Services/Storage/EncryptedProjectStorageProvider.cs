using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;

namespace ConstructionMaterialManager.Services.Storage
{
    public sealed class EncryptedProjectStorageProvider : IProjectStorageProvider
    {
        public string FormatName => "Encrypted Project";
        public string Extension => SecureFileService.EncryptedFileExtension;
        public string FileFilterEntry => "Encrypted Project (*.cmm)|*.cmm";
        public bool RequiresPassword => true;

        public bool CanLoad(string filePath) => SecureFileService.IsEncryptedFile(filePath);

        public OperationResult Save(AppData data, string filePath, string? password = null)
        {
            if (string.IsNullOrEmpty(password))
                return OperationResult.Fail("A password is required to encrypt the project file.");

            return SecureFileService.SaveEncrypted(data, filePath, password);
        }

        public OperationResult<AppData> Load(string filePath, string? password = null)
        {
            if (string.IsNullOrEmpty(password))
                return OperationResult<AppData>.Fail("A password is required to decrypt the project file.");

            return SecureFileService.LoadEncrypted(filePath, password);
        }
    }
}
