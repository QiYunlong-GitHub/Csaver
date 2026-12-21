using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class HistoryViewModelTests
{
    private const string BlockedReason = "Current Junction target does not match the authorized destination.";

    [TestMethod]
    public void AllShowsEveryRecordAndNothingIsCheckedUntilTheFilterRuns()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);

        Assert.AreEqual(HistoryFilter.All, fixture.Model.Filter);
        CollectionAssert.AreEquivalent(new[] { "eligible", "blocked", "other" }, fixture.Model.Visible.Select(x => x.HistoryId).ToArray());
        Assert.IsTrue(fixture.Model.Visible.All(x => !x.CanRollBack && x.Eligibility.Length == 0));
        Assert.AreEqual(0, fixture.Executor.Requests.Count, "Showing all records must not run the rollback check.");
    }

    [TestMethod]
    public async Task TheCanRollBackFilterShowsOnlyWhatTheReadOnlyCheckReports()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);
        fixture.Executor.Respond = request => request.Kind == OperationKind.ListRollback
            ? Result(request, ("eligible", "ROLLBACK_CANDIDATE", string.Empty), ("blocked", "ROLLBACK_BLOCKED", BlockedReason))
            : Result(request);

        fixture.Model.Filter = HistoryFilter.CanRollBack;
        await WaitUntil(() => fixture.Model.Visible.Count == 2);

        CollectionAssert.AreEquivalent(new[] { "eligible", "blocked" }, fixture.Model.Visible.Select(x => x.HistoryId).ToArray());
        Assert.AreEqual(1, fixture.Executor.Requests.Count(x => x.Kind == OperationKind.ListRollback));
        Assert.IsTrue(Row(fixture, "eligible").CanRollBack);
        Assert.AreEqual(fixture.Localizer["History.Eligible"], Row(fixture, "eligible").Eligibility);
        Assert.IsFalse(Row(fixture, "blocked").CanRollBack);
        Assert.AreEqual(fixture.Localizer["History.Blocked"], Row(fixture, "blocked").Eligibility);
        Assert.AreEqual(BlockedReason, Row(fixture, "blocked").BlockedReason);
    }

    [TestMethod]
    public async Task BlockedRecordsCannotBeSelectedAndTheDetailGivesTheReason()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);
        fixture.Executor.Respond = request => request.Kind == OperationKind.ListRollback
            ? Result(request, ("eligible", "ROLLBACK_CANDIDATE", string.Empty), ("blocked", "ROLLBACK_BLOCKED", BlockedReason))
            : Result(request);
        fixture.Model.Filter = HistoryFilter.CanRollBack;
        await WaitUntil(() => fixture.Model.Visible.Count == 2);

        Row(fixture, "blocked").IsSelected = true;
        Assert.IsFalse(Row(fixture, "blocked").IsSelected);

        fixture.Model.Selected = Row(fixture, "blocked");
        Assert.IsTrue(fixture.Model.DetailText.Contains(BlockedReason, StringComparison.Ordinal), fixture.Model.DetailText);
        Assert.IsTrue(fixture.Model.DetailText.Contains(fixture.Localizer["History.Detail.Reason"], StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task PreviewSendsOnlyTheSelectedCandidatesHistoryIds()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);
        fixture.Executor.Respond = request => request.Kind == OperationKind.ListRollback
            ? Result(request, ("eligible", "ROLLBACK_CANDIDATE", string.Empty), ("blocked", "ROLLBACK_BLOCKED", BlockedReason))
            : Result(request, ("eligible", "ROLLBACK_CANDIDATE", string.Empty));
        fixture.Model.Filter = HistoryFilter.CanRollBack;
        await WaitUntil(() => fixture.Model.Visible.Count == 2);
        Row(fixture, "eligible").IsSelected = true;

        await fixture.Model.PreviewCommand.ExecuteAsync();

        var preview = fixture.Executor.Requests.Single(x => x.Kind == OperationKind.PreviewRollback);
        CollectionAssert.AreEqual(new[] { "eligible" }, preview.SelectedHistoryIds);
        Assert.AreEqual(0, preview.SelectedTaskIds.Count);
        Assert.IsTrue(fixture.Model.Results.Any(x => x.HistoryId == "eligible"));
    }

    [TestMethod]
    public async Task RollbackAsksFirstAndSendsTheSelectedHistoryIds()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);
        fixture.Executor.Respond = request => request.Kind == OperationKind.ListRollback
            ? Result(request, ("eligible", "ROLLBACK_CANDIDATE", string.Empty), ("blocked", "ROLLBACK_BLOCKED", BlockedReason))
            : Result(request, ("eligible", "REPAIR_MERGED", string.Empty));
        fixture.Model.Filter = HistoryFilter.CanRollBack;
        await WaitUntil(() => fixture.Model.Visible.Count == 2);
        Row(fixture, "eligible").IsSelected = true;
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.RollbackCommand.ExecuteAsync();

        var rollback = fixture.Executor.Requests.Single(x => x.Kind == OperationKind.Rollback);
        CollectionAssert.AreEqual(new[] { "eligible" }, rollback.SelectedHistoryIds);
        Assert.IsFalse(rollback.BroadRootAcknowledged);
    }

    [TestMethod]
    public async Task DecliningTheRollbackConfirmationRunsNothing()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);
        fixture.Executor.Respond = request => request.Kind == OperationKind.ListRollback
            ? Result(request, ("eligible", "ROLLBACK_CANDIDATE", string.Empty))
            : Result(request);
        fixture.Model.Filter = HistoryFilter.CanRollBack;
        await WaitUntil(() => fixture.Model.Visible.Count == 1);
        Row(fixture, "eligible").IsSelected = true;
        fixture.Dialogs.ConfirmResult = false;

        await fixture.Model.RollbackCommand.ExecuteAsync();

        Assert.AreEqual(0, fixture.Executor.Requests.Count(x => x.Kind == OperationKind.Rollback));
    }

    [TestMethod]
    public void ExportWritesTheHistoryCsvHeaderAndEveryRecord()
    {
        using var folder = new TempFolder();
        var fixture = new HistoryFixture(folder);
        var target = Path.Combine(folder.Path, "export.csv");

        fixture.Model.ExportCsv(target);

        var lines = File.ReadAllLines(target);
        Assert.IsTrue(lines[0].StartsWith("OperationId,Kind,Group,TaskId,", StringComparison.Ordinal));
        Assert.AreEqual(4, lines.Length, "One header line and one line for each of the three records.");
    }

    private static HistoryRow Row(HistoryFixture fixture, string historyId) =>
        fixture.Model.Visible.Single(x => x.HistoryId == historyId);

    private static OperationResult Result(OperationRequest request, params (string Id, string Status, string Detail)[] rows) => new()
    {
        OperationId = request.OperationId,
        Kind = request.Kind,
        Success = true,
        Tasks = rows.Select(row => new OperationTaskResult { TaskId = row.Id, Status = row.Status, Detail = row.Detail }).ToList()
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

// Saves three migration records in a temporary workspace: one eligible for rollback, one the check will block, and one
// that was never eligible. The view model reads them through the real HistoryService.
internal sealed class HistoryFixture
{
    public HistoryFixture(TempFolder folder)
    {
        var workspace = new PortableWorkspace(folder.Path);
        Directory.CreateDirectory(workspace.ConfigurationDirectory);
        var root = folder.Path.Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(workspace.ConfigurationPath, $$"""
            {
              "DestRoot": "{{root}}\\dest",
              "Tasks": [ { "TaskId": "alpha", "Group": "History", "Source": "{{root}}\\src\\alpha" } ]
            }
            """);

        var history = new HistoryService(workspace);
        var now = DateTimeOffset.UtcNow;
        history.Save(Record("eligible", "op-eligible", now.AddMinutes(-3), "OK", rollbackEligible: true, folder.Path));
        history.Save(Record("blocked", "op-blocked", now.AddMinutes(-2), "OK", rollbackEligible: true, folder.Path));
        history.Save(Record("other", "op-other", now.AddMinutes(-1), "FAIL_TRANSACTION", rollbackEligible: false, folder.Path));

        Localizer = new Localizer(new LocalizationService());
        Presenter = new StatusPresenter(Localizer);
        Dialogs = new FakeDialogService();
        Executor = new RecordingExecutor();
        Runner = new OperationRunner(Executor, Localizer);
        var configurations = new ConfigurationService();
        var resolver = new TaskResolver();
        Model = new HistoryViewModel(Localizer, Presenter, history, new OperationRequestFactory(workspace, configurations, resolver),
            Runner, Dialogs, importExisting: false);
    }

    public Localizer Localizer { get; }
    public StatusPresenter Presenter { get; }
    public FakeDialogService Dialogs { get; }
    public RecordingExecutor Executor { get; }
    public OperationRunner Runner { get; }
    public HistoryViewModel Model { get; }

    private static HistoryRecord Record(string historyId, string operationId, DateTimeOffset started, string status, bool rollbackEligible, string folder) => new()
    {
        HistoryId = historyId,
        OperationId = operationId,
        Kind = OperationKind.Migrate,
        TaskId = "alpha",
        Group = "History",
        Source = Path.Combine(folder, "src", "alpha"),
        Destination = Path.Combine(folder, "dest", "alpha"),
        StartedUtc = started,
        CompletedUtc = started.AddSeconds(5),
        Status = status,
        TransactionState = rollbackEligible ? "Committed" : "Failed",
        RollbackEligible = rollbackEligible,
        Detail = "fixture"
    };
}
