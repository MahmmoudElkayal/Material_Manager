using System;
using System.IO;
using System.Text;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Minimal, always-safe file logger. Every write is wrapped in try/catch so logging
    /// can never crash or interrupt the application.
    /// </summary>
    public static class AppLogger
    {
        private static readonly object _lock = new object();

        public static void LogError(string context, Exception ex)
        {
            Write("ERROR", context, ex?.ToString() ?? "(no exception information)");
        }

        public static void LogInfo(string context, string message)
        {
            Write("INFO", context, message);
        }

        private static void Write(string level, string? context, string? message)
        {
            lock (_lock)
            {
                try
                {
                    string directory = AppPaths.LogsDirectory;
                    if (!Directory.Exists(directory))
                        AppPaths.EnsureSecureDirectory(directory);

                    DateTime timestamp = DateTime.UtcNow;
                    string filePath = Path.Combine(directory, $"app_{timestamp:yyyyMMdd}.log");

                    var builder = new StringBuilder(256);
                    builder.Append(timestamp.ToString("O"))
                           .Append(" [")
                           .Append(level)
                           .Append("] ")
                           .Append(string.IsNullOrWhiteSpace(context) ? "(unknown)" : SingleLine(context))
                           .Append(": ")
                           .Append(SingleLine(message))
                           .AppendLine();

                    File.AppendAllText(filePath, builder.ToString(), new UTF8Encoding(false));
                }
                catch
                {
                    // Logging must never propagate failures to the caller.
                }
            }
        }

        private static string SingleLine(string? value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            return value
                .Replace("\r\n", " | ")
                .Replace('\r', ' ')
                .Replace('\n', ' ');
        }
    }
}
