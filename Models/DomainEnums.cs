using System;

namespace ConstructionMaterialManager.Models
{
    public enum MaterialCategory
    {
        Concrete,
        Steel,
        Paint,
        Tiles,
        General
    }

    public enum MeasurementUnit
    {
        Ton,
        Kilogram,
        CubicMeter,
        SquareMeter,
        Liter,
        Piece
    }

    public enum OrderStatus
    {
        Pending,
        Delivered
    }

    /// <summary>
    /// Converts strongly-typed domain enums to and from the display strings stored in JSON and XAML.
    /// </summary>
    public static class DomainEnumExtensions
    {
        public static string ToDisplayName(this MaterialCategory category) => category switch
        {
            MaterialCategory.Concrete => "Concrete",
            MaterialCategory.Steel => "Steel",
            MaterialCategory.Paint => "Paint",
            MaterialCategory.Tiles => "Tiles",
            MaterialCategory.General => "General",
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
        };

        public static string ToDisplayName(this MeasurementUnit unit) => unit switch
        {
            MeasurementUnit.Ton => "Ton",
            MeasurementUnit.Kilogram => "kg",
            MeasurementUnit.CubicMeter => "m³",
            MeasurementUnit.SquareMeter => "m²",
            MeasurementUnit.Liter => "Liter",
            MeasurementUnit.Piece => "Piece",
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null)
        };

        public static string ToDisplayName(this OrderStatus status) => status switch
        {
            OrderStatus.Pending => "Pending",
            OrderStatus.Delivered => "Delivered",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
        };

        public static bool TryParseCategory(string? value, out MaterialCategory category)
        {
            switch (value)
            {
                case "Concrete": category = MaterialCategory.Concrete; return true;
                case "Steel": category = MaterialCategory.Steel; return true;
                case "Paint": category = MaterialCategory.Paint; return true;
                case "Tiles": category = MaterialCategory.Tiles; return true;
                case "General": category = MaterialCategory.General; return true;
                default: category = default; return false;
            }
        }

        public static bool TryParseUnit(string? value, out MeasurementUnit unit)
        {
            switch (value)
            {
                case "Ton": unit = MeasurementUnit.Ton; return true;
                case "kg": unit = MeasurementUnit.Kilogram; return true;
                case "m³": unit = MeasurementUnit.CubicMeter; return true;
                case "m²": unit = MeasurementUnit.SquareMeter; return true;
                case "Liter": unit = MeasurementUnit.Liter; return true;
                case "Piece": unit = MeasurementUnit.Piece; return true;
                default: unit = default; return false;
            }
        }

        public static bool TryParseStatus(string? value, out OrderStatus status)
        {
            switch (value)
            {
                case "Pending": status = OrderStatus.Pending; return true;
                case "Delivered": status = OrderStatus.Delivered; return true;
                default: status = default; return false;
            }
        }
    }
}
