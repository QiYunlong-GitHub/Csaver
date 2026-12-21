using Csaver.Application;

namespace Csaver.Presentation;

// Language names are always shown in their own language, so they are not translated.
// ToString is what screen readers announce for a list item, so it returns the visible text.
public sealed record LanguageOption(string Culture, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed class ThemeOption : ObservableObject
{
    private readonly Localizer localizer;
    private readonly string titleKey;

    public ThemeOption(Localizer localizer, UiTheme theme, string titleKey)
    {
        this.localizer = localizer;
        this.titleKey = titleKey;
        Theme = theme;
        localizer.CultureChanged += (_, _) => OnPropertyChanged(nameof(Title));
    }

    public UiTheme Theme { get; }
    public string Title => localizer[titleKey];
    public override string ToString() => Title;
}

public sealed class SettingsViewModel : PageViewModel
{
    private readonly Localizer localizer;
    private readonly UiSettingsStore store;
    private readonly UiSettings settings;
    private readonly IThemeService theme;
    private readonly IDialogService dialogs;
    private LanguageOption selectedLanguage;
    private ThemeOption selectedTheme;

    public SettingsViewModel(Localizer localizer, UiSettingsStore store, UiSettings settings, IThemeService theme,
        IShellService shell, IDialogService dialogs, string workspacePath, string version)
    {
        this.localizer = localizer;
        this.store = store;
        this.settings = settings;
        this.theme = theme;
        this.dialogs = dialogs;
        WorkspacePath = workspacePath;
        Version = version;
        Languages = [new(LocalizationCatalog.English, "English"), new(LocalizationCatalog.Chinese, "简体中文")];
        Themes =
        [
            new(localizer, UiTheme.System, "Settings.Theme.System"),
            new(localizer, UiTheme.Light, "Settings.Theme.Light"),
            new(localizer, UiTheme.Dark, "Settings.Theme.Dark")
        ];
        selectedLanguage = Languages.FirstOrDefault(x => x.Culture.Equals(localizer.CultureName, StringComparison.OrdinalIgnoreCase)) ?? Languages[0];
        selectedTheme = Themes.FirstOrDefault(x => x.Theme == settings.Theme) ?? Themes[0];
        OpenWorkspaceCommand = new RelayCommand(() => shell.OpenFolder(WorkspacePath));
        localizer.CultureChanged += (_, _) => OnPropertyChanged(nameof(VersionText));
    }

    public IReadOnlyList<LanguageOption> Languages { get; }
    public IReadOnlyList<ThemeOption> Themes { get; }
    public string WorkspacePath { get; }
    public string Version { get; }
    public string VersionText => localizer.Format("Settings.About.Version", Version);
    public RelayCommand OpenWorkspaceCommand { get; }

    public LanguageOption SelectedLanguage
    {
        get => selectedLanguage;
        set
        {
            if (value is null || !SetProperty(ref selectedLanguage, value)) return;
            localizer.SetCulture(value.Culture);
            settings.Language = value.Culture;
            Save();
        }
    }

    public ThemeOption SelectedTheme
    {
        get => selectedTheme;
        set
        {
            if (value is null || !SetProperty(ref selectedTheme, value)) return;
            theme.Apply(value.Theme);
            settings.Theme = value.Theme;
            Save();
        }
    }

    // The choice still applies to this session when it cannot be saved; the user is told it will not persist.
    private void Save()
    {
        try { store.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.Show(localizer.Format("Settings.SaveFailed", ex.Message), DialogKind.Warning);
        }
    }
}
