using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Result of verifying the audit log hash chain.
    /// </summary>
    public sealed record AuditVerificationResult(
        bool IsValid,
        int EntryCount,
        long? FirstTamperedSequence,
        string Message);

    /// <summary>
    /// Append-only, hash-chained audit log. Each line is one JSON object; each entry
    /// contains the SHA-256 hash of the previous entry so deletions or edits are detectable.
    /// </summary>
    public sealed class AuditService
    {
        private const string GenesisHash = "GENESIS";

        private readonly object _lock = new object();
        private readonly string _logFilePath;

        public AuditService(string? logFilePath = null)
        {
            _logFilePath = string.IsNullOrWhiteSpace(logFilePath)
                ? AppPaths.AuditLogFilePath
                : logFilePath;
        }

        /// <summary>
        /// Appends an audit entry. Never throws: I/O failures are written to the application
        /// log so the calling operation can continue.
        /// </summary>
        public void Log(string username, string action, string target = "", string details = "")
        {
            lock (_lock)
            {
                try
                {
                    string? lastLine = ReadLastLine();
                    long nextSequence = 1;
                    string previousHash = GenesisHash;

                    if (!string.IsNullOrWhiteSpace(lastLine))
                    {
                        try
                        {
                            AuditEntry? lastEntry = JsonSerializer.Deserialize<AuditEntry>(lastLine);
                            if (lastEntry is not null)
                            {
                                nextSequence = lastEntry.Sequence + 1;
                                previousHash = string.IsNullOrEmpty(lastEntry.EntryHash)
                                    ? GenesisHash
                                    : lastEntry.EntryHash;
                            }
                        }
                        catch (JsonException ex)
                        {
                            AppLogger.LogError("AuditService.Log", ex);
                        }
                    }

                    var entry = new AuditEntry
                    {
                        Sequence = nextSequence,
                        TimestampUtc = DateTime.UtcNow,
                        Username = Sanitize(username),
                        Action = Sanitize(action),
                        Target = Sanitize(target),
                        Details = Sanitize(details),
                        PreviousHash = previousHash
                    };
                    entry.EntryHash = ComputeHash(entry);

                    EnsureLogDirectory();
                    File.AppendAllText(_logFilePath, JsonSerializer.Serialize(entry) + "\n", new UTF8Encoding(false));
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
        /// Recomputes the whole hash chain and reports the first entry that does not match.
        /// </summary>
        public AuditVerificationResult VerifyIntegrity()
        {
            lock (_lock)
            {
                if (!File.Exists(_logFilePath))
                    return new AuditVerificationResult(true, 0, null, "Audit log is empty (no entries).");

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

                        string actualHash = ComputeHash(entry);
                        if (!string.Equals(entry.EntryHash, actualHash, StringComparison.Ordinal))
                        {
                            return new AuditVerificationResult(
                                false,
                                verifiedCount,
                                entry.Sequence,
                                $"Audit log entry {entry.Sequence} (line {lineNumber}) has been modified: hash mismatch.");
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
                    $"Audit log verified: {verifiedCount} entries are intact.");
            }
        }

        private static string ComputeHash(AuditEntry entry)
        {
            string payload =
                $"{entry.Sequence}|{entry.TimestampUtc:O}|{entry.Username}|{entry.Action}|{entry.Target}|{entry.Details}|{entry.PreviousHash}";

            byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
            try
            {
                return Convert.ToHexString(SHA256.HashData(payloadBytes));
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

        private string? ReadLastLine()
        {
            if (!File.Exists(_logFilePath))
                return null;

            string? lastLine = null;
            foreach (string line in File.ReadLines(_logFilePath, Encoding.UTF8))
            {
                if (!string.IsNullOrWhiteSpace(line))
                    lastLine = line;
            }

            return lastLine;
        }

        private void EnsureLogDirectory()
        {
            string? directory = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                AppPaths.EnsureSecureDirectory(directory);
        }
    }
}
