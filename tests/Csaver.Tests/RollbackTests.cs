using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Csaver.Application;
using Csaver.Core;
using Csaver.Windows;

namespace Csaver.Tests;

[TestClass]
public sealed class RollbackTests
{
    [TestMethod]
    public async Task RestoresMigratedContentAndKeepsFormerDestinationInQuarantine()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "retained.txt"), "destination-only");
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        Assert.IsTrue(result.Success, result.Message);
        Assert.AreEqual("COMPLETED", result.Tasks.Single().Status, result.Tasks.Single().Detail);
        Assert.IsFalse(junctions.Inspect(source).IsJunction);
        Assert.AreEqual("v1", File.ReadAllText(Path.Combine(source, "app.db")));
        Assert.AreEqual("cache-v1", File.ReadAllText(Path.Combine(source, "cache", "entry.bin")));
        Assert.AreEqual("destination-only", File.ReadAllText(Path.Combine(source, "retained.txt")));
        Assert.IsFalse(Directory.Exists(destination));
        Assert.AreEqual("v1", File.ReadAllText(Path.Combine(QuarantinePayload(folder, migrated), "app.db")));
        Assert.AreEqual("COMPLETED", new JournalStore().Load(RollbackJournalPath(folder, migrated))!.State);
        Assert.IsFalse(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);
    }

    [TestMethod]
    public async Task KeepsChangesTheApplicationWroteAfterMigration()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        File.WriteAllText(Path.Combine(destination, "app.db"), "v2");
        File.WriteAllText(Path.Combine(destination, "new.log"), "written-after-migration");

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        Assert.IsTrue(result.Success, result.Message);
        Assert.AreEqual("COMPLETED", result.Tasks.Single().Status, result.Tasks.Single().Detail);
        Assert.AreEqual("v2", File.ReadAllText(Path.Combine(source, "app.db")));
        Assert.AreEqual("written-after-migration", File.ReadAllText(Path.Combine(source, "new.log")));
        Assert.AreEqual("v2", File.ReadAllText(Path.Combine(QuarantinePayload(folder, migrated), "app.db")));
    }

    [TestMethod]
    public async Task PreviewChangesNothing()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());

        var preview = await RunRollbackAsync(workspace, migrated, OperationKind.PreviewRollback, junctions, new WindowsTreeService());

        Assert.IsTrue(preview.Success, preview.Message);
        Assert.AreEqual("PLAN", preview.Tasks.Single().Status);
        Assert.IsTrue(junctions.Inspect(source).IsJunction);
        Assert.IsTrue(File.Exists(Path.Combine(destination, "app.db")));
        Assert.IsFalse(File.Exists(RollbackJournalPath(folder, migrated)));
        Assert.IsFalse(Directory.Exists(Path.Combine(folder.Path, ".csaver-quarantine")));
        Assert.IsTrue(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);
    }

    [TestMethod]
    public async Task RefusesWhileTheRecordedGuardApplicationRuns()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        // Record a guard that matches the process running this test, as if the application were open now.
        var journal = JsonNode.Parse(File.ReadAllText(migrated.JournalPath))!.AsObject();
        journal["guard"] = "^" + Regex.Escape(Process.GetCurrentProcess().ProcessName) + "$";
        File.WriteAllText(migrated.JournalPath, journal.ToJsonString());

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        var row = result.Tasks.Single();
        Assert.AreEqual("ROLLBACK_BLOCKED", row.Status);
        StringAssert.Contains(row.Detail, "is running");
        Assert.IsTrue(junctions.Inspect(source).IsJunction);
        Assert.IsTrue(File.Exists(Path.Combine(destination, "app.db")));
        Assert.IsFalse(File.Exists(RollbackJournalPath(folder, migrated)));
        Assert.IsTrue(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);
    }

    [TestMethod]
    public async Task RefusesWhenTheManifestDoesNotAuthorizeTheRollback()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        File.WriteAllText(migrated.ManifestPath, File.ReadAllText(migrated.ManifestPath).Replace("\"OK\"", "\"FAILED\"", StringComparison.Ordinal));

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        var row = result.Tasks.Single();
        Assert.AreEqual("ROLLBACK_BLOCKED", row.Status);
        StringAssert.Contains(row.Detail, "exactly one committed row");
        Assert.IsTrue(junctions.Inspect(source).IsJunction);
        Assert.IsTrue(File.Exists(Path.Combine(destination, "app.db")));
        Assert.IsFalse(File.Exists(RollbackJournalPath(folder, migrated)));
    }

    [TestMethod]
    public async Task RefusesWhenTheMigratedDestinationIsMissing()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        Directory.Delete(destination, true);

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        var row = result.Tasks.Single();
        Assert.AreEqual("FAILED_INCOMPLETE", row.Status);
        StringAssert.Contains(row.Detail, "is missing");
        Assert.IsTrue(junctions.Inspect(source).IsJunction);
        Assert.IsFalse(File.Exists(RollbackJournalPath(folder, migrated)));
    }

    [TestMethod]
    public async Task RetryAfterFailedRestoreCopyRestoresInsteadOfCompleting()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());

        var first = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new FailFirstRestoreCopyTreeService(destination));

        Assert.AreEqual("FAILED_INCOMPLETE", first.Tasks.Single().Status, first.Tasks.Single().Detail);
        Assert.IsTrue(junctions.Inspect(source).IsJunction);
        Assert.IsTrue(File.Exists(Path.Combine(destination, "app.db")));
        Assert.AreEqual("RollbackIncomplete", new JournalStore().Load(RollbackJournalPath(folder, migrated))!.State);
        Assert.IsTrue(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);

        var retry = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        Assert.AreEqual("COMPLETED", retry.Tasks.Single().Status, retry.Tasks.Single().Detail);
        Assert.AreEqual("v1", File.ReadAllText(Path.Combine(source, "app.db")));
        Assert.IsFalse(Directory.Exists(destination));
        Assert.AreEqual("v1", File.ReadAllText(Path.Combine(QuarantinePayload(folder, migrated), "app.db")));
        Assert.IsFalse(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);
    }

    [TestMethod]
    public async Task DestinationChangedDuringRestoreIsRefusedAndRetryRestoresIt()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        var lateFile = Path.Combine(destination, "late.txt");

        var first = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions,
            new ChangeDestinationAfterRestoreCopyTreeService(destination, lateFile, "written-during-restore"));

        var row = first.Tasks.Single();
        Assert.AreEqual("FAILED_INCOMPLETE", row.Status);
        StringAssert.Contains(row.Detail, "destination changed after it was copied");
        Assert.IsTrue(junctions.Inspect(source).IsJunction);
        Assert.IsTrue(File.Exists(lateFile));
        Assert.IsFalse(File.Exists(Path.Combine(source, "late.txt")));
        Assert.AreEqual("RollbackIncomplete", new JournalStore().Load(RollbackJournalPath(folder, migrated))!.State);

        var retry = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        Assert.AreEqual("COMPLETED", retry.Tasks.Single().Status, retry.Tasks.Single().Detail);
        Assert.AreEqual("written-during-restore", File.ReadAllText(Path.Combine(source, "late.txt")));
        Assert.AreEqual("written-during-restore", File.ReadAllText(Path.Combine(QuarantinePayload(folder, migrated), "late.txt")));
    }

    [TestMethod]
    public async Task CompletesWhenTheRestoredSourceWasNotRecordedAsReplaced()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        // Crash window: the restored copy reached the source, but the journal still says RestoreStaged.
        SimulateRestoredSourceWithoutJournalEntry(folder, junctions, migrated, source, destination);

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        Assert.AreEqual("COMPLETED", result.Tasks.Single().Status, result.Tasks.Single().Detail);
        Assert.AreEqual("v1", File.ReadAllText(Path.Combine(source, "app.db")));
        Assert.IsFalse(Directory.Exists(destination));
        Assert.AreEqual("v1", File.ReadAllText(Path.Combine(QuarantinePayload(folder, migrated), "app.db")));
        Assert.IsFalse(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);
    }

    [TestMethod]
    public async Task RefusesToContinueWhenTheRestoredSourceDoesNotMatchTheDestination()
    {
        using var folder = new TempFolder();
        var (workspace, source, destination) = PrepareFolders(folder);
        var junctions = new FakeJunctionService();
        var migrated = await MigrateAsync(workspace, junctions, new WindowsTreeService());
        SimulateRestoredSourceWithoutJournalEntry(folder, junctions, migrated, source, destination);
        File.WriteAllText(Path.Combine(source, "tampered.txt"), "not-migrated");

        var result = await RunRollbackAsync(workspace, migrated, OperationKind.Rollback, junctions, new WindowsTreeService());

        var row = result.Tasks.Single();
        Assert.AreEqual("FAILED_INCOMPLETE", row.Status);
        StringAssert.Contains(row.Detail, "does not match the destination");
        Assert.IsFalse(junctions.Inspect(source).IsJunction);
        Assert.IsTrue(File.Exists(Path.Combine(source, "tampered.txt")));
        Assert.IsTrue(File.Exists(Path.Combine(destination, "app.db")));
        Assert.AreEqual("RollbackIncomplete", new JournalStore().Load(RollbackJournalPath(folder, migrated))!.State);
        Assert.IsTrue(RecordOf(workspace, OperationKind.Migrate).RollbackEligible);
    }

    private static string Configuration(string source, string destination, string guard) =>
        "{\"DestRoot\":" + System.Text.Json.JsonSerializer.Serialize(Path.GetDirectoryName(destination)) +
        ",\"Tasks\":[{\"TaskId\":\"test\",\"Group\":\"Test\",\"Source\":" + System.Text.Json.JsonSerializer.Serialize(source) +
        ",\"Dest\":" + System.Text.Json.JsonSerializer.Serialize(destination) +
        ",\"Guard\":" + System.Text.Json.JsonSerializer.Serialize(guard) + "}]}";

    // Source holds v1 data and a nested directory. The destination is created by the migration itself.
    private static (PortableWorkspace Workspace, string Source, string Destination) PrepareFolders(TempFolder folder)
    {
        var source = Directory.CreateDirectory(Path.Combine(folder.Path, "source")).FullName;
        var destination = Path.Combine(folder.Path, "destination");
        File.WriteAllText(Path.Combine(source, "app.db"), "v1");
        Directory.CreateDirectory(Path.Combine(source, "cache"));
        File.WriteAllText(Path.Combine(source, "cache", "entry.bin"), "cache-v1");
        var workspace = new PortableWorkspace(folder.Path);
        workspace.Initialize(Configuration(source, destination, guard: string.Empty));
        return (workspace, source, destination);
    }

    private static async Task<HistoryRecord> MigrateAsync(PortableWorkspace workspace, FakeJunctionService junctions, ITreeService trees)
    {
        var engine = new NativeOperationEngine(junctions, trees, new ConfigurationService(), new TaskResolver(), new JournalStore());
        var result = await engine.ExecuteAsync(new OperationRequest
        {
            OperationId = Guid.NewGuid().ToString("N"), Kind = OperationKind.Migrate, BaseDirectory = workspace.BaseDirectory,
            ConfigurationPath = workspace.ConfigurationPath, ConfigurationSha256 = workspace.ComputeConfigurationSha256(),
            SelectedTaskIds = ["test"], Nonce = Guid.NewGuid().ToString("N")
        });
        Assert.IsTrue(result.Success, result.Message);
        return RecordOf(workspace, OperationKind.Migrate);
    }

    private static async Task<OperationResult> RunRollbackAsync(PortableWorkspace workspace, HistoryRecord record, OperationKind kind,
        FakeJunctionService junctions, ITreeService trees)
    {
        var engine = new NativeOperationEngine(junctions, trees, new ConfigurationService(), new TaskResolver(), new JournalStore());
        return await engine.ExecuteAsync(new OperationRequest
        {
            OperationId = Guid.NewGuid().ToString("N"), Kind = kind, BaseDirectory = workspace.BaseDirectory,
            ConfigurationPath = workspace.ConfigurationPath, ConfigurationSha256 = workspace.ComputeConfigurationSha256(),
            SelectedHistoryIds = [record.HistoryId], Nonce = Guid.NewGuid().ToString("N")
        });
    }

    private static HistoryRecord RecordOf(PortableWorkspace workspace, OperationKind kind) =>
        new HistoryService(workspace).Load(false).Single(x => x.Kind == kind);

    private static string RollbackJournalPath(TempFolder folder, HistoryRecord record) =>
        Path.Combine(folder.Path, ".csaver-journal", "rollback-" + record.OperationId + ".json");

    private static string QuarantinePayload(TempFolder folder, HistoryRecord record) =>
        Path.Combine(folder.Path, ".csaver-quarantine", record.OperationId, "payload");

    // Recreates the state after an earlier attempt removed the Junction and copied the restore into the source,
    // but before it wrote the journal state that follows the copy.
    private static void SimulateRestoredSourceWithoutJournalEntry(TempFolder folder, FakeJunctionService junctions,
        HistoryRecord migrated, string source, string destination)
    {
        junctions.Delete(source);
        new WindowsTreeService().CopyPreserving(destination, source);
        new JournalStore().Create(RollbackJournalPath(folder, migrated), new NativeJournal
        {
            OperationId = migrated.OperationId, Kind = "Rollback", TaskId = migrated.TaskId, Group = migrated.Group,
            CanonicalSource = source, CanonicalDest = destination, State = "RestoreStaged",
            ManifestPath = Path.Combine(folder.Path, "_rollback_manifest.csv")
        });
    }
}

