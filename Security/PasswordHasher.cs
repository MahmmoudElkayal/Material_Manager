using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Password policy enforcement and PBKDF2-SHA256 password hashing/verification.
    /// </summary>
    public static class PasswordHasher
    {
        public const int DefaultIterations = 310_000;
        public const int SaltSizeBytes = 16;
        public const int HashSizeBytes = 32;
        public const int MinPasswordLength = 8;
        public const int MaxPasswordLength = 128;

        private const int MinIterations = 10_000;
        private const int MaxIterations = 2_000_000;

        /// <summary>
        /// Validates that a password meets the minimum policy: 8-128 characters with at
        /// least one uppercase letter, one lowercase letter, and one ASCII digit.
        /// </summary>
        public static OperationResult ValidatePasswordPolicy(string? password)
        {
            if (string.IsNullOrEmpty(password))
                return OperationResult.Fail("Password is required.");

            var problems = new List<string>();

            if (password.Length < MinPasswordLength)
                problems.Add($"at least {MinPasswordLength} characters");
            if (password.Length > MaxPasswordLength)
                problems.Add($"at most {MaxPasswordLength} characters");

            bool hasUpper = false;
            bool hasLower = false;
            bool hasDigit = false;

            foreach (char c in password)
            {
                if (char.IsUpper(c)) hasUpper = true;
                else if (char.IsLower(c)) hasLower = true;
                else if (c is >= '0' and <= '9') hasDigit = true;
            }

            if (!hasUpper) problems.Add("at least one uppercase letter");
            if (!hasLower) problems.Add("at least one lowercase letter");
            if (!hasDigit) problems.Add("at least one digit");

            if (problems.Count > 0)
                return OperationResult.Fail("Password requirements not met: " + string.Join("; ", problems) + ".");

            return OperationResult.Ok();
        }

        /// <summary>
        /// Hashes a password with PBKDF2-SHA256 using a fresh cryptographically random salt.
        /// </summary>
        public static (string HashBase64, string SaltBase64, int Iterations) HashPassword(
            string password,
            int iterations = DefaultIterations)
        {
            ArgumentNullException.ThrowIfNull(password);
            if (iterations < MinIterations)
                throw new ArgumentOutOfRangeException(nameof(iterations), iterations, $"Iterations must be at least {MinIterations}.");

            byte[] salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
            byte[]? passwordBytes = null;
            byte[]? derivedKey = null;

            try
            {
                passwordBytes = Encoding.UTF8.GetBytes(password);
                derivedKey = Rfc2898DeriveBytes.Pbkdf2(
                    passwordBytes,
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    HashSizeBytes);

                return (Convert.ToBase64String(derivedKey), Convert.ToBase64String(salt), iterations);
            }
            finally
            {
                if (passwordBytes is not null)
                    CryptographicOperations.ZeroMemory(passwordBytes);
                if (derivedKey is not null)
                    CryptographicOperations.ZeroMemory(derivedKey);
            }
        }

        /// <summary>
        /// Verifies a password against a previously stored PBKDF2 hash using a
        /// constant-time comparison. Returns false for any malformed input.
        /// </summary>
        public static bool VerifyPassword(string? password, string? expectedHashBase64, string? saltBase64, int iterations)
        {
            if (string.IsNullOrEmpty(password)
                || string.IsNullOrEmpty(expectedHashBase64)
                || string.IsNullOrEmpty(saltBase64))
            {
                return false;
            }

            if (iterations < MinIterations || iterations > MaxIterations)
                return false;

            byte[] salt;
            byte[] expectedHash;

            try
            {
                salt = Convert.FromBase64String(saltBase64);
                expectedHash = Convert.FromBase64String(expectedHashBase64);
            }
            catch (FormatException)
            {
                return false;
            }

            if (salt.Length != SaltSizeBytes || expectedHash.Length != HashSizeBytes)
                return false;

            byte[]? passwordBytes = null;
            byte[]? derivedKey = null;

            try
            {
                passwordBytes = Encoding.UTF8.GetBytes(password);
                derivedKey = Rfc2898DeriveBytes.Pbkdf2(
                    passwordBytes,
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    HashSizeBytes);

                return CryptographicOperations.FixedTimeEquals(derivedKey, expectedHash);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (CryptographicException)
            {
                return false;
            }
            finally
            {
                if (passwordBytes is not null)
                    CryptographicOperations.ZeroMemory(passwordBytes);
                if (derivedKey is not null)
                    CryptographicOperations.ZeroMemory(derivedKey);
            }
        }
    }
}
