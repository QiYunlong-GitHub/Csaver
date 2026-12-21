using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class RepairViewModelTests
{
    [TestMethod]
    public void TasksNeedingRepairAreMarkedAndOnlyEnabledOnesStartSelected()
    {
        using var folder = new TempFolder();
        var fixture = new RepairFixture(folder);

        Assert.IsTrue(Row(fixture, "plain").NeedsRepair);
        Assert.IsTrue(Row(fixture, "wrong").NeedsRepair);
        Assert.IsFalse(Row(fixture, "healthy").NeedsRepair);
        Assert.IsFalse(Row(fixture, "absent").NeedsRepair);
        Assert.AreEqual(fixture.Localizer.DisplayCode("WrongJunction", "PathState"), Row(fixture, "wrong").PathStateLabel);
        Assert.IsTrue(Row(fixture, "plain").IsSelected);
        Assert.IsFalse(Row(fixture, "off").Enabled);
        Assert.IsFalse(Row(fixture, "off").IsSelected);
    }

    [TestMethod]
    public async Task RunSendsThePolicyTheAbortFlagAndTheSelectedTasks()
    {
        using var folder = new TempFolder();
        var fixture = new RepairFixture(folder);
        fixture.Model.Policy = RepairPolicy.SourceWins;
        fixture.Model.AbortOnConflict = true;
        foreach (var row in fixture.Model.Tasks) row.IsSelected = row.TaskId == "wrong";
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.RunCommand.ExecuteAsync();

        var request = fixture.Executor.Requests.Single();
        Assert.AreEqual(OperationKind.Repair, request.Kind);
        Assert.AreEqual(RepairPolicy.SourceWins, request.RepairPolicy);
        Assert.IsTrue(request.AbortOnConflict);
        CollectionAssert.AreEqual(new[] { "wrong" }, request.SelectedTaskIds);
    }

    [TestMethod]
    public async Task PreviewSendsAPreviewRequestWithoutAskingForConfirmation()
    {
        using var folder = new TempFolder();
        var fixture = new RepairFixture(folder);
        fixture.Dialogs.ConfirmResult = false;

        await fixture.Model.PreviewCommand.ExecuteAsync();

        var request = fixture.Executor.Requests.Single();
        Assert.AreEqual(OperationKind.PreviewRepair, request.Kind);
        Assert.AreEqual(RepairPolicy.DestWins, request.RepairPolicy);
    }

    [TestMethod]
    public async Task DecliningTheRepairConfirmationRunsNothing()
    {
        using var folder = new TempFolder();
        var fixture = new RepairFixture(folder);
        fixture.Dialogs.ConfirmResult = false;

        await fixture.Model.RunCommand.ExecuteAsync();

        Assert.AreEqual(0, fixture.Executor.Requests.Count);
        Assert.IsFalse(fixture.Runner.IsRunning);
    }

    [TestMethod]
    public async Task ResultsShowConflictCountsAndTheArchiveAndBackupPaths()
    {
        using var folder = new TempFolder();
        var fixture = new RepairFixture(folder);
        var archive = Path.Combine(folder.Path, "dest", "_repair_conflicts", "run", "plain");
        var backup = Path.Combine(folder.Path, "dest", "_repair_backup", "run", "plain");
        fixture.Executor.Respond = request => new OperationResult
        {
            OperationId = request.OperationId,
            Kind = request.Kind,
            Success = true,
            Tasks = [new OperationTaskResult { TaskId = "plain", Status = "REPAIR_MERGED", ConflictCount = 2, ArchivePath = archive, BackupPath = backup }]
        };
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.RunCommand.ExecuteAsync();

        var row = fixture.Model.Results.Single();
        Assert.AreEqual(fixture.Localizer.Format("Repair.Conflicts", 2), row.ConflictText);
        Assert.AreEqual(archive, row.ArchivePath);
        Assert.AreEqual(backup, row.BackupPath);
        Assert.AreEqual(fixture.Presenter.Label("REPAIR_MERGED"), row.StatusLabel);
        Assert.AreEqual(StatusTone.Success, row.Tone);
    }

    [TestMethod]
    public void EveryRepairPolicyHasANameInBothCatalogs()
    {
        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var chinese = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.Chinese);

        foreach (var policy in Enum.GetValues<RepairPolicy>())
        {
            var key = "RepairPolicy." + policy;
            Assert.IsTrue(english.TryGetValue(key, out var englishName) && englishName.Length > 0, key + " has no English name.");
            Assert.IsTrue(chinese.TryGetValue(key, out var chineseName) && chineseName.Length > 0, key + " has no Chinese name.");
        }
    }

    [TestMethod]
    public void PolicyNamesFollowTheLanguage()
    {
        using var folder = new TempFolder();
        var fixture = new RepairFixture(folder);

        fixture.Localizer.SetCulture("zh-CN");
        Assert.AreEqual("较新者优先", fixture.Model.Policies.Single(x => x.Policy == RepairPolicy.Newer).Label);

        fixture.Localizer.SetCulture("en-US");
        Assert.AreEqual("Newer wins", fixture.Model.Policies.Single(x => x.Policy == RepairPolicy.Newer).Label);
    }

    private static RepairTaskRow Row(RepairFixture fixture, string taskId) => fixture.Model.Tasks.Single(x => x.TaskId == taskId);
}

