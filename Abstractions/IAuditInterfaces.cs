using System.Collections.Generic;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IAuditWriter
    {
        void Log(string username, string action, string target = "", string details = "");
    }

    public interface IAuditReader
    {
        IReadOnlyList<AuditEntry> GetEntries();
        AuditVerificationResult VerifyIntegrity();
    }
}
