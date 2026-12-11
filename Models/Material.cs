using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Represents a construction material in the catalog.
    /// </summary>
    public class Material : ObservableObject
    {
        private string _name = string.Empty;
        private string _category = string.Empty;
        private string _unit = string.Empty;
        private decimal _unitPrice;

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public string Category
        {
            get => _category;
            set => SetProperty(ref _category, value);
        }

        public string Unit
        {
            get => _unit;
            set => SetProperty(ref _unit, value);
        }

        public decimal UnitPrice
        {
            get => _unitPrice;
            set => SetProperty(ref _unitPrice, value);
        }
    }
}
