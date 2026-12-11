using System;
using System.Security.Cryptography;
using System.Text;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Versioned container describing how a payload was encrypted. The envelope only
    /// contains non-secret parameters; the key is always derived from the password.
    /// </summary>
    public sealed class EncryptedEnvelope
    {
        public string Format { get; set; } = EncryptionService.ExpectedFormat;
        public string Kdf { get; set; } = EncryptionService.ExpectedKdf;
        public int Iterations { get; set; } = PasswordHasher.DefaultIterations;
        public string Salt { get; set; } = string.Empty;
        public string Nonce { get; set; } = string.Empty;
        public string Tag { get; set; } = string.Empty;
        public string Ciphertext { get; set; } = string.Empty;
    }

    /// <summary>
    /// Password-based authenticated encryption (AES-256-GCM with PBKDF2-SHA256 key derivation).
    /// </summary>
    public static class EncryptionService
    {
        public const string ExpectedFormat = "CMM-ENC-V2";
        public const string LegacyFormatV1 = "CMM-ENC-V1";
        public const string ExpectedKdf = "PBKDF2-SHA256";
        public const int KeySizeBytes = 32;
        public const int NonceSizeBytes = 12;
        public const int TagSizeBytes = 16;
        public const int SaltSizeBytes = 16;

        private const int MinIterations = 10_000;
        private const int MaxIterations = 2_000_000;
        private const string DecryptionFailedMessage =
            "Decryption failed: incorrect password or the file has been tampered with.";

        private static readonly byte[] s_legacyAssociatedDataV1 = Encoding.UTF8.GetBytes(LegacyFormatV1);

        /// <summary>
        /// Encrypts a string using a password-derived key. Throws for invalid arguments;
        /// callers that need non-throwing behaviour should validate first.
        /// </summary>
        public static EncryptedEnvelope EncryptString(
            string plaintext,
            string password,
            int iterations = PasswordHasher.DefaultIterations)
        {
            ArgumentNullException.ThrowIfNull(plaintext);
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException("A non-empty password is required.", nameof(password));
            if (iterations < MinIterations)
                throw new ArgumentOutOfRangeException(nameof(iterations), iterations, $"Iterations must be at least {MinIterations}.");

            byte[] salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
            byte[] tag = new byte[TagSizeBytes];
            byte[]? key = null;
            byte[]? plaintextBytes = null;

            try
            {
                key = Rfc2898DeriveBytes.Pbkdf2(
                    password,
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    KeySizeBytes);

                plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
                byte[] ciphertext = new byte[plaintextBytes.Length];

                byte[] aad = BuildAssociatedDataV2(ExpectedFormat, ExpectedKdf, iterations);
                using (var aes = new AesGcm(key, TagSizeBytes))
                {
                    aes.Encrypt(nonce, plaintextBytes, ciphertext, tag, aad);
                }

                return new EncryptedEnvelope
                {
                    Iterations = iterations,
                    Salt = Convert.ToBase64String(salt),
                    Nonce = Convert.ToBase64String(nonce),
                    Tag = Convert.ToBase64String(tag),
                    Ciphertext = Convert.ToBase64String(ciphertext)
                };
            }
            finally
            {
                if (key is not null)
                    CryptographicOperations.ZeroMemory(key);
                if (plaintextBytes is not null)
                    CryptographicOperations.ZeroMemory(plaintextBytes);
            }
        }

        /// <summary>
        /// Decrypts an envelope produced by <see cref="EncryptString"/>. All malformed,
        /// tampered, or wrong-password cases return a failure result instead of throwing.
        /// </summary>
        public static OperationResult<string> DecryptString(EncryptedEnvelope? envelope, string? password)
        {
            if (envelope is null)
                return OperationResult<string>.Fail("No encrypted data was provided.");

            bool isV2 = string.Equals(envelope.Format, ExpectedFormat, StringComparison.Ordinal);
            bool isLegacyV1 = string.Equals(envelope.Format, LegacyFormatV1, StringComparison.Ordinal);
            if (!isV2 && !isLegacyV1)
                return OperationResult<string>.Fail("Unsupported encrypted file format.");
            if (!string.Equals(envelope.Kdf, ExpectedKdf, StringComparison.Ordinal))
                return OperationResult<string>.Fail("Unsupported key derivation function.");
            if (envelope.Iterations < MinIterations || envelope.Iterations > MaxIterations)
                return OperationResult<string>.Fail("Invalid key derivation iteration count.");
            if (string.IsNullOrEmpty(password))
                return OperationResult<string>.Fail("A password is required to decrypt the data.");

            byte[] salt;
            byte[] nonce;
            byte[] tag;
            byte[] ciphertext;

            try
            {
                salt = Convert.FromBase64String(envelope.Salt);
                nonce = Convert.FromBase64String(envelope.Nonce);
                tag = Convert.FromBase64String(envelope.Tag);
                ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            }
            catch (FormatException)
            {
                return OperationResult<string>.Fail(DecryptionFailedMessage);
            }

            if (salt.Length != SaltSizeBytes
                || nonce.Length != NonceSizeBytes
                || tag.Length != TagSizeBytes)
            {
                return OperationResult<string>.Fail(DecryptionFailedMessage);
            }

            byte[]? key = null;
            byte[]? plaintext = null;

            try
            {
                key = Rfc2898DeriveBytes.Pbkdf2(
                    password,
                    salt,
                    envelope.Iterations,
                    HashAlgorithmName.SHA256,
                    KeySizeBytes);

                plaintext = new byte[ciphertext.Length];

                byte[] aad = isV2
                    ? BuildAssociatedDataV2(envelope.Format, envelope.Kdf, envelope.Iterations)
                    : s_legacyAssociatedDataV1;

                using (var aes = new AesGcm(key, TagSizeBytes))
                {
                    aes.Decrypt(nonce, ciphertext, tag, plaintext, aad);
                }

                return OperationResult<string>.Ok(Encoding.UTF8.GetString(plaintext));
            }
            catch (AuthenticationTagMismatchException)
            {
                return OperationResult<string>.Fail(DecryptionFailedMessage);
            }
            catch (CryptographicException)
            {
                return OperationResult<string>.Fail(DecryptionFailedMessage);
            }
            catch (FormatException)
            {
                return OperationResult<string>.Fail(DecryptionFailedMessage);
            }
            finally
            {
                if (key is not null)
                    CryptographicOperations.ZeroMemory(key);
                if (plaintext is not null)
                    CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        private static byte[] BuildAssociatedDataV2(string format, string kdf, int iterations)
        {
            return Encoding.UTF8.GetBytes($"{format}|{kdf}|{iterations}");
        }
    }
}
