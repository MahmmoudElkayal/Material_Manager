using System;
using System.Threading.Tasks;
using ConstructionMaterialManager.Abstractions;
using ConstructionMaterialManager.Services;

namespace ConstructionMaterialManager.ViewModels
{
    public sealed class ChangePasswordViewModel : ObservableObject
    {
        private readonly IAuthenticationService _authService;

        private string _errorMessage = string.Empty;
        private bool _hasError;
        private bool _isBusy;

        public ChangePasswordViewModel(IAuthenticationService authService)
        {
            _authService = authService ?? throw new ArgumentNullException(nameof(authService));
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
                }
            }
        }

        public bool CanInteract => !IsBusy;

        public async Task<bool> SubmitAsync(
            string currentPassword,
            string newPassword,
            string confirmPassword)
        {
            if (IsBusy)
                return false;

            ClearError();

            if (string.IsNullOrEmpty(currentPassword))
            {
                SetError("Current password is required.");
                return false;
            }

            if (string.IsNullOrEmpty(newPassword))
            {
                SetError("New password is required.");
                return false;
            }

            if (string.IsNullOrEmpty(confirmPassword))
            {
                SetError("Please confirm the new password.");
                return false;
            }

            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                SetError("New password and confirmation do not match.");
                return false;
            }

            IsBusy = true;
            OperationResult result;
            try
            {
                result = await Task.Run(() => _authService.ChangePassword(currentPassword, newPassword));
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
