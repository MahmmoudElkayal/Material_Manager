# MaterialManager

A WPF desktop application for managing construction materials, calculating quantities, and tracking purchase orders. Built with .NET 8 and designed for the Egyptian construction market (prices in EGP).

**Version 3.0** upgrades the codebase to a **SOLID + MVVM** architecture with full dependency inversion, segregated interfaces, pluggable storage/export providers (JSON, AES-256-GCM `.cmm`, TXT, and formula-safe CSV), hardened local security, and 248 automated xUnit tests.

## Features

### Material Catalog
- Add, edit, and delete construction materials (Admin role enforced)
- Categories: Concrete, Steel, Paint, Tiles, General
- Units: Ton, kg, m³, m², Liter, Piece
- Color-coded rows by category
- Real-time validation and case-insensitive duplicate detection
- Confirmation warning when deleting or renaming a material referenced by existing orders

### Engineering Calculators
Four specialized calculators with built-in waste factors:

| Calculator | Formula | Waste |
|---|---|---|
| **Concrete** | Volume = L × W × D × Count | +10% |
| **Steel** | Weight = (D² / 162) × Length × Count | +5% |
| **Paint** | Liters = (Area × Coats) / CoverageRate | — |
| **Tiles** | Tiles = ceil((L × W) / TileArea × (1 + Waste%)) | Configurable 5–20% |

### Order Management
- Create purchase orders directly from calculator results
- Unit-aware ordering (`Ton → kg` for Steel, `m² → Piece` for Tiles) and inline mismatch warnings with manual quantity override
- Track order status (`Pending` / `Delivered`) and record `CreatedBy` + calculation `Notes`
- Filter by search text, category, status, and date range
- Export order summaries as **Text (`.txt`)** or **CSV (`.csv`)** with RFC-4180 quoting and CWE-1236 formula-injection neutralization

### Data Persistence
- Save and load data as JSON (`.json`, schema versions 1–10)
- Save and load authenticated password-encrypted **`.cmm`** project files (`CMM-ENC-V2`, backward compatible with `CMM-ENC-V1`)
- Summary dashboard with catalog count, order stats, and **This Month / All Time** spend toggle
- Optional sample data set in `sample_data.json`

## Security Architecture (v2.1 – v3.0)

All security features run locally; nothing leaves the machine.

- **PBKDF2-SHA256 Authentication & Lockout**:
  - 310,000 iterations, 16-byte CSPRNG salt, 32-byte hash, constant-time `CryptographicOperations.FixedTimeEquals`
  - Timing-safe unknown-username handling (executes dummy PBKDF2 verification to eliminate timing oracles)
  - 5-attempt / 5-minute account lockout (`TimeProvider`-driven) with Admin unlock
  - Password policy: 8–128 chars with at least 1 uppercase, 1 lowercase, and 1 digit
  - Async PBKDF2 execution off the WPF UI thread (`IsBusy` wait state)
- **Fail-Closed DPAPI User Store**:
  - `DpapiUserStore` protects `users.dat` with Windows DPAPI (`CurrentUser` scope), GUID atomic temp-file writes, and a cross-process named `Mutex`
  - Empty or corrupted `users.dat` fails closed (`IsStoreCorrupted == true`), blocking both sign-in and first-run setup
- **Session & Idle Auto-Lock**:
  - Lock / Switch User loop never re-exposes `MainWindow` while unauthenticated
  - Automatic session lock after **15 minutes** of user inactivity
- **Role-Based Access Control (RBAC)**:
  - `Admin` vs `User` roles enforced across `AuthService`, ViewModels, and UI
  - Last-admin protection prevents deactivating or demoting the final active administrator
- **Authenticated Encryption (`.cmm`)**:
  - **AES-256-GCM** (`CMM-ENC-V2`) with PBKDF2-SHA256 key derivation and full header binding (`Format|Kdf|Iterations`) in GCM associated data (AAD), while still decrypting legacy `CMM-ENC-V1` files
- **Tamper-Evident Audit Log (`audit.jsonl`)**:
  - Append-only JSONL chained with **keyed HMAC-SHA256** (`audit.jsonl.key` protected by Windows DPAPI), `O(1)` tail cache, and no silent chain reset on corrupt tail lines
  - `VerifyIntegrity()` detects edited entries, deleted lines, unkeyed SHA-256 chain recomputations, or missing integrity keys
