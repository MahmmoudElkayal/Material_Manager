using System.IO;
using System.Threading.Tasks;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Security;
using ConstructionMaterialManager.Services;
using ConstructionMaterialManager.Services.Export;
using ConstructionMaterialManager.Services.Storage;
using ConstructionMaterialManager.ViewModels;
using Xunit;

namespace ConstructionMaterialManager.Tests
{
    public sealed class ViewModelsTests : IDisposable
    {
        private const string AdminName = "admin";
        private const string AdminPassword = "Admin123!";
        private const string StandardName = "worker";
        private const string StandardPassword = "Worker123!";

        private readonly string _directory;
        private readonly FakeTimeProvider _clock;
        private readonly AuditService _auditService;
        private readonly AuthService _authService;
        private readonly ICalculationService _calculationService;
        private readonly IDataValidationService _validationService;
        private readonly IProjectStorageCoordinator _storageCoordinator;
        private readonly IOrderExportCoordinator _exportCoordinator;

        public ViewModelsTests()
        {
            _directory = TestSupport.CreateTempDirectory();
            _clock = new FakeTimeProvider(new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero));
            _auditService = new AuditService(
                Path.Combine(_directory, "audit.jsonl"),
                new XorDataProtector(),
                timeProvider: _clock);
            _authService = new AuthService(
                Path.Combine(_directory, "users.dat"),
                new XorDataProtector(),
                _auditService,
                _clock);

            Assert.True(_authService.CreateInitialAdmin(AdminName, AdminPassword).Success);
            Assert.True(_authService.CreateUser(StandardName, StandardPassword, UserRole.User).Success);

            _calculationService = new DefaultCalculationService();
            _validationService = new DefaultDataValidationService();
            _storageCoordinator = new ProjectStorageCoordinator(new IProjectStorageProvider[]
            {
                new EncryptedProjectStorageProvider(),
                new JsonProjectStorageProvider()
            });
            _exportCoordinator = new OrderExportCoordinator(new IOrderExporter[]
            {
                new TextOrderExporter(),
                new CsvOrderExporter(_validationService)
            });
        }

        public void Dispose()
        {
            TestSupport.DeleteTempDirectory(_directory);
        }

        // ------------------------------------------------------------- MainViewModel

        [Fact]
        public void MainViewModel_AddEditDeleteMaterial_EnforcesRbacAndTracksDirtyState()
        {
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService();
            var lifecycle = new StubLifecycleService();
            var vm = CreateMainViewModel(dialogs, files, lifecycle);

            Assert.True(vm.IsAdminUser);
            Assert.Equal(10, vm.CatalogCount);
            Assert.False(vm.IsDirty);

            vm.NewMaterialName = "Ready Mix C30";
            vm.SelectedNewCategory = "Concrete";
            vm.SelectedNewUnit = "m³";
            vm.NewMaterialPriceText = "1650";

            Assert.True(vm.AddMaterialCommand.CanExecute(null));
            vm.AddMaterialCommand.Execute(null);

            Assert.Equal(11, vm.CatalogCount);
            Assert.True(vm.IsDirty);
            Assert.Contains(" *", vm.WindowTitle);

            Material added = vm.Materials[^1];
            dialogs.NextEditMaterialResult = new Material
            {
                Name = "Ready Mix C35",
                Category = "Concrete",
                Unit = "m³",
                UnitPrice = 1800m
            };
            vm.EditMaterialCommand.Execute(added);
            Assert.Equal("Ready Mix C35", added.Name);
            Assert.Equal(1800m, added.UnitPrice);

            dialogs.ConfirmResult = true;
            vm.DeleteMaterialCommand.Execute(added);
            Assert.Equal(10, vm.CatalogCount);

            // Switch to standard User -> catalog mutations are denied.
            _authService.Logout();
            Assert.True(_authService.Login(StandardName, StandardPassword).Success);

            Assert.False(vm.IsAdminUser);
            vm.NewMaterialName = "Blocked";
            vm.SelectedNewCategory = "General";
            vm.SelectedNewUnit = "Piece";
            vm.NewMaterialPriceText = "10";
            Assert.False(vm.AddMaterialCommand.CanExecute(null));
            Assert.False(vm.EditMaterialCommand.CanExecute(vm.Materials[0]));
            Assert.False(vm.DeleteMaterialCommand.CanExecute(vm.Materials[0]));
            Assert.False(vm.ManageUsersCommand.CanExecute(null));
            Assert.False(vm.AuditLogCommand.CanExecute(null));
        }

