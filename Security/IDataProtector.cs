namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Abstraction over OS-provided data protection so that components such as
    /// <see cref="AuthService"/> can be tested with an in-memory implementation.
    /// </summary>
    public interface IDataProtector
    {
        /// <summary>
        /// Encrypts the supplied bytes so that only the current user can read them back.
        /// </summary>
        byte[] Protect(byte[] plaintext);

        /// <summary>
        /// Reverses <see cref="Protect"/>.
        /// </summary>
        byte[] Unprotect(byte[] protectedBytes);
    }
}
