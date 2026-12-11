using System;
using System.Collections.Generic;
using System.Globalization;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class EditMaterialViewModel : ObservableObject
    {
        private static readonly IReadOnlyList<string> s_categories =
            new[] { "Concrete", "Steel", "Paint", "Tiles", "General" };

        private static readonly IReadOnlyList<string> s_units =
            new[] { "Ton", "kg", "m³", "m²", "Liter", "Piece" };

        private readonly Material _originalMaterial;
        private readonly IReadOnlyList<Material> _catalog;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;

        private string _name = string.Empty;
        private string _selectedCategory = "General";
        private string _selectedUnit = "Ton";
        private string _priceText = string.Empty;
        private bool _isNameInvalid;
        private bool _isPriceInvalid;
        private string _validationError = string.Empty;
        private bool _hasValidationError;
        private bool _canSave;

        public EditMaterialViewModel(
            Material originalMaterial,
            IReadOnlyList<Material> catalog,
            ICalculationService? calculationService = null,
            IDataValidationService? validationService = null)
        {
            _originalMaterial = originalMaterial ?? throw new ArgumentNullException(nameof(originalMaterial));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _calculationService = calculationService ?? new DefaultCalculationService();
            _validationService = validationService ?? new DefaultDataValidationService();

            _name = originalMaterial.Name;
            _selectedCategory = Array.IndexOf((string[])s_categories, originalMaterial.Category) >= 0
                ? originalMaterial.Category
                : "General";
            _selectedUnit = Array.IndexOf((string[])s_units, originalMaterial.Unit) >= 0
                ? originalMaterial.Unit
                : "Ton";
            _priceText = originalMaterial.UnitPrice.ToString(CultureInfo.InvariantCulture);

            Validate();
        }

        public IReadOnlyList<string> Categories => s_categories;
        public IReadOnlyList<string> Units => s_units;

        public string Name
        {
            get => _name;
            set
            {
                if (SetProperty(ref _name, value))
                    Validate();
            }
        }

        public string SelectedCategory
        {
            get => _selectedCategory;
            set
            {
                if (SetProperty(ref _selectedCategory, value))
                    Validate();
            }
        }

        public string SelectedUnit
        {
            get => _selectedUnit;
            set
            {
                if (SetProperty(ref _selectedUnit, value))
                    Validate();
            }
        }

        public string PriceText
        {
            get => _priceText;
            set
            {
                if (SetProperty(ref _priceText, value))
                    Validate();
            }
        }

        public bool IsNameInvalid
        {
            get => _isNameInvalid;
            private set => SetProperty(ref _isNameInvalid, value);
        }

        public bool IsPriceInvalid
        {
            get => _isPriceInvalid;
            private set => SetProperty(ref _isPriceInvalid, value);
        }

        public string ValidationError
        {
            get => _validationError;
            private set => SetProperty(ref _validationError, value);
        }

        public bool HasValidationError
        {
            get => _hasValidationError;
            private set => SetProperty(ref _hasValidationError, value);
        }

        public bool CanSave
        {
            get => _canSave;
            private set => SetProperty(ref _canSave, value);
        }

        public Material? BuildUpdatedMaterial()
        {
            Validate();
            if (!CanSave)
                return null;

            if (!_calculationService.TryParsePositiveDecimal(
                    PriceText, out decimal price, DataValidationService.MaxPrice))
            {
                Validate();
                return null;
            }

            var updated = new Material
            {
                Name = _validationService.SanitizeText(Name),
                Category = SelectedCategory,
                Unit = SelectedUnit,
                UnitPrice = price
            };

            OperationResult result = _validationService.ValidateMaterial(
                updated,
                _catalog,
                excludeSelf: _originalMaterial);

            if (!result.Success)
            {
                ValidationError = result.ErrorMessage;
                HasValidationError = true;
                CanSave = false;
                return null;
            }

            return updated;
        }

        private void Validate()
        {
            string cleanName = _validationService.SanitizeText(Name);
            bool nameValid = cleanName.Length > 0;
            bool priceValid = _calculationService.TryParsePositiveDecimal(
                PriceText, out decimal price, DataValidationService.MaxPrice);

            string error = string.Empty;

            if (!nameValid)
            {
                error = "Material name is required.";
            }
            else if (!priceValid)
            {
                error = "Unit price must be greater than zero and at most "
                    + DataValidationService.MaxPrice.ToString(CultureInfo.InvariantCulture) + ".";
            }
            else
            {
                var candidate = new Material
                {
                    Name = cleanName,
                    Category = SelectedCategory,
                    Unit = SelectedUnit,
                    UnitPrice = price
                };

                OperationResult result = _validationService.ValidateMaterial(
                    candidate,
                    _catalog,
                    excludeSelf: _originalMaterial);

                if (!result.Success)
                {
                    error = result.ErrorMessage;
                    nameValid = false;
                }
            }

            IsNameInvalid = !nameValid;
            IsPriceInvalid = !priceValid;
            ValidationError = error;
            HasValidationError = error.Length > 0;
            CanSave = nameValid && priceValid && error.Length == 0;
        }
    }
}
