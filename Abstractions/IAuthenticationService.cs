using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IAuthenticationService
    {
        bool HasAnyUsers { get; }
        bool IsStoreCorrupted { get; }
        string StoreErrorMessage { get; }

        OperationResult<UserAccount> CreateInitialAdmin(string username, string password);
        OperationResult<UserAccount> Login(string username, string password);
        void Logout();
        OperationResult ChangePassword(string currentPassword, string newPassword);
    }
}
