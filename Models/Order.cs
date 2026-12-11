using System;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Represents a purchase order created from a calculator result.
    /// </summary>
    public class Order
    {
        public int OrderNumber { get; set; }

        public string MaterialName { get; set; } = string.Empty;

        public string Category { get; set; } = string.Empty;

        public decimal Quantity { get; set; }

        public string Unit { get; set; } = string.Empty;

        public decimal UnitPrice { get; set; }

        /// <summary>Quantity multiplied by unit price (in EGP).</summary>
        public decimal Total { get; set; }

        public DateTime Date { get; set; }

        /// <summary>Pending or Delivered.</summary>
        public string Status { get; set; } = "Pending";

        public string Notes { get; set; } = string.Empty;

        public string CreatedBy { get; set; } = string.Empty;
    }
}
