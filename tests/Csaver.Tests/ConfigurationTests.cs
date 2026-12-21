using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class TaskLocationMapperTests
{
    [TestMethod]
    public void FoldersInsideAKnownRootAreStoredAsRootAndRelativePath()
    {
        using var folder = new TempFolder();
        var home = Path.Combine(folder.Path, "home");
        var roaming = Path.Combine(home, "AppData", "Roaming");
        var roots = new Dictionary<string, string> { ["Home"] = home, ["Roaming"] = roaming, ["Unset"] = string.Empty };

        Assert.AreEqual(new TaskLocation("Roaming", "Trae", null), TaskLocationMapper.Map(Path.Combine(roaming, "Trae"), roots));
        Assert.AreEqual(new TaskLocation("Home", Path.Combine("Projects", "x"), null), TaskLocationMapper.Map(Path.Combine(home, "Projects", "x"), roots));
    }

    [TestMethod]
    public void TheRootItselfAndFoldersOutsideEveryRootAreStoredAsSources()
    {
        using var folder = new TempFolder();
        var home = Path.Combine(folder.Path, "home");
        var roots = new Dictionary<string, string> { ["Home"] = home };
        var outside = Path.Combine(folder.Path, "elsewhere", "x");

        Assert.AreEqual(new TaskLocation(null, null, home), TaskLocationMapper.Map(home, roots));
        Assert.AreEqual(new TaskLocation(null, null, outside), TaskLocationMapper.Map(outside, roots));
    }
}

[TestClass]
public sealed class ConfigurationViewModelTests
{
    [TestMethod]
    public void EditsStayUnsavedUntilSaveAndSaveWritesTheFile()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        Assert.IsFalse(fixture.Model.IsDirty);
        Assert.AreEqual(2, fixture.Model.Tasks.Count);

        fixture.Model.Tasks[0].Group = "Renamed";

        Assert.IsTrue(fixture.Model.IsDirty);
        Assert.IsFalse(File.ReadAllText(fixture.ConfigurationPath).Contains("Renamed", StringComparison.Ordinal));

        fixture.Model.SaveCommand.Execute(null);

