using System.Collections.Generic;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services
{
    public sealed class DefaultDataValidationService : IDataValidationService
    {
        public string SanitizeText(string? input, int maxLength = DataValidationService.MaxNameLength)
            => DataValidationService.SanitizeText(input, maxLength);

        public string SanitizeForExport(string? input)
            => DataValidationService.SanitizeForExport(input);

        public OperationResult ValidateFilePath(
            string? filePath,
            IEnumerable<string>? allowedExtensions = null)
            => DataValidationService.ValidateFilePath(filePath, allowedExtensions);

        public OperationResult ValidateMaterial(
            Material? material,
            IEnumerable<Material>? existingCatalog = null,
            Material? excludeSelf = null)
            => DataValidationService.ValidateMaterial(material, existingCatalog, excludeSelf);

        public OperationResult ValidateOrder(Order? order)
            => DataValidationService.ValidateOrder(order);

        public OperationResult<AppData> ValidateAndSanitizeAppData(AppData? data)
            => DataValidationService.ValidateAndSanitizeAppData(data);
    }
}
