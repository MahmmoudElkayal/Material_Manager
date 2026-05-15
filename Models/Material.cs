namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Represents a construction material in the catalog.
    /// </summary>
    public class Material
    {
        public string Name { get; set; }
        public string Category { get; set; } // Concrete, Steel, Paint, Tiles, General
        public string Unit { get; set; }     // Ton, kg, m³, m², Liter, Piece
        public decimal UnitPrice { get; set; } // Price in EGP
    }
}
