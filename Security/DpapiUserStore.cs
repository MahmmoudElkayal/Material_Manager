using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// DPAPI-protected, mutex-guarded, atomic JSON user repository (SRP).
    /// Fails closed whenever an existing store file is empty, corrupted, or unreadable.
    /// </summary>
    public sealed class DpapiUserStore : IUserStore
    {
        private const string DefaultStoreCorruptedMessage =
            "The local user store could not be read or has been tampered with. Sign-in is blocked for safety.";

        private static readonly JsonSerializerOptions s_jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = false
        };

        private readonly string _storageFilePath;
        private readonly IDataProtector _protector;
        private readonly IAppLogger _logger;
        private readonly string _storeMutexName;

        public DpapiUserStore(
            string? storageFilePath = null,
            IDataProtector? protector = null,
            IAppLogger? logger = null)
        {
            _storageFilePath = string.IsNullOrWhiteSpace(storageFilePath)
                ? AppPaths.UsersFilePath
                : storageFilePath;
            _protector = protector ?? new DpapiDataProtector();
            _logger = logger ?? new FileAppLogger();
            _storeMutexName = BuildStoreMutexName(_storageFilePath);
        }

        public string StorageFilePath => _storageFilePath;

        public OperationResult<List<UserAccount>> Load(out bool storeCorrupted)
        {
            bool corrupted = false;

            try
            {
                OperationResult<List<UserAccount>> result = ExecuteWithStoreLock(() =>
                {
                    try
                    {
                        if (!File.Exists(_storageFilePath))
                        {
                            return OperationResult<List<UserAccount>>.Ok(new List<UserAccount>());
                        }

                        var fileInfo = new FileInfo(_storageFilePath);
                        if (fileInfo.Length == 0 || fileInfo.Length > FileHelper.MaxJsonFileSizeBytes)
                        {
                            _logger.LogInfo(
                                "DpapiUserStore.Load",
                                $"User store at '{_storageFilePath}' has invalid size ({fileInfo.Length} bytes). Failing closed.");
                            corrupted = true;
                            return OperationResult<List<UserAccount>>.Fail(DefaultStoreCorruptedMessage);
                        }

                        byte[] protectedBytes = File.ReadAllBytes(_storageFilePath);
                        byte[] plaintext = _protector.Unprotect(protectedBytes);

                        try
                        {
                            string json = Encoding.UTF8.GetString(plaintext);
                            UserStoreEnvelope? store = JsonSerializer.Deserialize<UserStoreEnvelope>(json, s_jsonOptions);

                            if (store is null || store.Users is null)
                            {
                                corrupted = true;
                                return OperationResult<List<UserAccount>>.Fail(DefaultStoreCorruptedMessage);
                            }

                            var loaded = new List<UserAccount>(store.Users.Count);
                            foreach (UserAccount? user in store.Users)
                            {
                                if (user is not null && !string.IsNullOrWhiteSpace(user.Username))
                                {
                                    loaded.Add(user);
                                }
                            }

                            return OperationResult<List<UserAccount>>.Ok(loaded);
                        }
                        finally
                        {
                            CryptographicOperations.ZeroMemory(plaintext);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError("DpapiUserStore.Load", ex);
                        corrupted = true;
                        return OperationResult<List<UserAccount>>.Fail(DefaultStoreCorruptedMessage);
                    }
                });

                storeCorrupted = corrupted;
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError("DpapiUserStore.Load", ex);
                storeCorrupted = true;
                return OperationResult<List<UserAccount>>.Fail(DefaultStoreCorruptedMessage);
            }
        }

        public OperationResult Save(IReadOnlyList<UserAccount> users)
        {
            ArgumentNullException.ThrowIfNull(users);

            try
            {
                return ExecuteWithStoreLock(() =>
                {
                    string? tempPath = null;
                    try
                    {
                        string? directory = Path.GetDirectoryName(_storageFilePath);
                        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                        {
                            AppPaths.EnsureSecureDirectory(directory);
                        }

                        var store = new UserStoreEnvelope();
                        store.Users.AddRange(users);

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

                        tempPath = _storageFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        File.WriteAllBytes(tempPath, protectedBytes);
                        File.Move(tempPath, _storageFilePath, overwrite: true);
                        tempPath = null;

                        return OperationResult.Ok();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError("DpapiUserStore.Save", ex);
                        return OperationResult.Fail($"Could not save user data: {ex.Message}");
                    }
                    finally
                    {
                        if (tempPath is not null)
                        {
                            TryDelete(tempPath);
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("DpapiUserStore.Save", ex);
                return OperationResult.Fail($"Could not save user data: {ex.Message}");
            }
        }

        private T ExecuteWithStoreLock<T>(Func<T> action)
        {
            using var mutex = new Mutex(initiallyOwned: false, name: _storeMutexName);
            bool acquired = false;
            try
            {
                try
                {
                    acquired = mutex.WaitOne(TimeSpan.FromSeconds(5));
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }

                if (!acquired)
                    throw new TimeoutException("Timed out waiting for exclusive access to the local user store.");

                return action();
            }
            finally
            {
                if (acquired)
                    mutex.ReleaseMutex();
            }
        }

        private static string BuildStoreMutexName(string storageFilePath)
        {
            string normalized;
            try
            {
                normalized = Path.GetFullPath(storageFilePath).ToUpperInvariant();
            }
            catch
            {
                normalized = storageFilePath;
            }

            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            string hex = Convert.ToHexString(hash.AsSpan(0, 16));
            return $"Local\\CMM_UserStore_{hex}";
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

        private sealed class UserStoreEnvelope
        {
            public List<UserAccount> Users { get; set; } = new List<UserAccount>();
        }
    }
}
