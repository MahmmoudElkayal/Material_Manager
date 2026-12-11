# MaterialManager

A WPF desktop application for managing construction materials, calculating quantities, and tracking purchase orders. Built with .NET 8 and designed for the Egyptian construction market (prices in EGP).

**Version 2.0** adds local user accounts, role-based access control, password-encrypted project files, and a tamper-evident audit trail on top of the original catalog, calculators, and order management features.

## Features

### Material Catalog
- Add, edit, and delete construction materials
- Categories: Concrete, Steel, Paint, Tiles, General
- Units: Ton, kg, m³, m², Liter, Piece
- Color-coded rows by category
- Duplicate names are detected case-insensitively; names, categories, units, and prices are validated before saving

### Engineering Calculators
Four specialized calculators with built-in waste factors:

| Calculator | Formula | Waste |
|---|---|---|
| **Concrete** | Volume = L × W × D × Count | +10% (configurable) |
| **Steel** | Weight = (D² / 162) × Length × Count | +5% (configurable) |
| **Paint** | Liters = (Area × Coats) / CoverageRate | — |
| **Tiles** | Tiles = ceil((L × W) / TileArea × (1 + Waste%)) | Configurable 5–20% |

### Order Management
- Create purchase orders from calculator results
- Track order status (Pending / Delivered)
- Filter by category, status, and date range
- Search by material name
- Export order summary as a text file (with Pending / Delivered / Other counts)
- Unit-aware ordering: steel results convert from tons to kilograms, and tile results can use the computed piece count when a material is priced per piece

### Data Persistence
- Save and load data as JSON (schema versions 1–10)
- Summary dashboard with catalog count, order stats, and monthly spending
- Save and load password-encrypted `.cmm` project files
- Optional sample data set in `sample_data.json`

## Security (v2.0)

All security features run locally; nothing leaves the machine.

### Authentication & Accounts
- First-run administrator creation; the local store is created once and then locked to that admin
- Passwords are stored only as **PBKDF2-SHA256** hashes (16-byte random salt, 32-byte hash, 310,000 iterations by default)
- Password policy: 8–128 characters with at least one uppercase letter, one lowercase letter, and one digit
- **Account lockout** after 5 failed sign-in attempts (5-minute lockout); administrators can unlock accounts
- The user store (`users.dat`) is protected with **Windows DPAPI** (`CurrentUser` scope) and written atomically
- Public account views (`CurrentUser`, `GetUsers()`) never expose hash or salt material

### Role-Based Access Control
- Roles: `User` and `Admin`
- Only administrators can create users, activate/deactivate accounts, change roles, reset passwords, unlock accounts, or list all users
- **Last-admin protection**: the only active administrator cannot be deactivated or demoted, and administrators cannot deactivate their own account

### Encrypted Project Files
- Save/load application data as `.cmm` files encrypted with **AES-256-GCM**
- Encryption keys are derived from the password with PBKDF2-SHA256
- The envelope records only non-secret parameters (`Format`, `Kdf`, `Iterations`, `Salt`, `Nonce`, `Tag`)
- Wrong passwords, tampered ciphertext, tampered nonce/tag/salt, and unknown format/KDF headers all fail with a generic error and never leak plaintext

### Audit Log
- Append-only `audit.jsonl` written as one JSON object per line
- Each entry stores the SHA-256 hash of the previous entry, starting from `GENESIS`, forming a hash chain
- `VerifyIntegrity()` detects edited entries, reordered entries, and deleted lines, reporting the first tampered sequence number
- Newlines, tabs, and control characters in audit fields are sanitized so they cannot forge extra log lines
- The audit log viewer is available from the main window

### Input & File Validation
- Central validation for materials, orders, and whole data sets
- Totals are re-computed and verified on load (`Quantity × UnitPrice` must match `Total`), so tampered files are rejected
- Duplicate material names and duplicate order numbers are rejected
- File size limit of **10 MB** for JSON and encrypted files; empty files and malformed JSON are rejected
- Windows reserved device names (`CON`, `NUL`, `COM1`, `LPT9`, …) and invalid characters are rejected for export paths
- JSON is written atomically through a temporary file, so a failed save never corrupts an existing file

