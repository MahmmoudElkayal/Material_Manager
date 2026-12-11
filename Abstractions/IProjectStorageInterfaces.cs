using System.Collections.Generic;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    /// <summary>
    /// Strategy interface for saving and loading project files in a specific format (OCP).
    /// </summary>
    public interface IProjectStorageProvider
    {
        string FormatName { get; }
        string Extension { get; }
        string FileFilterEntry { get; }
        bool RequiresPassword { get; }

        bool CanLoad(string filePath);
        OperationResult Save(AppData data, string filePath, string? password = null);
        OperationResult<AppData> Load(string filePath, string? password = null);
    }

    public interface IProjectStorageCoordinator
    {
        IReadOnlyList<IProjectStorageProvider> Providers { get; }
        string BuildOpenFilter();
        string BuildSaveFilter();
        IProjectStorageProvider? ResolveForSave(string filePath, bool forceEncrypted = false);
        IProjectStorageProvider? ResolveForLoad(string filePath);
        bool RequiresPasswordForSave(string filePath, bool forceEncrypted = false);
        bool RequiresPasswordForLoad(string filePath);
        OperationResult Save(AppData data, string filePath, string? password = null, bool forceEncrypted = false);
        OperationResult<AppData> Load(string filePath, string? password = null);
    }
}