        [Fact]
        public async Task MainViewModel_SaveLoadAndSpendScopeToggle_WorkHeadlessly()
        {
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService();
            var lifecycle = new StubLifecycleService();
            var vm = CreateMainViewModel(dialogs, files, lifecycle);

            vm.Orders.Add(new Order
            {
                OrderNumber = 1,
                MaterialName = "Cement",
                Category = "Concrete",
                Quantity = 2m,
                Unit = "Ton",
                UnitPrice = 2500m,
                Total = 5000m,
                Date = new DateTime(2026, 3, 1),
                Status = "Delivered",
                CreatedBy = AdminName
            });
            vm.Orders.Add(new Order
            {
                OrderNumber = 2,
                MaterialName = "Sand",
                Category = "Concrete",
                Quantity = 10m,
                Unit = "m³",
                UnitPrice = 350m,
                Total = 3500m,
                Date = new DateTime(2026, 6, 15),
                Status = "Pending",
                CreatedBy = AdminName
            });
            vm.MarkDirty();
            vm.RefreshDashboard();

            Assert.Equal("EGP 3,500", vm.TotalSpentDisplay);
            Assert.Equal("This Month", vm.SpendScopeLabel);

            vm.ToggleSpendScopeCommand.Execute(null);
            Assert.Equal("EGP 8,500", vm.TotalSpentDisplay);
            Assert.Equal("All Time", vm.SpendScopeLabel);

            string cmmPath = Path.Combine(_directory, "project.cmm");
            files.NextSaveFilePath = cmmPath;
            dialogs.NextPassword = "Encrypt123!";
            await vm.SaveCommand.ExecuteAsync();

            Assert.False(vm.IsDirty);
            Assert.True(File.Exists(cmmPath));

            // Make dirty then verify Load confirms discard and loads saved encrypted data.
            vm.Materials.Clear();
            vm.MarkDirty();
            dialogs.ConfirmYesNoCancelQueue.Enqueue(DialogConfirmationResult.No);
            files.NextOpenFilePath = cmmPath;
            dialogs.NextPassword = "Encrypt123!";

            await vm.LoadCommand.ExecuteAsync();
            Assert.Equal(10, vm.CatalogCount);
            Assert.Equal(2, vm.OrdersCount);
            Assert.False(vm.IsDirty);
            Assert.Contains(_auditService.GetEntries(), e => e.Action == "DATA_SAVED");
            Assert.Contains(_auditService.GetEntries(), e => e.Action == "DATA_LOADED");
        }

        [Fact]
        public void MainViewModel_LockCancelNeverShowsWindowUnauthenticated()
        {
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService();
            var lifecycle = new StubLifecycleService();
            var vm = CreateMainViewModel(dialogs, files, lifecycle);

            vm.MarkDirty();

            // 1) User cancels login; 2) User cancels unsaved-changes prompt (returns to login);
            // 3) User cancels login again; 4) User clicks Yes to save, fails save (cancels save dialog -> returns to login);
            // 5) User signs back in legitimately.
            dialogs.LoginActions.Enqueue(() => false);
            dialogs.ConfirmYesNoCancelQueue.Enqueue(DialogConfirmationResult.Cancel);
            dialogs.LoginActions.Enqueue(() => false);
            dialogs.ConfirmYesNoCancelQueue.Enqueue(DialogConfirmationResult.Yes);
            files.NextSaveFilePath = null; // save cancelled -> returns to login
            dialogs.LoginActions.Enqueue(() =>
            {
                _authService.Login(AdminName, AdminPassword);
                return true;
            });

            vm.LockSwitchUserCommand.Execute(null);

            Assert.Equal(1, lifecycle.HideCount);
            Assert.Equal(1, lifecycle.ShowCount);
            Assert.Equal(0, lifecycle.ShutdownCount);
            Assert.NotNull(_authService.CurrentUser);
        }