## v2.0 Improvements & Bug Fixes
- Added local accounts, RBAC, lockout, password change/reset, and user management UI
- Added AES-256-GCM encrypted project save/load and a hash-chained audit log
- Order totals are validated against quantity and unit price on load and before saving
- Calculator results now align with catalogue units (Ton → kg, m² → piece counts) and clearly flag genuine unit mismatches instead of producing silently wrong orders
- Decimal parsing used for persistable data is culture-invariant, so comma-decimal locales cannot corrupt numbers
- The paint calculator accepts wall dimensions (L × H) in addition to a prepared area
- Tile waste is restricted to 5–20%, and tile counts round up using `Math.Ceiling`
- The text export reports Pending / Delivered / Other counts and sanitizes newlines in free-text fields
- Numeric input is bounded and guarded against overflow throughout the calculators and validators

## Tech Stack

- **.NET 8** (WPF)
- **C# 12** with nullable reference types
- **System.Text.Json** for serialization
- **Windows Presentation Foundation** for UI
- **xUnit** for automated tests
- **Windows DPAPI** for the local user store

## Getting Started

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or newer SDK targeting .NET 8)
- Windows 10/11

### Build & Run

```bash
# Clone the repository
git clone https://github.com/<your-username>/MaterialManager.git
cd MaterialManager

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
# Run the full xUnit suite
dotnet test MaterialManager.sln --verbosity normal
```

The test project targets `net8.0-windows` and contains 211 tests covering calculators, validation, cryptography, authentication/RBAC, the audit log, and file I/O. Tests never touch the real `%LocalAppData%\ConstructionMaterialManager` folder; each file-based test uses a unique temporary directory and deletes it afterwards.

## Project Structure

```
MaterialManager/
├── MaterialManager.sln                  # Solution (app + tests)
├── ConstructionMaterialManager.csproj   # WPF application project
├── sample_data.json                     # Example catalogue and orders
├── App.xaml / App.xaml.cs               # Application entry point & global styles
├── Models/
│   ├── Material.cs                      # Material catalogue entry
│   ├── Order.cs                         # Purchase order record
│   ├── AppData.cs                       # JSON persistence container
│   ├── UserAccount.cs                   # Local account + UserRole enum
│   └── AuditEntry.cs                    # Hash-chained audit record
├── Services/
│   ├── CalculationService.cs            # Concrete, steel, paint, tile & order math
│   ├── DataValidationService.cs         # Validation, sanitisation, file-path checks
│   └── OperationResult.cs               # Success/failure result types
├── Security/
│   ├── PasswordHasher.cs                # Password policy + PBKDF2-SHA256
│   ├── EncryptionService.cs             # AES-256-GCM envelope
│   ├── SecureFileService.cs             # .cmm encrypted project I/O
│   ├── AuthService.cs                   # Accounts, login, lockout, RBAC
│   ├── AuditService.cs                  # SHA-256 hash-chained audit log
│   ├── AppPaths.cs / AppLogger.cs       # Paths and diagnostic logging
│   ├── IDataProtector.cs                # DPAPI abstraction
│   └── DpapiDataProtector.cs            # Windows DPAPI implementation
├── Helpers/
│   └── FileHelper.cs                    # Atomic JSON I/O and text export
├── Windows/
│   ├── MainWindow.xaml                  # Catalog, dashboard, navigation
│   ├── CalculatorWindow.xaml            # 4-tab engineering calculator
│   ├── OrdersWindow.xaml                # Order management & filtering
│   ├── EditMaterialWindow.xaml          # Add/edit material dialog
│   ├── LoginWindow.xaml                 # Sign-in & first-run admin setup
│   ├── ChangePasswordWindow.xaml        # Password change dialog
│   ├── PasswordPromptWindow.xaml        # Password prompt for encrypted files
│   ├── UserManagementWindow.xaml        # Admin user administration
│   └── AuditLogWindow.xaml              # Audit log viewer & integrity check
└── Tests/
    └── ConstructionMaterialManager.Tests/
        ├── ConstructionMaterialManager.Tests.csproj
        ├── CalculationServiceTests.cs
        ├── DataValidationServiceTests.cs
        ├── SecurityCryptoTests.cs
        ├── AuthAndAuditServiceTests.cs
        └── FileHelperAndSecureFileTests.cs
```

## Local Data Files

When the application runs it stores its data under `%LocalAppData%\ConstructionMaterialManager`:

| File | Purpose |
|---|---|
| `users.dat` | DPAPI-protected user account store |
| `audit.jsonl` | Append-only, hash-chained audit log |
| `logs/` | Diagnostic application logs |

Project data itself is saved wherever the user chooses, as plain `.json` or encrypted `.cmm`.

## License

MIT
