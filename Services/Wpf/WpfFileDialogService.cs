using System.Linq;
using System.Windows;
using ConstructionMaterialManager.Abstractions;
using Microsoft.Win32;

namespace ConstructionMaterialManager.Services.Wpf
{
    public sealed class WpfFileDialogService : IFileDialogService
    {
        public string? ShowOpenFile(string filter, string title)
        {
            var dialog = new OpenFileDialog
            {
                Filter = filter,
                Title = title
            };

            Window? owner = GetActiveOwner();
            return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true
                ? dialog.FileName
                : null;
        }

        public string? ShowSaveFile(string filter, string defaultExt, string defaultFileName, string title)
        {
            var dialog = new SaveFileDialog
            {
                Filter = filter,
                DefaultExt = defaultExt,
                FileName = defaultFileName,
                Title = title
            };

            Window? owner = GetActiveOwner();
            return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true
                ? dialog.FileName
                : null;
        }

        private static Window? GetActiveOwner()
        {
            if (Application.Current is null)
                return null;

            Window? active = Application.Current.Windows
                .OfType<Window>()
                .FirstOrDefault(w => w.IsActive && w.IsVisible);

            if (active is not null)
                return active;

            if (Application.Current.MainWindow is Window main && main.IsVisible)
                return main;

            return null;
        }
    }
}
