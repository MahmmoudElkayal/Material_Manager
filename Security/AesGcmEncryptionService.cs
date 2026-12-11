using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Instance adapter for AES-256-GCM authenticated encryption.
    /// </summary>
    public sealed class AesGcmEncryptionService : IEncryptionService
    {
        public EncryptedEnvelope EncryptString(
            string plaintext,
            string password,
            int iterations = PasswordHasher.DefaultIterations)
        {
            return EncryptionService.EncryptString(plaintext, password, iterations);
        }

        public OperationResult<string> DecryptString(EncryptedEnvelope? envelope, string? password)
        {
            return EncryptionService.DecryptString(envelope, password);
        }
    }
}
