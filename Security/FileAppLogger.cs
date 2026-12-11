using System;
using ConstructionMaterialManager.Abstractions;

namespace ConstructionMaterialManager.Security
{
    public sealed class FileAppLogger : IAppLogger
    {
        public void LogError(string context, Exception ex)
        {
            AppLogger.LogError(context, ex);
        }

        public void LogInfo(string context, string message)
        {
            AppLogger.LogInfo(context, message);
        }
    }
}
