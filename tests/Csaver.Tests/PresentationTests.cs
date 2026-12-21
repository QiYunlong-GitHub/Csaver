using Microsoft.VisualStudio.TestTools.UnitTesting;
using Csaver.Application;
using Csaver.Presentation;

namespace Csaver.Tests;

[TestClass]
public sealed class ShellViewModelTests
{
    [TestMethod]
    public void StartsOnTheFirstPageAndNavigates()
    {
        var localizer = new Localizer(new LocalizationService());
        var first = new FakePage();
        var second = new FakePage();
        var settings = new FakePage();
        var shell = Shell(localizer, out var items, first, second, settings);

        Assert.AreSame(first, shell.CurrentPage);
        Assert.IsTrue(items[0].IsSelected);

        Assert.IsTrue(shell.Navigate(items[2]));

        Assert.AreSame(settings, shell.CurrentPage);
        Assert.IsFalse(items[0].IsSelected);
        Assert.IsTrue(items[2].IsSelected);
        Assert.AreEqual(1, first.LeaveRequests);
    }

    [TestMethod]
    public void SelectCommandNavigates()
    {
        var localizer = new Localizer(new LocalizationService());
        var second = new FakePage();
        var shell = Shell(localizer, out var items, new FakePage(), second, new FakePage());

        items[1].SelectCommand!.Execute(null);

        Assert.AreSame(second, shell.CurrentPage);
    }

    [TestMethod]
    public void StaysOnAPageThatRefusesToLeave()
    {
        var localizer = new Localizer(new LocalizationService());
        var guarded = new FakePage { AllowLeave = false };
        var shell = Shell(localizer, out var items, guarded, new FakePage(), new FakePage());
        var changes = new List<string?>();
        shell.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        Assert.IsFalse(shell.Navigate(items[1]));

        Assert.AreSame(guarded, shell.CurrentPage);
        Assert.IsTrue(items[0].IsSelected);
        Assert.IsFalse(items[1].IsSelected);
        Assert.AreEqual(0, changes.Count);
    }

    [TestMethod]
    public void AsksEveryPageBeforeClosingAndStopsAtTheFirstRefusal()
    {
        var localizer = new Localizer(new LocalizationService());
        var first = new FakePage();
        var busy = new FakePage { AllowClose = false };
        var last = new FakePage();
        var shell = Shell(localizer, out _, first, busy, last);

        Assert.IsFalse(shell.ConfirmClose());
        Assert.AreEqual(1, first.CloseRequests);
        Assert.AreEqual(1, busy.CloseRequests);
        Assert.AreEqual(0, last.CloseRequests);

        busy.AllowClose = true;
        Assert.IsTrue(shell.ConfirmClose());
    }

    [TestMethod]
    public void TitlesFollowTheLanguage()
    {
        var localizer = new Localizer(new LocalizationService());
        var shell = Shell(localizer, out var items, new FakePage(), new FakePage(), new FakePage());
        var itemChanges = new List<string?>();
        var shellChanges = new List<string?>();
        items[2].PropertyChanged += (_, e) => itemChanges.Add(e.PropertyName);
        shell.PropertyChanged += (_, e) => shellChanges.Add(e.PropertyName);

        Assert.AreEqual("Settings", items[2].Title);
        Assert.AreEqual("Csaver Portable Migration", shell.Title);

        localizer.SetCulture("zh-CN");

        Assert.AreEqual("设置", items[2].Title);
        Assert.AreEqual("Csaver 便携迁移工具", shell.Title);
        CollectionAssert.Contains(itemChanges, nameof(NavigationItem.Title));
        CollectionAssert.Contains(shellChanges, nameof(ShellViewModel.Title));
        CollectionAssert.Contains(shellChanges, nameof(ShellViewModel.PageTitle));
    }

    private static ShellViewModel Shell(Localizer localizer, out List<NavigationItem> items, FakePage first, FakePage second, FakePage footer)
    {
        items =
        [
            new NavigationItem(localizer, "Nav.Migrate", "\uE80F", first),
            new NavigationItem(localizer, "Nav.History", "\uE80F", second),
            new NavigationItem(localizer, "Nav.Settings", "\uE713", footer)
        ];
        return new ShellViewModel(localizer, [items[0], items[1]], [items[2]]);
    }
}

[TestClass]
public sealed class SettingsViewModelTests
{
    [TestMethod]
    public void StartsFromTheSavedChoices()
    {
        using var folder = new TempFolder();
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");
        var model = Settings(folder, localizer, new UiSettings { Language = "zh-CN", Theme = UiTheme.Dark }, out _, out _, out _);

        Assert.AreEqual("zh-CN", model.SelectedLanguage.Culture);
        Assert.AreEqual(UiTheme.Dark, model.SelectedTheme.Theme);
        CollectionAssert.AreEqual(new[] { "English", "简体中文" }, model.Languages.Select(x => x.DisplayName).ToArray());
        Assert.AreEqual("深色", model.SelectedTheme.Title);
        Assert.AreEqual("版本 1.2.3", model.VersionText);
    }

