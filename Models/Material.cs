namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Represents a construction material in the catalog.
    /// </summary>
    public class Material
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>One of: Concrete, Steel, Paint, Tiles, General.</summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>One of: Ton, kg, m³, m², Liter, Piece.</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>Price per unit in EGP.</summary>
        public decimal UnitPrice { get; set; }
    }
}