        [Fact]
        public void MainViewModel_IdleTimeoutLocksSessionAfter15Minutes()
        {
            var dialogs = new StubDialogService();
            dialogs.LoginActions.Enqueue(() => false);
            var files = new StubFileDialogService();
            var lifecycle = new StubLifecycleService();
            var vm = CreateMainViewModel(dialogs, files, lifecycle);

            _clock.Advance(TimeSpan.FromMinutes(14));
            Assert.False(vm.HasIdleTimedOut());

            _clock.Advance(TimeSpan.FromMinutes(2));
            Assert.True(vm.HasIdleTimedOut());

            vm.HandleIdleTimeout();
            Assert.Equal(1, lifecycle.HideCount);
            Assert.Equal(1, lifecycle.ShutdownCount);
            Assert.Contains(_auditService.GetEntries(), e => e.Action == "SESSION_IDLE_LOCK");
        }

        [Fact]
        public async Task MainViewModel_HandleWindowClosing_ReturnsFalseWhileBusy()
        {
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService
            {
                NextSaveFilePath = Path.Combine(_directory, "busy-save.cmm")
            };
            dialogs.NextPassword = "Encrypt123!";
            var lifecycle = new StubLifecycleService();
            var blockingStorage = new BlockingSaveStorageCoordinator();

            using var vm = new MainViewModel(
                _authService,
                _authService,
                _auditService,
                _calculationService,
                _validationService,
                blockingStorage,
                dialogs,
                files,
                lifecycle,
                _clock);

            vm.MarkDirty();
            Task saveTask = vm.SaveCommand.ExecuteAsync();
            await blockingStorage.SaveStarted.Task;

            Assert.True(vm.IsBusy);
            Assert.False(vm.HandleWindowClosing());

            blockingStorage.AllowSaveCompletion.SetResult(OperationResult.Ok());
            await saveTask;

            Assert.False(vm.IsBusy);
            Assert.False(vm.IsDirty);
            Assert.True(vm.HandleWindowClosing());
        }

        [Fact]
        public void MainViewModel_DeleteMaterial_RefreshesAddFormDuplicateValidation()
        {
            var dialogs = new StubDialogService { ConfirmResult = true };
            var files = new StubFileDialogService();
            var lifecycle = new StubLifecycleService();
            using var vm = CreateMainViewModel(dialogs, files, lifecycle);

            Material cement = vm.Materials.First(m => m.Name == "Cement");
            vm.NewMaterialName = "cement";
            Assert.True(vm.IsNewNameInvalid);

            vm.DeleteMaterialCommand.Execute(cement);

            Assert.False(vm.IsNewNameInvalid);
        }

        [Fact]
        public void MainViewModel_Dispose_DetachesSessionChangedHandler()
        {
            var dialogs = new StubDialogService();
            var files = new StubFileDialogService();
            var lifecycle = new StubLifecycleService();
            var vm = CreateMainViewModel(dialogs, files, lifecycle);
            string before = vm.UserStatusText;

            vm.Dispose();
            _authService.Logout();

            Assert.Equal(before, vm.UserStatusText);
        }

        // ------------------------------------------------------- CalculatorViewModel