// Test doubles that change one behavior of the real tree service and delegate everything else.
internal abstract class DelegatingTreeService : ITreeService
{
    protected WindowsTreeService Inner { get; } = new();

    public DirectoryStatistics GetStatistics(string root, CancellationToken cancellationToken = default) =>
        Inner.GetStatistics(root, cancellationToken);

    public DirectoryScanResult GetStatisticsSkippingReparsePoints(string root, IReadOnlyCollection<string> trustedReparsePoints, CancellationToken cancellationToken = default) =>
        Inner.GetStatisticsSkippingReparsePoints(root, trustedReparsePoints, cancellationToken);

    public DirectorySnapshot CaptureSnapshot(string root, CancellationToken cancellationToken = default) =>
        Inner.CaptureSnapshot(root, cancellationToken);

    public SnapshotComparison Compare(DirectorySnapshot expected, DirectorySnapshot actual, bool allowDestinationOnly, bool ignoreLastAccess = true) =>
        Inner.Compare(expected, actual, allowDestinationOnly, ignoreLastAccess);

    public abstract void CopyPreserving(string source, string destination, IProgress<OperationProgress>? progress = null,
        string operationId = "", string taskId = "", CancellationToken cancellationToken = default);

    // The restore copy is the only copy whose source is the migrated destination.
    protected static bool IsCopyFrom(string source, string destination) =>
        string.Equals(Path.GetFullPath(source).TrimEnd('\\'), Path.GetFullPath(destination).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}

// Fails the first restore copy, as a locked file or an ACL problem would.
internal sealed class FailFirstRestoreCopyTreeService(string destination) : DelegatingTreeService
{
    private bool failed;

    public override void CopyPreserving(string source, string destinationPath, IProgress<OperationProgress>? progress = null,
        string operationId = "", string taskId = "", CancellationToken cancellationToken = default)
    {
        if (!failed && IsCopyFrom(source, destination))
        {
            failed = true;
            throw new IOException("Injected restore copy failure.");
        }
        Inner.CopyPreserving(source, destinationPath, progress, operationId, taskId, cancellationToken);
    }
}

// Writes a file into the destination right after the first restore copy, as the application would.
internal sealed class ChangeDestinationAfterRestoreCopyTreeService(string destination, string file, string contents) : DelegatingTreeService
{
    private bool applied;

    public override void CopyPreserving(string source, string destinationPath, IProgress<OperationProgress>? progress = null,
        string operationId = "", string taskId = "", CancellationToken cancellationToken = default)
    {
        Inner.CopyPreserving(source, destinationPath, progress, operationId, taskId, cancellationToken);
        if (!applied && IsCopyFrom(source, destination))
        {
            applied = true;
            File.WriteAllText(file, contents);
        }
    }
}
