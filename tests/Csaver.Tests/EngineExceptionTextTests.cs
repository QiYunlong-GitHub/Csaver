using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class EngineExceptionTextTests
{
    private const string SafeMode = "If this keeps recurring, migrate in Windows Safe Mode, where third-party startup apps and background services are not loaded; the user guide gives detailed steps to enter and exit Safe Mode. This transaction has no snapshot evidence yet. Run Recover Incomplete Transaction, then Preview Migration and Run Migration again. Do not use Repair for a copy verification failure; Repair is for a broken Junction. The source was left intact and no Junction was created.";

    // The exception keeps its type and English message, and the text it carries is the same text.
    [TestMethod]
    public void EngineExceptionsKeepTheirTypeAndCarryTheirText()
    {
        var text = EngineText.SourceNotOrdinary();

        var exception = EngineException.Io(null, text);

        Assert.IsInstanceOfType(exception, typeof(IOException));
        Assert.AreEqual(text.English, exception.Message);
        CollectionAssert.AreEqual(new[] { text }, EngineException.PartsOf(exception)!.ToArray());
        Assert.IsNull(EngineException.PartsOf(new IOException("An operating system message.")), "A message the engine did not write carries no text.");
    }

    // The English messages that the engine builds from parts must read exactly as they always have.
    [TestMethod]
    public void EnglishInstabilityMessagesAreUnchanged()
    {
        var unguarded = Task("");
        var comparison = new SnapshotComparison { Success = false, MismatchCount = 1, MissingCount = 1, Details = ["a.txt: changed", "b.txt: missing"] };
        var notStable = EngineInstability.SourceInstability(InstabilityStage.NotStable, unguarded, comparison, sourceStillChanging: true, snapshotEvidence: false);
        Assert.AreEqual(
            "Source is not stable before copying: a.txt: changed; b.txt: missing | MismatchCount=1; MissingCount=1; changedEntries=changed, missing. "
            + "The source directory is still being modified; a second source snapshot changed again. "
            + "Close every application writing to the source directory, including tray and background helpers. " + SafeMode,
            EngineException.Join(notStable));

        var many = new SnapshotComparison
        {
            Success = false, MismatchCount = 2, MissingCount = 3,
            Details = ["x1: a", "x2: b", "x3: c", "x4: d", "x5: e", "x6: f"],
        };
        var evidence = EngineInstability.SourceInstability(InstabilityStage.MigrationSource, unguarded, many, sourceStillChanging: true, snapshotEvidence: true);
        Assert.AreEqual(
            "Source changed during migration: x1: a; x2: b; x3: c; x4: d; x5: e (+1 more differences) | MismatchCount=2; MissingCount=3; changedEntries=a, b, c, d, e. "
            + "The source directory is still being modified; a second source snapshot changed again. "
            + "This journal already contains snapshot evidence, so automatic recovery will be refused. Keep the source, destination, and journal intact and follow the user guide to resolve the transaction manually.",
            EngineException.Join(evidence));
    }

    [TestMethod]
    public void EnglishCopyTimeMessagesAreUnchanged()
    {
        Assert.AreEqual(
            "Guard process appeared during copying: Guard 'csaver-test-guard-9f2a' is running while Csaver is copying. "
            + "Copying stopped before the cutover; no files were recopied and no difference was ignored. "
            + "Close the application matching Guard 'csaver-test-guard-9f2a', including its tray and background helpers. " + SafeMode,
            EngineException.Join(EngineInstability.GuardAppearedDuringCopy("csaver-test-guard-9f2a")));

        Assert.AreEqual(
            "Source changed during copying: Source statistics changed during copying (files 3 -> 4, bytes 10 -> 12). "
            + "Copying stopped before the cutover; no files were recopied and no difference was ignored. "
            + "Close every application writing to the source directory, including tray and background helpers. " + SafeMode,
            EngineException.Join(EngineInstability.SourceChangedDuringCopy("", 3, 4, 10, 12)));
    }

    [TestMethod]
    public void EnglishEngineMessagesWithArgumentsAreUnchanged()
    {
        Assert.AreEqual("Source file 'C:\\src\\alpha' is locked or unreadable: denied. Close the application using this directory (for example Trae CN) before migrating.",
            EngineText.SourceLocked("C:\\src\\alpha", "denied").English);
        Assert.AreEqual("Cannot stage source 'C:\\a' to 'C:\\b': denied. Close applications using the source directory before retrying.",
            EngineText.StageFailed("C:\\a", "C:\\b", "denied").English);
        Assert.AreEqual("The Junction is valid and was kept, but the commit could not be recorded: boom. Inspect the journal at J.json before retrying.",
            EngineText.CommitNotRecorded("boom", "J.json").English);
        Assert.AreEqual("StructuralMetadata verified; destination-only entries=3; LinkValidated", EngineText.MigrationVerified(3).English);
        Assert.AreEqual("Journal=j; Source=s; Destination=d; ", EngineText.RecoveryContext("j", "s", "d").English);
        Assert.AreEqual("The former destination cannot be quarantined safely (destination present: True; quarantine present: False). Inspect 'D' and 'Q'.",
            EngineText.QuarantineAmbiguous("True", "False", "D", "Q").English);
        Assert.AreEqual("Cannot copy 'a' to 'b': c. A previous failed migration may have left read-only or restricted files in the destination; close applications using the destination and retry. Retry failed: d",
            EngineText.CopyFailed("a", "b", "c", "d").English);
    }

    // Each message's English catalog template must render the same text as the engine's English.
    [TestMethod]
    public void EnglishCatalogRendersTheEngineTextForEveryMessageWithArguments()
    {
        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var messages = new[]
        {
            EngineText.MigrationVerified(3), EngineText.MoreDifferences(2), EngineText.InstabilityStats(1, 2, "a, b"),
            EngineText.CauseGuardRunning("g"), EngineText.CauseStatisticsChanged(1, 2, 3, 4), EngineText.GuidanceGuardNamed("g"),
            EngineText.SourceLocked("p", "d"), EngineText.UnsafeReparseInSource("p"), EngineText.StageFailed("s", "t", "d"),
            EngineText.CommitNotRecorded("d", "j"), EngineText.ManifestWriteFailedMigration("d"), EngineText.ManifestWriteFailedRepair("d"),
            EngineText.StagedCopyNotRemoved("d", "p"), EngineText.CopyFailed("s", "d", "e", "r"), EngineText.DaclFailed("d", "e"),
            EngineText.DirectoryNotAccessible("Source", "d"), EngineText.DirectoryNotAccessible("Destination", "d"), EngineText.CStageExists("p"),
            EngineText.RecoveryContext("j", "s", "d"), EngineText.RecoveryStateInvalid("s"), EngineText.GuardExpressionInvalid("d"),
            EngineText.SourceAndStagingBoth("s", "t"), EngineText.RestoredSourceMissing("s", "d"), EngineText.QuarantineAmbiguous("True", "False", "d", "q"),
            EngineText.JunctionTargetMissing("d"), EngineText.PathOpenFailed("p"), EngineText.UnsafeReparseEncountered("r"),
        };
        foreach (var message in messages)
        {
            var template = english[message.Key];
            Assert.AreEqual(message.English, string.Format(CultureInfo.InvariantCulture, template, message.Args.ToArray()), message.Key);
        }
    }

    // Every key the engine writes must exist in both catalogs, so no message can show a raw key.
    [TestMethod]
    public void EveryEngineKeyHasAnEntryInBothCatalogs()
    {
        var root = FindRepositoryRoot();
        var source = string.Join("\n",
            File.ReadAllText(Path.Combine(root, "src", "Csaver.Core", "EngineText.cs")),
            File.ReadAllText(Path.Combine(root, "src", "Csaver.Core", "EngineInstability.cs")),
            File.ReadAllText(Path.Combine(root, "src", "Csaver.Windows", "NativeOperationEngine.cs")));
        var keys = Regex.Matches(source, "\"(Engine\\.[A-Za-z.]+)\"").Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
        Assert.IsTrue(keys.Count >= 60, "The scan found too few engine keys, so the pattern no longer matches the source.");

        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var chinese = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.Chinese);
        var missing = keys.Where(key => !english.ContainsKey(key) || !chinese.ContainsKey(key)).ToList();
        Assert.AreEqual(0, missing.Count, "Add these to both engine catalogs: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void ChineseTextTranslatesTheSamePartsInOrder()
    {
        var comparison = new SnapshotComparison { Success = false, MismatchCount = 1, MissingCount = 1, Details = ["a.txt: changed", "b.txt: missing"] };
        var parts = EngineInstability.SourceInstability(InstabilityStage.NotStable, Task(""), comparison, sourceStillChanging: true, snapshotEvidence: false);
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");

        var chinese = ResultDetail.For(localizer, parts, EngineException.Join(parts));

        StringAssert.StartsWith(chinese,
            "复制前源目录尚不稳定：a.txt: changed; b.txt: missing｜不匹配数量=1；缺失数量=1；变化的条目：changed, missing。源目录仍在被修改；第二次源快照又发生了变化。请关闭所有写入源目录的应用，包括托盘和后台辅助程序。");
        StringAssert.Contains(chinese, "如果问题反复出现，请在 Windows 安全模式下迁移。");
    }

    // The parts a task result carries go over the worker pipe as JSON, so they must survive a round trip.
    [TestMethod]
    public void TaskResultPartsSurviveTheWorkerJsonRoundTrip()
    {
        var parts = new[] { EngineText.MigrationVerified(2), EngineText.ClauseSeparator(), EngineText.ManifestWriteFailedMigration("denied") };
        var row = new OperationTaskResult { TaskId = "alpha", Status = "FAIL_MANIFEST", Detail = EngineException.Join(parts), DetailParts = parts };

        var json = JsonSerializer.Serialize(row, JsonDefaults.Options);
        var back = JsonSerializer.Deserialize<OperationTaskResult>(json, JsonDefaults.Options)!;

        var restored = back.DetailParts!.ToArray();
        Assert.AreEqual(parts.Length, restored.Length);
        for (var i = 0; i < parts.Length; i++)
        {
            // Records compare their argument lists by reference, so compare the fields one by one.
            Assert.AreEqual(parts[i].Key, restored[i].Key);
            Assert.AreEqual(parts[i].English, restored[i].English);
            CollectionAssert.AreEqual(parts[i].Args.ToArray(), restored[i].Args.ToArray());
        }
        Assert.AreEqual(row.Detail, back.Detail);
    }

    private static ResolvedMigrationTask Task(string guard) => new()
    {
        TaskId = "alpha", Group = "DevCache", Source = @"C:\src\alpha", Destination = @"D:\dest\alpha", DestinationSource = "Test",
        DestinationRoot = @"D:\dest", Guard = guard,
    };

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Csaver.Gui.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found.");
    }
}
