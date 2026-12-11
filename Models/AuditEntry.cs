using System;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// A single, hash-chained audit log entry. Each entry links to the previous entry
    /// through <see cref="PreviousHash"/> so tampering can be detected.
    /// </summary>
    public class AuditEntry
    {
        public long Sequence { get; set; }
        public DateTime TimestampUtc { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string Target { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public string PreviousHash { get; set; } = string.Empty;
        public string EntryHash { get; set; } = string.Empty;
    }
}
