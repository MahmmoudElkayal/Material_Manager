# MaterialManager

A WPF desktop application for managing construction materials, calculating quantities, and tracking purchase orders. Built with .NET 8 and designed for the Egyptian construction market (prices in EGP).

## Features

### Material Catalog
- Add, view, and delete construction materials
- Categories: Concrete, Steel, Paint, Tiles, General
- Units: Ton, kg, m³, m², Liter, Piece
- Color-coded rows by category

### Engineering Calculators
Four specialized calculators with built-in waste factors:

| Calculator | Formula | Waste |
|---|---|---|
| **Concrete** | Volume = L × W × D × Count | +10% |
| **Steel** | Weight = (D² / 162) × Length × Count | +5% |
| **Paint** | Liters = (Area × Coats) / CoverageRate | — |
| **Tiles** | Tiles = ceil((L × W) / TileArea × (1 + Waste%)) | Configurable 5-20% |

### Order Management
- Create purchase orders from calculator results
- Track order status (Pending / Delivered)
- Filter by category, status, and date range
- Search by material name
- Export order summary as text file

### Data Persistence
- Save and load data as JSON
- Summary dashboard with catalog count, order stats, and monthly spending

## Tech Stack

- **.NET 8** (WPF)
- **C# 12** with nullable reference types
- **System.Text.Json** for serialization
- **Windows Presentation Foundation** for UI

## Getting Started

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10/11

### Build & Run

```bash
# Clone the repository
git clone https://github.com/<your-username>/MaterialManager.git
cd MaterialManager

# Restore dependencies
dotnet restore

# Build
dotnet build

# Run
dotnet run
```

Or open `WPF_Project.slnx` in Visual Studio 2022+ and press F5.

## Project Structure

```
MaterialManager/
├── Models/
│   ├── Material.cs       # Material catalog entry
│   ├── Order.cs          # Purchase order record
│   └── AppData.cs        # JSON serialization container
├── Windows/
│   ├── MainWindow.xaml   # Main catalog & dashboard
│   ├── CalculatorWindow  # 4-tab engineering calculator
│   └── OrdersWindow      # Order management & filtering
├── Helpers/
│   └── FileHelper.cs     # JSON I/O and text export
└── App.xaml              # Global styles & color palette
```

## License

MIT
