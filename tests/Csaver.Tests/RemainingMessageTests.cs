using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

// The messages translated for Task 11 keep the English text the engine wrote before. The expected strings below are that
// text, and the Chinese checks show that each part reaches the translated detail.
[TestClass]
public sealed class RemainingMessageTests
{
    [TestMethod]
    public void ProgressAndRowMessagesKeepTheirEnglishText()
    {
        AssertEnglish(EngineText.ExplainingProgress(), "Resolving configuration without inspecting files or changing paths.");
        AssertEnglish(EngineText.InspectingProgress(), "Inspecting task safety and size.");
        AssertEnglish(EngineText.RepairPlanProgress(), "Building a read-only repair plan.");
        AssertEnglish(EngineText.RecoveringProgress(), "Validating the pre-cutover journal without deleting data.");
        AssertEnglish(EngineText.StabilizingProgress(), "Waiting for the source to stop changing before copying.");
        AssertEnglish(EngineText.CopyingProgress(), "Copying without deleting destination-only data.");
        AssertEnglish(EngineText.JunctionCutoverProgress(), "Entering non-cancellable Junction cutover.");
        AssertEnglish(EngineText.RepairCutoverProgress(), "Entering non-cancellable repair cutover.");
        AssertEnglish(EngineText.RestoreStagingProgress(), "Copying the current destination to source-side staging.");
        AssertEnglish(EngineText.RollbackCutoverProgress(), "Entering non-cancellable rollback cutover.");
        AssertEnglish(EngineText.CopiedFiles(1234), "Copied " + 1234L.ToString("N0") + " files");
        AssertEnglish(EngineText.AlreadyLinkedNoChanges(), "Healthy Junction is already present; no changes required.");
        AssertEnglish(EngineText.NoWarnings(), "; warnings=none");
        AssertEnglish(EngineText.SourceDoesNotExist(), "Source does not exist.");
        AssertEnglish(EngineText.AlreadyLinkedSkipped(), "Healthy Junction is already present.");
        AssertEnglish(EngineText.RepairSourceAbsent(), "Source absent.");
        AssertEnglish(EngineText.RepairHealthyJunction(), "Healthy Junction.");
        AssertEnglish(EngineText.UnsafeNonJunctionReparsePoint(), "Unsafe non-Junction reparse point.");
        AssertEnglish(EngineText.RepairSourceUnavailable(), "Repair source is unavailable.");
        AssertEnglish(EngineText.RepairConflictAborted(), "Conflict encountered; no cutover performed.");
        AssertEnglish(EngineText.NotAttemptedBatchStopped(),
            "Not attempted: an earlier task in this run stopped the batch. Resolve that task, then run again.");
        AssertEnglish(EngineText.LinkValidatedRepair(), "LinkValidated");
        AssertEnglish(EngineText.BlockedByJournals("p (state=X)"),
            "Blocked by incomplete forward migration journal(s): p (state=X). Resolve or recover the journal before retrying; no new migration transaction was started.");
    }

    [TestMethod]
    public void ExplainRowJoinsToTheSameEnglishDetail()
    {
        var separator = EngineText.ClauseSeparator();
        var parts = new[]
        {
            EngineText.Field("Engine.Field.TaskId", "TaskId", "alpha"), separator,
            EngineText.Field("Engine.Field.Group", "Group", "DevCache"), separator,
            EngineText.Field("Engine.Field.Source", "Source", @"C:\src\alpha"), separator,
            EngineText.Field("Engine.Field.Destination", "Destination", @"D:\dest\alpha"), separator,
            EngineText.Field("Engine.Field.DestinationSource", "DestinationSource", "TaskDest"), separator,
            EngineText.ExplainState(disabled: false), separator,
            EngineText.Flag("Dynamic", false), separator,
            EngineText.Flag("BroadRootWarning", false), separator,
            EngineText.Flag("BroadRootAcknowledged", false), separator,
            EngineText.PathStateLabel(), EngineText.PathStateValue("Absent"),
        };

        Assert.AreEqual(
            @"TaskId=alpha; Group=DevCache; Source=C:\src\alpha; Destination=D:\dest\alpha; DestinationSource=TaskDest; State=Enabled; Dynamic=No; BroadRootWarning=No; BroadRootAcknowledged=No; PathState=Absent",
            EngineException.Join(parts));
    }

