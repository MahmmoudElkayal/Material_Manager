using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.Windows
{
    /// <summary>
    /// Edits an existing catalog material with live validation and duplicate-name detection.
    /// </summary>
    public partial class EditMaterialWindow : Window
    {
        private static readonly string[] Categories = { "Concrete", "Steel", "Paint", "Tiles", "General" };
        private static readonly string[] Units = { "Ton", "kg", "m³", "m²", "Liter", "Piece" };

        private readonly Material _originalMaterial;
        private readonly IReadOnlyList<Material> _catalog;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private bool _isValid;

        public EditMaterialWindow(
            Material material,
            IReadOnlyList<Material> catalog,
            ICalculationService? calculationService = null,
            IDataValidationService? validationService = null)
        {
            ArgumentNullException.ThrowIfNull(material);
            ArgumentNullException.ThrowIfNull(catalog);

            _originalMaterial = material;
            _catalog = catalog;
            _calculationService = calculationService ?? new DefaultCalculationService();
            _validationService = validationService ?? new DefaultDataValidationService();

            InitializeComponent();

            CategoryCombo.ItemsSource = Categories;
            UnitCombo.ItemsSource = Units;

            NameBox.Text = material.Name;
            PriceBox.Text = material.UnitPrice.ToString(CultureInfo.InvariantCulture);

            CategoryCombo.SelectedItem = material.Category;
            if (CategoryCombo.SelectedIndex < 0)
                CategoryCombo.SelectedIndex = Array.IndexOf(Categories, "General");

            UnitCombo.SelectedItem = material.Unit;
            if (UnitCombo.SelectedIndex < 0)
                UnitCombo.SelectedIndex = 0;

            ValidateInputs();

            Loaded += (_, _) =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            };
        }

        public Material? UpdatedMaterial { get; private set; }

        private void Input_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidateInputs();
        }

        private void Input_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ValidateInputs();
        }

        private void ValidateInputs()
        {
            if (SaveButton is null || CategoryCombo is null || UnitCombo is null)
                return;

            string name = _validationService.SanitizeText(NameBox.Text);
            bool nameValid = name.Length > 0;

            bool priceValid = _calculationService.TryParsePositiveDecimal(
                PriceBox.Text,
                out decimal price,
                DataValidationService.MaxPrice);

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
                    Name = name,
                    Category = CategoryCombo.SelectedItem as string ?? string.Empty,
                    Unit = UnitCombo.SelectedItem as string ?? string.Empty,
                    UnitPrice = price
                };

                OperationResult validation = _validationService.ValidateMaterial(
                    candidate,
                    _catalog,
                    excludeSelf: _originalMaterial);

                if (!validation.Success)
                {
                    error = validation.ErrorMessage;
                    nameValid = false;
                }
            }

            SetBorderValidity(NameBox, nameValid);
            SetBorderValidity(PriceBox, priceValid);

            if (error.Length > 0)
            {
                ValidationText.Text = error;
                ValidationBanner.Visibility = Visibility.Visible;
            }
            else
            {
                ValidationText.Text = string.Empty;
                ValidationBanner.Visibility = Visibility.Collapsed;
            }

            _isValid = nameValid && priceValid && error.Length == 0;
            SaveButton.IsEnabled = _isValid;
        }

        private static void SetBorderValidity(Control control, bool isValid)
        {
            if (isValid)
                control.ClearValue(Control.BorderBrushProperty);
            else
                control.BorderBrush = Brushes.Red;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ValidateInputs();

            if (!_isValid)
                return;

            if (!_calculationService.TryParsePositiveDecimal(
                    PriceBox.Text,
                    out decimal price,
                    DataValidationService.MaxPrice))
            {
                ValidateInputs();
                return;
            }

            var updated = new Material
            {
                Name = _validationService.SanitizeText(NameBox.Text),
                Category = CategoryCombo.SelectedItem as string ?? string.Empty,
                Unit = UnitCombo.SelectedItem as string ?? string.Empty,
                UnitPrice = price
            };

            OperationResult validation = _validationService.ValidateMaterial(
                updated,
                _catalog,
                excludeSelf: _originalMaterial);

            if (!validation.Success)
            {
                ValidationText.Text = validation.ErrorMessage;
                ValidationBanner.Visibility = Visibility.Visible;
                SaveButton.IsEnabled = false;
                _isValid = false;
                return;
            }

            UpdatedMaterial = updated;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
