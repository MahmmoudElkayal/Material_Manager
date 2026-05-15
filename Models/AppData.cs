using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Container class used for JSON serialization/deserialization of all app data.
    /// </summary>
    public class AppData
    {
        public List<Material> Materials { get; set; } = new List<Material>();
        public List<Order> Orders { get; set; } = new List<Order>();
    }
}