        [Fact]
        public void CalculatorViewModel_ResolvesConversionsMismatchesAndResetsStaleState()
        {
            var materials = new List<Material>
            {
                new() { Name = "Cement", Category = "Concrete", Unit = "Ton", UnitPrice = 2500m },
                new() { Name = "Rebar 12mm", Category = "Steel", Unit = "kg", UnitPrice = 40m },
                new() { Name = "Ceramic 40x40", Category = "Tiles", Unit = "Piece", UnitPrice = 50m }
            };
            var orders = new List<Order>();
            var dialogs = new StubDialogService { ConfirmResult = true };
            int dirtyCallbacks = 0;

            var vm = new CalculatorViewModel(
                materials, orders, _authService, _auditService,
                _calculationService, _validationService, dialogs,
                () => dirtyCallbacks++, _clock);

            // Tab 0: Concrete -> Cement (Ton vs m³) mismatch & manual quantity override
            vm.ConcreteLengthText = "5";
            vm.ConcreteWidthText = "4";
            vm.ConcreteDepthText = "0.2";
            vm.ConcreteCountText = "1";
            Assert.True(vm.CalculateConcreteCommand.CanExecute(null));
            vm.CalculateConcreteCommand.Execute(null);

            vm.SelectedMaterial = materials[0]; // Cement in Ton
            Assert.True(vm.HasOrderNotice);
            Assert.True(vm.IsOrderNoticeWarning);
            Assert.False(vm.IsOrderQuantityReadOnly);

            vm.OrderQuantityText = "2";
            Assert.Equal("5,000.00", vm.OrderTotalText.Replace("5000.00", "5,000.00"));
            Assert.True(vm.CreateOrderCommand.CanExecute(null));
            vm.CreateOrderCommand.Execute(null);

            Assert.Single(orders);
            Assert.Equal(2m, orders[0].Quantity);
            Assert.Equal(5000m, orders[0].Total);
            Assert.Equal(AdminName, orders[0].CreatedBy);
            Assert.Equal(1, dirtyCallbacks);
            // Stale state reset
            Assert.Equal(string.Empty, vm.OrderQuantityText);
            Assert.Null(vm.SelectedMaterial);
            Assert.False(vm.CreateOrderCommand.CanExecute(null));

            // Tab 1: Steel -> Ton converted to kg
            vm.SelectedTabIndex = 1;
            vm.SteelLengthText = "12";
            vm.SteelCountText = "10";
            vm.CalculateSteelCommand.Execute(null);
            vm.SelectedMaterial = materials[1]; // Rebar in kg
            Assert.True(vm.HasOrderNotice);
            Assert.False(vm.IsOrderNoticeWarning);
            Assert.True(vm.IsOrderQuantityReadOnly);
            Assert.Contains("Ton to kg", vm.OrderNoticeText);

            // Tab 3: Tiles -> m² converted to Piece count
            vm.SelectedTabIndex = 3;
            vm.TilesLengthText = "4";
            vm.TilesWidthText = "4";
            vm.TilesWasteText = "10";
            vm.CalculateTilesCommand.Execute(null);
            vm.SelectedMaterial = materials[2]; // Piece
            Assert.Equal("110", vm.OrderQuantityText);
            Assert.Contains("piece count", vm.OrderNoticeText);
        }

        // ----------------------------------------------------------- OrdersViewModel

        [Fact]
        public void OrdersViewModel_FiltersExportsCsvAndEnforcesAdminDelete()
        {
            var orders = new List<Order>
            {
                new()
                {
                    OrderNumber = 1, MaterialName = "Cement", Category = "Concrete",
                    Quantity = 2m, Unit = "Ton", UnitPrice = 2500m, Total = 5000m,
                    Date = new DateTime(2026, 6, 1), Status = "Pending", CreatedBy = AdminName
                },
                new()
                {
                    OrderNumber = 2, MaterialName = "Rebar 12mm", Category = "Steel",
                    Quantity = 1m, Unit = "Ton", UnitPrice = 38000m, Total = 38000m,
                    Date = new DateTime(2026, 6, 10), Status = "Delivered", CreatedBy = AdminName
                }
            };

            var dialogs = new StubDialogService { ConfirmResult = true };
            var files = new StubFileDialogService();
            var vm = new OrdersViewModel(
                orders, _authService, _auditService, _exportCoordinator,
                dialogs, files, timeProvider: _clock);

            Assert.Equal(2, vm.OrderCount);
            Assert.Equal(1, vm.PendingCount);
            Assert.Equal(1, vm.DeliveredCount);

            vm.SearchText = "cem";
            Assert.Equal(1, vm.OrderCount);

            // Invalid From > To clears dates and warns once
            vm.FromDate = new DateTime(2026, 6, 20);
            vm.ToDate = new DateTime(2026, 6, 5);
            Assert.Null(vm.FromDate);
            Assert.Null(vm.ToDate);
            Assert.NotEmpty(dialogs.Warnings);

            vm.ClearFiltersCommand.Execute(null);
            Assert.Equal(2, vm.OrderCount);

            // Mark delivered
            vm.SelectedOrder = vm.DisplayedOrders[0];
            vm.MarkDeliveredCommand.Execute(null);
            Assert.Equal(2, vm.DeliveredCount);

            // CSV export
            string csvPath = Path.Combine(_directory, "orders.csv");
            files.NextSaveFilePath = csvPath;
            vm.ExportSummaryCommand.Execute(null);
            Assert.True(File.Exists(csvPath));

            // Admin delete succeeds; Standard User delete disabled
            vm.SelectedOrder = vm.DisplayedOrders[0];
            vm.DeleteOrderCommand.Execute(null);
            Assert.Equal(1, vm.OrderCount);

            _authService.Logout();
            Assert.True(_authService.Login(StandardName, StandardPassword).Success);
            var userVm = new OrdersViewModel(
                orders, _authService, _auditService, _exportCoordinator,
                dialogs, files, timeProvider: _clock);
            userVm.SelectedOrder = userVm.DisplayedOrders[0];
            Assert.False(userVm.DeleteOrderCommand.CanExecute(null));
        }