- **Input, Export & Crash Hardening**:
  - Re-computed order totals on load, 10 MB file size cap, `MaxDepth` JSON guards, reserved Windows device name blocking (`CON`, `NUL`, `COM1`…), newline-injection sanitization, CSV formula-injection neutralization, and global unhandled exception logging without exposing stack traces

## SOLID & MVVM Architecture (v3.0)

- **Single Responsibility (SRP)**: Persistence (`DpapiUserStore`), session/auth (`AuthService`), calculation (`DefaultCalculationService`), validation (`DefaultDataValidationService`), storage (`ProjectStorageCoordinator`), exports (`OrderExportCoordinator`), and UI state (`ViewModels/*`) are separated cleanly; WPF code-behind files are thin binding shells.
- **Open/Closed (OCP)**: Pluggable `IProjectStorageProvider` (`.json`, `.cmm`), `IOrderExporter` (`.txt`, `.csv`), `IUnitConversionRule` (`SteelTonToKgRule`, `TilesAreaToPieceRule`), and strongly-typed domain enums (`MaterialCategory`, `MeasurementUnit`, `OrderStatus`).
- **Liskov Substitution (LSP)**: Sealed immutable `OperationResult` / `OperationResult<T>` implementing covariant `IOperationResult` / `IOperationResult<out T>`.
- **Interface Segregation (ISP)**: Windows and ViewModels depend only on narrow contracts (`ISessionContext`, `IAuthenticationService`, `IUserAdministrationService`, `IAuditWriter`, `IAuditReader`, `IDialogService`, `IFileDialogService`, `IApplicationLifecycleService`).
- **Dependency Inversion (DIP)**: `AppCompositionRoot` wires all dependencies from abstractions down to implementations, enabling 100% headless unit testing of ViewModels and time-dependent lockouts (`TimeProvider`).

## Tech Stack

- **.NET 8** (WPF, `net8.0-windows`)
- **C# 12** with nullable reference types enabled
- **System.Text.Json** & **System.Security.Cryptography** (`AesGcm`, `HMACSHA256`, `Rfc2898DeriveBytes`, Windows `ProtectedData`)
- **xUnit** for automated domain, crypto, architecture, and headless MVVM tests

## Getting Started

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or newer SDK targeting .NET 8)
- Windows 10/11

### Build & Run

```bash
# Restore dependencies
dotnet restore MaterialManager.sln

# Build the solution (application + tests)
dotnet build MaterialManager.sln --no-incremental

# Run the application
dotnet run --project ConstructionMaterialManager.csproj
```

Or open `MaterialManager.sln` in Visual Studio 2022+ and press F5.

### Test

```bash
# Run the full xUnit suite (248 tests)
dotnet test MaterialManager.sln --verbosity normal
```

All file-based tests run inside unique temporary directories under `%TEMP%` and clean up on disposal, never touching `%LocalAppData%\ConstructionMaterialManager`.

## Project Structure

```
MaterialManager/
├── MaterialManager.sln                          # Solution (app + tests)
├── ConstructionMaterialManager.csproj           # WPF application project
├── sample_data.json                             # Example catalogue and orders
├── App.xaml / App.xaml.cs                       # Startup composition, styles & global error hooks
├── Abstractions/                                # Segregated interfaces (ISP / DIP / OCP)
├── Models/                                      # Observable models, DomainEnums, UserAccount, AuditEntry
├── ViewModels/                                  # ObservableObject, RelayCommand, AsyncRelayCommand & 8 ViewModels
├── Services/
│   ├── AppCompositionRoot.cs                    # Single Composition Root
│   ├── OperationResult.cs                       # Sealed immutable LSP result contracts
│   ├── CalculationService.cs / DefaultCalculationService.cs / DefaultUnitConversionPolicy.cs
│   ├── DataValidationService.cs / DefaultDataValidationService.cs
│   ├── Storage/                                 # IProjectStorageProvider (.json, .cmm) & Coordinator
│   ├── Export/                                  # IOrderExporter (.txt, .csv) & Coordinator
│   └── Wpf/                                     # WPF dialog, file dialog & lifecycle adapters
├── Security/                                    # PBKDF2, AES-256-GCM, DPAPI store, Auth, HMAC Audit, Logger
├── Helpers/                                     # FileHelper (atomic JSON & TXT export)
├── Windows/                                     # Thin MVVM WPF Views (Main, Calculator, Orders, Auth/Security dialogs)
└── Tests/
    └── ConstructionMaterialManager.Tests/       # 248 unit, security, SOLID & headless ViewModel tests
```

## License

MIT
