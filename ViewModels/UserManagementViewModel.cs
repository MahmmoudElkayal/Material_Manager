using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Models;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class UserManagementViewModel : ObservableObject
    {
        private static readonly IReadOnlyList<UserRole> s_roles = new[] { UserRole.User, UserRole.Admin };

        private readonly IUserAdministrationService _userAdminService;
        private readonly ISessionContext _sessionContext;
        private readonly IDialogService _dialogService;

        private UserAccount? _selectedUser;
        private string _newUsername = string.Empty;
        private UserRole _selectedRole = UserRole.User;
        private bool _isBusy;
        private string _statusMessage = string.Empty;
        private bool _hasStatus;
        private bool _isStatusError;

        public UserManagementViewModel(
            IUserAdministrationService userAdminService,
            ISessionContext sessionContext,
            IDialogService dialogService)
        {
            _userAdminService = userAdminService ?? throw new ArgumentNullException(nameof(userAdminService));
            _sessionContext = sessionContext ?? throw new ArgumentNullException(nameof(sessionContext));
            _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));

            Users = new ObservableCollection<UserAccount>();

            ToggleActiveCommand = new RelayCommand(ToggleActive, CanModifySelectedUser);
            ToggleRoleCommand = new RelayCommand(ToggleRole, CanModifySelectedUser);
            ResetPasswordCommand = new AsyncRelayCommand(ResetPasswordAsync, CanModifySelectedUser);
            UnlockAccountCommand = new RelayCommand(UnlockAccount, CanUnlockSelectedUser);
            RefreshCommand = new RelayCommand(() => RefreshUsers());

            RefreshUsers();

            if (!IsAdminUser)
            {
                ShowStatus("Administrator privileges are required to manage users.", isError: true);
            }
        }

        public ObservableCollection<UserAccount> Users { get; }
        public IReadOnlyList<UserRole> Roles => s_roles;

        public RelayCommand ToggleActiveCommand { get; }
        public RelayCommand ToggleRoleCommand { get; }
        public AsyncRelayCommand ResetPasswordCommand { get; }
        public RelayCommand UnlockAccountCommand { get; }
        public RelayCommand RefreshCommand { get; }

        public bool IsAdminUser => _sessionContext.IsAdmin;

        public UserAccount? SelectedUser
        {
            get => _selectedUser;
            set
            {
                if (SetProperty(ref _selectedUser, value))
                    RaiseCommandStates();
            }
        }

        public string NewUsername
        {
            get => _newUsername;
            set => SetProperty(ref _newUsername, value);
        }

        public UserRole SelectedRole
        {
            get => _selectedRole;
            set => SetProperty(ref _selectedRole, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    OnPropertyChanged(nameof(CanCreateUser));
                    OnPropertyChanged(nameof(CanClose));
                    RaiseCommandStates();
                }
            }
        }

        public bool CanCreateUser => !IsBusy && IsAdminUser;
        public bool CanClose => !IsBusy;

        public string StatusMessage
        {
            get => _statusMessage;
            private set => SetProperty(ref _statusMessage, value);
        }

        public bool HasStatus
        {
            get => _hasStatus;
            private set => SetProperty(ref _hasStatus, value);
        }

        public bool IsStatusError
        {
            get => _isStatusError;
            private set => SetProperty(ref _isStatusError, value);
        }

        public void RefreshUsers(string? selectUsername = null)
        {
            IReadOnlyList<UserAccount> users = _userAdminService.GetUsers();
            Users.Clear();
            foreach (UserAccount user in users)
            {
                Users.Add(user);
            }

            if (!string.IsNullOrWhiteSpace(selectUsername))
            {
                SelectedUser = Users.FirstOrDefault(u =>
                    string.Equals(u.Username, selectUsername, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                SelectedUser = null;
            }

            RaiseCommandStates();
        }

        public async Task<bool> CreateUserAsync(string password)
        {
            if (IsBusy)
                return false;

            string username = NewUsername.Trim();
            UserRole role = SelectedRole;

            IsBusy = true;
            OperationResult<UserAccount> result;
            try
            {
                result = await Task.Run(() => _userAdminService.CreateUser(username, password, role));
            }
            finally
            {
                IsBusy = false;
            }

            if (result.Success)
            {
                NewUsername = string.Empty;
                SelectedRole = UserRole.User;
                ShowStatus($"User '{username}' was created.", isError: false);
                RefreshUsers(username);
                return true;
            }

            ShowStatus(result.ErrorMessage, isError: true);
            RefreshUsers();
            return false;
        }

        private void ToggleActive()
        {
            if (SelectedUser is not UserAccount selected)
                return;

            bool makeActive = !selected.IsActive;
            OperationResult result = _userAdminService.SetUserActive(selected.Username, makeActive);
            HandleActionResult(
                result,
                $"User '{selected.Username}' was {(makeActive ? "activated" : "deactivated")}.",
                selected.Username);
        }

        private void ToggleRole()
        {
            if (SelectedUser is not UserAccount selected)
                return;

            UserRole newRole = selected.Role == UserRole.Admin ? UserRole.User : UserRole.Admin;
            OperationResult result = _userAdminService.SetUserRole(selected.Username, newRole);
            HandleActionResult(
                result,
                $"User '{selected.Username}' is now {(newRole == UserRole.Admin ? "an Administrator" : "a standard User")}.",
                selected.Username);
        }

        private async Task ResetPasswordAsync()
        {
            if (IsBusy || SelectedUser is not UserAccount selected)
                return;

            string? newPassword = _dialogService.PromptPassword(
                $"Reset Password: {selected.Username}",
                "Enter a new password for this account:",
                requireConfirmation: true,
                enforcePolicy: true);

            if (newPassword is null)
                return;

            string targetUsername = selected.Username;
            IsBusy = true;
            OperationResult result;
            try
            {
                result = await Task.Run(() => _userAdminService.ResetUserPassword(targetUsername, newPassword));
            }
            finally
            {
                IsBusy = false;
            }

            HandleActionResult(result, $"Password for '{targetUsername}' was reset.", targetUsername);
        }

        private void UnlockAccount()
        {
            if (SelectedUser is not UserAccount selected)
                return;

            OperationResult result = _userAdminService.UnlockUser(selected.Username);
            HandleActionResult(result, $"Account '{selected.Username}' was unlocked.", selected.Username);
        }

        private bool CanModifySelectedUser() => !IsBusy && IsAdminUser && SelectedUser is not null;

        private bool CanUnlockSelectedUser() =>
            CanModifySelectedUser()
            && SelectedUser is not null
            && (SelectedUser.FailedLoginAttempts > 0 || SelectedUser.LockoutUntilUtc is not null);

        private void HandleActionResult(OperationResult result, string successMessage, string selectUsername)
        {
            ShowStatus(
                result.Success ? successMessage : result.ErrorMessage,
                isError: !result.Success);

            RefreshUsers(selectUsername);
        }

        private void ShowStatus(string message, bool isError)
        {
            StatusMessage = string.IsNullOrWhiteSpace(message) ? "The operation failed." : message;
            IsStatusError = isError;
            HasStatus = true;
        }

        private void RaiseCommandStates()
        {
            ToggleActiveCommand.RaiseCanExecuteChanged();
            ToggleRoleCommand.RaiseCanExecuteChanged();
            ResetPasswordCommand.RaiseCanExecuteChanged();
            UnlockAccountCommand.RaiseCanExecuteChanged();
        }
    }
}
