using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class MigrateViewModelTests
{
    [TestMethod]
    public void TasksAreGroupedAndOnlyEnabledOnesStartSelected()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder);

        CollectionAssert.AreEqual(new[] { "DevCache", "Feishu" }, fixture.Model.Groups.Select(x => x.Name).ToArray());
        var devCache = fixture.Model.Groups.Single(x => x.Name == "DevCache");
        Assert.AreEqual(2, devCache.Count);
        Assert.IsTrue(devCache.Tasks.All(x => x.IsSelected));
        var disabled = Row(fixture, "gamma");
        Assert.IsFalse(disabled.Enabled);
        Assert.IsFalse(disabled.IsSelected);
        Assert.AreEqual(fixture.Localizer.DisplayCode("Directory", "PathState"), Row(fixture, "alpha").PathStateLabel);
    }

    [TestMethod]
    public async Task DecliningTheConfirmationRunsNothing()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder);
        fixture.Dialogs.ConfirmResult = false;

        await fixture.Model.MigrateCommand.ExecuteAsync();

        Assert.AreEqual(0, fixture.Executor.Requests.Count);
        Assert.IsFalse(fixture.Runner.IsRunning);
    }

    [TestMethod]
    public async Task ExplainSendsTheSelectedEnabledTasksWithTheExplainKind()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder);

        await fixture.Model.ExplainCommand.ExecuteAsync();

        var request = fixture.Executor.Requests.Single();
        Assert.AreEqual(OperationKind.ExplainConfiguration, request.Kind);
        Assert.IsTrue(request.SelectedTaskIds.Contains("alpha") && request.SelectedTaskIds.Contains("beta"));
        Assert.IsFalse(request.SelectedTaskIds.Contains("gamma"), "A disabled task must not be sent to the engine.");
        Assert.IsFalse(fixture.Runner.IsRunning);
    }

    [TestMethod]
    public async Task ExplainWithNothingSelectedAsksForASelectionAndRunsNothing()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder);
        foreach (var row in fixture.Model.Groups.SelectMany(x => x.Tasks)) row.IsSelected = false;

        await fixture.Model.ExplainCommand.ExecuteAsync();

        Assert.AreEqual(0, fixture.Executor.Requests.Count);
        Assert.AreEqual(fixture.Localizer["NoSelection"], fixture.Dialogs.Messages.Last());
    }

    [TestMethod]
    public async Task MigrateRunsTheSelectedTasksAndShowsEachOutcome()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder);
        fixture.Executor.Respond = request => Result(request, ("alpha", "OK"), ("beta", "FAIL_TRANSACTION"));
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.MigrateCommand.ExecuteAsync();

        var request = fixture.Executor.Requests.Single();
        Assert.AreEqual(OperationKind.Migrate, request.Kind);
        // Dynamic Feishu tasks come from this machine's LarkShell folders, so the list can hold more than these two.
        Assert.IsTrue(request.SelectedTaskIds.Contains("alpha") && request.SelectedTaskIds.Contains("beta"));
        Assert.IsFalse(request.SelectedTaskIds.Contains("gamma"), "A disabled task must not be sent to the engine.");
        Assert.AreEqual(fixture.Presenter.Label("OK"), Row(fixture, "alpha").LastStatusLabel);
        Assert.AreEqual(StatusTone.Success, Row(fixture, "alpha").LastTone);
        Assert.AreEqual(StatusTone.Failure, Row(fixture, "beta").LastTone);
        Assert.IsFalse(fixture.Runner.IsRunning);
    }

    [TestMethod]
    public async Task BroadFolderNeedsTheAcknowledgementBeforeItRuns()
    {
        using var folder = new TempFolder();
        var root = folder.Path.Replace("\\", "\\\\", StringComparison.Ordinal);
        var configuration = $$"""
            {
              "DestRoot": "{{root}}\\dest",
              "Tasks": [ { "TaskId": "wide", "Group": "Tencent", "Source": "{{root}}\\src\\Tencent" } ]
            }
            """;
        var fixture = new MigrateFixture(folder, configuration: configuration);
        Assert.IsTrue(Row(fixture, "wide").IsBroadRoot);
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.MigrateCommand.ExecuteAsync();

        Assert.AreEqual(0, fixture.Executor.Requests.Count, "A broad folder must not run before it is acknowledged.");
        Assert.AreEqual(fixture.Localizer["Migrate.BroadRootRequired"], fixture.Dialogs.Messages.Last());

        fixture.Model.BroadRootAcknowledged = true;
        await fixture.Model.MigrateCommand.ExecuteAsync();

        var request = fixture.Executor.Requests.Single();
        Assert.IsTrue(request.BroadRootAcknowledged);
        Assert.IsTrue(request.SelectedTaskIds.Contains("wide"));
    }

    [TestMethod]
    public async Task UnfinishedForwardMigrationsAreListedAndRecoveryRunsForTheirTasks()
    {
        using var folder = new TempFolder();
        var journalPath = Path.Combine(folder.Path, "forward-alpha.json");
        new JournalStore().Create(journalPath, new NativeJournal
        {
            OperationId = "op-1",
            Kind = "ForwardMigration",
            TaskId = "alpha",
            Group = "DevCache",
            State = "RecoveryRequired"
        });
        var fixture = new MigrateFixture(folder, journals: () => [journalPath]);

        Assert.IsTrue(fixture.Model.HasRecoveryWork);
        Assert.AreEqual("alpha", fixture.Model.RecoveryItems.Single().TaskId);
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.RecoverCommand.ExecuteAsync();

        var request = fixture.Executor.Requests.Single();
        Assert.AreEqual(OperationKind.RecoverIncompleteMigration, request.Kind);
        CollectionAssert.AreEqual(new[] { "alpha" }, request.SelectedTaskIds);
    }

    [TestMethod]
    public void ProblemsInTheConfigurationAreShownInsteadOfTasks()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder, configuration: "{ not json");

        Assert.AreEqual(0, fixture.Model.Groups.Count);
        Assert.IsTrue(fixture.Model.Notice.StartsWith("The configuration must be fixed", StringComparison.Ordinal), fixture.Model.Notice);
    }

    [TestMethod]
    public async Task ClosingTheWindowIsRefusedWhileAnOperationRuns()
    {
        using var folder = new TempFolder();
        var executor = new BlockingExecutor();
        var fixture = new MigrateFixture(folder, executor: executor);

        var run = fixture.Model.PreviewCommand.ExecuteAsync();
        await executor.Started.Task;

        Assert.IsFalse(fixture.Model.ConfirmClose());
        Assert.AreEqual(fixture.Localizer["Operation.CloseWhileRunning"], fixture.Dialogs.Messages.Last());
        Assert.IsTrue(fixture.Runner.Cancel());
        await run;
        Assert.IsTrue(fixture.Model.ConfirmClose());
    }

    [TestMethod]
    public async Task RunnerRefusesASecondRunAndCancelsTheFirstOnRequest()
    {
        var executor = new BlockingExecutor();
        var runner = new OperationRunner(executor, new Localizer(new LocalizationService()));
        var request = new OperationRequest { Kind = OperationKind.PreviewMigration };

        var first = runner.RunAsync(request);
        await executor.Started.Task;

        Assert.IsTrue(runner.IsRunning);
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => runner.RunAsync(request));
        Assert.IsTrue(runner.Cancel());
        var result = await first;
        Assert.IsTrue(result.Cancelled);
        Assert.IsFalse(result.Success);
        Assert.IsFalse(runner.IsRunning);
    }

    [TestMethod]
    public async Task CancelIsRefusedOnceTheCutoverStarts()
    {
        var executor = new CutoverExecutor();
        var runner = new OperationRunner(executor, new Localizer(new LocalizationService()));
        var run = runner.RunAsync(new OperationRequest { Kind = OperationKind.Migrate });

        await executor.InCutover.Task;
        await WaitUntil(() => runner.InCriticalSection);

        Assert.IsFalse(runner.CanCancel);
        Assert.IsFalse(runner.Cancel());
        executor.Release.TrySetResult(true);
        var result = await run;
        Assert.IsFalse(result.Cancelled);
    }

    private static MigrationTaskRow Row(MigrateFixture fixture, string taskId) =>
        fixture.Model.Groups.SelectMany(x => x.Tasks).Single(x => x.TaskId == taskId);

    private static OperationResult Result(OperationRequest request, params (string TaskId, string Status)[] rows) => new()
    {
        OperationId = request.OperationId,
        Kind = request.Kind,
        Success = true,
        Tasks = rows.Select(row => new OperationTaskResult { TaskId = row.TaskId, Status = row.Status }).ToList()
    };

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The expected state was not reached in time.");
            await Task.Delay(10);
        }
    }
}

