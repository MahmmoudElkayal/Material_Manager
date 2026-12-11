using System;
using System.Security.Cryptography;
using System.Text;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Windows DPAPI implementation of <see cref="IDataProtector"/>. Data is scoped to the
    /// current Windows user, so the protected user store cannot be read by other accounts.
    /// </summary>
    public sealed class DpapiDataProtector : IDataProtector
    {
        private static readonly byte[] s_entropy =
            Encoding.UTF8.GetBytes("ConstructionMaterialManager.Users.v1");

        public byte[] Protect(byte[] plaintext)
        {
            ArgumentNullException.ThrowIfNull(plaintext);
            return ProtectedData.Protect(plaintext, s_entropy, DataProtectionScope.CurrentUser);
        }

        public byte[] Unprotect(byte[] protectedBytes)
        {
            ArgumentNullException.ThrowIfNull(protectedBytes);
            return ProtectedData.Unprotect(protectedBytes, s_entropy, DataProtectionScope.CurrentUser);
        }
    }
}
