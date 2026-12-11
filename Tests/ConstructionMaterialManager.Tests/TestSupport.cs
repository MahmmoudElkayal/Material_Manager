using System.IO;
using System.Security.Cryptography;
using ConstructionMaterialManager.Security;

namespace ConstructionMaterialManager.Tests
{
    /// <summary>
    /// Shared helpers for tests that need isolated temporary storage.
    /// Nothing here ever touches the real %LocalAppData% application folder.
    /// </summary>
    internal static class TestSupport
    {
        public static string CreateTempDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "ConstructionMaterialManager.Tests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(path);
            return path;
        }

        public static void DeleteTempDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch (IOException)
            {
                // Cleanup is best effort.
            }
            catch (UnauthorizedAccessException)
            {
                // Cleanup is best effort.
            }
        }
    }

    /// <summary>
    /// Deterministic in-memory <see cref="IDataProtector"/> used so account storage can be
    /// exercised without relying on the Windows DPAPI store of the build machine.
    /// </summary>
    internal sealed class XorDataProtector : IDataProtector
    {
        private readonly byte[] _key;

        public XorDataProtector()
            : this(RandomNumberGenerator.GetBytes(32))
        {
        }

        public XorDataProtector(byte[] key)
        {
            _key = key.Length == 0 ? throw new ArgumentException("Key is required.", nameof(key)) : key;
        }

        public byte[] Protect(byte[] plaintext) => Transform(plaintext);

        public byte[] Unprotect(byte[] protectedBytes) => Transform(protectedBytes);

        private byte[] Transform(byte[] input)
        {
            ArgumentNullException.ThrowIfNull(input);

            byte[] output = new byte[input.Length];
            for (int i = 0; i < input.Length; i++)
            {
                output[i] = (byte)(input[i] ^ _key[i % _key.Length]);
            }

            return output;
        }
    }

    /// <summary>
    /// Controllable <see cref="TimeProvider"/> for deterministic lockout and expiration tests.
    /// </summary>
    internal sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeTimeProvider(DateTimeOffset? initialUtcNow = null)
        {
            _utcNow = initialUtcNow ?? new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
