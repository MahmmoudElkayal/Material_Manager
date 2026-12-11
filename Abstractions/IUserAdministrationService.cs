using System.Collections.Generic;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IUserAdministrationService
    {
        IReadOnlyList<UserAccount> GetUsers();
        OperationResult<UserAccount> CreateUser(string username, string password, UserRole role);
        OperationResult SetUserActive(string username, bool isActive);
        OperationResult SetUserRole(string username, UserRole role);
        OperationResult ResetUserPassword(string username, string newPassword);
        OperationResult UnlockUser(string username);
    }
}