        // --------------------------------------------------------- Dialog ViewModels

        [Fact]
        public async Task DialogViewModels_HandleAuthEditUsersAndAudit()
        {
            // LoginViewModel on corrupted store fails closed
            string corruptUsersPath = Path.Combine(_directory, "corrupt.dat");
            File.WriteAllBytes(corruptUsersPath, new byte[] { 9, 8, 7 });
            var corruptAuth = new AuthService(corruptUsersPath, new DpapiDataProtector());
            var corruptLoginVm = new LoginViewModel(corruptAuth);
            Assert.True(corruptLoginVm.IsStoreCorrupted);
            Assert.False(corruptLoginVm.CanInteract);
            Assert.False(await corruptLoginVm.SubmitAsync("Pass123!", "Pass123!"));

            // ChangePasswordViewModel
            var cpVm = new ChangePasswordViewModel(_authService);
            Assert.False(await cpVm.SubmitAsync(AdminPassword, "NewPass123!", "Mismatch1!"));
            Assert.True(cpVm.HasError);
            Assert.True(await cpVm.SubmitAsync(AdminPassword, "NewPass123!", "NewPass123!"));

            // UserManagementViewModel
            var dialogs = new StubDialogService { NextPassword = "ResetUser123!" };
            var umVm = new UserManagementViewModel(_authService, _authService, dialogs);
            Assert.Equal(2, umVm.Users.Count);

            umVm.NewUsername = "engineer";
            umVm.SelectedRole = UserRole.User;
            Assert.True(await umVm.CreateUserAsync("EngPass123!"));
            Assert.Equal(3, umVm.Users.Count);

            umVm.SelectedUser = umVm.Users[^1];
            umVm.ToggleActiveCommand.Execute(null);
            umVm.ToggleRoleCommand.Execute(null);
            await umVm.ResetPasswordCommand.ExecuteAsync();

            // AuditLogViewModel
            var auditVm = new AuditLogViewModel(_auditService);
            Assert.True(auditVm.IsIntegrityValid);
            Assert.NotEmpty(auditVm.Entries);

            // EditMaterialViewModel
            var catalog = new List<Material>
            {
                new() { Name = "Cement", Category = "Concrete", Unit = "Ton", UnitPrice = 2500m },
                new() { Name = "Sand", Category = "Concrete", Unit = "m³", UnitPrice = 350m }
            };
            var editVm = new EditMaterialViewModel(catalog[0], catalog, _calculationService, _validationService);
            Assert.True(editVm.CanSave);
            editVm.Name = "Sand"; // duplicate
            Assert.False(editVm.CanSave);
            Assert.True(editVm.IsNameInvalid);
            editVm.Name = "Portland Cement";
            editVm.PriceText = "2750";
            Material? updated = editVm.BuildUpdatedMaterial();
            Assert.NotNull(updated);
            Assert.Equal("Portland Cement", updated!.Name);
            Assert.Equal(2750m, updated.UnitPrice);
        }

