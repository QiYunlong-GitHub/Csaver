namespace Csaver.Presentation;

// Lets the user choose a folder. The WPF app shows the system folder dialog; tests return fixed paths.
public interface IFolderPicker
{
    // Returns the chosen absolute folder, or null when the user cancels.
    string? PickFolder(string? initialFolder);
}
