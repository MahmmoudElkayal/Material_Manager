using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ConstructionMaterialManager.Security
{
    /// <summary>
    /// Central location for the application's on-disk paths.
    /// </summary>
    public static class AppPaths
    {
        /// <summary>
        /// Root folder for all application data, under the per-user local application data.
        /// </summary>
        public static string AppDataDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ConstructionMaterialManager");

        /// <summary>
        /// DPAPI-protected user account store.
        /// </summary>
        public static string UsersFilePath => Path.Combine(AppDataDirectory, "users.dat");

        /// <summary>
        /// Hash-chained audit log (one JSON object per line).
        /// </summary>
        public static string AuditLogFilePath => Path.Combine(AppDataDirectory, "audit.jsonl");

        /// <summary>
        /// Folder for diagnostic application logs.
        /// </summary>
        public static string LogsDirectory => Path.Combine(AppDataDirectory, "logs");

        /// <summary>
        /// Creates the directory when missing and, on Windows, restricts its ACL to the
        /// current user plus the local Administrators and SYSTEM accounts. Directory
        /// hardening is best effort so restricted environments never break the application.
        /// </summary>
        public static void EnsureSecureDirectory(string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                return;

            Directory.CreateDirectory(directoryPath);

            if (!OperatingSystem.IsWindows())
                return;

            try
            {
                var directoryInfo = new DirectoryInfo(directoryPath);
                DirectorySecurity security = directoryInfo.GetAccessControl();
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

                AddFullControlRule(security, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                AddFullControlRule(security, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null));

                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    SecurityIdentifier? userSid = identity.User;
                    if (userSid is not null)
                        AddFullControlRule(security, userSid);
                }

                directoryInfo.SetAccessControl(security);
            }
            catch
            {
                // Directory hardening is best effort; never block the caller.
            }
        }

        private static void AddFullControlRule(DirectorySecurity security, SecurityIdentifier sid)
        {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }
    }
}
