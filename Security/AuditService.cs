using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Result of verifying the audit log HMAC hash chain.
    /// </summary>
    public sealed record AuditVerificationResult(
        bool IsValid,
        int EntryCount,
        long? FirstTamperedSequence,
        string Message);

    /// <summary>
    /// Append-only, HMAC-SHA256 hash-chained audit log. Each line is one JSON object; each
    /// entry stores the keyed HMAC-SHA256 digest chaining from the previous entry so both
    /// offline edits/deletions and unkeyed chain recomputations are detected.
    /// </summary>
    public sealed class AuditService : IAuditWriter, IAuditReader
    {
        private const string GenesisHash = "GENESIS";
        private const string CorruptTailMarker = "CORRUPT_TAIL";
        private const int HmacKeySizeBytes = 32;

        private readonly object _lock = new object();
        private readonly string _logFilePath;
        private readonly string _keyFilePath;
        private readonly IDataProtector _protector;
        private readonly byte[]? _hmacKeyOverride;
        private readonly TimeProvider _timeProvider;

        private bool _tailInitialized;
        private long _lastSequence;
        private string _lastHash = GenesisHash;
        private bool _chainCorrupted;
        private byte[]? _cachedHmacKey;

        public AuditService(
            string? logFilePath = null,
            IDataProtector? protector = null,
            byte[]? hmacKeyOverride = null,
            TimeProvider? timeProvider = null)
        {
            _logFilePath = string.IsNullOrWhiteSpace(logFilePath)
                ? AppPaths.AuditLogFilePath
                : logFilePath;
            _keyFilePath = _logFilePath + ".key";
            _protector = protector ?? new DpapiDataProtector();
            _timeProvider = timeProvider ?? TimeProvider.System;

            if (hmacKeyOverride is not null)
            {
                if (hmacKeyOverride.Length < 16)
                    throw new ArgumentException("HMAC key must be at least 16 bytes.", nameof(hmacKeyOverride));
                _hmacKeyOverride = hmacKeyOverride.ToArray();
            }
        }

        /// <summary>
        /// Appends an audit entry in O(1) time using the cached chain tail and keyed HMAC-SHA256.
        /// Never throws: I/O failures are written to the application log so callers can continue.
        /// </summary>
        public void Log(string username, string action, string target = "", string details = "")
        {
            lock (_lock)
            {
                try
                {
                    InitializeTailCacheIfNeeded();

                    byte[]? hmacKey = EnsureHmacKeyForWrite();
                    if (hmacKey is null)
                    {
                        AppLogger.LogInfo(
                            "AuditService.Log",
                            $"Skipping audit append for '{action}' because the integrity key is unavailable for an existing log.");
                        return;
                    }

                    long nextSequence = _lastSequence + 1;
                    string previousHash = _chainCorrupted ? CorruptTailMarker : _lastHash;

                    var entry = new AuditEntry
                    {
                        Sequence = nextSequence,
                        TimestampUtc = _timeProvider.GetUtcNow().UtcDateTime,
                        Username = Sanitize(username),
                        Action = Sanitize(action),
                        Target = Sanitize(target),
                        Details = Sanitize(details),
                        PreviousHash = previousHash
                    };
                    entry.EntryHash = ComputeHmac(entry, hmacKey);

                    EnsureLogDirectory();
                    File.AppendAllText(_logFilePath, JsonSerializer.Serialize(entry) + "\n", new UTF8Encoding(false));

                    _lastSequence = entry.Sequence;
                    _lastHash = entry.EntryHash;
                    _chainCorrupted = false;
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("AuditService.Log", ex);
                }
            }
        }

        /// <summary>
        /// Returns all parsable audit entries in file order. Missing files yield an empty list.
        /// </summary>
        public IReadOnlyList<AuditEntry> GetEntries()
        {
            lock (_lock)
            {
                var entries = new List<AuditEntry>();

                if (!File.Exists(_logFilePath))
                    return entries;

                try
                {
                    foreach (string line in File.ReadLines(_logFilePath, Encoding.UTF8))
                    {
                        if (string.IsNullOrWhiteSpace(line))
                            continue;

                        try
                        {
                            AuditEntry? entry = JsonSerializer.Deserialize<AuditEntry>(line);
                            if (entry is not null)
                                entries.Add(entry);
                        }
                        catch (JsonException ex)
                        {
                            AppLogger.LogError("AuditService.GetEntries", ex);
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("AuditService.GetEntries", ex);
                }

                return entries;
            }
        }

        /// <summary>
        /// Recomputes the full HMAC-SHA256 hash chain and reports the first invalid entry.
        /// </summary>
        public AuditVerificationResult VerifyIntegrity()
        {
            lock (_lock)
            {
                if (!File.Exists(_logFilePath))
                    return new AuditVerificationResult(true, 0, null, "Audit log is empty (no entries).");

                byte[]? hmacKey = null;
                long expectedSequence = 1;
                string expectedPreviousHash = GenesisHash;
                int verifiedCount = 0;
                int lineNumber = 0;

                try
                {
                    foreach (string line in File.ReadLines(_logFilePath, Encoding.UTF8))
                    {
                        lineNumber++;

                        if (string.IsNullOrWhiteSpace(line))
                            continue;

                        if (hmacKey is null)
                        {
                            hmacKey = TryLoadHmacKeyForVerify();
                            if (hmacKey is null)
                            {
                                return new AuditVerificationResult(
                                    false,
                                    verifiedCount,
                                    expectedSequence,
                                    "Audit integrity key is missing or unreadable.");
                            }
                        }

                        AuditEntry? entry;
                        try
                        {
                            entry = JsonSerializer.Deserialize<AuditEntry>(line);
                        }
                        catch (JsonException ex)
                        {
                            AppLogger.LogError("AuditService.VerifyIntegrity", ex);
                            return new AuditVerificationResult(
                                false,
                                verifiedCount,
                                expectedSequence,
                                $"Audit log line {lineNumber} is not valid JSON; the log may have been tampered with.");
                        }

                        if (entry is null)
                        {
                            return new AuditVerificationResult(
                                false,
                                verifiedCount,
                                expectedSequence,
                                $"Audit log line {lineNumber} is empty or invalid.");
                        }

                        verifiedCount++;

                        if (entry.Sequence != expectedSequence)
                        {
                            return new AuditVerificationResult(
                                false,
                                verifiedCount,
                                entry.Sequence,
                                $"Audit log sequence mismatch at entry {entry.Sequence} (line {lineNumber}): expected {expectedSequence}.");
                        }

                        if (!string.Equals(entry.PreviousHash, expectedPreviousHash, StringComparison.Ordinal))
                        {
                            return new AuditVerificationResult(
                                false,
                                verifiedCount,
                                entry.Sequence,
                                $"Audit log chain is broken at entry {entry.Sequence} (line {lineNumber}): previous hash does not match.");
                        }

                        string actualHash = ComputeHmac(entry, hmacKey);
                        if (!string.Equals(entry.EntryHash, actualHash, StringComparison.Ordinal))
                        {
                            return new AuditVerificationResult(
                                false,
                                verifiedCount,
                                entry.Sequence,
                                $"Audit log entry {entry.Sequence} (line {lineNumber}) has been modified: HMAC mismatch.");
                        }

                        expectedSequence = entry.Sequence + 1;
                        expectedPreviousHash = entry.EntryHash;
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.LogError("AuditService.VerifyIntegrity", ex);
                    return new AuditVerificationResult(
                        false,
                        verifiedCount,
                        null,
                        $"Audit log could not be read: {ex.Message}");
                }

                if (verifiedCount == 0)
                    return new AuditVerificationResult(true, 0, null, "Audit log is empty (no entries).");

                return new AuditVerificationResult(
                    true,
                    verifiedCount,
                    null,
                    $"Audit log verified (HMAC-SHA256): {verifiedCount} entries are intact.");
            }
        }

        private void InitializeTailCacheIfNeeded()
        {
            if (_tailInitialized)
                return;

            _tailInitialized = true;
            _lastSequence = 0;
            _lastHash = GenesisHash;
            _chainCorrupted = false;

            if (!File.Exists(_logFilePath))
                return;

            string? lastLine = null;
            int nonEmptyLineCount = 0;

            foreach (string line in File.ReadLines(_logFilePath, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                nonEmptyLineCount++;
                lastLine = line;
            }

            if (nonEmptyLineCount == 0 || string.IsNullOrWhiteSpace(lastLine))
                return;

            try
            {
                AuditEntry? lastEntry = JsonSerializer.Deserialize<AuditEntry>(lastLine);
                if (lastEntry is not null && lastEntry.Sequence > 0 && !string.IsNullOrEmpty(lastEntry.EntryHash))
                {
                    _lastSequence = lastEntry.Sequence;
                    _lastHash = lastEntry.EntryHash;
                    return;
                }
            }
            catch (JsonException ex)
            {
                AppLogger.LogError("AuditService.InitializeTailCacheIfNeeded", ex);
            }

            // Never reset back to Sequence = 1 / GENESIS on a corrupted tail.
            _chainCorrupted = true;
            _lastSequence = nonEmptyLineCount;
            _lastHash = CorruptTailMarker;
        }

        private byte[]? EnsureHmacKeyForWrite()
        {
            if (_hmacKeyOverride is not null)
                return _hmacKeyOverride;

            if (_cachedHmacKey is not null)
                return _cachedHmacKey;

            if (File.Exists(_keyFilePath))
            {
                _cachedHmacKey = TryLoadKeyFromDisk();
                return _cachedHmacKey;
            }

            // If an audit file already exists with entries but no key exists, do not mint a
            // new key that would mask missing-key verification errors.
            if (File.Exists(_logFilePath) && new FileInfo(_logFilePath).Length > 0)
                return null;

            byte[] key = RandomNumberGenerator.GetBytes(HmacKeySizeBytes);
            byte[] protectedKey = _protector.Protect(key);

            EnsureLogDirectory();
            string tempPath = _keyFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tempPath, protectedKey);
                File.Move(tempPath, _keyFilePath, overwrite: true);
                _cachedHmacKey = key;
                return _cachedHmacKey;
            }
            catch
            {
                TryDelete(tempPath);
                CryptographicOperations.ZeroMemory(key);
                throw;
            }
        }

        private byte[]? TryLoadHmacKeyForVerify()
        {
            if (_hmacKeyOverride is not null)
                return _hmacKeyOverride;

            if (_cachedHmacKey is not null)
                return _cachedHmacKey;

            if (!File.Exists(_keyFilePath))
                return null;

            _cachedHmacKey = TryLoadKeyFromDisk();
            return _cachedHmacKey;
        }

        private byte[]? TryLoadKeyFromDisk()
        {
            try
            {
                byte[] protectedKey = File.ReadAllBytes(_keyFilePath);
                byte[] key = _protector.Unprotect(protectedKey);
                if (key.Length < 16)
                {
                    CryptographicOperations.ZeroMemory(key);
                    return null;
                }

                return key;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("AuditService.TryLoadKeyFromDisk", ex);
                return null;
            }
        }

        private static string ComputeHmac(AuditEntry entry, byte[] hmacKey)
        {
            string payload =
                $"{entry.Sequence}|{entry.TimestampUtc:O}|{entry.Username}|{entry.Action}|{entry.Target}|{entry.Details}|{entry.PreviousHash}";

            byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
            try
            {
                return Convert.ToHexString(HMACSHA256.HashData(hmacKey, payloadBytes));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(payloadBytes);
            }
        }

        private static string Sanitize(string? value)
        {
            return DataValidationService.SanitizeForExport(value) ?? string.Empty;
        }

        private void EnsureLogDirectory()
        {
            string? directory = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                AppPaths.EnsureSecureDirectory(directory);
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
    }
}