    [TestMethod]
    public void RepairPreviewJoinsToTheSameEnglishDetail()
    {
        var separator = EngineText.ClauseSeparator();
        var parts = new[]
        {
            EngineText.SourceStateLabel(), EngineText.PathStateValue("Absent"), separator,
            EngineText.Conflicts(2), separator,
            EngineText.PolicyLabel(), EngineText.PolicyValue(RepairPolicy.DestWins), separator,
            EngineText.Archive(@"D:\a"), separator,
            EngineText.Backup(@"D:\b"), separator,
            EngineText.AbortOnConflict(false), separator,
            EngineText.ConflictPaths("x|y"),
        };

        Assert.AreEqual(@"SourceState=Absent; conflicts=2; policy=DestWins; archive=D:\a; backup=D:\b; abortOnConflict=False; conflictPaths=x|y",
            EngineException.Join(parts));
        Assert.AreEqual("conflictPaths=none", EngineText.ConflictPathsNone().English);
    }

    [TestMethod]
    public void RecoveryAndRollbackMessagesKeepTheirEnglishText()
    {
        AssertEnglish(EngineText.RecoveryNoMatch(),
            "Exactly one matching incomplete ForwardMigration journal is required; none was found.");
        AssertEnglish(EngineText.RecoveryManyMatches(2),
            "Exactly one matching incomplete ForwardMigration journal is required; found 2. Recovery was refused without changing data.");
        AssertEnglish(EngineText.RecoveredDetail("J", "S", "D"),
            "Journal=J; Source=S; Destination=D; State=Recovered; LastError preserved; no source, destination, staging data, manifest, or journal was deleted. A fresh migration may now be prepared.");
        AssertEnglish(EngineText.RollbackJournalRequired(),
            "A committed, non-retryable migration journal with a snapshot is required.");
        AssertEnglish(EngineText.RollbackIdentityMismatch(), "History and journal identity does not match; rollback is blocked.");
        AssertEnglish(EngineText.RollbackManifestMissing(), "The committed migration manifest is missing.");
        AssertEnglish(EngineText.RollbackManifestRowMismatch(),
            "The migration manifest does not contain exactly one committed row for this operation, task, source, and destination.");
        AssertEnglish(EngineText.RollbackJunctionTargetChanged(),
            "Current Junction target does not match the authorized destination.");
        AssertEnglish(EngineText.RollbackBroadRootAcknowledgement(), "Broad root requires explicit acknowledgement before rollback.");
        AssertEnglish(EngineText.RollbackAuthorizedJunctionMismatch(), "Authorized Junction target mismatch.");
        AssertEnglish(EngineText.RollbackDestinationMissing(), "The migrated destination folder is missing. Nothing was changed.");
        AssertEnglish(EngineText.RollbackEligible(),
            "Rollback eligible. Run Rollback restores what the destination holds now to the source and keeps the former destination in quarantine. No changes made.");
        AssertEnglish(EngineText.RollbackGuardRunning("Weixin"),
            "A guarded application ('Weixin') is running. Close it, then run the rollback again. Nothing was changed.");
        AssertEnglish(EngineText.RollbackAlreadyCompleted(), "Rollback already completed; former destination retained in quarantine.");
        AssertEnglish(EngineText.RollbackSourceRestored(), "Source restored; former destination retained in quarantine.");
    }

