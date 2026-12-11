using System.Collections.Generic;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Container class used for JSON serialization/deserialization of all app data.
    /// </summary>
    public class AppData
    {
        /// <summary>Schema version of the persisted data. Missing values default to 1.</summary>
        public int SchemaVersion { get; set; } = 1;

        public List<Material> Materials { get; set; } = new List<Material>();

        public List<Order> Orders { get; set; } = new List<Order>();
    }
}