        private MainViewModel CreateMainViewModel(
            IDialogService dialogs,
            IFileDialogService files,
            IApplicationLifecycleService lifecycle)
        {
            return new MainViewModel(
                _authService,
                _authService,
                _auditService,
                _calculationService,
                _validationService,
                _storageCoordinator,
                dialogs,
                files,
                lifecycle,
                _clock);
        }

        private sealed class StubDialogService : IDialogService
        {
            public List<string> Warnings { get; } = new();
            public List<string> Errors { get; } = new();
            public bool ConfirmResult { get; set; }
            public Queue<DialogConfirmationResult> ConfirmYesNoCancelQueue { get; } = new();
            public Queue<Func<bool>> LoginActions { get; } = new();
            public string? NextPassword { get; set; }
            public Material? NextEditMaterialResult { get; set; }

            public void ShowInfo(string message, string title) { }
            public void ShowWarning(string message, string title) => Warnings.Add(message);
            public void ShowError(string message, string title) => Errors.Add(message);
            public bool Confirm(string message, string title, bool isWarning = false) => ConfirmResult;

            public DialogConfirmationResult ConfirmYesNoCancel(string message, string title, bool isWarning = true)
                => ConfirmYesNoCancelQueue.Count > 0 ? ConfirmYesNoCancelQueue.Dequeue() : DialogConfirmationResult.No;

            public string? PromptPassword(string title, string prompt, bool requireConfirmation = false, bool enforcePolicy = false)
                => NextPassword;

            public bool ShowLogin()
                => LoginActions.Count > 0 && LoginActions.Dequeue().Invoke();

            public Material? ShowEditMaterial(Material material, IReadOnlyList<Material> catalog)
                => NextEditMaterialResult;

            public void ShowCalculator(IList<Material> materials, IList<Order> orders, Action? onOrderCreated = null) { }
            public void ShowOrders(IList<Order> orders, Action? onOrdersChanged = null) { }
            public bool ShowChangePassword() => false;
            public void ShowUserManagement() { }
            public void ShowAuditLog() { }
        }

        private sealed class StubFileDialogService : IFileDialogService
        {
            public string? NextOpenFilePath { get; set; }
            public string? NextSaveFilePath { get; set; }

            public string? ShowOpenFile(string filter, string title) => NextOpenFilePath;
            public string? ShowSaveFile(string filter, string defaultExt, string defaultFileName, string title)
                => NextSaveFilePath;
        }

        private sealed class StubLifecycleService : IApplicationLifecycleService
        {
            public int HideCount { get; private set; }
            public int ShowCount { get; private set; }
            public int ShutdownCount { get; private set; }
            public bool ExplicitShutdownMode { get; private set; }

            public void HideMainWindow() => HideCount++;
            public void ShowMainWindow() => ShowCount++;
            public void SetExplicitShutdownMode(bool explicitShutdown) => ExplicitShutdownMode = explicitShutdown;
            public void Shutdown(int exitCode = 0) => ShutdownCount++;
        }

        private sealed class BlockingSaveStorageCoordinator : IProjectStorageCoordinator
        {
            public TaskCompletionSource<bool> SaveStarted { get; } =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            public TaskCompletionSource<OperationResult> AllowSaveCompletion { get; } =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            public IReadOnlyList<IProjectStorageProvider> Providers => Array.Empty<IProjectStorageProvider>();
            public string BuildOpenFilter() => string.Empty;
            public string BuildSaveFilter() => string.Empty;
            public IProjectStorageProvider? ResolveForSave(string filePath, bool forceEncrypted = false) => null;
            public IProjectStorageProvider? ResolveForLoad(string filePath) => null;
            public bool RequiresPasswordForSave(string filePath, bool forceEncrypted = false) => true;
            public bool RequiresPasswordForLoad(string filePath) => true;

            public OperationResult Save(AppData data, string filePath, string? password = null, bool forceEncrypted = false)
            {
                SaveStarted.TrySetResult(true);
                return AllowSaveCompletion.Task.GetAwaiter().GetResult();
            }

            public OperationResult<AppData> Load(string filePath, string? password = null)
                => OperationResult<AppData>.Fail("Not implemented.");
        }
    }
}
