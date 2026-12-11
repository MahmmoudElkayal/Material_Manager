using System.Collections.Generic;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Abstractions
{
    /// <summary>
    /// Strategy interface for exporting purchase order summaries (OCP).
    /// </summary>
    public interface IOrderExporter
    {
        string FormatName { get; }
        string Extension { get; }
        string FileFilterEntry { get; }

        OperationResult Export(IReadOnlyList<Order> orders, string filePath, string? exportedBy = null);
    }

    public interface IOrderExportCoordinator
    {
        IReadOnlyList<IOrderExporter> Exporters { get; }
        string BuildFilter();
        IOrderExporter? ResolveByPath(string filePath);
        OperationResult Export(IReadOnlyList<Order> orders, string filePath, string? exportedBy = null);
    }
}
