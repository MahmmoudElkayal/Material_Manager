using System;
using System.Collections.Generic;
using System.Linq;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Coordinates local authentication, account administration, session state, and lockout
    /// enforcement while delegating persistence to <see cref="IUserStore"/>, password hashing
    /// to <see cref="IPasswordHasher"/>, and auditing to <see cref="IAuditWriter"/>.
    /// </summary>
    public sealed class AuthService : ISessionContext, IAuthenticationService, IUserAdministrationService
    {
        public const int MaxFailedAttempts = 5;
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

        private const int MinUsernameLength = 3;
        private const int MaxUsernameLength = 32;
        private const string AdminRequiredMessage = "Administrator privileges are required for this action.";

        private static readonly (string Hash, string Salt, int Iterations) s_dummyPbkdf2 =
            PasswordHasher.HashPassword("TimingSafeDummy!1");

        private readonly IUserStore _userStore;
        private readonly IPasswordHasher _passwordHasher;
        private readonly IAuditWriter? _auditWriter;
        private readonly TimeProvider _timeProvider;
        private readonly List<UserAccount> _users = new List<UserAccount>();

        private string? _currentUsername;
        private UserAccount? _currentUserView;

        public AuthService(
            string? storageFilePath = null,
            IDataProtector? protector = null,
            AuditService? auditService = null,
            TimeProvider? timeProvider = null)
            : this(
                new DpapiUserStore(storageFilePath, protector),
                new Pbkdf2PasswordHasher(),
                auditService,
                timeProvider)
        {
        }

        public AuthService(
            IUserStore userStore,
            IPasswordHasher passwordHasher,
            IAuditWriter? auditWriter = null,
            TimeProvider? timeProvider = null)
        {
            _userStore = userStore ?? throw new ArgumentNullException(nameof(userStore));
            _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
            _auditWriter = auditWriter;
            _timeProvider = timeProvider ?? TimeProvider.System;

            LoadUsers();
        }

        public event EventHandler? SessionChanged;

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

        public string CurrentUsername => _currentUserView?.Username ?? string.Empty;

        public bool IsAdmin
        {
            get
            {
                UserAccount? user = CurrentUser;
                return user is not null && user.IsActive && user.Role == UserRole.Admin;
            }
        }

        public bool HasAnyUsers => _users.Count > 0;

        public bool IsStoreCorrupted { get; private set; }

        public string StoreErrorMessage { get; private set; } = string.Empty;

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
            if (IsStoreCorrupted)
            {
                AuditFor(username, "AUTH_STORE_CORRUPTED", "Blocked initial admin setup because store is corrupted.");
                return OperationResult<UserAccount>.Fail(StoreErrorMessage);
            }

            if (HasAnyUsers)
                return OperationResult<UserAccount>.Fail("An administrator account already exists.");

            var usernameValidation = ValidateUsername(username);
            if (!usernameValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    usernameValidation.ErrorMessage,
                    usernameValidation.Warnings);

            var passwordValidation = _passwordHasher.ValidatePasswordPolicy(password);
            if (!passwordValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    passwordValidation.ErrorMessage,
                    passwordValidation.Warnings);

            var (hash, salt, iterations) = _passwordHasher.HashPassword(password);
            var admin = new UserAccount
            {
                Username = username.Trim(),
                PasswordHash = hash,
                PasswordSalt = salt,
                Iterations = iterations,
                Role = UserRole.Admin,
                IsActive = true,
                CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
            };

            _users.Add(admin);

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                _users.Remove(admin);
                return OperationResult<UserAccount>.Fail(
                    saveResult.ErrorMessage,
                    saveResult.Warnings);
            }

            _currentUsername = admin.Username;
            _currentUserView = SanitizeClone(admin);
            Audit("INITIAL_ADMIN_CREATED", admin.Username);
            OnSessionChanged();

            return OperationResult<UserAccount>.Ok(SanitizeClone(admin));
        }

        /// <summary>
        /// Authenticates a user, applying lockout after repeated failures.
        /// </summary>
        public OperationResult<UserAccount> Login(string username, string password)
        {
            if (IsStoreCorrupted)
            {
                AuditFor(username, "AUTH_STORE_CORRUPTED", "Blocked login because user store is corrupted.");
                return OperationResult<UserAccount>.Fail(StoreErrorMessage);
            }

            UserAccount? user = FindUser(username);

            if (user is null)
            {
                if (!string.IsNullOrEmpty(password))
                {
                    _ = _passwordHasher.VerifyPassword(
                        password,
                        s_dummyPbkdf2.Hash,
                        s_dummyPbkdf2.Salt,
                        s_dummyPbkdf2.Iterations);
                }
                AuditFor(username, "LOGIN_FAILED", "Unknown username.");
                return OperationResult<UserAccount>.Fail("Invalid username or password.");
            }

            if (!user.IsActive)
            {
                AuditFor(username, "LOGIN_BLOCKED", "Account is deactivated.");
                return OperationResult<UserAccount>.Fail("Account is deactivated. Contact an administrator.");
            }

            DateTime now = _timeProvider.GetUtcNow().UtcDateTime;

            if (user.LockoutUntilUtc is DateTime lockoutUntil)
            {
                if (lockoutUntil > now)
                {
                    int remainingMinutes = (int)Math.Ceiling((lockoutUntil - now).TotalMinutes);
                    if (remainingMinutes < 1)
                        remainingMinutes = 1;

                    AuditFor(username, "LOGIN_BLOCKED", "Account is locked out.");
                    return OperationResult<UserAccount>.Fail(
                        $"Account is locked. Try again in {remainingMinutes} minute(s).");
                }

                user.FailedLoginAttempts = 0;
                user.LockoutUntilUtc = null;
            }

            if (!_passwordHasher.VerifyPassword(password, user.PasswordHash, user.PasswordSalt, user.Iterations))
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
            OnSessionChanged();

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
            OnSessionChanged();
        }

        /// <summary>
        /// Changes the signed-in user's password after verifying the current one.
        /// </summary>
        public OperationResult ChangePassword(string currentPassword, string newPassword)
        {
            UserAccount? user = GetCurrentUserInternal();
            if (user is null)
                return OperationResult.Fail("You must be signed in to change your password.");

            if (!_passwordHasher.VerifyPassword(currentPassword, user.PasswordHash, user.PasswordSalt, user.Iterations))
            {
                Audit("PASSWORD_CHANGE_FAILED", user.Username);
                return OperationResult.Fail("Current password is incorrect.");
            }

            var policyValidation = _passwordHasher.ValidatePasswordPolicy(newPassword);
            if (!policyValidation.Success)
                return OperationResult.Fail(
                    policyValidation.ErrorMessage,
                    policyValidation.Warnings);

            if (_passwordHasher.VerifyPassword(newPassword, user.PasswordHash, user.PasswordSalt, user.Iterations))
                return OperationResult.Fail("New password must be different from the current password.");

            string previousHash = user.PasswordHash;
            string previousSalt = user.PasswordSalt;
            int previousIterations = user.Iterations;

            var (hash, salt, iterations) = _passwordHasher.HashPassword(newPassword);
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
                    usernameValidation.ErrorMessage,
                    usernameValidation.Warnings);

            if (FindUser(username) is not null)
                return OperationResult<UserAccount>.Fail("A user with that username already exists.");

            if (!Enum.IsDefined(role))
                return OperationResult<UserAccount>.Fail("Invalid user role.");

            var passwordValidation = _passwordHasher.ValidatePasswordPolicy(password);
            if (!passwordValidation.Success)
                return OperationResult<UserAccount>.Fail(
                    passwordValidation.ErrorMessage,
                    passwordValidation.Warnings);

            var (hash, salt, iterations) = _passwordHasher.HashPassword(password);
            var user = new UserAccount
            {
                Username = username.Trim(),
                PasswordHash = hash,
                PasswordSalt = salt,
                Iterations = iterations,
                Role = role,
                IsActive = true,
                CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
            };

            _users.Add(user);

            var saveResult = SaveUsers();
            if (!saveResult.Success)
            {
                _users.Remove(user);
                return OperationResult<UserAccount>.Fail(
                    saveResult.ErrorMessage,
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

            var policyValidation = _passwordHasher.ValidatePasswordPolicy(newPassword);
            if (!policyValidation.Success)
                return OperationResult.Fail(
                    policyValidation.ErrorMessage,
                    policyValidation.Warnings);

            string previousHash = user.PasswordHash;
            string previousSalt = user.PasswordSalt;
            int previousIterations = user.Iterations;
            int previousFailedAttempts = user.FailedLoginAttempts;
            DateTime? previousLockout = user.LockoutUntilUtc;

            var (hash, salt, iterations) = _passwordHasher.HashPassword(newPassword);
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

        private void LoadUsers()
        {
            OperationResult<List<UserAccount>> result = _userStore.Load(out bool storeCorrupted);
            _users.Clear();

            if (!result.Success || storeCorrupted)
            {
                IsStoreCorrupted = true;
                StoreErrorMessage = result.ErrorMessage;
                return;
            }

            IsStoreCorrupted = false;
            StoreErrorMessage = string.Empty;
            if (result.Data is not null)
            {
                _users.AddRange(result.Data);
            }
        }

        private OperationResult SaveUsers() => _userStore.Save(_users);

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
            _auditWriter?.Log(_currentUsername ?? string.Empty, action, target, details);
        }

        private void AuditFor(string? username, string action, string details)
        {
            _auditWriter?.Log(username ?? string.Empty, action, string.Empty, details);
        }

        private void OnSessionChanged()
        {
            SessionChanged?.Invoke(this, EventArgs.Empty);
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
                OnSessionChanged();
                return;
            }

            _currentUserView = SanitizeClone(user);
            OnSessionChanged();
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
    }
}