        Assert.IsFalse(fixture.Model.IsDirty);
        Assert.AreEqual("Renamed", new ConfigurationService().LoadFile(fixture.ConfigurationPath).Configuration!.Tasks[0].Group);
        Assert.AreEqual(fixture.Localizer["Config.Saved"], fixture.Model.Status);
    }

    [TestMethod]
    public void ChoosingASourceFolderStoresItAsRootAndRelativePath()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Folders.Result = Path.Combine(fixture.Home, "AppData", "Roaming", "Trae");
        fixture.Model.Selected = fixture.Model.Tasks[0];

        fixture.Model.ChooseSourceCommand.Execute(null);

        Assert.AreEqual("Roaming\\Trae", fixture.Model.Tasks[0].LocationText);
        Assert.IsTrue(fixture.Model.IsDirty);
        fixture.Model.SaveCommand.Execute(null);

        var saved = new ConfigurationService().LoadFile(fixture.ConfigurationPath).Configuration!.Tasks.Single(x => x.TaskId == "alpha");
        Assert.AreEqual("Roaming", saved.Root);
        Assert.AreEqual("Trae", saved.Rel);
        Assert.IsNull(saved.Source);
    }

    [TestMethod]
    public void ChoosingTheDestinationRootMarksTheEditorDirty()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var chosen = Path.Combine(folder.Path, "other-destination");
        fixture.Folders.Result = chosen;

        fixture.Model.ChooseDestinationCommand.Execute(null);

        Assert.AreEqual(chosen, fixture.Model.DestinationRoot);
        Assert.IsTrue(fixture.Model.IsDirty);
    }

    [TestMethod]
    public void DecliningToDiscardKeepsTheEdits()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Model.Tasks[0].Group = "Edited";
        fixture.Dialogs.ConfirmResult = false;

        Assert.IsFalse(fixture.Model.ConfirmLeave());

        Assert.AreEqual("Edited", fixture.Model.Tasks[0].Group);
        Assert.IsTrue(fixture.Model.IsDirty);
    }

    [TestMethod]
    public void AgreeingToDiscardReloadsTheSavedFile()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Model.Tasks[0].Group = "Edited";
        fixture.Dialogs.ConfirmResult = true;

        Assert.IsTrue(fixture.Model.ConfirmLeave());

        Assert.AreEqual("DevCache", fixture.Model.Tasks[0].Group);
        Assert.IsFalse(fixture.Model.IsDirty);
    }

    [TestMethod]
    public void InvalidEditsAreRefusedAndTheFileIsNotChanged()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var before = File.ReadAllText(fixture.ConfigurationPath);
        fixture.Model.Tasks[0].Group = string.Empty;

        fixture.Model.SaveCommand.Execute(null);

        Assert.IsTrue(fixture.Model.IsDirty);
        Assert.AreEqual(fixture.Localizer["Config.Save.Blocked"], fixture.Model.Status);
        Assert.AreEqual(fixture.Localizer["Config.Group.Required"], fixture.Model.Tasks[0].Problem);
        Assert.AreEqual(before, File.ReadAllText(fixture.ConfigurationPath));
    }

    [TestMethod]
    public void AddingAFolderUsesItsNameForTheGroupAndAnUniqueTaskId()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Folders.Result = Path.Combine(fixture.Home, "AppData", "Roaming", "Trae");

        fixture.Model.AddFolderCommand.Execute(null);

        var added = fixture.Model.Selected!;
        Assert.AreEqual("Trae", added.Group);
        Assert.AreEqual("trae", added.TaskId);
        Assert.AreEqual("Roaming\\Trae", added.LocationText);
        Assert.AreEqual(fixture.Localizer["Config.Destination.Automatic"], added.DestinationText);
        Assert.IsNull(added.ToDefinition().Dest, "A new task uses the automatic destination.");
        Assert.IsNull(added.Problem);
        Assert.AreEqual(3, fixture.Model.Tasks.Count);

        fixture.Folders.Result = Path.Combine(fixture.Home, "Other", "Trae");
        fixture.Model.AddFolderCommand.Execute(null);

        Assert.AreEqual("trae-2", fixture.Model.Selected!.TaskId);
        Assert.IsNull(fixture.Model.Selected.Problem);
    }

    [TestMethod]
    public void ADuplicateTaskIdBlocksSaveAndIsNamedInline()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var before = File.ReadAllText(fixture.ConfigurationPath);

        fixture.Model.Tasks[1].TaskId = fixture.Model.Tasks[0].TaskId;

        Assert.AreEqual(fixture.Localizer["Config.TaskId.Duplicate"], fixture.Model.Tasks[1].Problem);
        fixture.Model.SaveCommand.Execute(null);
        Assert.AreEqual(fixture.Localizer["Config.Save.Blocked"], fixture.Model.Status);
        Assert.AreEqual(before, File.ReadAllText(fixture.ConfigurationPath));
    }

    [TestMethod]
    public void RemovingATaskAsksForConfirmation()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Model.Selected = fixture.Model.Tasks[0];
        fixture.Dialogs.ConfirmResult = false;

        fixture.Model.RemoveTaskCommand.Execute(null);

        Assert.AreEqual(2, fixture.Model.Tasks.Count);
        Assert.AreEqual(fixture.Localizer["Config.Remove.Confirm"], fixture.Dialogs.Messages.Last());

        fixture.Dialogs.ConfirmResult = true;
        fixture.Model.RemoveTaskCommand.Execute(null);

        Assert.AreEqual(1, fixture.Model.Tasks.Count);
        Assert.IsTrue(fixture.Model.IsDirty);
    }

    [TestMethod]
    public void RemovingAMigratedTaskShowsTheWarning()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Migrated.Add("alpha");
        fixture.Model.Reload();
        fixture.Model.Selected = fixture.Model.Tasks.Single(x => x.TaskId == "alpha");
        fixture.Dialogs.ConfirmResult = false;

        fixture.Model.RemoveTaskCommand.Execute(null);

        Assert.AreEqual(fixture.Localizer["Config.Remove.Migrated"], fixture.Dialogs.Messages.Last());
        Assert.AreEqual(2, fixture.Model.Tasks.Count);
    }

    [TestMethod]
    public void ChangingTheSourceOfAMigratedTaskShowsTheWarningBeforeItApplies()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Migrated.Add("alpha");
        fixture.Model.Reload();
        var alpha = fixture.Model.Tasks.Single(x => x.TaskId == "alpha");
        fixture.Model.Selected = alpha;
        fixture.Folders.Result = Path.Combine(fixture.Home, "Elsewhere");

        fixture.Dialogs.ConfirmResult = false;
        fixture.Model.ChooseSourceCommand.Execute(null);

        Assert.AreEqual(fixture.Localizer["Config.Warn.MigratedPath"], fixture.Dialogs.Messages.Last());
        Assert.AreEqual("Home\\.alpha", alpha.LocationText);

        fixture.Dialogs.ConfirmResult = true;
        fixture.Model.ChooseSourceCommand.Execute(null);

        Assert.AreEqual("Home\\Elsewhere", alpha.LocationText);
    }

    [TestMethod]
    public void WildcardsAreAcceptedOnlyInTheLastPartOfASource()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var beta = fixture.Model.Tasks.Single(x => x.TaskId == "beta");

        beta.SourcePattern = Path.Combine(fixture.Home, "x*", "b");
        Assert.AreEqual(fixture.Localizer["Issue.WildcardShapeInvalid"], beta.Problem);

        beta.SourcePattern = Path.Combine(fixture.Home, "x", "b*");
        Assert.IsNull(beta.Problem);
    }

    [TestMethod]
    public void SourcesMayStartWithEnvironmentVariablesButMustBeAbsoluteOnceExpanded()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var beta = fixture.Model.Tasks.Single(x => x.TaskId == "beta");

        beta.SourcePattern = "%USERPROFILE%\\AppData\\Local\\SomeApp";
        Assert.IsNull(beta.Problem);

        beta.SourcePattern = "%CSAVER_TEST_UNKNOWN_VARIABLE%\\SomeApp";
        Assert.AreEqual(fixture.Localizer["Config.Source.NotAbsolute"], beta.Problem);

        beta.SourcePattern = "relative\\SomeApp";
        Assert.AreEqual(fixture.Localizer["Config.Source.NotAbsolute"], beta.Problem);
    }

    [TestMethod]
    public void SaveSelectsTheFirstTaskThatHasAProblem()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var alpha = fixture.Model.Tasks.Single(x => x.TaskId == "alpha");
        var beta = fixture.Model.Tasks.Single(x => x.TaskId == "beta");
        beta.Guard = "(feishu";
        fixture.Model.Selected = alpha;

        fixture.Model.SaveCommand.Execute(null);

        Assert.AreSame(beta, fixture.Model.Selected);
        Assert.AreEqual(fixture.Localizer["Config.Save.Blocked"], fixture.Model.Status);
    }

    [TestMethod]
    public void AnInvalidGuardPatternIsNamedAndBlocksSave()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var beta = fixture.Model.Tasks.Single(x => x.TaskId == "beta");

        beta.Guard = "(feishu";

        Assert.AreEqual(fixture.Localizer.Format("Config.Guard.Invalid", "(feishu"), beta.Problem);
        fixture.Model.SaveCommand.Execute(null);
        Assert.AreEqual(fixture.Localizer["Config.Save.Blocked"], fixture.Model.Status);
    }

    [TestMethod]
    public void TrustedLinksMustBeRelativePathsInsideTheTask()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var alpha = fixture.Model.Tasks.Single(x => x.TaskId == "alpha");

        alpha.TrustedText = "..\\escape";
        Assert.AreEqual(fixture.Localizer["Config.Trusted.Invalid"], alpha.Problem);

        alpha.TrustedText = "cache\\store";
        Assert.IsNull(alpha.Problem);
        Assert.AreEqual("cache\\store", alpha.TrustedText);
    }

    [TestMethod]
    public void GuardPickerAddsTheCheckedProgramToTheTaskGuard()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var beta = fixture.Model.Tasks.Single(x => x.TaskId == "beta");
        fixture.Model.Selected = beta;

        fixture.Model.OpenGuardPickerCommand.Execute(null);
        Assert.IsTrue(fixture.Model.GuardPicker.IsOpen);
        fixture.Model.GuardPicker.Visible.Single(x => x.ProcessName == "Weixin").IsChecked = true;
        fixture.Model.ApplyGuardCommand.Execute(null);

        Assert.AreEqual("feishu|lark|Weixin", beta.Guard);
        Assert.IsFalse(fixture.Model.GuardPicker.IsOpen);
        Assert.IsNull(beta.Problem);
    }

    [TestMethod]
    public void TheJsonViewLoadsTheEditedTextOnApplyAndSaveWritesIt()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var service = new ConfigurationService();

        fixture.Model.ShowJsonCommand.Execute(null);
        Assert.IsTrue(fixture.Model.IsJsonView);
        var edited = service.Parse(fixture.Model.JsonText).Configuration!;
        Assert.AreEqual(2, edited.Tasks.Count);
        edited.Tasks[0].Group = "Renamed";
        fixture.Model.JsonText = service.SerializeCanonical(edited);
        Assert.AreEqual("DevCache", fixture.Model.Tasks[0].Group, "Editing the text changes nothing until Apply.");
        Assert.IsFalse(fixture.Model.IsDirty);

        fixture.Model.ApplyJsonCommand.Execute(null);

        Assert.IsTrue(fixture.Model.IsFormView);
        Assert.AreEqual("Renamed", fixture.Model.Tasks[0].Group);
        Assert.IsTrue(fixture.Model.IsDirty, "Applied text is unsaved until Save.");
        Assert.IsFalse(File.ReadAllText(fixture.ConfigurationPath).Contains("Renamed", StringComparison.Ordinal));

        fixture.Model.SaveCommand.Execute(null);

        Assert.IsFalse(fixture.Model.IsDirty);
        Assert.AreEqual("Renamed", service.LoadFile(fixture.ConfigurationPath).Configuration!.Tasks[0].Group);
    }

    [TestMethod]
    public void InvalidJsonIsNotAppliedAndTheIssuesAreShown()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        fixture.Model.ShowJsonCommand.Execute(null);
        fixture.Model.JsonText = "{ not json";

        fixture.Model.ApplyJsonCommand.Execute(null);

        Assert.IsTrue(fixture.Model.IsJsonView);
        Assert.IsFalse(string.IsNullOrWhiteSpace(fixture.Model.Status));
        Assert.AreEqual(2, fixture.Model.Tasks.Count);
        Assert.IsFalse(fixture.Model.IsDirty);
    }

    [TestMethod]
    public void AMigratedTaskMovedInTheJsonViewIsWarnedAboutOnSave()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var service = new ConfigurationService();
        fixture.Migrated.Add("alpha");
        fixture.Model.Reload();
        var before = File.ReadAllText(fixture.ConfigurationPath);

        fixture.Model.ShowJsonCommand.Execute(null);
        var edited = service.Parse(fixture.Model.JsonText).Configuration!;
        edited.Tasks[0].Root = "Roaming";
        edited.Tasks[0].Rel = "Trae";
        fixture.Model.JsonText = service.SerializeCanonical(edited);
        fixture.Model.ApplyJsonCommand.Execute(null);
        Assert.IsTrue(fixture.Model.Tasks[0].IsMigrated, "A task keeps its migrated state when the JSON view replaces its editor.");

        fixture.Dialogs.ConfirmResult = false;
        fixture.Model.SaveCommand.Execute(null);

        Assert.AreEqual(fixture.Localizer["Config.Warn.MigratedPath"], fixture.Dialogs.Messages.Last());
        Assert.AreEqual(before, File.ReadAllText(fixture.ConfigurationPath));

        fixture.Dialogs.ConfirmResult = true;
        fixture.Model.SaveCommand.Execute(null);

        var saved = service.LoadFile(fixture.ConfigurationPath).Configuration!.Tasks.Single(x => x.TaskId == "alpha");
        Assert.AreEqual("Roaming", saved.Root);
        Assert.AreEqual("Trae", saved.Rel);
    }

    [TestMethod]
    public void DroppingAMigratedTaskInTheJsonViewAsksBeforeItApplies()
    {
        using var folder = new TempFolder();
        var fixture = new ConfigFixture(folder);
        var service = new ConfigurationService();
        fixture.Migrated.Add("alpha");
        fixture.Model.Reload();

        fixture.Model.ShowJsonCommand.Execute(null);
        var edited = service.Parse(fixture.Model.JsonText).Configuration!;
        edited.Tasks.RemoveAt(0);
        fixture.Model.JsonText = service.SerializeCanonical(edited);
        fixture.Dialogs.ConfirmResult = false;

        fixture.Model.ApplyJsonCommand.Execute(null);

        Assert.AreEqual(fixture.Localizer["Config.Remove.Migrated"], fixture.Dialogs.Messages.Last());
        Assert.IsTrue(fixture.Model.IsJsonView);
        Assert.AreEqual(2, fixture.Model.Tasks.Count);

        fixture.Dialogs.ConfirmResult = true;
        fixture.Model.ApplyJsonCommand.Execute(null);

        Assert.IsTrue(fixture.Model.IsFormView);
        CollectionAssert.AreEqual(new[] { "beta" }, fixture.Model.Tasks.Select(x => x.TaskId).ToArray());
    }
}

