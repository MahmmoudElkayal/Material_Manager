using System;
using ConstructionMaterialManager.ViewModels;

namespace ConstructionMaterialManager.Models
{
    /// <summary>
    /// Represents a purchase order created from a calculator result.
    /// </summary>
    public class Order : ObservableObject
    {
        private int _orderNumber;
        private string _materialName = string.Empty;
        private string _category = string.Empty;
        private decimal _quantity;
        private string _unit = string.Empty;
        private decimal _unitPrice;
        private decimal _total;
        private DateTime _date;
        private string _status = "Pending";
        private string _notes = string.Empty;
        private string _createdBy = string.Empty;

        public int OrderNumber
        {
            get => _orderNumber;
            set => SetProperty(ref _orderNumber, value);
        }

        public string MaterialName
        {
            get => _materialName;
            set => SetProperty(ref _materialName, value);
        }

        public string Category
        {
            get => _category;
            set => SetProperty(ref _category, value);
        }

        public decimal Quantity
        {
            get => _quantity;
            set => SetProperty(ref _quantity, value);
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

        public decimal Total
        {
            get => _total;
            set => SetProperty(ref _total, value);
        }

        public DateTime Date
        {
            get => _date;
            set => SetProperty(ref _date, value);
        }

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        public string Notes
        {
            get => _notes;
            set => SetProperty(ref _notes, value);
        }

        public string CreatedBy
        {
            get => _createdBy;
            set => SetProperty(ref _createdBy, value);
        }
    }
}