    [TestMethod]
    public void ChangingTheLanguageSwitchesTextAndIsSaved()
    {
        using var folder = new TempFolder();
        var localizer = new Localizer(new LocalizationService());
        var model = Settings(folder, localizer, new UiSettings(), out var store, out _, out _);
        var themeTitle = model.Themes[0];
        var titleChanged = false;
        themeTitle.PropertyChanged += (_, e) => titleChanged |= e.PropertyName == nameof(ThemeOption.Title);

        model.SelectedLanguage = model.Languages.Single(x => x.Culture == "zh-CN");

        Assert.AreEqual("zh-CN", localizer.CultureName);
        Assert.AreEqual("跟随 Windows", themeTitle.Title);
        Assert.IsTrue(titleChanged);
        Assert.AreEqual("zh-CN", store.Load().Language);
    }

    [TestMethod]
    public void ChangingTheThemeAppliesItAndIsSaved()
    {
        using var folder = new TempFolder();
        var localizer = new Localizer(new LocalizationService());
        var model = Settings(folder, localizer, new UiSettings(), out var store, out var theme, out _);

        model.SelectedTheme = model.Themes.Single(x => x.Theme == UiTheme.Light);

        CollectionAssert.AreEqual(new[] { UiTheme.Light }, theme.Applied);
        Assert.AreEqual(UiTheme.Light, store.Load().Theme);
        Assert.IsNull(store.Load().Language, "Changing the theme must not pin the language.");
    }

    [TestMethod]
    public void ASettingThatCannotBeSavedStillAppliesAndWarns()
    {
        using var folder = new TempFolder();
        var blocker = Path.Combine(folder.Path, "blocker");
        File.WriteAllText(blocker, "a file where the data folder should be");
        var localizer = new Localizer(new LocalizationService());
        var theme = new FakeThemeService();
        var dialogs = new FakeDialogService();
        var model = new SettingsViewModel(localizer, new UiSettingsStore(Path.Combine(blocker, "ui-settings.json")), new UiSettings(),
            theme, new FakeShellService(), dialogs, folder.Path, "1.2.3");

        model.SelectedTheme = model.Themes.Single(x => x.Theme == UiTheme.Dark);

        CollectionAssert.AreEqual(new[] { UiTheme.Dark }, theme.Applied);
        Assert.AreEqual(1, dialogs.Messages.Count);
        StringAssert.StartsWith(dialogs.Messages[0], "The setting applies now, but it could not be saved");
    }

    [TestMethod]
    public void OpenWorkspaceOpensTheWorkspaceFolder()
    {
        using var folder = new TempFolder();
        var localizer = new Localizer(new LocalizationService());
        var model = Settings(folder, localizer, new UiSettings(), out _, out _, out var shell);

        model.OpenWorkspaceCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { folder.Path }, shell.Opened);
    }

    private static SettingsViewModel Settings(TempFolder folder, Localizer localizer, UiSettings settings,
        out UiSettingsStore store, out FakeThemeService theme, out FakeShellService shell)
    {
        store = new UiSettingsStore(Path.Combine(folder.Path, "data", "ui-settings.json"));
        theme = new FakeThemeService();
        shell = new FakeShellService();
        return new SettingsViewModel(localizer, store, settings, theme, shell, new FakeDialogService(), folder.Path, "1.2.3");
    }
}

internal sealed class FakePage : IPageViewModel
{
    public bool AllowLeave { get; set; } = true;
    public bool AllowClose { get; set; } = true;
    public int LeaveRequests { get; private set; }
    public int CloseRequests { get; private set; }
    public bool ConfirmLeave() { LeaveRequests++; return AllowLeave; }
    public bool ConfirmClose() { CloseRequests++; return AllowClose; }
}

internal sealed class FakeThemeService : IThemeService
{
    public List<UiTheme> Applied { get; } = [];
    public void Apply(UiTheme theme) => Applied.Add(theme);
}

internal sealed class FakeShellService : IShellService
{
    public List<string> Opened { get; } = [];
    public void OpenFolder(string path) => Opened.Add(path);
}

internal sealed class FakeDialogService : IDialogService
{
    public List<string> Messages { get; } = [];
    public bool ConfirmResult { get; set; } = true;
    public void Show(string message, DialogKind kind = DialogKind.Information) => Messages.Add(message);
    public bool Confirm(string message, DialogKind kind = DialogKind.Warning) { Messages.Add(message); return ConfirmResult; }
}