// Wires the Migrate view model to real catalog and request code over a temporary folder. Only the Windows junction
// and the executor are replaced, so nothing touches the real file system outside the folder.
internal sealed class MigrateFixture
{
    public MigrateFixture(TempFolder folder, IOperationExecutor? executor = null, string? configuration = null, Func<IEnumerable<string>>? journals = null)
    {
        var workspace = new PortableWorkspace(folder.Path);
        Directory.CreateDirectory(workspace.ConfigurationDirectory);
        var root = folder.Path.Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(workspace.ConfigurationPath, configuration ?? DefaultConfiguration(root));

        var junctions = new FixedJunctions(folder.Path);
        var configurations = new ConfigurationService();
        var resolver = new TaskResolver();
        Localizer = new Localizer(new LocalizationService());
        Presenter = new StatusPresenter(Localizer);
        Dialogs = new FakeDialogService();
        Executor = executor as RecordingExecutor ?? new RecordingExecutor();
        Runner = new OperationRunner(executor ?? Executor, Localizer);
        Model = new MigrateViewModel(Localizer, Presenter,
            new MigrationCatalog(workspace, configurations, resolver, junctions, journals ?? (() => [])),
            new OperationRequestFactory(workspace, configurations, resolver), Runner, Dialogs);
    }

    public Localizer Localizer { get; }
    public StatusPresenter Presenter { get; }
    public FakeDialogService Dialogs { get; }
    public RecordingExecutor Executor { get; }
    public OperationRunner Runner { get; }
    public MigrateViewModel Model { get; }

