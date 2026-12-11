using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Instance adapter for PBKDF2-SHA256 password hashing and policy validation.
    /// </summary>
    public sealed class Pbkdf2PasswordHasher : IPasswordHasher
    {
        public OperationResult ValidatePasswordPolicy(string? password)
        {
            return PasswordHasher.ValidatePasswordPolicy(password);
        }

        public (string HashBase64, string SaltBase64, int Iterations) HashPassword(
            string password,
            int iterations = PasswordHasher.DefaultIterations)
        {
            return PasswordHasher.HashPassword(password, iterations);
        }

        public bool VerifyPassword(
            string? password,
            string? expectedHashBase64,
            string? saltBase64,
            int iterations)
        {
            return PasswordHasher.VerifyPassword(password, expectedHashBase64, saltBase64, iterations);
        }
    }
}
