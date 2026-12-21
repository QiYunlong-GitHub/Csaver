using System.IO;
using Csaver.Presentation;
using Microsoft.Win32;

namespace Csaver.App.Services;

// The system folder dialog. It starts in the folder that is already set, when that folder still exists.
public sealed class FolderPicker(Localizer localizer) : IFolderPicker
{
    public string? PickFolder(string? initialFolder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = localizer["Config.PickFolder"],
            InitialDirectory = !string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder) ? initialFolder : null
        };
        var owner = System.Windows.Application.Current?.MainWindow;
        var accepted = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return accepted == true ? dialog.FolderName : null;
    }
}