// Wires the Repair view model to real catalog and request code over a temporary folder. Only the Windows junction service
// and the executor are replaced, so nothing outside the folder is read or changed.
internal sealed class RepairFixture
{
    public RepairFixture(TempFolder folder)
    {
        var workspace = new PortableWorkspace(folder.Path);
        Directory.CreateDirectory(workspace.ConfigurationDirectory);
        var root = folder.Path.Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(workspace.ConfigurationPath, $$"""
            {
              "DestRoot": "{{root}}\\dest",
              "Tasks": [
                { "TaskId": "plain", "Group": "Repair", "Source": "{{root}}\\src\\plain" },
                { "TaskId": "wrong", "Group": "Repair", "Source": "{{root}}\\src\\wrong" },
                { "TaskId": "healthy", "Group": "Repair", "Source": "{{root}}\\src\\healthy", "Dest": "{{root}}\\dest\\healthy" },
                { "TaskId": "absent", "Group": "Repair", "Source": "{{root}}\\src\\absent" },
                { "TaskId": "off", "Group": "Repair", "Source": "{{root}}\\src\\off", "Disabled": true }
              ]
            }
            """);

        Localizer = new Localizer(new LocalizationService());
        Presenter = new StatusPresenter(Localizer);
        Dialogs = new FakeDialogService();
        Executor = new RecordingExecutor();
        Runner = new OperationRunner(Executor, new Localizer(new LocalizationService()));
        var configurations = new ConfigurationService();
        var resolver = new TaskResolver();
        var catalog = new MigrationCatalog(workspace, configurations, resolver, new StateJunctions(folder.Path), () => []);
        Model = new RepairViewModel(Localizer, Presenter, catalog, new OperationRequestFactory(workspace, configurations, resolver),
            Runner, Dialogs);
    }

    public Localizer Localizer { get; }
    public StatusPresenter Presenter { get; }
    public FakeDialogService Dialogs { get; }
    public RecordingExecutor Executor { get; }
    public OperationRunner Runner { get; }
    public RepairViewModel Model { get; }
}

// Reports each source by its folder name: plain and off are plain folders, wrong points at another folder, healthy points
// at its destination, and absent does not exist.
internal sealed class StateJunctions(string root) : IJunctionService
{
    public JunctionInfo Inspect(string path) => Path.GetFileName(path) switch
    {
        "plain" or "off" => new JunctionInfo(Exists: true, IsDirectory: true, IsReparsePoint: false, IsJunction: false, Target: null),
        "wrong" => new JunctionInfo(Exists: true, IsDirectory: true, IsReparsePoint: true, IsJunction: true, Target: Path.Combine(root, "elsewhere")),
        "healthy" => new JunctionInfo(Exists: true, IsDirectory: true, IsReparsePoint: true, IsJunction: true, Target: Path.Combine(root, "dest", "healthy")),
        _ => new JunctionInfo(Exists: false, IsDirectory: false, IsReparsePoint: false, IsJunction: false, Target: null)
    };

    public void Create(string path, string target) => throw new NotSupportedException("The test junction service does not change paths.");
    public void Delete(string path) => throw new NotSupportedException("The test junction service does not change paths.");
}
