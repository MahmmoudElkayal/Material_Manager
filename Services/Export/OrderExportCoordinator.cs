using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Services.Export
{
    public sealed class OrderExportCoordinator : IOrderExportCoordinator
    {
        private readonly IReadOnlyList<IOrderExporter> _exporters;

        public OrderExportCoordinator(IEnumerable<IOrderExporter> exporters)
        {
            ArgumentNullException.ThrowIfNull(exporters);
            _exporters = exporters.ToList();
            if (_exporters.Count == 0)
                throw new ArgumentException("At least one order exporter must be registered.", nameof(exporters));
        }

        public IReadOnlyList<IOrderExporter> Exporters => _exporters;

        public string BuildFilter()
        {
            return string.Join("|", _exporters.Select(e => e.FileFilterEntry));
        }

        public IOrderExporter? ResolveByPath(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return null;

            string ext = Path.GetExtension(filePath.Trim());
            return _exporters.FirstOrDefault(e =>
                string.Equals(e.Extension, ext, StringComparison.OrdinalIgnoreCase));
        }

        public OperationResult Export(IReadOnlyList<Order> orders, string filePath, string? exportedBy = null)
        {
            IOrderExporter? exporter = ResolveByPath(filePath);
            if (exporter is null)
                return OperationResult.Fail("Unsupported export format.");

            return exporter.Export(orders, filePath.Trim(), exportedBy);
        }
    }
}