    [TestMethod]
    public void WorkerAndLockMessagesKeepTheirEnglishText()
    {
        AssertEnglish(EngineText.OperationBusy(),
            "Csaver could not start because another operation is running for this installation, or the operation lock is unavailable. Nothing was changed. Wait for the other operation to finish, then try again.");
        AssertEnglish(EngineText.UacCancelled(), "UAC elevation was cancelled.");
        AssertEnglish(EngineText.WorkerNotStarted("boom"), "Elevated worker could not be started: boom");
        AssertEnglish(EngineText.WorkerMalformedFrame(), "Elevated worker returned malformed IPC JSON.");
        AssertEnglish(EngineText.WorkerEmptyFrame(), "Elevated worker returned an empty IPC message.");
        AssertEnglish(EngineText.WorkerPipeReadFailed("x"), "IPC pipe read failed: x");
        AssertEnglish(EngineText.WorkerPipeDisposed("x"), "IPC pipe was disposed while waiting for the terminal frame: x");
        AssertEnglish(EngineText.WorkerConnectTimedOut(), "Timed out waiting for the elevated worker to connect.");
        AssertEnglish(EngineText.WorkerClosedBeforeTerminal(), "The elevated worker closed the pipe before a terminal frame was read.");
        AssertEnglish(EngineText.WorkerPipeNotOwned(), "Could not connect to the pipe because it was not owned by the current user.");
        AssertEnglish(EngineText.WorkerPipeUnavailable(), "The worker IPC pipe is unavailable.");
        AssertEnglish(EngineText.WorkerDisconnected(), "Elevated worker disconnected before a terminal result; filesystem state is unknown.");
        AssertEnglish(EngineText.TerminalFrameNotDelivered(), "the terminal IPC frame was not delivered");
        AssertEnglish(EngineText.RestoredPrefix(), " (restored from durable worker result; ");
        AssertEnglish(EngineText.RestoredSuffix(), ".)");
        AssertEnglish(EngineText.WorkerReturnedError(), "Elevated worker returned an error.");
        AssertEnglish(EngineText.WorkerFailed("x"), "Elevated worker failed: x");
        AssertEnglish(EngineText.NoTerminalResult(), "No terminal worker result was delivered; filesystem state is unknown.");
        AssertEnglish(EngineText.WorkerRequestEmpty(), "Worker request JSON is empty.");
        AssertEnglish(EngineText.WorkerRequestMalformed(), "Worker request JSON is malformed.");
        AssertEnglish(EngineText.WorkerNonceMissing(), "Worker request nonce is missing.");
        AssertEnglish(EngineText.WorkerNonceMismatch(), "Worker nonce mismatch.");
        AssertEnglish(EngineText.WorkerArgumentMissing("--pipe"), "Missing worker argument: --pipe");
    }

    [TestMethod]
    public void QuarantineMessagesKeepTheirEnglishText()
    {
        AssertEnglish(EngineText.StoredPathMismatch(), "StoredPath does not match the indexed payload path.");
        AssertEnglish(EngineText.QuarantinePayloadMissing(), "Quarantine payload is missing.");
    }

    [TestMethod]
    public void ChineseExplainRowTranslatesEachField()
    {
        var parts = new[]
        {
            EngineText.Field("Engine.Field.TaskId", "TaskId", "alpha"), EngineText.ClauseSeparator(),
            EngineText.ExplainState(disabled: true), EngineText.ClauseSeparator(),
            EngineText.Flag("Dynamic", true), EngineText.ClauseSeparator(),
            EngineText.PathStateLabel(), EngineText.PathStateValue("HealthyJunction"),
        };

        Assert.AreEqual("任务标识=alpha；状态=已禁用；动态=是；路径状态=已迁移（联接）",
            ResultDetail.For(Chinese(), parts, EngineException.Join(parts)));
    }

