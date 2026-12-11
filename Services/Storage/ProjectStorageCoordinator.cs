using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services.Storage
{
    public sealed class ProjectStorageCoordinator : IProjectStorageCoordinator
    {
        private readonly IReadOnlyList<IProjectStorageProvider> _providers;

        public ProjectStorageCoordinator(IEnumerable<IProjectStorageProvider> providers)
        {
            ArgumentNullException.ThrowIfNull(providers);
            _providers = providers.ToList();
            if (_providers.Count == 0)
                throw new ArgumentException("At least one storage provider must be registered.", nameof(providers));
        }

        public IReadOnlyList<IProjectStorageProvider> Providers => _providers;

        public string BuildOpenFilter()
        {
            string allPatterns = string.Join(";", _providers.Select(p => "*" + p.Extension));
            var parts = new List<string> { $"Supported Files ({allPatterns})|{allPatterns}" };
            parts.AddRange(_providers.Select(p => p.FileFilterEntry));
            return string.Join("|", parts);
        }

        public string BuildSaveFilter()
        {
            return string.Join("|", _providers.Select(p => p.FileFilterEntry));
        }

        public IProjectStorageProvider? ResolveForSave(string filePath, bool forceEncrypted = false)
        {
            if (forceEncrypted)
            {
                return _providers.FirstOrDefault(p => p.RequiresPassword) ?? _providers.FirstOrDefault();
            }

            if (string.IsNullOrWhiteSpace(filePath))
                return null;

            string trimmedPath = filePath.Trim();

            // Preserve encryption when saving back over an existing encrypted file (e.g., encrypted .json).
            if (File.Exists(trimmedPath))
            {
                IProjectStorageProvider? existingEncrypted = _providers.FirstOrDefault(p =>
                    p.RequiresPassword && p.CanLoad(trimmedPath));
                if (existingEncrypted is not null)
                    return existingEncrypted;
            }

            string ext = Path.GetExtension(trimmedPath);
            IProjectStorageProvider? byExtension = _providers.FirstOrDefault(p =>
                string.Equals(p.Extension, ext, StringComparison.OrdinalIgnoreCase));

            if (byExtension is not null)
                return byExtension;

            return _providers.FirstOrDefault(p => p.CanLoad(trimmedPath));
        }

        public IProjectStorageProvider? ResolveForLoad(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return null;

            string trimmedPath = filePath.Trim();

            // Check encrypted/specialized sniffers before fallback extension providers.
            return _providers.FirstOrDefault(p => p.RequiresPassword && p.CanLoad(trimmedPath))
                ?? _providers.FirstOrDefault(p => p.CanLoad(trimmedPath));
        }

        public bool RequiresPasswordForSave(string filePath, bool forceEncrypted = false)
            => ResolveForSave(filePath, forceEncrypted)?.RequiresPassword ?? false;

        public bool RequiresPasswordForLoad(string filePath)
            => ResolveForLoad(filePath)?.RequiresPassword ?? false;

        public OperationResult Save(AppData data, string filePath, string? password = null, bool forceEncrypted = false)
        {
            IProjectStorageProvider? provider = ResolveForSave(filePath, forceEncrypted);
            if (provider is null)
                return OperationResult.Fail("Unsupported save file format.");

            return provider.Save(data, filePath.Trim(), password);
        }

        public OperationResult<AppData> Load(string filePath, string? password = null)
        {
            IProjectStorageProvider? provider = ResolveForLoad(filePath);
            if (provider is null)
                return OperationResult<AppData>.Fail("Unsupported project file format.");

            return provider.Load(filePath.Trim(), password);
        }
    }
}
