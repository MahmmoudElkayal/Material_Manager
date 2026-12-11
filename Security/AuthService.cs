using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Manages local user accounts: initial admin creation, sign-in, lockout handling,
    /// role changes, and password management. The user store is DPAPI-protected and
    /// written atomically. Passwords are only stored as salted PBKDF2 hashes, and the
    /// public account views never expose hash material.
    /// </summary>
    public sealed class AuthService
    {
        public const int MaxFailedAttempts = 5;
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

        private const int MinUsernameLength = 3;
        private const int MaxUsernameLength = 32;
        private const string AdminRequiredMessage = "Administrator privileges are required for this action.";

        private static readonly JsonSerializerOptions s_jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = false
        };

        private readonly string _storageFilePath;
        private readonly IDataProtector _protector;
        private readonly AuditService? _auditService;
        private readonly List<UserAccount> _users = new List<UserAccount>();

        private string? _currentUsername;
        private UserAccount? _currentUserView;

        public AuthService(
            string? storageFilePath = null,
            IDataProtector? protector = null,
            AuditService? auditService = null)
        {
            _storageFilePath = string.IsNullOrWhiteSpace(storageFilePath)
                ? AppPaths.UsersFilePath
                : storageFilePath;
            _protector = protector ?? new DpapiDataProtector();
            _auditService = auditService;

            LoadUsers();
        }

        /// <summary>
        /// A non-secret snapshot of the signed-in account, or null when signed out.
        /// </summary>
        public UserAccount? CurrentUser
        {
            get
            {
                UserAccount? view = _currentUserView;
                return view is null ? null : SanitizeClone(view);
            }
        }

        public bool IsAdmin
        {
            get
            {
                UserAccount? user = CurrentUser;
                return user is not null && user.IsActive && user.Role == UserRole.Admin;
            }
        }

        public bool HasAnyUsers => _users.Count > 0;

        /// <summary>
        /// Validates a username: 3-32 characters using only letters, digits, '_', '-', '.'.
        /// </summary>
        public static OperationResult ValidateUsername(string? username)
        {
            if (string.IsNullOrWhiteSpace(username))
                return OperationResult.Fail("Username is required.");

            string trimmed = username.Trim();

            if (trimmed.Length < MinUsernameLength || trimmed.Length > MaxUsernameLength)
                return OperationResult.Fail(
                    $"Username must be between {MinUsernameLength} and {MaxUsernameLength} characters long.");

            foreach (char c in trimmed)
            {
                if (!char.IsLetterOrDigit(c) && c != '_' && c != '-' && c != '.')
                    return OperationResult.Fail("Username may only contain letters, digits, '_', '-', and '.'.");
            }

            return OperationResult.Ok();
        }

        /// <summary>
        /// Creates the first administrator account. Only valid when no users exist yet.
        /// </summary>
        public OperationResult<UserAccount> CreateInitialAdmin(string username, string password)
        {
            if (HasAnyUsers)
                return OperationResult<UserAccount>.Fail("An administrator account already exists.");

            var usernameValidation = ValidateUsername(username);
            if (!usernameValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    usernameValidation.ErrorMessage ?? "Invalid username.",
                    usernameValidation.Warnings);

            var passwordValidation = PasswordHasher.ValidatePasswordPolicy(password);
            if (!passwordValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    passwordValidation.ErrorMessage ?? "Invalid password.",
                    passwordValidation.Warnings);

            var (hash, salt, iterations) = PasswordHasher.HashPassword(password);
            var admin = new UserAccount
            {
                Username = username.Trim(),
                PasswordHash = hash,
                PasswordSalt = salt,
                Iterations = iterations,
                Role = UserRole.Admin,
                IsActive = true
            };

            _users.Add(admin);

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                _users.Remove(admin);
                return OperationResult<UserAccount>.Fail(
                    saveResult.ErrorMessage ?? "Could not save the administrator account.",
                    saveResult.Warnings);
            }

            _currentUsername = admin.Username;
            _currentUserView = SanitizeClone(admin);
            Audit("INITIAL_ADMIN_CREATED", admin.Username);

            return OperationResult<UserAccount>.Ok(SanitizeClone(admin));
        }

        /// <summary>
        /// Authenticates a user, applying lockout after repeated failures.
        /// </summary>
        public OperationResult<UserAccount> Login(string username, string password)
        {
            UserAccount? user = FindUser(username);

            if (user is null)
            {
                AuditFor(username, "LOGIN_FAILED", "Unknown username.");
                return OperationResult<UserAccount>.Fail("Invalid username or password.");
            }

            if (!user.IsActive)
            {
                AuditFor(username, "LOGIN_BLOCKED", "Account is deactivated.");
                return OperationResult<UserAccount>.Fail("Account is deactivated. Contact an administrator.");
            }

            DateTime now = DateTime.UtcNow;

            if (user.LockoutUntilUtc is DateTime lockoutUntil && lockoutUntil > now)
            {
                int remainingMinutes = (int)Math.Ceiling((lockoutUntil - now).TotalMinutes);
                if (remainingMinutes < 1)
                    remainingMinutes = 1;

                AuditFor(username, "LOGIN_BLOCKED", "Account is locked out.");
                return OperationResult<UserAccount>.Fail(
                    $"Account is locked. Try again in {remainingMinutes} minute(s).");
            }

            if (!PasswordHasher.VerifyPassword(password, user.PasswordHash, user.PasswordSalt, user.Iterations))
            {
                user.FailedLoginAttempts++;

                string failureMessage;
                if (user.FailedLoginAttempts >= MaxFailedAttempts)
                {
                    user.LockoutUntilUtc = now.Add(LockoutDuration);
                    failureMessage =
                        $"Too many failed sign-in attempts. The account is locked for {LockoutDuration.TotalMinutes:0} minutes.";
                }
                else
                {
                    failureMessage = "Invalid username or password.";
                }

                SaveUsers();
                AuditFor(username, "LOGIN_FAILED", $"Failed attempt {user.FailedLoginAttempts}.");

                return OperationResult<UserAccount>.Fail(failureMessage);
            }

            user.FailedLoginAttempts = 0;
            user.LockoutUntilUtc = null;
            user.LastLoginUtc = now;
            SaveUsers();

            _currentUsername = user.Username;
            _currentUserView = SanitizeClone(user);

            AuditFor(user.Username, "LOGIN_SUCCESS", user.Username);

            return OperationResult<UserAccount>.Ok(SanitizeClone(user));
        }

        /// <summary>
        /// Signs the current user out and records the event.
        /// </summary>
        public void Logout()
        {
            if (_currentUsername is null)
                return;

            Audit("LOGOUT", _currentUsername);
            _currentUsername = null;
            _currentUserView = null;
        }

        /// <summary>
        /// Changes the signed-in user's password after verifying the current one.
        /// </summary>
        public OperationResult ChangePassword(string currentPassword, string newPassword)
        {
            UserAccount? user = GetCurrentUserInternal();
            if (user is null)
                return OperationResult.Fail("You must be signed in to change your password.");

            if (!PasswordHasher.VerifyPassword(currentPassword, user.PasswordHash, user.PasswordSalt, user.Iterations))
            {
                Audit("PASSWORD_CHANGE_FAILED", user.Username);
                return OperationResult.Fail("Current password is incorrect.");
            }

            var policyValidation = PasswordHasher.ValidatePasswordPolicy(newPassword);
            if (!policyValidation.Success)
                return OperationResult.Fail(
                    policyValidation.ErrorMessage ?? "Invalid password.",
                    policyValidation.Warnings);

            if (PasswordHasher.VerifyPassword(newPassword, user.PasswordHash, user.PasswordSalt, user.Iterations))
                return OperationResult.Fail("New password must be different from the current password.");

            string previousHash = user.PasswordHash;
            string previousSalt = user.PasswordSalt;
            int previousIterations = user.Iterations;

            var (hash, salt, iterations) = PasswordHasher.HashPassword(newPassword);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            user.Iterations = iterations;

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                user.PasswordHash = previousHash;
                user.PasswordSalt = previousSalt;
                user.Iterations = previousIterations;
                return saveResult;
            }

            Audit("PASSWORD_CHANGED", user.Username);
            return OperationResult.Ok();
        }

        /// <summary>
        /// Creates a new account. Requires administrator privileges.
        /// </summary>
        public OperationResult<UserAccount> CreateUser(string username, string password, UserRole role)
        {
            var denied = EnsureAdmin<UserAccount>(nameof(CreateUser));
            if (denied is not null)
                return denied;

            var usernameValidation = ValidateUsername(username);
            if (!usernameValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    usernameValidation.ErrorMessage ?? "Invalid username.",
                    usernameValidation.Warnings);

            if (FindUser(username) is not null)
                return OperationResult<UserAccount>.Fail("A user with that username already exists.");

            if (!Enum.IsDefined(role))
                return OperationResult<UserAccount>.Fail("Invalid user role.");

            var passwordValidation = PasswordHasher.ValidatePasswordPolicy(password);
            if (!passwordValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    passwordValidation.ErrorMessage ?? "Invalid password.",
                    passwordValidation.Warnings);

            var (hash, salt, iterations) = PasswordHasher.HashPassword(password);
            var user = new UserAccount
            {
                Username = username.Trim(),
                PasswordHash = hash,
                PasswordSalt = salt,
                Iterations = iterations,
                Role = role,
                IsActive = true
            };

            _users.Add(user);

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                _users.Remove(user);
                return OperationResult<UserAccount>.Fail(
                    saveResult.ErrorMessage ?? "Could not save the user account.",
                    saveResult.Warnings);
            }

            Audit("USER_CREATED", user.Username, role.ToString());
            return OperationResult<UserAccount>.Ok(SanitizeClone(user));
        }

        /// <summary>
        /// Activates or deactivates an account. Requires administrator privileges.
        /// </summary>
        public OperationResult SetUserActive(string username, bool isActive)
        {
            var denied = EnsureAdmin(nameof(SetUserActive));
            if (denied is not null)
                return denied;

            UserAccount? user = FindUser(username);
            if (user is null)
                return OperationResult.Fail("User not found.");

            if (user.IsActive == isActive)
                return OperationResult.Ok();

            if (!isActive)
            {
                if (IsCurrentUser(user))
                    return OperationResult.Fail("You cannot deactivate your own account.");

                if (user.Role == UserRole.Admin && user.IsActive && CountActiveAdmins() <= 1)
                    return OperationResult.Fail("Cannot deactivate the last active administrator.");
            }

            bool previousState = user.IsActive;
            user.IsActive = isActive;

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                user.IsActive = previousState;
                return saveResult;
            }

            Audit(isActive ? "USER_ACTIVATED" : "USER_DEACTIVATED", user.Username);
            RefreshCurrentUserView();
            return OperationResult.Ok();
        }

        /// <summary>
        /// Changes a user's role. Requires administrator privileges and protects the last admin.
        /// </summary>
        public OperationResult SetUserRole(string username, UserRole role)
        {
            var denied = EnsureAdmin(nameof(SetUserRole));
            if (denied is not null)
                return denied;

            UserAccount? user = FindUser(username);
            if (user is null)
                return OperationResult.Fail("User not found.");

            if (!Enum.IsDefined(role))
                return OperationResult.Fail("Invalid user role.");

            if (user.Role == role)
                return OperationResult.Ok();

            if (role != UserRole.Admin
                && user.Role == UserRole.Admin
                && user.IsActive
                && CountActiveAdmins() <= 1)
            {
                return OperationResult.Fail("Cannot demote the last active administrator.");
            }

            UserRole previousRole = user.Role;
            user.Role = role;

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                user.Role = previousRole;
                return saveResult;
            }

            Audit("USER_ROLE_CHANGED", user.Username, $"{previousRole} -> {role}");
            RefreshCurrentUserView();
            return OperationResult.Ok();
        }

        /// <summary>
        /// Resets a user's password without knowing the old one. Requires administrator privileges.
        /// </summary>
        public OperationResult ResetUserPassword(string username, string newPassword)
        {
            var denied = EnsureAdmin(nameof(ResetUserPassword));
            if (denied is not null)
                return denied;

            UserAccount? user = FindUser(username);
            if (user is null)
                return OperationResult.Fail("User not found.");

            var policyValidation = PasswordHasher.ValidatePasswordPolicy(newPassword);
            if (!policyValidation.Success)
                return OperationResult.Fail(
                    policyValidation.ErrorMessage ?? "Invalid password.",
                    policyValidation.Warnings);

            string previousHash = user.PasswordHash;
            string previousSalt = user.PasswordSalt;
            int previousIterations = user.Iterations;
            int previousFailedAttempts = user.FailedLoginAttempts;
            DateTime? previousLockout = user.LockoutUntilUtc;

            var (hash, salt, iterations) = PasswordHasher.HashPassword(newPassword);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            user.Iterations = iterations;
            user.FailedLoginAttempts = 0;
            user.LockoutUntilUtc = null;

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                user.PasswordHash = previousHash;
                user.PasswordSalt = previousSalt;
                user.Iterations = previousIterations;
                user.FailedLoginAttempts = previousFailedAttempts;
                user.LockoutUntilUtc = previousLockout;
                return saveResult;
            }

            Audit("PASSWORD_RESET", user.Username);
            return OperationResult.Ok();
        }

        /// <summary>
        /// Clears a user's failed-attempt counter and lockout. Requires administrator privileges.
        /// </summary>
        public OperationResult UnlockUser(string username)
        {
            var denied = EnsureAdmin(nameof(UnlockUser));
            if (denied is not null)
                return denied;

            UserAccount? user = FindUser(username);
            if (user is null)
                return OperationResult.Fail("User not found.");

            if (user.FailedLoginAttempts == 0 && user.LockoutUntilUtc is null)
                return OperationResult.Ok();

            int previousFailedAttempts = user.FailedLoginAttempts;
            DateTime? previousLockout = user.LockoutUntilUtc;

            user.FailedLoginAttempts = 0;
            user.LockoutUntilUtc = null;

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                user.FailedLoginAttempts = previousFailedAttempts;
                user.LockoutUntilUtc = previousLockout;
                return saveResult;
            }

            Audit("USER_UNLOCKED", user.Username);
            return OperationResult.Ok();
        }

        /// <summary>
        /// Returns all accounts as sanitized copies (no hash or salt). Requires administrator privileges.
        /// </summary>
        public IReadOnlyList<UserAccount> GetUsers()
        {
            if (!IsAdmin)
            {
                Audit("ACCESS_DENIED", nameof(GetUsers));
                return Array.Empty<UserAccount>();
            }

            return _users
                .OrderBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
                .Select(SanitizeClone)
                .ToList();
        }

        private OperationResult? EnsureAdmin(string action)
        {
            if (IsAdmin)
                return null;

            Audit("ACCESS_DENIED", action);
            return OperationResult.Fail(AdminRequiredMessage);
        }

        private OperationResult<T>? EnsureAdmin<T>(string action)
        {
            if (IsAdmin)
                return null;

            Audit("ACCESS_DENIED", action);
            return OperationResult<T>.Fail(AdminRequiredMessage);
        }

        private void Audit(string action, string target = "", string details = "")
        {
            _auditService?.Log(_currentUsername ?? string.Empty, action, target, details);
        }

        private void AuditFor(string? username, string action, string details)
        {
            _auditService?.Log(username ?? string.Empty, action, string.Empty, details);
        }

        private UserAccount? FindUser(string? username)
        {
            if (string.IsNullOrWhiteSpace(username))
                return null;

            string trimmed = username.Trim();
            return _users.FirstOrDefault(u =>
                string.Equals(u.Username, trimmed, StringComparison.OrdinalIgnoreCase));
        }

        private UserAccount? GetCurrentUserInternal()
        {
            return _currentUsername is null ? null : FindUser(_currentUsername);
        }

        private bool IsCurrentUser(UserAccount user)
        {
            return _currentUsername is not null
                && string.Equals(user.Username, _currentUsername, StringComparison.OrdinalIgnoreCase);
        }

        private int CountActiveAdmins()
        {
            return _users.Count(u => u.IsActive && u.Role == UserRole.Admin);
        }

        private void RefreshCurrentUserView()
        {
            if (_currentUsername is null)
            {
                _currentUserView = null;
                return;
            }

            UserAccount? user = GetCurrentUserInternal();
            if (user is null)
            {
                _currentUsername = null;
                _currentUserView = null;
                return;
            }

            _currentUserView = SanitizeClone(user);
        }

        private static UserAccount SanitizeClone(UserAccount source)
        {
            return new UserAccount
            {
                Username = source.Username,
                PasswordHash = string.Empty,
                PasswordSalt = string.Empty,
                Iterations = source.Iterations,
                Role = source.Role,
                IsActive = source.IsActive,
                FailedLoginAttempts = source.FailedLoginAttempts,
                LockoutUntilUtc = source.LockoutUntilUtc,
                CreatedAtUtc = source.CreatedAtUtc,
                LastLoginUtc = source.LastLoginUtc
            };
        }

        private void LoadUsers()
        {
            try
            {
                if (!File.Exists(_storageFilePath))
                    return;

                var fileInfo = new FileInfo(_storageFilePath);
                if (fileInfo.Length == 0 || fileInfo.Length > FileHelper.MaxJsonFileSizeBytes)
                {
                    AppLogger.LogInfo(
                        "AuthService.LoadUsers",
                        $"Ignoring user store at '{_storageFilePath}' because its size ({fileInfo.Length} bytes) is invalid.");
                    return;
                }

                byte[] protectedBytes = File.ReadAllBytes(_storageFilePath);
                byte[] plaintext = _protector.Unprotect(protectedBytes);

                try
                {
                    string json = Encoding.UTF8.GetString(plaintext);
                    UserStore? store = JsonSerializer.Deserialize<UserStore>(json, s_jsonOptions);

                    if (store is null)
                        return;

                    List<UserAccount>? storedUsers = store.Users;
                    if (storedUsers is null)
                        return;

                    _users.Clear();
                    foreach (UserAccount? user in storedUsers)
                    {
                        if (user is not null && !string.IsNullOrWhiteSpace(user.Username))
                            _users.Add(user);
                    }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plaintext);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("AuthService.LoadUsers", ex);
                _users.Clear();
            }
        }

        private OperationResult SaveUsers()
        {
            try
            {
                string? directory = Path.GetDirectoryName(_storageFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    AppPaths.EnsureSecureDirectory(directory);

                var store = new UserStore();
                store.Users.AddRange(_users);

                string json = JsonSerializer.Serialize(store, s_jsonOptions);
                byte[] plaintext = Encoding.UTF8.GetBytes(json);

                byte[] protectedBytes;
                try
                {
                    protectedBytes = _protector.Protect(plaintext);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plaintext);
                }

                string tempPath = _storageFilePath + ".tmp";
                try
                {
                    File.WriteAllBytes(tempPath, protectedBytes);
                    File.Move(tempPath, _storageFilePath, overwrite: true);
                }
                catch
                {
                    TryDelete(tempPath);
                    throw;
                }

                return OperationResult.Ok();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("AuthService.SaveUsers", ex);
                return OperationResult.Fail($"Could not save user data: {ex.Message}");
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Temp file cleanup is best effort.
            }
        }

        private sealed class UserStore
        {
            public List<UserAccount> Users { get; set; } = new List<UserAccount>();
        }
    }
}