    private static string DefaultConfiguration(string root) => $$"""
        {
          "DestRoot": "{{root}}\\dest",
          "Tasks": [
            { "TaskId": "alpha", "Group": "DevCache", "Source": "{{root}}\\src\\alpha" },
            { "TaskId": "beta", "Group": "DevCache", "Source": "{{root}}\\src\\beta" },
            { "TaskId": "gamma", "Group": "Feishu", "Source": "{{root}}\\src\\gamma", "Disabled": true }
          ]
        }
        """;
}

// Records each request and answers with the result the test sets up.
internal sealed class RecordingExecutor : IOperationExecutor
{
    public List<OperationRequest> Requests { get; } = [];
    public Func<OperationRequest, OperationResult> Respond { get; set; } = request => new OperationResult
    {
        OperationId = request.OperationId,
        Kind = request.Kind,
        Success = true
    };

    public Task<OperationResult> RunAsync(OperationRequest request, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Respond(request));
    }
}

// Starts and then waits until it is cancelled, so the test can cancel a running operation.
internal sealed class BlockingExecutor : IOperationExecutor
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<OperationResult> RunAsync(OperationRequest request, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        Started.TrySetResult();
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new OperationResult { OperationId = request.OperationId, Kind = request.Kind };
    }
}

// Reports a cutover step, then waits for the test to release it.
internal sealed class CutoverExecutor : IOperationExecutor
{
    public TaskCompletionSource InCutover { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<OperationResult> RunAsync(OperationRequest request, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        progress.Report(new OperationProgress { OperationId = request.OperationId, Stage = "Cutover", Message = "Entering cutover.", CriticalSection = true });
        InCutover.TrySetResult();
        await Release.Task;
        return new OperationResult { OperationId = request.OperationId, Kind = request.Kind, Success = true };
    }
}

// Every path is an existing plain folder, so the catalog reports each source as Directory.
internal sealed class FixedJunctions(string root) : IJunctionService
{
    public JunctionInfo Inspect(string path) =>
        path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? new JunctionInfo(Exists: true, IsDirectory: true, IsReparsePoint: false, IsJunction: false, Target: null)
            : new JunctionInfo(Exists: false, IsDirectory: false, IsReparsePoint: false, IsJunction: false, Target: null);

    public void Create(string path, string target) => throw new NotSupportedException("The test junction service does not change paths.");
    public void Delete(string path) => throw new NotSupportedException("The test junction service does not change paths.");
}
