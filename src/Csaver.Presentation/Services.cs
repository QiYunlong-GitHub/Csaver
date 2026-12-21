using Csaver.Application;

namespace Csaver.Presentation;

// Implemented by the WPF app. View models depend on these interfaces so the tests can use fakes.
public interface IThemeService
{
    void Apply(UiTheme theme);
}

public interface IShellService
{
    void OpenFolder(string path);
}

public enum DialogKind { Information, Warning, Error }

public interface IDialogService
{
    void Show(string message, DialogKind kind = DialogKind.Information);
    bool Confirm(string message, DialogKind kind = DialogKind.Warning);
}