// A small configuration on disk, with the view model reading it and fake picker, dialogs, and process list.
internal sealed class ConfigFixture
{
    public ConfigFixture(TempFolder folder)
    {
        Home = Path.Combine(folder.Path, "home");
        ConfigurationPath = Path.Combine(folder.Path, "config", "migration-tasks.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigurationPath)!);
        var root = folder.Path.Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(ConfigurationPath, $$"""
            {
              "DestRoot": "{{root}}\\dest",
              "Tasks": [
                { "TaskId": "alpha", "Group": "DevCache", "Root": "Home", "Rel": ".alpha" },
                { "TaskId": "beta", "Group": "Feishu", "Source": "{{root}}\\src\\beta", "Guard": "feishu|lark" }
              ]
            }
            """);

        Localizer = new Localizer(new LocalizationService());
        Dialogs = new FakeDialogService();
        Folders = new FixedFolderPicker();
        Migrated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new Dictionary<string, string>
        {
            ["Home"] = Home,
            ["Roaming"] = Path.Combine(Home, "AppData", "Roaming")
        };
        Model = new ConfigurationViewModel(Localizer, new ConfigurationService(), ConfigurationPath, roots, Folders, Dialogs,
            (task, _) => Migrated.Contains(task.TaskId ?? string.Empty), new FakeProcessCatalog());
    }

    public string Home { get; }
    public string ConfigurationPath { get; }
    public Localizer Localizer { get; }
    public FakeDialogService Dialogs { get; }
    public FixedFolderPicker Folders { get; }
    public HashSet<string> Migrated { get; }
    public ConfigurationViewModel Model { get; }
}

// Returns the folder the test sets, and remembers where the dialog was asked to start.
internal sealed class FixedFolderPicker : IFolderPicker
{
    public string? Result { get; set; }
    public string? LastInitialFolder { get; private set; }

    public string? PickFolder(string? initialFolder)
    {
        LastInitialFolder = initialFolder;
        return Result;
    }
}

// A fixed list of running programs, so the Guard picker tests do not depend on what is running.
internal sealed class FakeProcessCatalog : IProcessCatalog
{
    public IReadOnlyList<RunningProgram> ListRunning() =>
    [
        new RunningProgram("Weixin", "微信"),
        new RunningProgram("chrome", "Chrome"),
        new RunningProgram("WeChatAppEx", string.Empty)
    ];
}
