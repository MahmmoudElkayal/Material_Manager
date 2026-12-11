using System.Collections.Generic;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Helpers;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services.Export
{
    public sealed class TextOrderExporter : IOrderExporter
    {
        public string FormatName => "Text Summary";
        public string Extension => ".txt";
        public string FileFilterEntry => "Text files (*.txt)|*.txt";

        public OperationResult Export(IReadOnlyList<Order> orders, string filePath, string? exportedBy = null)
        {
            return FileHelper.ExportSummaryToTxt(orders, filePath, exportedBy);
        }
    }
}
