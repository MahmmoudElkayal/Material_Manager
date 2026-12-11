using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class AuthAndAuditServiceTests : IDisposable
    {
        private const string AdminName = "admin";
        private const string AdminPassword = "Admin123!";
        private const string StandardName = "bob";
        private const string StandardPassword = "Bob12345!";

        private readonly string _directory;
        private readonly string _usersPath;
        private readonly string _auditPath;
        private readonly IDataProtector _protector;

        public AuthAndAuditServiceTests()
        {
            _directory = TestSupport.CreateTempDirectory();
            _usersPath = Path.Combine(_directory, "users.dat");
            _auditPath = Path.Combine(_directory, "audit.jsonl");
            _protector = new XorDataProtector();
        }

        public void Dispose()
        {
            TestSupport.DeleteTempDirectory(_directory);
        }

        // ------------------------------------------------------------- initial admin

        [Fact]
        public void CreateInitialAdmin_SucceedsOnceAndFailsWhenUsersExist()
        {
            AuthService auth = NewAuth();

            OperationResult<UserAccount> created = auth.CreateInitialAdmin(AdminName, AdminPassword);
            OperationResult<UserAccount> second = auth.CreateInitialAdmin("other", "Other123!");

            Assert.True(created.Success, created.ErrorMessage);
            Assert.True(auth.HasAnyUsers);
            Assert.False(second.Success);
            Assert.Contains("already exists", second.ErrorMessage);
            Assert.NotNull(created.Data);
            Assert.Equal(UserRole.Admin, created.Data!.Role);
            Assert.True(created.Data.IsActive);
        }

        [Theory]
        [InlineData("ab")]
        [InlineData("has space")]
        [InlineData("bad@name")]
        [InlineData("")]
        [InlineData("   ")]
        public void CreateInitialAdmin_RejectsInvalidUsernames(string username)
        {
            AuthService auth = NewAuth();

            OperationResult<UserAccount> result = auth.CreateInitialAdmin(username, AdminPassword);

            Assert.False(result.Success);
            Assert.NotEmpty(result.ErrorMessage);
            Assert.False(auth.HasAnyUsers);
        }

        [Theory]
        [InlineData("short")]
        [InlineData("alllowercase1")]
        [InlineData("ALLUPPERCASE1")]
        [InlineData("NoDigitsHere")]
        public void CreateInitialAdmin_RejectsWeakPasswords(string password)
        {
            AuthService auth = NewAuth();

            OperationResult<UserAccount> result = auth.CreateInitialAdmin(AdminName, password);

            Assert.False(result.Success);
            Assert.False(auth.HasAnyUsers);
        }

        // --------------------------------------------------------------------- login

        [Fact]
        public void Login_SucceedsWithValidCredentialsAndFailsWithWrongPassword()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            auth.Logout();

            OperationResult<UserAccount> success = auth.Login(AdminName, AdminPassword);
            OperationResult<UserAccount> failure = auth.Login(AdminName, "Wrong123!");

            Assert.True(success.Success, success.ErrorMessage);
            Assert.NotNull(auth.CurrentUser);
            Assert.Equal(AdminName, auth.CurrentUser!.Username);
            Assert.False(failure.Success);
        }

        [Fact]
        public void Login_LocksAccountAfterMaxFailedAttempts()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);

            for (int i = 0; i < AuthService.MaxFailedAttempts - 1; i++)
            {
                OperationResult<UserAccount> failed = auth.Login(StandardName, "Wrong123!");
                Assert.False(failed.Success);
                Assert.Contains("Invalid username or password", failed.ErrorMessage);
            }

            OperationResult<UserAccount> lockout = auth.Login(StandardName, "Wrong123!");
            Assert.False(lockout.Success);
            Assert.Contains("locked", lockout.ErrorMessage);

            OperationResult<UserAccount> whileLocked = auth.Login(StandardName, StandardPassword);
            Assert.False(whileLocked.Success);
            Assert.Contains("locked", whileLocked.ErrorMessage);

            Assert.True(auth.UnlockUser(StandardName).Success);

            OperationResult<UserAccount> afterUnlock = auth.Login(StandardName, StandardPassword);
            Assert.True(afterUnlock.Success, afterUnlock.ErrorMessage);
        }

        [Fact]
        public void Login_RejectsDeactivatedAccount()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);
            Assert.True(auth.SetUserActive(StandardName, false).Success);
            auth.Logout();

            OperationResult<UserAccount> result = auth.Login(StandardName, StandardPassword);

            Assert.False(result.Success);
            Assert.Contains("deactivated", result.ErrorMessage);
        }

        // ----------------------------------------------------------------------- RBAC

        [Fact]
        public void StandardUser_CannotPerformAdministrativeActions()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);
            auth.Logout();
            Assert.True(auth.Login(StandardName, StandardPassword).Success);

            Assert.False(auth.IsAdmin);
            Assert.False(auth.CreateUser("eve", "Eve1234!", UserRole.User).Success);
            Assert.False(auth.SetUserActive(StandardName, false).Success);
            Assert.False(auth.SetUserRole(StandardName, UserRole.Admin).Success);
            Assert.False(auth.ResetUserPassword(AdminName, "Reset123!").Success);
            Assert.False(auth.UnlockUser(AdminName).Success);
            Assert.Empty(auth.GetUsers());
        }

        [Fact]
        public void StandardUser_IsDeniedWithAdministratorMessage()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);
            auth.Logout();
            Assert.True(auth.Login(StandardName, StandardPassword).Success);

            OperationResult result = auth.SetUserRole(AdminName, UserRole.User);

            Assert.False(result.Success);
            Assert.Contains("Administrator", result.ErrorMessage);
        }

        // ------------------------------------------------------------ last-admin rules

        [Fact]
        public void SingleAdmin_CannotDeactivateOrDemoteSelf()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);

            OperationResult deactivate = auth.SetUserActive(AdminName, false);
            OperationResult demote = auth.SetUserRole(AdminName, UserRole.User);

            Assert.False(deactivate.Success);
            Assert.Contains("own account", deactivate.ErrorMessage);
            Assert.False(demote.Success);
            Assert.Contains("last active administrator", demote.ErrorMessage);
        }

        [Fact]
        public void SecondAdmin_CanBeDeactivatedAndDemotedWhenAnotherAdminExists()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser("admin2", "Admin123!", UserRole.Admin).Success);

            OperationResult deactivate = auth.SetUserActive("admin2", false);
            Assert.True(deactivate.Success, deactivate.ErrorMessage);

            OperationResult reactivate = auth.SetUserActive("admin2", true);
            Assert.True(reactivate.Success, reactivate.ErrorMessage);

            OperationResult demote = auth.SetUserRole("admin2", UserRole.User);
            Assert.True(demote.Success, demote.ErrorMessage);
        }

        // ------------------------------------------------------------- password changes

        [Fact]
        public void ChangePassword_RejectsWrongCurrentWeakAndReusedPasswords()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);

            OperationResult wrongCurrent = auth.ChangePassword("Wrong123!", "NewPass123!");
            OperationResult weak = auth.ChangePassword(AdminPassword, "weak");
            OperationResult reused = auth.ChangePassword(AdminPassword, AdminPassword);

            Assert.False(wrongCurrent.Success);
            Assert.Contains("incorrect", wrongCurrent.ErrorMessage);
            Assert.False(weak.Success);
            Assert.False(reused.Success);
            Assert.Contains("different", reused.ErrorMessage);
        }

        [Fact]
        public void ChangePassword_PersistsAcrossNewServiceInstance()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.ChangePassword(AdminPassword, "NewPass123!").Success);

            AuthService reloaded = NewAuth();

            Assert.False(reloaded.Login(AdminName, AdminPassword).Success);
            OperationResult<UserAccount> login = reloaded.Login(AdminName, "NewPass123!");
            Assert.True(login.Success, login.ErrorMessage);
        }

        [Fact]
        public void ResetUserPassword_ClearsLockoutAndUsesNewPassword()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);

            for (int i = 0; i < AuthService.MaxFailedAttempts; i++)
            {
                auth.Login(StandardName, "Wrong123!");
            }

            Assert.False(auth.Login(StandardName, StandardPassword).Success);
            Assert.True(auth.ResetUserPassword(StandardName, "Reset123!").Success);

            OperationResult<UserAccount> login = auth.Login(StandardName, "Reset123!");
            Assert.True(login.Success, login.ErrorMessage);
        }

        // ------------------------------------------------------------- sanitized views

        [Fact]
        public void CurrentUserAndGetUsers_NeverExposeHashMaterial()
        {
            AuthService auth = NewAuth();
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);

            UserAccount? current = auth.CurrentUser;
            IReadOnlyList<UserAccount> users = auth.GetUsers();

            Assert.NotNull(current);
            Assert.Equal(string.Empty, current!.PasswordHash);
            Assert.Equal(string.Empty, current.PasswordSalt);
            Assert.Equal(2, users.Count);

            foreach (UserAccount user in users)
            {
                Assert.Equal(string.Empty, user.PasswordHash);
                Assert.Equal(string.Empty, user.PasswordSalt);
            }
        }

        // ------------------------------------------------------------- DPAPI end-to-end

        [Fact]
        public void AuthService_PersistsAcrossDpapiProtectedStoreRoundtrip()
        {
            var creator = new AuthService(_usersPath, new DpapiDataProtector());
            OperationResult<UserAccount> created = creator.CreateInitialAdmin(AdminName, AdminPassword);
            Assert.True(created.Success, created.ErrorMessage);

            var reader = new AuthService(_usersPath, new DpapiDataProtector());
            OperationResult<UserAccount> login = reader.Login(AdminName, AdminPassword);

            Assert.True(login.Success, login.ErrorMessage);
            Assert.True(reader.IsAdmin);
        }

        // -------------------------------------------------------------------- audit log

        [Fact]
        public void AuditLog_StartsFromGenesisAndVerifies()
        {
            var audit = new AuditService(_auditPath);

            audit.Log("admin", "LOGIN_SUCCESS", "admin", "signed in");
            audit.Log("admin", "MATERIAL_CREATED", "Cement", "unit price 2500");
            audit.Log("admin", "LOGOUT", "admin");

            IReadOnlyList<AuditEntry> entries = audit.GetEntries();
            AuditVerificationResult verification = audit.VerifyIntegrity();

            Assert.Equal(3, entries.Count);
            Assert.Equal("GENESIS", entries[0].PreviousHash);
            Assert.Equal(1L, entries[0].Sequence);
            Assert.Equal(2L, entries[1].Sequence);
            Assert.Equal(3L, entries[2].Sequence);
            Assert.True(verification.IsValid, verification.Message);
            Assert.Equal(3, verification.EntryCount);
            Assert.Null(verification.FirstTamperedSequence);
        }

        [Fact]
        public void AuditLog_EmptyLogVerifies()
        {
            var audit = new AuditService(_auditPath);

            AuditVerificationResult verification = audit.VerifyIntegrity();

            Assert.True(verification.IsValid);
            Assert.Equal(0, verification.EntryCount);
            Assert.Null(verification.FirstTamperedSequence);
        }

        [Fact]
        public void AuditLog_ModifiedEntryFailsVerification()
        {
            var audit = new AuditService(_auditPath);
            audit.Log("admin", "ACTION_1", "target");
            audit.Log("admin", "ACTION_2", "target");
            audit.Log("admin", "ACTION_3", "target");

            string[] lines = File.ReadAllLines(_auditPath);
            AuditEntry entry = JsonSerializer.Deserialize<AuditEntry>(lines[1])!;
            entry.Details = "tampered details";
            lines[1] = JsonSerializer.Serialize(entry);
            File.WriteAllLines(_auditPath, lines);

            AuditVerificationResult verification = audit.VerifyIntegrity();

            Assert.False(verification.IsValid);
            Assert.Equal(2L, verification.FirstTamperedSequence);
        }

        [Fact]
        public void AuditLog_DeletedMiddleEntryFailsVerification()
        {
            var audit = new AuditService(_auditPath);
            audit.Log("admin", "ACTION_1", "target");
            audit.Log("admin", "ACTION_2", "target");
            audit.Log("admin", "ACTION_3", "target");
            audit.Log("admin", "ACTION_4", "target");

            string[] lines = File.ReadAllLines(_auditPath);
            File.WriteAllLines(_auditPath, new[] { lines[0], lines[2], lines[3] });

            AuditVerificationResult verification = audit.VerifyIntegrity();

            Assert.False(verification.IsValid);
            Assert.Equal(3L, verification.FirstTamperedSequence);
        }

        [Fact]
        public void AuditLog_NewlineInjectionCannotForgeExtraEntries()
        {
            var audit = new AuditService(_auditPath);
            const string injected =
                "\n{\"Sequence\":99,\"Action\":\"FORGED\",\"EntryHash\":\"deadbeef\"}";

            audit.Log("admin", "MATERIAL_CREATED", "tar\r\nget", injected);
            audit.Log("admin", "MATERIAL_CREATED", "Cement", "notes\twith\ttabs");

            string[] lines = File.ReadAllLines(_auditPath);
            IReadOnlyList<AuditEntry> entries = audit.GetEntries();

            Assert.Equal(2, lines.Length);
            Assert.Equal(2, entries.Count);
            Assert.DoesNotContain("\r", entries[0].Target);
            Assert.DoesNotContain("\n", entries[0].Details);
            Assert.DoesNotContain("\r", entries[0].Details);
            Assert.True(audit.VerifyIntegrity().IsValid);
        }

        [Fact]
        public void Login_LockoutExpiresAfterDurationAndResetsAttempts()
        {
            var clock = new FakeTimeProvider();
            var auth = new AuthService(_usersPath, _protector, new AuditService(_auditPath, timeProvider: clock), clock);
            Assert.True(auth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(auth.CreateUser(StandardName, StandardPassword, UserRole.User).Success);

            for (int i = 0; i < AuthService.MaxFailedAttempts; i++)
            {
                Assert.False(auth.Login(StandardName, "Wrong123!").Success);
            }

            // Still locked at +4m 59s.
            clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
            OperationResult<UserAccount> stillLocked = auth.Login(StandardName, StandardPassword);
            Assert.False(stillLocked.Success);
            Assert.Contains("locked", stillLocked.ErrorMessage);

            // Unlocked after full 5-minute window expires; failed counter resets cleanly.
            clock.Advance(TimeSpan.FromSeconds(2));
            OperationResult<UserAccount> unlocked = auth.Login(StandardName, StandardPassword);
            Assert.True(unlocked.Success, unlocked.ErrorMessage);
            Assert.Equal(0, unlocked.Data!.FailedLoginAttempts);
            Assert.Null(unlocked.Data.LockoutUntilUtc);
        }

        [Fact]
        public void AuthService_FailsClosedWhenUserStoreIsCorruptedOrEmpty()
        {
            File.WriteAllBytes(_usersPath, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02 });
            var corruptedAuth = new AuthService(_usersPath, new DpapiDataProtector());

            Assert.True(corruptedAuth.IsStoreCorrupted);
            Assert.False(corruptedAuth.HasAnyUsers);
            Assert.False(corruptedAuth.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.False(corruptedAuth.Login(AdminName, AdminPassword).Success);

            File.WriteAllBytes(_usersPath, Array.Empty<byte>());
            var emptyAuth = new AuthService(_usersPath, new DpapiDataProtector());

            Assert.True(emptyAuth.IsStoreCorrupted);
            Assert.False(emptyAuth.CreateInitialAdmin(AdminName, AdminPassword).Success);
        }

        [Fact]
        public void AuditLog_RejectsUnkeyedSha256RecomputationAndMissingKeyFile()
        {
            var audit = new AuditService(_auditPath);
            audit.Log("admin", "LOGIN_SUCCESS", "admin");
            audit.Log("admin", "MATERIAL_ADDED", "Cement");

            string[] lines = File.ReadAllLines(_auditPath);
            var tampered = new List<string>();
            string prevHash = "GENESIS";

            for (int i = 0; i < lines.Length; i++)
            {
                AuditEntry entry = JsonSerializer.Deserialize<AuditEntry>(lines[i])!;
                if (i == 1)
                    entry.Target = "ForgedMaterial";
                entry.PreviousHash = prevHash;
                string payload =
                    $"{entry.Sequence}|{entry.TimestampUtc:O}|{entry.Username}|{entry.Action}|{entry.Target}|{entry.Details}|{entry.PreviousHash}";
                entry.EntryHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
                prevHash = entry.EntryHash;
                tampered.Add(JsonSerializer.Serialize(entry));
            }

            File.WriteAllLines(_auditPath, tampered);
            AuditVerificationResult forgedResult = new AuditService(_auditPath).VerifyIntegrity();
            Assert.False(forgedResult.IsValid);

            File.Delete(_auditPath + ".key");
            AuditVerificationResult missingKeyResult = new AuditService(_auditPath).VerifyIntegrity();
            Assert.False(missingKeyResult.IsValid);
            Assert.Contains("key", missingKeyResult.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void AuditLog_CorruptedTailDoesNotResetToGenesis()
        {
            var audit1 = new AuditService(_auditPath);
            audit1.Log("admin", "LOGIN_SUCCESS", "admin");
            File.AppendAllText(_auditPath, "{corrupt json tail\n");

            var audit2 = new AuditService(_auditPath);
            audit2.Log("admin", "DATA_SAVED", "data.json");

            IReadOnlyList<AuditEntry> entries = audit2.GetEntries();
            Assert.Equal(2, entries.Count);
            Assert.Equal(3L, entries[1].Sequence);
            Assert.NotEqual("GENESIS", entries[1].PreviousHash);
            Assert.False(audit2.VerifyIntegrity().IsValid);
        }

        [Fact]
        public void AuditLog_CorruptTail_SubsequentAppendsChainAfterRecoveryEntry()
        {
            var audit1 = new AuditService(_auditPath);
            audit1.Log("admin", "LOGIN_SUCCESS", "admin");
            File.AppendAllText(_auditPath, "{corrupt json tail\n");

            var audit2 = new AuditService(_auditPath);
            audit2.Log("admin", "MATERIAL_ADDED", "Cement");
            audit2.Log("admin", "DATA_SAVED", "data.json");

            IReadOnlyList<AuditEntry> entries = audit2.GetEntries();
            Assert.Equal(3, entries.Count);
            Assert.Equal("CORRUPT_TAIL", entries[1].PreviousHash);
            Assert.Equal(entries[1].EntryHash, entries[2].PreviousHash);
        }

        private AuthService NewAuth()
        {
            return new AuthService(_usersPath, _protector, new AuditService(_auditPath));
        }
    }
}
