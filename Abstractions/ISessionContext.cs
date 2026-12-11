using System;
using ConstructionMaterialManager.Models;

namespace ConstructionMaterialManager.Abstractions
{
    /// <summary>
    /// Segregated read-only view of the current authenticated session.
    /// </summary>
    public interface ISessionContext
    {
        UserAccount? CurrentUser { get; }
        bool IsAdmin { get; }
        string CurrentUsername { get; }
        event EventHandler? SessionChanged;
    }
}
