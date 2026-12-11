using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IPasswordHasher
    {
        OperationResult ValidatePasswordPolicy(string? password);
        (string HashBase64, string SaltBase64, int Iterations) HashPassword(
            string password,
            int iterations = PasswordHasher.DefaultIterations);
        bool VerifyPassword(
            string? password,
            string? expectedHashBase64,
            string? saltBase64,
            int iterations);
    }

    public interface IEncryptionService
    {
        EncryptedEnvelope EncryptString(
            string plaintext,
            string password,
            int iterations = PasswordHasher.DefaultIterations);
        OperationResult<string> DecryptString(EncryptedEnvelope? envelope, string? password);
    }
}
