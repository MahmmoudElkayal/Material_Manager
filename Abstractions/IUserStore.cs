using System.Collections.Generic;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IUserStore
    {
        string StorageFilePath { get; }
        OperationResult<List<UserAccount>> Load(out bool storeCorrupted);
        OperationResult Save(IReadOnlyList<UserAccount> users);
    }
}
