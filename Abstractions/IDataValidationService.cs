using System.Collections.Generic;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    public interface IDataValidationService
    {
        string SanitizeText(string? input, int maxLength = DataValidationService.MaxNameLength);
        string SanitizeForExport(string? input);
        OperationResult ValidateFilePath(string? filePath, IEnumerable<string>? allowedExtensions = null);
        OperationResult ValidateMaterial(
            Material? material,
            IEnumerable<Material>? existingCatalog = null,
            Material? excludeSelf = null);
        OperationResult ValidateOrder(Order? order);
        OperationResult<AppData> ValidateAndSanitizeAppData(AppData? data);
    }
}
