using System.Security.Cryptography;
using System.Text;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class SecurityCryptoTests
    {
        private const int TestIterations = 10_000;

        // -------------------------------------------------------------- password policy

        [Fact]
        public void ValidatePasswordPolicy_RejectsNullAndEmpty()
        {
            Assert.False(PasswordHasher.ValidatePasswordPolicy(null).Success);
            Assert.False(PasswordHasher.ValidatePasswordPolicy(string.Empty).Success);
        }

        [Theory]
        [InlineData("Abc1234")]      // 7 characters
        [InlineData("Ab1")]          // too short
        public void ValidatePasswordPolicy_RejectsShortPasswords(string password)
        {
            OperationResult result = PasswordHasher.ValidatePasswordPolicy(password);

            Assert.False(result.Success);
            Assert.Contains("at least 8 characters", result.ErrorMessage);
        }

        [Fact]
        public void ValidatePasswordPolicy_RejectsPasswordsLongerThan128Characters()
        {
            string password = "Ab1" + new string('x', 126);

            OperationResult result = PasswordHasher.ValidatePasswordPolicy(password);

            Assert.Equal(129, password.Length);
            Assert.False(result.Success);
            Assert.Contains("at most 128 characters", result.ErrorMessage);
        }

        [Theory]
        [InlineData("abcdefg1")]
        [InlineData("alllower123")]
        public void ValidatePasswordPolicy_RejectsMissingUppercase(string password)
        {
            OperationResult result = PasswordHasher.ValidatePasswordPolicy(password);

            Assert.False(result.Success);
            Assert.Contains("uppercase", result.ErrorMessage);
        }

        [Theory]
        [InlineData("ABCDEFG1")]
        [InlineData("ALLUPPER123")]
        public void ValidatePasswordPolicy_RejectsMissingLowercase(string password)
        {
            OperationResult result = PasswordHasher.ValidatePasswordPolicy(password);

            Assert.False(result.Success);
            Assert.Contains("lowercase", result.ErrorMessage);
        }

        [Theory]
        [InlineData("Abcdefgh")]
        [InlineData("NoDigitsHere")]
        public void ValidatePasswordPolicy_RejectsMissingDigit(string password)
        {
            OperationResult result = PasswordHasher.ValidatePasswordPolicy(password);

            Assert.False(result.Success);
            Assert.Contains("digit", result.ErrorMessage);
        }

        [Theory]
        [InlineData("Admin123!")]
        [InlineData("Str0ngPassw0rd")]
        [InlineData("Aa1aaaaa")]
        public void ValidatePasswordPolicy_AcceptsStrongPasswords(string password)
        {
            OperationResult result = PasswordHasher.ValidatePasswordPolicy(password);

            Assert.True(result.Success, result.ErrorMessage);
        }

        // ------------------------------------------------------------ password hashing

        [Fact]
        public void HashPassword_AndVerifyPassword_Roundtrip()
        {
            const string password = "Str0ngPass1";

            (string hash, string salt, int iterations) = PasswordHasher.HashPassword(
                password, TestIterations);

            Assert.Equal(TestIterations, iterations);
            Assert.True(PasswordHasher.VerifyPassword(password, hash, salt, iterations));
            Assert.False(PasswordHasher.VerifyPassword("WrongPass2", hash, salt, iterations));
        }

        [Fact]
        public void HashPassword_UsesFreshSaltAndProducesDifferentHashes()
        {
            const string password = "Str0ngPass1";

            (string firstHash, string firstSalt, _) = PasswordHasher.HashPassword(
                password, TestIterations);
            (string secondHash, string secondSalt, _) = PasswordHasher.HashPassword(
                password, TestIterations);

            Assert.NotEqual(firstSalt, secondSalt);
            Assert.NotEqual(firstHash, secondHash);
            Assert.True(PasswordHasher.VerifyPassword(password, firstHash, firstSalt, TestIterations));
            Assert.True(PasswordHasher.VerifyPassword(password, secondHash, secondSalt, TestIterations));
        }

        [Fact]
        public void HashPassword_RejectsIterationsBelowMinimum()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                PasswordHasher.HashPassword("Str0ngPass1", 9_999));
        }

        [Fact]
        public void VerifyPassword_RejectsMissingInputs()
        {
            (string hash, string salt, int iterations) = PasswordHasher.HashPassword(
                "Str0ngPass1", TestIterations);

            Assert.False(PasswordHasher.VerifyPassword(null, hash, salt, iterations));
            Assert.False(PasswordHasher.VerifyPassword(string.Empty, hash, salt, iterations));
            Assert.False(PasswordHasher.VerifyPassword("Str0ngPass1", null, salt, iterations));
            Assert.False(PasswordHasher.VerifyPassword("Str0ngPass1", hash, null, iterations));
        }

        [Fact]
        public void VerifyPassword_RejectsMalformedBase64WithoutThrowing()
        {
            (_, string salt, int iterations) = PasswordHasher.HashPassword(
                "Str0ngPass1", TestIterations);

            Assert.False(PasswordHasher.VerifyPassword(
                "Str0ngPass1", "not-valid-base64!!!", salt, iterations));
            Assert.False(PasswordHasher.VerifyPassword(
                "Str0ngPass1", "AAAA", "also-not-base64!!!", iterations));
        }

        [Fact]
        public void VerifyPassword_RejectsInvalidSaltOrHashLength()
        {
            (string hash, _, int iterations) = PasswordHasher.HashPassword(
                "Str0ngPass1", TestIterations);
            string shortSalt = Convert.ToBase64String(new byte[8]);
            string shortHash = Convert.ToBase64String(new byte[8]);

            Assert.False(PasswordHasher.VerifyPassword("Str0ngPass1", hash, shortSalt, iterations));
            Assert.False(PasswordHasher.VerifyPassword("Str0ngPass1", shortHash, shortSalt, iterations));
        }

        [Theory]
        [InlineData(9_999)]
        [InlineData(2_000_001)]
        [InlineData(0)]
        [InlineData(-1)]
        public void VerifyPassword_RejectsOutOfRangeIterations(int iterations)
        {
            (string hash, string salt, _) = PasswordHasher.HashPassword(
                "Str0ngPass1", TestIterations);

            Assert.False(PasswordHasher.VerifyPassword("Str0ngPass1", hash, salt, iterations));
        }

        // ------------------------------------------------------------ symmetric crypto

        [Fact]
        public void EncryptString_AndDecryptString_RoundtripUnicode()
        {
            const string plaintext = "Hello, مرحبا! ∑ 42 — symbols & tabs\tand newline\nend";
            const string password = "Encrypt1!Pass";

            EncryptedEnvelope envelope = EncryptionService.EncryptString(
                plaintext, password, TestIterations);
            OperationResult<string> result = EncryptionService.DecryptString(envelope, password);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(plaintext, result.Data);
            Assert.Equal(EncryptionService.ExpectedFormat, envelope.Format);
            Assert.Equal(EncryptionService.ExpectedKdf, envelope.Kdf);
            Assert.Equal(TestIterations, envelope.Iterations);
        }

        [Fact]
        public void DecryptString_FailsWithWrongPasswordWithoutLeakingPlaintext()
        {
            const string plaintext = "Top secret material list";
            EncryptedEnvelope envelope = EncryptionService.EncryptString(
                plaintext, "Correct1!Pass", TestIterations);

            OperationResult<string> result = EncryptionService.DecryptString(
                envelope, "Wrong1!Pass");

            Assert.False(result.Success);
            Assert.Contains("Decryption failed", result.ErrorMessage);
            Assert.DoesNotContain(plaintext, result.ErrorMessage);
            Assert.Null(result.Data);
        }

        [Fact]
        public void DecryptString_FailsCleanlyWhenPayloadFieldsAreTampered()
        {
            const string plaintext = "Sensitive payload";
            const string password = "Correct1!Pass";
            EncryptedEnvelope original = EncryptionService.EncryptString(
                plaintext, password, TestIterations);

            var tamperings = new List<Action<EncryptedEnvelope>>
            {
                e => e.Ciphertext = FlipBase64Byte(e.Ciphertext),
                e => e.Nonce = FlipBase64Byte(e.Nonce),
                e => e.Tag = FlipBase64Byte(e.Tag),
                e => e.Salt = FlipBase64Byte(e.Salt)
            };

            foreach (Action<EncryptedEnvelope> tamper in tamperings)
            {
                EncryptedEnvelope copy = Clone(original);
                tamper(copy);

                OperationResult<string> result = EncryptionService.DecryptString(copy, password);

                Assert.False(result.Success);
                Assert.Contains("Decryption failed", result.ErrorMessage);
                Assert.DoesNotContain(plaintext, result.ErrorMessage);
            }
        }

        [Fact]
        public void DecryptString_RejectsUnsupportedFormatAndKdfHeaders()
        {
            EncryptedEnvelope envelope = EncryptionService.EncryptString(
                "Payload", "Correct1!Pass", TestIterations);

            EncryptedEnvelope badFormat = Clone(envelope);
            badFormat.Format = "CMM-ENC-V99";

            EncryptedEnvelope badKdf = Clone(envelope);
            badKdf.Kdf = "SCRYPT";

            OperationResult<string> formatResult = EncryptionService.DecryptString(
                badFormat, "Correct1!Pass");
            OperationResult<string> kdfResult = EncryptionService.DecryptString(
                badKdf, "Correct1!Pass");

            Assert.False(formatResult.Success);
            Assert.Contains("format", formatResult.ErrorMessage);
            Assert.False(kdfResult.Success);
            Assert.Contains("key derivation", kdfResult.ErrorMessage);
        }

        [Fact]
        public void DecryptString_DetectsDowngradeOrHeaderTamperingInV2()
        {
            const string password = "Correct1!Pass";
            EncryptedEnvelope envelope = EncryptionService.EncryptString(
                "Sensitive header-bound data", password, TestIterations);

            EncryptedEnvelope downgraded = Clone(envelope);
            downgraded.Format = EncryptionService.LegacyFormatV1;

            OperationResult<string> downgradeResult = EncryptionService.DecryptString(
                downgraded, password);

            Assert.False(downgradeResult.Success);
            Assert.Contains("Decryption failed", downgradeResult.ErrorMessage);
        }

        [Fact]
        public void DecryptString_SupportsLegacyV1EnvelopeBackwardCompatibly()
        {
            const string plaintext = "Legacy V1 project payload";
            const string password = "Legacy1!Pass";

            byte[] salt = RandomNumberGenerator.GetBytes(EncryptionService.SaltSizeBytes);
            byte[] nonce = RandomNumberGenerator.GetBytes(EncryptionService.NonceSizeBytes);
            byte[] tag = new byte[EncryptionService.TagSizeBytes];
            byte[] key = Rfc2898DeriveBytes.Pbkdf2(
                password, salt, TestIterations, HashAlgorithmName.SHA256, EncryptionService.KeySizeBytes);
            byte[] ptBytes = Encoding.UTF8.GetBytes(plaintext);
            byte[] ctBytes = new byte[ptBytes.Length];

            using (var aes = new AesGcm(key, EncryptionService.TagSizeBytes))
            {
                aes.Encrypt(nonce, ptBytes, ctBytes, tag, Encoding.UTF8.GetBytes(EncryptionService.LegacyFormatV1));
            }

            var v1Envelope = new EncryptedEnvelope
            {
                Format = EncryptionService.LegacyFormatV1,
                Kdf = EncryptionService.ExpectedKdf,
                Iterations = TestIterations,
                Salt = Convert.ToBase64String(salt),
                Nonce = Convert.ToBase64String(nonce),
                Tag = Convert.ToBase64String(tag),
                Ciphertext = Convert.ToBase64String(ctBytes)
            };

            OperationResult<string> result = EncryptionService.DecryptString(v1Envelope, password);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(plaintext, result.Data);
        }

        [Fact]
        public void DecryptString_RejectsInvalidArguments()
        {
            EncryptedEnvelope envelope = EncryptionService.EncryptString(
                "Payload", "Correct1!Pass", TestIterations);

            Assert.False(EncryptionService.DecryptString(null, "Correct1!Pass").Success);
            Assert.False(EncryptionService.DecryptString(envelope, null).Success);
            Assert.False(EncryptionService.DecryptString(envelope, string.Empty).Success);
        }

        [Fact]
        public void EncryptString_RejectsMissingPassword()
        {
            Assert.Throws<ArgumentNullException>(() =>
                EncryptionService.EncryptString(null!, "Correct1!Pass", TestIterations));
            Assert.Throws<ArgumentException>(() =>
                EncryptionService.EncryptString("Payload", string.Empty, TestIterations));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                EncryptionService.EncryptString("Payload", "Correct1!Pass", 9_999));
        }

        private static EncryptedEnvelope Clone(EncryptedEnvelope source)
        {
            return new EncryptedEnvelope
            {
                Format = source.Format,
                Kdf = source.Kdf,
                Iterations = source.Iterations,
                Salt = source.Salt,
                Nonce = source.Nonce,
                Tag = source.Tag,
                Ciphertext = source.Ciphertext
            };
        }

        private static string FlipBase64Byte(string base64)
        {
            byte[] bytes = Convert.FromBase64String(base64);
            Assert.NotEmpty(bytes);
            bytes[0] ^= 0xFF;
            return Convert.ToBase64String(bytes);
        }
    }
}
