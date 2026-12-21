using System.Diagnostics;
using System.IO;
using System.Windows;
using Csaver.Application;
using Csaver.Presentation;

namespace Csaver.App.Services;

#pragma warning disable WPF0001
// Application.ThemeMode is experimental in .NET 10 WPF (diagnostic WPF0001). Only this class sets it.
// If the API changes, the fallback is to swap the Fluent.Light.xaml and Fluent.Dark.xaml dictionaries here.
public sealed class ThemeService : IThemeService
{
    public void Apply(UiTheme theme) => System.Windows.Application.Current.ThemeMode = theme switch
    {
        UiTheme.Light => ThemeMode.Light,
        UiTheme.Dark => ThemeMode.Dark,
        _ => ThemeMode.System
    };
}
#pragma warning restore WPF0001

public sealed class ShellService : IShellService
{
    public void OpenFolder(string path)
    {
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }
}

public sealed class DialogService(Localizer localizer) : IDialogService
{
    public void Show(string message, DialogKind kind = DialogKind.Information) =>
        ShowCore(message, MessageBoxButton.OK, kind);

    public bool Confirm(string message, DialogKind kind = DialogKind.Warning) =>
        ShowCore(message, MessageBoxButton.OKCancel, kind) == MessageBoxResult.OK;

    private MessageBoxResult ShowCore(string message, MessageBoxButton buttons, DialogKind kind)
    {
        var image = kind switch
        {
            DialogKind.Error => MessageBoxImage.Error,
            DialogKind.Warning => MessageBoxImage.Warning,
            _ => MessageBoxImage.Information
        };
        var owner = System.Windows.Application.Current?.MainWindow;
        return owner is { IsLoaded: true }
            ? MessageBox.Show(owner, message, localizer["Dialog.Title"], buttons, image)
            : MessageBox.Show(message, localizer["Dialog.Title"], buttons, image);
    }
}

// Segoe Fluent Icons code points that also exist in Segoe MDL2 Assets, the Windows 10 fallback.
public static class Glyphs
{
    public const string Migrate = "\uE8B7";
    public const string Configuration = "\uE70F";
    public const string Repair = "\uE90F";
    public const string History = "\uE81C";
    public const string Quarantine = "\uE7BA";
    public const string Logs = "\uE8A5";
    public const string Settings = "\uE713";
}
