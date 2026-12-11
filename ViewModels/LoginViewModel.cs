using System;
using System.Threading.Tasks;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class LoginViewModel : ObservableObject
    {
        private readonly IAuthenticationService _authService;

        private string _username = string.Empty;
        private string _errorMessage = string.Empty;
        private bool _hasError;
        private bool _isBusy;

        public LoginViewModel(IAuthenticationService authService)
        {
            _authService = authService ?? throw new ArgumentNullException(nameof(authService));

            IsStoreCorrupted = _authService.IsStoreCorrupted;
            IsSetupMode = !IsStoreCorrupted && !_authService.HasAnyUsers;

            if (IsStoreCorrupted)
            {
                WindowTitle = "Sign In Blocked";
                HeaderTitle = "User Store Error";
                HeaderSubtitle = "Authentication cannot continue safely.";
                SubmitButtonText = "Sign In";
                SetError(_authService.StoreErrorMessage);
            }
            else if (IsSetupMode)
            {
                WindowTitle = "First-Run Setup";
                HeaderTitle = "Create Administrator Account";
                HeaderSubtitle = "No users exist yet. Create the initial Administrator account to secure this application.";
                SubmitButtonText = "Create Admin";
            }
            else
            {
                WindowTitle = "Sign In";
                HeaderTitle = "Sign In";
                HeaderSubtitle = "Enter your credentials to continue.";
                SubmitButtonText = "Sign In";
            }
        }

        public bool IsStoreCorrupted { get; }
        public bool IsSetupMode { get; }
        public string WindowTitle { get; }
        public string HeaderTitle { get; }
        public string HeaderSubtitle { get; }
        public string SubmitButtonText { get; }

        public string Username
        {
            get => _username;
            set => SetProperty(ref _username, value);
        }

        public string ErrorMessage
        {
            get => _errorMessage;
            private set => SetProperty(ref _errorMessage, value);
        }

        public bool HasError
        {
            get => _hasError;
            private set => SetProperty(ref _hasError, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    OnPropertyChanged(nameof(CanInteract));
                    OnPropertyChanged(nameof(CanCancel));
                }
            }
        }

        public bool CanInteract => !IsBusy && !IsStoreCorrupted;
        public bool CanCancel => !IsBusy;

        public async Task<bool> SubmitAsync(string password, string confirmPassword)
        {
            if (!CanInteract)
                return false;

            ClearError();

            string trimmedUsername = Username.Trim();
            if (string.IsNullOrWhiteSpace(trimmedUsername))
            {
                SetError("Username is required.");
                return false;
            }

            if (string.IsNullOrEmpty(password))
            {
                SetError("Password is required.");
                return false;
            }

            if (IsSetupMode && !string.Equals(password, confirmPassword, StringComparison.Ordinal))
            {
                SetError("Passwords do not match.");
                return false;
            }

            IsBusy = true;
            IOperationResult result;
            try
            {
                result = IsSetupMode
                    ? await Task.Run(() => _authService.CreateInitialAdmin(trimmedUsername, password))
                    : await Task.Run(() => _authService.Login(trimmedUsername, password));
            }
            finally
            {
                IsBusy = false;
            }

            if (!result.Success)
            {
                SetError(result.ErrorMessage);
                return false;
            }

            return true;
        }

        private void SetError(string message)
        {
            ErrorMessage = string.IsNullOrWhiteSpace(message) ? "The operation failed." : message;
            HasError = true;
        }

        private void ClearError()
        {
            ErrorMessage = string.Empty;
            HasError = false;
        }
    }
}
