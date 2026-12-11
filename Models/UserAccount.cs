using System;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Roles supported by the local authentication system.
    /// </summary>
    public enum UserRole
    {
        User = 0,
        Admin = 1
    }

    /// <summary>
    /// Represents a locally stored user account. Passwords are only ever stored as a
    /// salted PBKDF2 hash; the plaintext password is never persisted.
    /// </summary>
    public class UserAccount
    {
        public string Username { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string PasswordSalt { get; set; } = string.Empty;
        public int Iterations { get; set; }
        public UserRole Role { get; set; } = UserRole.User;
        public bool IsActive { get; set; } = true;
        public int FailedLoginAttempts { get; set; }
        public DateTime? LockoutUntilUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? LastLoginUtc { get; set; }
    }
}
