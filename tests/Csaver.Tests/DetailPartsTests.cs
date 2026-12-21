using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

// Detail text the engine builds from validation issues is kept as parts. The English Detail does not change, and the parts
// let the current language show the same issues. Records written before parts existed show their English text.
[TestClass]
public sealed class DetailPartsTests
{
    private const string GuardMessage = "A related application is running. Close it and retry.";
    private const string GuardChinese = "相关应用正在运行。请关闭后重试。";

    [TestMethod]
    public void PartsKeepTheEnglishDetailAndTheArgumentsOfEachIssue()
    {
        var issues = Issues();
        var parts = ValidationDetails.Parts(issues);

        Assert.AreEqual(GuardMessage + "; Destination scan failed: denied", ValidationDetails.English(issues));
        Assert.AreEqual(ValidationDetails.English(issues), string.Join(ValidationDetails.Separator, parts.Select(x => x.English)));
        CollectionAssert.AreEqual(new[] { "Issue.GuardProcessRunning", "Issue.DestinationScanFailed" }, parts.Select(x => x.Key).ToArray());
        CollectionAssert.AreEqual(new[] { "Destination", "failed", "denied" }, parts[1].Args.ToArray());
    }

    [TestMethod]
    public void ChineseTextTranslatesEachIssueAndEnglishKeepsTheDetail()
    {
        var issues = Issues();
        var detail = ValidationDetails.English(issues);
        var parts = ValidationDetails.Parts(issues);

        Assert.AreEqual(detail, ResultDetail.For(LocalizerFor("en-US"), parts, detail));
        Assert.AreEqual(GuardChinese + "；目标目录扫描失败：denied", ResultDetail.For(LocalizerFor("zh-CN"), parts, detail));
    }

    [TestMethod]
    public void PartsThatNoLongerMatchTheDetailAreNotShownInOtherLanguages()
    {
        // A rollback reason replaces Detail after the record's parts were copied, so the parts describe other text.
        var parts = ValidationDetails.Parts(new[] { new ValidationIssue("GuardProcessRunning", GuardMessage, TaskId: "alpha") });
        const string reason = "Current Junction target does not match the authorized destination.";

        Assert.AreEqual(reason, ResultDetail.For(LocalizerFor("zh-CN"), parts, reason));
    }

    [TestMethod]
    public void HistoryRecordsKeepTheirPartsAcrossASaveAndALoad()
    {
        using var folder = new TempFolder();
        var service = HistoryFor(folder);
        var issues = Issues();
        service.Save(Record("migrate", ValidationDetails.English(issues), ValidationDetails.Parts(issues)));

        var loaded = service.Load(false).Single();

        Assert.AreEqual(ValidationDetails.English(issues), loaded.Detail);
        Assert.IsNotNull(loaded.DetailParts);
        CollectionAssert.AreEqual(new[] { "Issue.GuardProcessRunning", "Issue.DestinationScanFailed" }, loaded.DetailParts.Select(x => x.Key).ToArray());
        Assert.AreEqual(GuardChinese + "；目标目录扫描失败：denied", ResultDetail.For(LocalizerFor("zh-CN"), loaded.DetailParts, loaded.Detail));
    }

    [TestMethod]
    public void RecordsWrittenBeforePartsExistShowTheirEnglishDetail()
    {
        using var folder = new TempFolder();
        var workspace = Workspace(folder);
        File.WriteAllText(Path.Combine(workspace.HistoryDirectory, "old-record.json"), """
            {
              "historyId": "old-record",
              "operationId": "op-old",
              "kind": "migrate",
              "taskId": "alpha",
              "source": "C:/src/alpha",
              "destination": "D:/dest/alpha",
              "status": "PREFLIGHT_FAILED",
              "detail": "Source is not a directory.",
              "startedUtc": "2026-11-01T10:00:00+00:00",
              "completedUtc": "2026-11-01T10:00:01+00:00"
            }
            """);

        var record = new HistoryService(workspace).Load(false).Single();

        Assert.IsNull(record.DetailParts);
        Assert.AreEqual("Source is not a directory.", ResultDetail.For(LocalizerFor("zh-CN"), record.DetailParts, record.Detail));
    }

    [TestMethod]
    public void MarkingARollbackConsumedKeepsThePartsAndAddsTheConsumedText()
    {
        using var folder = new TempFolder();
        var service = HistoryFor(folder);
        var issues = Issues();
        service.Save(Record("consumed", ValidationDetails.English(issues), ValidationDetails.Parts(issues)));

        service.MarkRollbackConsumed(service.Load(false).Single());

        var consumed = service.Load(false).Single();
        Assert.AreEqual(ValidationDetails.English(issues) + "; rollback consumed", consumed.Detail);
        Assert.AreEqual(GuardChinese + "；目标目录扫描失败：denied；已用于回滚", ResultDetail.For(LocalizerFor("zh-CN"), consumed.DetailParts, consumed.Detail));
    }

    [TestMethod]
    public async Task AGuardReasonShowsOnTheMigrateRowInTheCurrentLanguage()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder);
        var issues = new[] { new ValidationIssue("GuardProcessRunning", GuardMessage, TaskId: "alpha") };
        fixture.Executor.Respond = request => new OperationResult
        {
            OperationId = request.OperationId,
            Kind = request.Kind,
            Success = false,
            Tasks = [new OperationTaskResult
            {
                TaskId = "alpha", Status = "PREFLIGHT_FAILED", Detail = ValidationDetails.English(issues), DetailParts = ValidationDetails.Parts(issues)
            }]
        };
        fixture.Dialogs.ConfirmResult = true;

        await fixture.Model.MigrateCommand.ExecuteAsync();

        Assert.AreEqual(GuardMessage, MigrateRow(fixture, "alpha").LastDetail);
        Assert.IsFalse(MigrateRow(fixture, "beta").HasDetail, "A row without parts shows no reason.");
        fixture.Localizer.SetCulture("zh-CN");
        Assert.AreEqual(GuardChinese, MigrateRow(fixture, "alpha").LastDetail);
    }

    private static ValidationIssue[] Issues() =>
    [
        new("GuardProcessRunning", GuardMessage, TaskId: "alpha"),
        new("DestinationScanFailed", "Destination scan failed: denied", TaskId: "alpha", Args: ["Destination", "failed", "denied"]),
    ];

    private static PortableWorkspace Workspace(TempFolder folder)
    {
        var workspace = new PortableWorkspace(folder.Path);
        workspace.Initialize("{\"Tasks\":[]}");
        return workspace;
    }

    private static HistoryService HistoryFor(TempFolder folder) => new(Workspace(folder));

    private static HistoryRecord Record(string id, string detail, IReadOnlyList<LocalizedText> parts) => new()
    {
        HistoryId = id, OperationId = "op-" + id, Kind = OperationKind.Migrate, TaskId = "alpha", Group = "DevCache",
        Source = @"C:\src\alpha", Destination = @"D:\dest\alpha", CanonicalSource = @"C:\src\alpha", CanonicalDestination = @"D:\dest\alpha",
        StartedUtc = DateTimeOffset.UtcNow, CompletedUtc = DateTimeOffset.UtcNow, Status = "PREFLIGHT_FAILED",
        TransactionState = "PreflightFailed", Detail = detail, DetailParts = parts
    };

    private static Localizer LocalizerFor(string culture)
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture(culture);
        return localizer;
    }

    private static MigrationTaskRow MigrateRow(MigrateFixture fixture, string taskId) =>
        fixture.Model.Groups.SelectMany(x => x.Tasks).Single(x => x.TaskId == taskId);
}