    [TestMethod]
    public void ChineseRepairPreviewTranslatesEachField()
    {
        var parts = new[]
        {
            EngineText.SourceStateLabel(), EngineText.PathStateValue("Absent"), EngineText.ClauseSeparator(),
            EngineText.Conflicts(2), EngineText.ClauseSeparator(),
            EngineText.PolicyLabel(), EngineText.PolicyValue(RepairPolicy.DestWins), EngineText.ClauseSeparator(),
            EngineText.Archive(@"D:\a"), EngineText.ClauseSeparator(),
            EngineText.Backup(@"D:\b"), EngineText.ClauseSeparator(),
            EngineText.AbortOnConflict(false), EngineText.ClauseSeparator(),
            EngineText.ConflictPathsNone(),
        };

        Assert.AreEqual("源状态=不存在；冲突数=2；策略=目标优先；归档位置=D:\\a；备份位置=D:\\b；遇冲突中止=否；冲突路径=无",
            ResultDetail.For(Chinese(), parts, EngineException.Join(parts)));
    }

    [TestMethod]
    public void EveryProgressStageHasAChineseName()
    {
        var localizer = Chinese();

        Assert.AreEqual("解析配置", localizer.Text(EngineText.Stage("Explaining")));
        Assert.AreEqual("检查", localizer.Text(EngineText.Stage("Inspecting")));
        Assert.AreEqual("恢复", localizer.Text(EngineText.Stage("Recovering")));
        Assert.AreEqual("等待源目录稳定", localizer.Text(EngineText.Stage("Stabilizing")));
        Assert.AreEqual("复制", localizer.Text(EngineText.Stage("Copying")));
        Assert.AreEqual("切换", localizer.Text(EngineText.Stage("Cutover")));
        Assert.AreEqual("准备回滚", localizer.Text(EngineText.Stage("RestoreStaging")));
    }

    [TestMethod]
    public async Task TheRunnerShowsTheStageAndMessageInTheChosenLanguage()
    {
        var runner = new OperationRunner(new ProgressExecutor(), Chinese());

        var run = runner.RunAsync(new OperationRequest { Kind = OperationKind.Migrate });
        await WaitUntil(() => runner.Stage == "复制");

        Assert.AreEqual("复制", runner.Stage);
        Assert.AreEqual("已复制 " + 1234L.ToString("N0") + " 个文件", runner.Message);
        await run;
        Assert.IsTrue(runner.Log.Any(line => line.StartsWith("[复制] [alpha]", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task TheRunnerKeepsTheEnglishStageAndMessageInEnglish()
    {
        var english = new Localizer(new LocalizationService());
        english.SetCulture("en-US");
        var runner = new OperationRunner(new ProgressExecutor(), english);

        var run = runner.RunAsync(new OperationRequest { Kind = OperationKind.Migrate });
        await WaitUntil(() => runner.Stage == "Copying");

        Assert.AreEqual("Copying", runner.Stage);
        Assert.AreEqual("Copied " + 1234L.ToString("N0") + " files", runner.Message);
        await run;
        Assert.IsTrue(runner.Log.Any(line => line == "[Copying] [alpha] Copied " + 1234L.ToString("N0") + " files"));
    }

    private static Localizer Chinese()
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");
        return localizer;
    }

    private static void AssertEnglish(LocalizedText text, string expected) => Assert.AreEqual(expected, text.English, text.Key);

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
    }

    // Reports one copy progress item, then finishes after a short pause so the progress callback runs first.
    private sealed class ProgressExecutor : IOperationExecutor
    {
        public async Task<OperationResult> RunAsync(OperationRequest request, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
        {
            var message = EngineText.CopiedFiles(1234);
            progress.Report(new OperationProgress
            {
                OperationId = request.OperationId, TaskId = "alpha", Stage = "Copying", StageText = EngineText.Stage("Copying"),
                Message = message.English, MessageText = message,
            });
            await Task.Delay(300, cancellationToken);
            return new OperationResult { OperationId = request.OperationId, Kind = request.Kind, Success = true };
        }
    }
}
