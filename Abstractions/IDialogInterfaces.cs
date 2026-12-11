using System;
using System.Collections.Generic;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Abstractions
{
    public enum DialogConfirmationResult
    {
        Yes,
        No,
        Cancel
    }

    public interface IDialogService
    {
        void ShowInfo(string message, string title);
        void ShowWarning(string message, string title);
        void ShowError(string message, string title);
        bool Confirm(string message, string title, bool isWarning = false);
        DialogConfirmationResult ConfirmYesNoCancel(string message, string title, bool isWarning = true);
        string? PromptPassword(
            string title,
            string prompt,
            bool requireConfirmation = false,
            bool enforcePolicy = false);
        bool ShowLogin();
        Material? ShowEditMaterial(Material material, IReadOnlyList<Material> catalog);
        void ShowCalculator(IList<Material> materials, IList<Order> orders, Action? onOrderCreated = null);
        void ShowOrders(IList<Order> orders, Action? onOrdersChanged = null);
        bool ShowChangePassword();
        void ShowUserManagement();
        void ShowAuditLog();
    }

    public interface IFileDialogService
    {
        string? ShowOpenFile(string filter, string title);
        string? ShowSaveFile(string filter, string defaultExt, string defaultFileName, string title);
    }
}
