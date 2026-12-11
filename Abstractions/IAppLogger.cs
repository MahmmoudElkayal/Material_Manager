using System;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IAppLogger
    {
        void LogError(string context, Exception ex);
        void LogInfo(string context, string message);
    }
}
