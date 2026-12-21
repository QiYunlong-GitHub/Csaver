using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Csaver.Application;
using Csaver.Core;

namespace Csaver.Windows;

public sealed class NativeOperationEngine : IOperationEngine
{
    private readonly IJunctionService junctions;
    private readonly ITreeService trees;
    private readonly ConfigurationService configurations;
    private readonly TaskResolver resolver;
    private readonly JournalStore journals;

    // A 350+ MiB application profile can take minutes to copy. Refuse to start while the
    // source is still changing, and re-check periodically during the copy. Both are
    // early-abort guards only: the final snapshot comparison stays the authoritative check.
    private const int StabilityMaxSamples = 3;
    private static readonly TimeSpan StabilityPollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CopyStabilityCheckInterval = TimeSpan.FromSeconds(5);

    public NativeOperationEngine(IJunctionService junctions, ITreeService trees, ConfigurationService configurations, TaskResolver resolver, JournalStore journals)
    {
        this.junctions = junctions;
        this.trees = trees;
        this.configurations = configurations;
        this.resolver = resolver;
        this.journals = journals;
    }

    public Task<OperationResult> ExecuteAsync(OperationRequest request, IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default) =>
        Task.Run(() => Execute(request, progress, cancellationToken), cancellationToken);

    private OperationResult Execute(OperationRequest request, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var result = new OperationResult { OperationId = request.OperationId, Kind = request.Kind, StartedUtc = started };
        try
        {
            ValidateRequest(request);
            if (request.Kind == OperationKind.Health)
            {
                result.Success = true;
                result.SetMessage(EngineText.Healthy());
                return Complete(result);
            }

            var workspace = new PortableWorkspace(request.BaseDirectory);
            var history = new HistoryService(workspace);
            if (request.Kind is OperationKind.ListRollback or OperationKind.PreviewRollback or OperationKind.Rollback)
                ExecuteRollbackCommand(request, result, history, progress, cancellationToken);
            else if (request.Kind == OperationKind.ViewQuarantine)
            {
                result.Success = true;
                result.SetMessage(EngineText.QuarantineCount(new QuarantineService(trees).Load().Count));
            }
            else
            {
                var loaded = configurations.LoadFile(request.ConfigurationPath);
                if (!loaded.IsValid || loaded.Configuration is null) throw new InvalidDataException(string.Join(Environment.NewLine, loaded.Issues.Select(x => x.Message)));
                var selected = resolver.Resolve(loaded.Configuration).Where(x => request.SelectedTaskIds.Contains(x.TaskId, StringComparer.OrdinalIgnoreCase)).ToList();
                if (!string.IsNullOrWhiteSpace(request.ResolvedTaskSetHash))
                {
                    if (request.FrozenTasks.Count == 0 || !TaskResolver.FrozenEquals(selected, request.FrozenTasks) || !request.ResolvedTaskSetHash.Equals(TaskResolver.ComputeResolvedTaskSetHash(request.FrozenTasks), StringComparison.OrdinalIgnoreCase))
                        throw EngineException.Invalid(EngineText.TaskSetChanged());
                }
                if (selected.Count == 0) throw EngineException.Invalid(EngineText.NoTasksResolved());
                if (request.Kind == OperationKind.ExplainConfiguration)
                    ExecuteExplainConfiguration(request, selected, result, progress, cancellationToken);
                else if (request.Kind == OperationKind.PreviewRepair)
                    ExecuteRepairPreview(request, selected, result, progress, cancellationToken);
                else if (request.Kind == OperationKind.PreviewMigration)
                    ExecutePreview(request, selected, result, progress, cancellationToken);
                else if (request.Kind == OperationKind.RecoverIncompleteMigration)
                    ExecuteRecovery(request, selected, result, progress, cancellationToken);
                else if (request.Kind == OperationKind.Migrate)
                    ExecuteMigration(request, selected, result, history, progress, cancellationToken);
                else if (request.Kind == OperationKind.Repair)
                    ExecuteRepair(request, selected, result, history, progress, cancellationToken);
                else throw EngineException.Invalid(EngineText.UnsupportedOperation());
            }
        }
        catch (OperationCanceledException)
        {
            result.Cancelled = true;
            result.Success = false;
            result.SetMessage(EngineText.Cancelled());
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.SetMessage(EngineException.MessageOf(ex));
        }
        return Complete(result);
    }

    private void ValidateRequest(OperationRequest request)
    {
        if (request.SchemaVersion != 1) throw EngineException.BadData(null, EngineText.UnsupportedSchema());
        if (string.IsNullOrWhiteSpace(request.OperationId) || string.IsNullOrWhiteSpace(request.Nonce)) throw EngineException.BadData(null, EngineText.RequestIdentity());
        var baseDirectory = Path.GetFullPath(request.BaseDirectory).TrimEnd('\\');
        var expectedConfiguration = Path.Combine(baseDirectory, "config", "migration-tasks.json");
        if (!Path.GetFullPath(request.ConfigurationPath).Equals(expectedConfiguration, StringComparison.OrdinalIgnoreCase))
            throw EngineException.Denied(EngineText.ConfigPathOutside());
        if (!File.Exists(expectedConfiguration)) throw EngineException.Attach(new FileNotFoundException(EngineText.ConfigMissing().English, expectedConfiguration), EngineText.ConfigMissing());
        using var stream = File.OpenRead(expectedConfiguration);
        var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        if (!hash.Equals(request.ConfigurationSha256, StringComparison.OrdinalIgnoreCase)) throw EngineException.BadData(null, EngineText.ConfigChanged());
        if (!Enum.IsDefined(request.Kind)) throw EngineException.BadData(null, EngineText.NotAllowlisted());
    }

    private void ExecuteExplainConfiguration(OperationRequest request, List<ResolvedMigrationTask> tasks, OperationResult result, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        foreach (var task in tasks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pathState = CurrentPathState(task);
            progress?.Report(Progress(request, task, "Explaining", EngineText.ExplainingProgress()));
            var explainParts = ExplainParts(request, task, pathState);
            result.Tasks.Add(new OperationTaskResult
            {
                TaskId = task.TaskId,
                Group = task.Group,
                Source = task.Source,
                Destination = task.Destination,
                DestinationSource = task.DestinationSource,
                Disabled = task.Disabled,
                IsDynamic = task.IsDynamic,
                IsBroadRoot = task.IsBroadRoot,
                BroadRootAcknowledged = task.IsBroadRoot && request.BroadRootAcknowledged,
                PathState = pathState,
                Status = task.Disabled ? "DISABLED" : "CONFIGURED",
                TransactionState = "ReadOnly",
                Detail = EngineException.Join(explainParts), DetailParts = explainParts
            });
        }
        result.Success = true;
        result.SetMessage(EngineText.ExplainSummary(result.Tasks.Count));
    }

    private string CurrentPathState(ResolvedMigrationTask task)
    {
        var info = junctions.Inspect(task.Source);
        if (!info.Exists) return "Absent";
        if (!info.IsDirectory) return "File";
        if (!info.IsReparsePoint) return "Directory";
        if (!info.IsJunction) return "UnsafeReparse";
        return PathsEqual(info.Target, task.Destination) ? "HealthyJunction" : "WrongJunction";
    }

    private void ExecutePreview(OperationRequest request, List<ResolvedMigrationTask> tasks, OperationResult result, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var inspector = new TaskInspectionService(junctions, trees);
        foreach (var task in tasks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var incomplete = FindIncompleteForwardJournals(request, task);
            if (incomplete.Count > 0)
            {
                result.Tasks.Add(RecoveryBlockedTask(task, incomplete));
                continue;
            }
            progress?.Report(Progress(request, task, "Inspecting", EngineText.InspectingProgress()));
            var inspection = inspector.Inspect(task, mutating: false, request.BroadRootAcknowledged, cancellationToken);
            var alreadyLinked = inspection.CanMutate && inspection.PathState == "HealthyJunction";
            var previewParts = alreadyLinked ? new[] { EngineText.AlreadyLinkedNoChanges() } : new[] { EngineText.PathStateValue(inspection.PathState), EngineText.NoWarnings() };
            result.Tasks.Add(new OperationTaskResult
            {
                TaskId = task.TaskId, Group = task.Group, Source = task.Source, Destination = task.Destination,
                Status = !inspection.CanMutate ? "PREFLIGHT_FAILED" : alreadyLinked ? "SKIP_ALREADY_LINK" : "PLAN",
                TransactionState = alreadyLinked ? "AlreadyLinked" : "Preview",
                Detail = alreadyLinked || inspection.Issues.Count == 0 ? EngineException.Join(previewParts) : ValidationDetails.English(inspection.Issues),
                DetailParts = alreadyLinked || inspection.Issues.Count == 0 ? previewParts : ValidationDetails.Parts(inspection.Issues),
                Retryable = inspection.Issues.Any(x => x.Retryable), FileCount = inspection.FileCount, SizeBytes = inspection.SizeBytes,
                DestinationSource = task.DestinationSource, IsBroadRoot = task.IsBroadRoot, BroadRootAcknowledged = task.IsBroadRoot && request.BroadRootAcknowledged, VerificationTier = "StructuralMetadata"
            });
        }
        result.Success = result.Tasks.All(x => x.Status is "PLAN" or "SKIP_ALREADY_LINK");
        var blocked = result.Tasks.Count(x => x.Status == "PREFLIGHT_FAILED");
        var linked = result.Tasks.Count(x => x.Status == "SKIP_ALREADY_LINK");
        result.SetMessage(EngineText.PreviewSummary(result.Tasks.Count, blocked, linked));
    }

    private void ExecuteRepairPreview(OperationRequest request, List<ResolvedMigrationTask> tasks, OperationResult result, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        foreach (var task in tasks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(Progress(request, task, "Inspecting", EngineText.RepairPlanProgress()));
            var row = NewTaskResult(task);
            row.BroadRootAcknowledged = task.IsBroadRoot && request.BroadRootAcknowledged;
            var sourceInfo = junctions.Inspect(task.Source);
            var mergeSource = sourceInfo.IsJunction ? sourceInfo.Target : task.Source;
            var conflicts = new List<string>();
            if (!string.IsNullOrWhiteSpace(mergeSource) && Directory.Exists(mergeSource) && Directory.Exists(task.Destination))
            {
                foreach (var file in Directory.EnumerateFiles(mergeSource, "*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var target = Path.Combine(task.Destination, Path.GetRelativePath(mergeSource, file));
                    if (File.Exists(target) && !FilesEquivalent(file, target)) conflicts.Add(Path.GetRelativePath(mergeSource, file));
                }
            }
            row.Status = sourceInfo.IsJunction && PathsEqual(sourceInfo.Target, task.Destination) ? "REPAIR_PLAN_HEALTHY" : "REPAIR_PLAN";
            row.TransactionState = "Preview"; row.ConflictCount = conflicts.Count; row.VerificationTier = "StructuralMetadata";
            var archive = Path.Combine(FindDestinationRoot(task.Destination), "_repair_conflicts", "<operation>", Path.GetFileName(task.Source));
            var backup = Path.Combine(FindDestinationRoot(task.Destination), "_repair_backup", "<operation>", Path.GetFileName(task.Source));
            SetDetail(row, [EngineText.SourceStateLabel(), EngineText.PathStateValue(CurrentPathState(task)), EngineText.ClauseSeparator(), EngineText.Conflicts(conflicts.Count), EngineText.ClauseSeparator(), EngineText.PolicyLabel(), EngineText.PolicyValue(request.RepairPolicy), EngineText.ClauseSeparator(), EngineText.Archive(archive), EngineText.ClauseSeparator(), EngineText.Backup(backup), EngineText.ClauseSeparator(), EngineText.AbortOnConflict(request.AbortOnConflict), EngineText.ClauseSeparator(), conflicts.Count == 0 ? EngineText.ConflictPathsNone() : EngineText.ConflictPaths(string.Join("|", conflicts.Take(20)))]);
            // Only the folders the policy uses. Source copies that lose go to the archive. Destination files that a winning source replaces go to the backup.
            row.ArchivePath = conflicts.Count > 0 && request.RepairPolicy != RepairPolicy.SourceWins ? archive : string.Empty;
            row.BackupPath = conflicts.Count > 0 && (request.RepairPolicy is RepairPolicy.SourceWins or RepairPolicy.Newer) ? backup : string.Empty;
            result.Tasks.Add(row);
        }
        result.Success = true;
        result.SetMessage(EngineText.RepairPreviewSummary(result.Tasks.Count));
    }

    private void ExecuteRecovery(OperationRequest request, List<ResolvedMigrationTask> tasks, OperationResult result, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        foreach (var task in tasks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(Progress(request, task, "Recovering", EngineText.RecoveringProgress()));
            var row = NewTaskResult(task);
            var matches = FindIncompleteForwardJournals(request, task);
            if (matches.Count != 1)
            {
                row.Status = "RECOVERY_REFUSED";
                row.TransactionState = matches.Count == 0 ? "RecoveryRequired" : "Ambiguous";
                row.Retryable = true;
                SetDetail(row, [matches.Count == 0 ? EngineText.RecoveryNoMatch() : EngineText.RecoveryManyMatches(matches.Count)]);
                result.Tasks.Add(row);
                continue;
            }

            var match = matches[0];
            row.JournalPath = match.Path;
            var journal = match.Journal;
            try
            {
                if (!string.Equals(journal.State, "RecoveryRequired", StringComparison.OrdinalIgnoreCase))
                    throw EngineException.Invalid(EngineText.RecoveryStateInvalid(journal.State));
                if (!string.Equals(journal.Kind, "ForwardMigration", StringComparison.OrdinalIgnoreCase))
                    throw EngineException.Invalid(EngineText.RecoveryKindInvalid());
                if (!PathsEqual(journal.CanonicalSource, task.Source) || !PathsEqual(journal.CanonicalDest, task.Destination))
                    throw EngineException.Invalid(EngineText.JournalMismatch());
                if (journal.SourceSnapshot is not null || journal.DestinationSnapshot is not null)
                    throw EngineException.Invalid(EngineText.JournalEvidence());
                if (PathsEqual(task.Source, task.Destination))
                    throw EngineException.Invalid(EngineText.SourceEqualsDestination());

                var sourceInfo = junctions.Inspect(task.Source);
                if (!sourceInfo.Exists || !sourceInfo.IsDirectory || sourceInfo.IsReparsePoint)
                    throw EngineException.Io(null, EngineText.SourceNotOrdinary());
                EnsureDirectoryAccessible(task.Source, "Source");

                var destinationInfo = junctions.Inspect(task.Destination);
                if (destinationInfo.Exists)
                {
                    if (!destinationInfo.IsDirectory || destinationInfo.IsReparsePoint)
                        throw EngineException.Io(null, EngineText.DestinationNotOrdinary());
                    EnsureDirectoryAccessible(task.Destination, "Destination");
                }
                else if (File.Exists(task.Destination))
                {
                    throw EngineException.Io(null, EngineText.DestinationIsFile());
                }

                if (!string.IsNullOrWhiteSpace(journal.CStage) && (Directory.Exists(journal.CStage) || File.Exists(journal.CStage)))
                    throw EngineException.Io(null, EngineText.CStageExists(journal.CStage));

                const string metadata = "Pre-cutover recovery validated; source and destination retained; no data deleted.";
                journals.RecoverPreCutover(match.Path, journal.OperationId, metadata);
                row.Status = "RECOVERED";
                row.TransactionState = "Recovered";
                row.Retryable = false;
                SetDetail(row, [EngineText.RecoveredDetail(match.Path, task.Source, task.Destination)]);
            }
            catch (Exception ex)
            {
                row.Status = "RECOVERY_REFUSED";
                row.TransactionState = "RecoveryRequired";
                row.Retryable = true;
                var cause = EngineException.PartsOf(ex) ?? new[] { LocalizedText.Plain(ex.Message) };
                SetDetail(row, new[] { EngineText.RecoveryContext(match.Path, task.Source, task.Destination) }.Concat(cause).Append(EngineText.NoDataDeleted()).ToList());
            }
            result.Tasks.Add(row);
        }

        result.Success = result.Tasks.Count > 0 && result.Tasks.All(x => x.Status == "RECOVERED");
        result.SetMessage(result.Success
            ? EngineText.RecoverySummary(result.Tasks.Count)
            : EngineText.RecoveryRefused(result.Tasks.Count(x => x.Status == "RECOVERY_REFUSED")));
    }

    private static void EnsureDirectoryAccessible(string path, string label)
    {
        try
        {
            _ = Directory.GetFileSystemEntries(path);
        }
        catch (Exception ex)
        {
            throw EngineException.Io(ex, EngineText.DirectoryNotAccessible(label, ex.Message));
        }
    }



    // Runs while the journal is in Copying, before any file is copied and before any
    // snapshot is attached. Consecutive identical source snapshots are required.
    private void WaitForStableSource(OperationRequest request, ResolvedMigrationTask task, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var baseline = trees.CaptureSnapshot(task.Source, cancellationToken);
        SnapshotComparison? lastComparison = null;
        for (var sample = 1; sample <= StabilityMaxSamples; sample++)
        {
            cancellationToken.WaitHandle.WaitOne(StabilityPollInterval);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(Progress(request, task, "Stabilizing", EngineText.StabilitySample(sample, StabilityMaxSamples)));
            var current = trees.CaptureSnapshot(task.Source, cancellationToken);
            lastComparison = trees.Compare(baseline, current, allowDestinationOnly: false);
            if (lastComparison.Success) return;
            baseline = current;
        }
        throw EngineException.Io(null, EngineInstability.SourceInstability(InstabilityStage.NotStable, task, lastComparison!, sourceStillChanging: true, snapshotEvidence: false).ToArray());
    }

    private IReadOnlyList<LocalizedText>? DetectCopyTimeInstability(ResolvedMigrationTask task, DirectoryScanResult baseline, CancellationToken cancellationToken)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(task.Guard) && TaskInspectionService.IsBusy(task.Guard))
                return EngineInstability.GuardAppearedDuringCopy(task.Guard);
        }
        catch (ArgumentException) { /* GuardRegexInvalid is already reported by configuration validation. */ }
        try
        {
            var current = trees.GetStatisticsSkippingReparsePoints(task.Source, task.TrustedReparsePoints, cancellationToken);
            if (current.FileCount != baseline.FileCount || current.Bytes != baseline.Bytes)
                return EngineInstability.SourceChangedDuringCopy(task.Guard, baseline.FileCount, current.FileCount, baseline.Bytes, current.Bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A transient scan failure is not evidence of an unstable source; the final
            // snapshot comparison remains the authoritative fail-closed check.
        }
        return null;
    }

    // CopyPreserving reports progress every 100 files. Wrapping that callback gives a
    // cheap periodic hook without changing the ITreeService signature or its three
    // implementations. Throwing IOException here leaves the journal in Copying, so it
    // becomes RecoveryRequired with no snapshot evidence and stays recoverable.
    private sealed class StabilityCheckProgress(IProgress<OperationProgress>? inner, Func<IReadOnlyList<LocalizedText>?> check) : IProgress<OperationProgress>
    {
        private DateTime lastCheckUtc = DateTime.MinValue;

        public void Report(OperationProgress value)
        {
            inner?.Report(value);
            var now = DateTime.UtcNow;
            if (now - lastCheckUtc < CopyStabilityCheckInterval) return;
            lastCheckUtc = now;
            var instability = check();
            if (instability is not null) throw EngineException.Io(null, instability.ToArray());
        }
    }

    private static void EnsureSourceMovable(string source, CancellationToken cancellationToken)
    {
        var pending = new Stack<string>();
        pending.Push(source);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw EngineException.Io(null, EngineText.UnsafeReparseInSource(path));
                if ((attributes & FileAttributes.Directory) != 0) { pending.Push(path); continue; }
                FileStream? handle = null;
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    try { handle = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None); break; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        if (attempt == 2)
                            throw EngineException.Io(ex, EngineText.SourceLocked(path, ex.Message));
                        Thread.Sleep(100);
                    }
                }
                handle?.Dispose();
            }
        }
    }

    private static void ClearReadOnlyAttributes(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0) { pending.Push(path); continue; }
                if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            }
        }
    }

    private void ExecuteMigration(OperationRequest request, List<ResolvedMigrationTask> tasks, OperationResult result, HistoryService history, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var inspector = new TaskInspectionService(junctions, trees);
        var stoppedAt = -1;
        for (var index = 0; index < tasks.Count; index++)
        {
            var task = tasks[index];
            cancellationToken.ThrowIfCancellationRequested();
            var taskStarted = DateTimeOffset.UtcNow;
            var row = NewTaskResult(task);
            row.BroadRootAcknowledged = task.IsBroadRoot && request.BroadRootAcknowledged;
            var incomplete = FindIncompleteForwardJournals(request, task);
            if (incomplete.Count > 0)
            {
                var blocked = RecoveryBlockedTask(task, incomplete);
                result.Tasks.Add(blocked);
                SaveHistory(history, request, blocked, taskStarted);
                stoppedAt = index;
                break;
            }
            var inspection = inspector.Inspect(task, mutating: true, request.BroadRootAcknowledged, cancellationToken);
            row.FileCount = inspection.FileCount;
            row.SizeBytes = inspection.SizeBytes;
            if (!inspection.CanMutate)
            {
                row.Status = "PREFLIGHT_FAILED"; row.TransactionState = "PreflightFailed"; row.Retryable = inspection.Issues.Any(x => x.Retryable);
                row.Detail = ValidationDetails.English(inspection.Issues); row.DetailParts = ValidationDetails.Parts(inspection.Issues); result.Tasks.Add(row); SaveHistory(history, request, row, taskStarted); stoppedAt = index; break;
            }
            if (inspection.PathState == "Absent")
            {
                row.Status = "SKIP_ABSENT"; row.TransactionState = "Skipped"; SetDetail(row, [EngineText.SourceDoesNotExist()]); result.Tasks.Add(row); SaveHistory(history, request, row, taskStarted); continue;
            }
            if (inspection.PathState == "HealthyJunction")
            {
                row.Status = "SKIP_ALREADY_LINK"; row.TransactionState = "Skipped"; SetDetail(row, [EngineText.AlreadyLinkedSkipped()]); result.Tasks.Add(row); SaveHistory(history, request, row, taskStarted); continue;
            }

            var id = Guid.NewGuid().ToString("N");
            var destinationRoot = FindDestinationRoot(task.Destination);
            var journalDirectory = Path.Combine(destinationRoot, ".csaver-journal");
            Directory.CreateDirectory(journalDirectory);
            var journalPath = Path.Combine(journalDirectory, "forward-" + id + ".json");
            row.JournalPath = journalPath;
            var stageParent = Path.Combine(Path.GetDirectoryName(task.Source)!, ".csaver-forward-stage", id);
            var stagePayload = Path.Combine(stageParent, "payload");
            var journal = new NativeJournal { OperationId = id, Kind = "ForwardMigration", TaskId = task.TaskId, Group = task.Group, CanonicalSource = task.Source, CanonicalDest = task.Destination, DestinationSource = task.DestinationSource, BroadRootAcknowledged = request.BroadRootAcknowledged, CStage = stagePayload, Guard = task.Guard, ManifestPath = Path.Combine(destinationRoot, "_migration_manifest.csv") };
            var linkValidated = false;
            try
            {
                journals.Create(journalPath, journal);
                journals.Transition(journalPath, journal, "Copying");
                // Fail before copying and before attaching snapshots to the journal, so a
                // locked source stays recoverable instead of becoming a post-cutover refusal.
                EnsureSourceMovable(task.Source, cancellationToken);
                progress?.Report(Progress(request, task, "Stabilizing", EngineText.StabilizingProgress()));
                WaitForStableSource(request, task, progress, cancellationToken);
                var baselineStats = trees.GetStatisticsSkippingReparsePoints(task.Source, task.TrustedReparsePoints, cancellationToken);
                var stabilityProgress = new StabilityCheckProgress(progress, () => DetectCopyTimeInstability(task, baselineStats, cancellationToken));
                progress?.Report(Progress(request, task, "Copying", EngineText.CopyingProgress()));
                trees.CopyPreserving(task.Source, task.Destination, stabilityProgress, request.OperationId, task.TaskId, cancellationToken);
                journals.Transition(journalPath, journal, "Copied");
                var sourceSnapshot = trees.CaptureSnapshot(task.Source, cancellationToken);
                var destinationSnapshot = trees.CaptureSnapshot(task.Destination, cancellationToken);
                var verification = trees.Compare(sourceSnapshot, destinationSnapshot, allowDestinationOnly: true);
                if (!verification.Success)
                {
                    // A mismatch here is usually the guarded application rewriting its own data
                    // mid-copy. Re-snapshot the source to confirm, then fail closed with an
                    // actionable message. This stays before the journal's snapshot assignments,
                    // so the transaction remains eligible for Recover Incomplete Transaction.
                    var stillChanging = false;
                    try
                    {
                        var rescan = trees.CaptureSnapshot(task.Source, cancellationToken);
                        stillChanging = !trees.Compare(sourceSnapshot, rescan, allowDestinationOnly: false).Success;
                    }
                    catch { /* diagnostic only; never mask the verification failure */ }
                    throw EngineException.Io(null, EngineInstability.SourceInstability(InstabilityStage.CopyVerification, task, verification, stillChanging, snapshotEvidence: false).ToArray());
                }
                journal.SourceSnapshot = sourceSnapshot;
                journal.DestinationSnapshot = destinationSnapshot;
                journals.Transition(journalPath, journal, "Verified");
                var fresh = trees.CaptureSnapshot(task.Source, cancellationToken);
                var stable = trees.Compare(sourceSnapshot, fresh, allowDestinationOnly: false);
                if (!stable.Success)
                    throw EngineException.Io(null, EngineInstability.SourceInstability(InstabilityStage.MigrationSource, task, stable, sourceStillChanging: true, snapshotEvidence: true).ToArray());
                journals.Transition(journalPath, journal, "SourceVerified");

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(Progress(request, task, "Cutover", EngineText.JunctionCutoverProgress(), true));
                Directory.CreateDirectory(stageParent);
                try { Directory.Move(task.Source, stagePayload); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { throw EngineException.Io(ex, EngineText.StageFailed(task.Source, stagePayload, ex.Message)); }
                journals.Transition(journalPath, journal, "SourceStaged");
                junctions.Create(task.Source, task.Destination);
                journals.Transition(journalPath, journal, "JunctionCreated");
                var link = junctions.Inspect(task.Source);
                if (!link.IsJunction || !PathsEqual(link.Target, task.Destination)) throw EngineException.Io(null, EngineText.FinalJunctionInvalid());
                journals.Transition(journalPath, journal, "LinkValidated");
                linkValidated = true;
                // The validated Junction is authoritative from here on. Nothing below rolls it back.
                row.FileCount = sourceSnapshot.FileCount; row.SizeBytes = sourceSnapshot.Bytes;
                SetDetail(row, new[] { EngineText.MigrationVerified(verification.DestinationOnlyCount) });
                var stagingProblem = RemoveStagedCopy(stageParent, stagePayload);
                journals.Transition(journalPath, journal, stagingProblem is null ? "Committed" : "CommittedWithStaging", stagingProblem?.English ?? string.Empty, retryable: false);
                row.TransactionState = journal.State;
                row.Retryable = false;
                if (stagingProblem is null) row.Status = "OK";
                else { row.Status = "COMMITTED_WITH_STAGING"; SetDetail(row, [.. row.DetailParts ?? Array.Empty<LocalizedText>(), EngineText.ClauseSeparator(), stagingProblem!]); }
                try { AppendManifest(journal.ManifestPath, row, id, "StructuralMetadata"); }
                catch (Exception ex)
                {
                    row.Status = "FAIL_MANIFEST";
                    SetDetail(row, [.. row.DetailParts ?? Array.Empty<LocalizedText>(), EngineText.ClauseSeparator(), EngineText.ManifestWriteFailedMigration(ex.Message)]);
                }
            }
            catch (Exception ex) when (!linkValidated)
            {
                RecoverSource(task.Source, stagePayload);
                TryTransition(journalPath, journal, "RecoveryRequired", ex.Message);
                row.Status = "FAIL_TRANSACTION"; row.TransactionState = "RecoveryRequired"; row.Retryable = true; SetFailureDetail(row, ex);
            }
            catch (Exception ex)
            {
                row.Status = "FAIL_POST_CUTOVER"; row.TransactionState = "LinkValidated"; row.Retryable = false;
                SetDetail(row, new[] { EngineText.CommitNotRecorded(ex.Message, journalPath) });
            }
            result.Tasks.Add(row);
            SaveHistory(history, request, row, taskStarted, id);
            if (row.Status.StartsWith("FAIL", StringComparison.OrdinalIgnoreCase))
            {
                stoppedAt = index;
                break;
            }
        }
        for (var index = stoppedAt + 1; stoppedAt >= 0 && index < tasks.Count; index++)
            result.Tasks.Add(NotAttemptedRow(tasks[index]));
        result.Success = result.Tasks.All(x => !x.Status.StartsWith("FAIL", StringComparison.OrdinalIgnoreCase) && x.Status is not ("PREFLIGHT_FAILED" or "NOT_ATTEMPTED"));
        result.SetMessage(EngineText.MigrationSummary(
            result.Tasks.Count(x => x.Status == "OK"),
            result.Tasks.Count(x => x.Status == "COMMITTED_WITH_STAGING"),
            result.Tasks.Count(x => x.Status.StartsWith("SKIP", StringComparison.OrdinalIgnoreCase)),
            result.Tasks.Count(x => x.Status.StartsWith("FAIL", StringComparison.OrdinalIgnoreCase) || x.Status == "PREFLIGHT_FAILED"),
            result.Tasks.Count(x => x.Status == "NOT_ATTEMPTED")));
    }

    private void ExecuteRepair(OperationRequest request, List<ResolvedMigrationTask> tasks, OperationResult result, HistoryService history, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var inspector = new TaskInspectionService(junctions, trees);
        foreach (var task in tasks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var started = DateTimeOffset.UtcNow;
            var row = NewTaskResult(task);
            row.BroadRootAcknowledged = task.IsBroadRoot && request.BroadRootAcknowledged;
            var sourceInfo = junctions.Inspect(task.Source);
            if (!sourceInfo.Exists) { row.Status = "REPAIR_SKIP_ABSENT"; row.TransactionState = "Skipped"; SetDetail(row, [EngineText.RepairSourceAbsent()]); result.Tasks.Add(row); SaveHistory(history, request, row, started); continue; }
            if (sourceInfo.IsJunction && PathsEqual(sourceInfo.Target, task.Destination)) { row.Status = "REPAIR_OK_HEALTHY"; row.TransactionState = "Skipped"; SetDetail(row, [EngineText.RepairHealthyJunction()]); result.Tasks.Add(row); SaveHistory(history, request, row, started); continue; }
            if (sourceInfo.IsReparsePoint && !sourceInfo.IsJunction) { row.Status = "REPAIR_NEEDS_REVIEW"; row.TransactionState = "PreflightFailed"; SetDetail(row, [EngineText.UnsafeNonJunctionReparsePoint()]); result.Tasks.Add(row); SaveHistory(history, request, row, started); continue; }
            var inspection = inspector.Inspect(task, true, request.BroadRootAcknowledged, cancellationToken);
            var blocking = inspection.Issues.Where(x => x.Code is not "JunctionTargetMismatch").ToList();
            if (blocking.Any(x => x.Severity == IssueSeverity.Error)) { row.Status = "REPAIR_NEEDS_REVIEW"; row.TransactionState = "PreflightFailed"; row.Detail = ValidationDetails.English(blocking); row.DetailParts = ValidationDetails.Parts(blocking); result.Tasks.Add(row); SaveHistory(history, request, row, started); continue; }

            var mergeSource = sourceInfo.IsJunction ? sourceInfo.Target! : task.Source;
            var originalJunctionTarget = sourceInfo.IsJunction ? sourceInfo.Target : null;
            if (!Directory.Exists(mergeSource)) { row.Status = "REPAIR_NEEDS_REVIEW"; row.TransactionState = "PreflightFailed"; SetDetail(row, [EngineText.RepairSourceUnavailable()]); result.Tasks.Add(row); SaveHistory(history, request, row, started); continue; }
            var id = Guid.NewGuid().ToString("N");
            var destinationRoot = FindDestinationRoot(task.Destination);
            var journalPath = Path.Combine(destinationRoot, ".csaver-journal", "repair-" + id + ".json");
            var stagePayload = Path.Combine(Path.GetDirectoryName(task.Source)!, ".csaver-repair-stage", id, "payload");
            var conflictRoot = Path.Combine(destinationRoot, "_repair_conflicts", id, Path.GetFileName(task.Source));
            var backupRoot = Path.Combine(destinationRoot, "_repair_backup", id, Path.GetFileName(task.Source));
            var journal = new NativeJournal { OperationId = id, Kind = "Repair", TaskId = task.TaskId, Group = task.Group, CanonicalSource = task.Source, CanonicalDest = task.Destination, DestinationSource = task.DestinationSource, BroadRootAcknowledged = request.BroadRootAcknowledged, CStage = stagePayload, QuarantinePath = conflictRoot, ManifestPath = Path.Combine(destinationRoot, "_repair_manifest.csv") };
            row.JournalPath = journalPath;
            var linkValidated = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(journalPath)!);
                journals.Create(journalPath, journal);
                journals.Transition(journalPath, journal, "Merging");
                var merge = Merge(mergeSource, task.Destination, conflictRoot, backupRoot, request.RepairPolicy, request.AbortOnConflict, cancellationToken);
                journal.ConflictCount = merge.Conflicts;
                row.ConflictCount = merge.Conflicts;
                if (merge.Aborted) { journals.Transition(journalPath, journal, "ConflictAborted"); row.Status = "REPAIR_ABORTED"; row.TransactionState = "ConflictAborted"; SetDetail(row, [EngineText.RepairConflictAborted()]); }
                else
                {
                    journal.DestinationSnapshot = trees.CaptureSnapshot(task.Destination, cancellationToken);
                    journals.Transition(journalPath, journal, "Verified");
                    progress?.Report(Progress(request, task, "Cutover", EngineText.RepairCutoverProgress(), true));
                    if (sourceInfo.IsJunction) junctions.Delete(task.Source);
                    else { Directory.CreateDirectory(Path.GetDirectoryName(stagePayload)!); Directory.Move(task.Source, stagePayload); }
                    // Both source shapes share the same auditable state chain; writing journal.State
                    // directly here used to bypass JournalStore and skip the JunctionCreated step.
                    journals.Transition(journalPath, journal, "SourceStaged");
                    junctions.Create(task.Source, task.Destination);
                    journals.Transition(journalPath, journal, "JunctionCreated");
                    var finalLink = junctions.Inspect(task.Source);
                    if (!finalLink.IsJunction || !PathsEqual(finalLink.Target, task.Destination)) throw EngineException.Io(null, EngineText.FinalRepairJunctionInvalid());
                    journals.Transition(journalPath, journal, "LinkValidated");
                    linkValidated = true;
                    row.FileCount = journal.DestinationSnapshot.FileCount; row.SizeBytes = journal.DestinationSnapshot.Bytes;
                    SetDetail(row, [EngineText.Field("Engine.Field.Copied", "copied", merge.Copied.ToString()), EngineText.ClauseSeparator(), EngineText.Field("Engine.Field.Conflicts", "conflicts", merge.Conflicts.ToString()), EngineText.ClauseSeparator(), EngineText.Field("Engine.Field.Archived", "archived", merge.Archived.ToString()), EngineText.ClauseSeparator(), EngineText.Field("Engine.Field.Overwritten", "overwritten", merge.Overwritten.ToString()), EngineText.ClauseSeparator(), EngineText.LinkValidatedRepair()]);
                    row.ConflictCount = merge.Conflicts;
                    row.QuarantinePath = conflictRoot;
                    row.ArchivePath = merge.Archived > 0 ? conflictRoot : string.Empty;
                    row.BackupPath = merge.Overwritten > 0 ? backupRoot : string.Empty;
                    // The validated Junction is authoritative from here on. Nothing below rolls it back.
                    var stagingProblem = RemoveStagedCopy(Path.GetDirectoryName(stagePayload)!, stagePayload);
                    journals.Transition(journalPath, journal, stagingProblem is null ? "Committed" : "CommittedWithStaging", stagingProblem?.English ?? string.Empty, retryable: false);
                    row.TransactionState = journal.State;
                    row.Retryable = false;
                    if (stagingProblem is null) row.Status = "REPAIR_MERGED";
                    else { row.Status = "REPAIR_COMMITTED_WITH_STAGING"; SetDetail(row, [.. row.DetailParts ?? new[] { LocalizedText.Plain(row.Detail) }, EngineText.ClauseSeparator(), stagingProblem!]); }
                    try { AppendManifest(journal.ManifestPath, row, id, "StructuralMetadata"); }
                    catch (Exception ex)
                    {
                        row.Status = "REPAIR_NEEDS_REVIEW";
                        SetDetail(row, [.. row.DetailParts ?? new[] { LocalizedText.Plain(row.Detail) }, EngineText.ClauseSeparator(), EngineText.ManifestWriteFailedRepair(ex.Message)]);
                    }
                }
            }
            catch (Exception ex) when (!linkValidated)
            {
                RecoverRepair(task.Source, originalJunctionTarget, stagePayload);
                journal.RecoveryPath = originalJunctionTarget ?? stagePayload;
                TryTransition(journalPath, journal, "RecoveryRequired", ex.Message);
                row.Status = "REPAIR_NEEDS_REVIEW"; row.TransactionState = "RecoveryRequired"; row.Retryable = true; SetFailureDetail(row, ex);
            }
            catch (Exception ex)
            {
                row.Status = "REPAIR_NEEDS_REVIEW"; row.TransactionState = "LinkValidated"; row.Retryable = false;
                SetDetail(row, new[] { EngineText.CommitNotRecorded(ex.Message, journalPath) });
            }
            result.Tasks.Add(row); SaveHistory(history, request, row, started, id);
        }
        result.Success = result.Tasks.All(x => x.Status is "REPAIR_MERGED" or "REPAIR_OK_HEALTHY" or "REPAIR_SKIP_ABSENT" or "REPAIR_COMMITTED_WITH_STAGING");
        result.SetMessage(EngineText.RepairSummary(result.Tasks.Count));
    }

    private void ExecuteRollbackCommand(OperationRequest request, OperationResult result, HistoryService history, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var records = history.Load(false).Where(x => x.Kind == OperationKind.Migrate && x.RollbackEligible).ToList();
        if (request.Kind == OperationKind.ListRollback)
        {
            foreach (var item in records)
            {
                var row = FromHistory(item, "ROLLBACK_CANDIDATE");
                var candidateJournal = journals.Load(item.JournalPath);
                if (!ValidateRollbackAuthorization(item, candidateJournal, out var reason)) { row.Status = "ROLLBACK_BLOCKED"; SetDetail(row, [reason]); }
                else if (!junctions.Inspect(item.Source).IsJunction || !PathsEqual(junctions.Inspect(item.Source).Target, item.Destination)) { row.Status = "ROLLBACK_BLOCKED"; SetDetail(row, [EngineText.RollbackJunctionTargetChanged()]); }
                result.Tasks.Add(row);
            }
            result.Success = true; result.SetMessage(EngineText.RollbackCandidates(records.Count)); return;
        }
        var selected = records.Where(x => request.SelectedHistoryIds.Contains(x.HistoryId, StringComparer.OrdinalIgnoreCase)).ToList();
        if (selected.Count == 0) throw EngineException.Invalid(EngineText.NoRollbackSelected());
        foreach (var record in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = FromHistory(record, "PLAN");
            if (request.Kind == OperationKind.Rollback && TaskResolver.IsBroadRoot(record.Source) && !request.BroadRootAcknowledged)
            {
                row.Status = "ROLLBACK_BLOCKED"; SetDetail(row, [EngineText.RollbackBroadRootAcknowledgement()]);
                result.Tasks.Add(row);
                continue;
            }
            var journal = journals.Load(record.JournalPath);
            if (!ValidateRollbackAuthorization(record, journal, out var authorizationError)) { row.Status = "ROLLBACK_BLOCKED"; SetDetail(row, [authorizationError]); result.Tasks.Add(row); continue; }
            var link = junctions.Inspect(record.Source);
            var linkedToDestination = link.IsJunction && PathsEqual(link.Target, record.Destination);
            // An earlier attempt may already have removed the Junction. Only a rollback that has started its cutover
            // may continue without one, and ExecuteRollback verifies the restored content before it goes on.
            var resumes = !link.IsJunction && RollbackStarted(record);
            if (!linkedToDestination && !resumes) { row.Status = "FAILED_AMBIGUOUS"; SetDetail(row, [EngineText.RollbackAuthorizedJunctionMismatch()]); result.Tasks.Add(row); continue; }
            if (!Directory.Exists(record.Destination))
            {
                row.Status = "FAILED_INCOMPLETE"; SetDetail(row, [EngineText.RollbackDestinationMissing()]); result.Tasks.Add(row); continue;
            }
            if (request.Kind == OperationKind.PreviewRollback)
            {
                SetDetail(row, [EngineText.RollbackEligible()]);
                result.Tasks.Add(row); continue;
            }
            // Same guard rule as migration: do not replace a folder while its application runs.
            // Journals written before Guard was recorded have no guard, so this check is skipped for them.
            var guard = journal!.Guard;
            if (!string.IsNullOrWhiteSpace(guard))
            {
                bool guardBusy;
                try { guardBusy = TaskInspectionService.IsBusy(guard); }
                catch (ArgumentException ex) { row.Status = "ROLLBACK_BLOCKED"; SetDetail(row, new[] { EngineText.GuardExpressionInvalid(ex.Message) }); result.Tasks.Add(row); continue; }
                if (guardBusy) { row.Status = "ROLLBACK_BLOCKED"; SetDetail(row, [EngineText.RollbackGuardRunning(guard)]); result.Tasks.Add(row); continue; }
            }
            ExecuteRollback(request, record, journal, row, history, progress, cancellationToken);
            result.Tasks.Add(row);
        }
        result.Success = result.Tasks.All(x => x.Status is "PLAN" or "COMPLETED");
        result.SetMessage(request.Kind == OperationKind.PreviewRollback ? EngineText.RollbackPreviewComplete() : EngineText.RollbackComplete());
    }

    // True when the rollback journal for this record has passed its first copy step, so the source may already hold
    // the restored copy and the Junction may already be gone.
    private bool RollbackStarted(HistoryRecord record)
    {
        var journalPath = Path.Combine(FindDestinationRoot(record.Destination), ".csaver-journal", "rollback-" + record.OperationId + ".json");
        var state = journals.Load(journalPath)?.State;
        return state is "RestoreStaged" or "RollbackIncomplete" or "SourceReplaced" or "DestinationQuarantined" or "COMPLETED";
    }

    private bool ValidateRollbackAuthorization(HistoryRecord record, NativeJournal? journal, out LocalizedText error)
    {
        error = LocalizedText.Plain(string.Empty);
        if (journal is null || journal.State != "Committed" || journal.Retryable || journal.DestinationSnapshot is null) { error = EngineText.RollbackJournalRequired(); return false; }
        if (!string.Equals(journal.OperationId, record.OperationId, StringComparison.OrdinalIgnoreCase) || !string.Equals(journal.TaskId, record.TaskId, StringComparison.OrdinalIgnoreCase) || !PathsEqual(journal.CanonicalSource, record.Source) || !PathsEqual(journal.CanonicalDest, record.Destination) || !string.Equals(journal.Group, record.Group, StringComparison.OrdinalIgnoreCase))
        { error = EngineText.RollbackIdentityMismatch(); return false; }
        if (string.IsNullOrWhiteSpace(record.ManifestPath) || !File.Exists(record.ManifestPath)) { error = EngineText.RollbackManifestMissing(); return false; }
        var rows = HistoryService.ParseCsv(File.ReadAllText(record.ManifestPath, Encoding.UTF8));
        static string Field(Dictionary<string, string> row, string name) => row.TryGetValue(name, out var value) ? value : string.Empty;
        // One row must bind the operation, task, group, source, destination, and OK status together.
        // Matches for each value spread across different rows do not authorize a rollback.
        var committedRows = rows.Count(row =>
            Field(row, "OperationId").Equals(record.OperationId, StringComparison.OrdinalIgnoreCase) &&
            Field(row, "TaskId").Equals(record.TaskId, StringComparison.OrdinalIgnoreCase) &&
            Field(row, "Group").Equals(record.Group, StringComparison.OrdinalIgnoreCase) &&
            Field(row, "Status").Equals("OK", StringComparison.Ordinal) &&
            PathsEqual(Field(row, "Source"), record.Source) &&
            PathsEqual(Field(row, "Dest"), record.Destination));
        if (committedRows != 1) { error = EngineText.RollbackManifestRowMismatch(); return false; }
        return true;
    }
    private void ExecuteRollback(OperationRequest request, HistoryRecord record, NativeJournal authorization, OperationTaskResult row, HistoryService history, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        var id = record.OperationId;
        var root = FindDestinationRoot(record.Destination);
        var rollbackJournalPath = Path.Combine(root, ".csaver-journal", "rollback-" + id + ".json");
        var stage = Path.Combine(Path.GetDirectoryName(record.Source)!, ".csaver-rollback-stage", id);
        var stagePayload = Path.Combine(stage, "payload");
        var quarantineRoot = Path.Combine(root, ".csaver-quarantine", id);
        var quarantinePayload = Path.Combine(quarantineRoot, "payload");
        var journal = new NativeJournal { OperationId = id, Kind = "Rollback", TaskId = record.TaskId, Group = record.Group, CanonicalSource = record.Source, CanonicalDest = record.Destination, CStage = stagePayload, QuarantinePath = quarantinePayload, ManifestPath = Path.Combine(root, "_rollback_manifest.csv"), DestinationSnapshot = authorization.DestinationSnapshot, State = "PreflightPassed" };
        try
        {
            var existing = journals.Load(rollbackJournalPath);
            if (existing is not null)
            {
                if (!string.Equals(existing.OperationId, id, StringComparison.OrdinalIgnoreCase) || !string.Equals(existing.TaskId, record.TaskId, StringComparison.OrdinalIgnoreCase) || !PathsEqual(existing.CanonicalSource, record.Source) || !PathsEqual(existing.CanonicalDest, record.Destination)) throw EngineException.Denied(EngineText.RollbackJournalIdentity());
                journal = existing;
            }
            else
            {
                journals.Create(rollbackJournalPath, journal);
                journals.Transition(rollbackJournalPath, journal, "RestoreStaging");
            }
            if (journal.State == "COMPLETED")
            {
                // A previous attempt finished the cutover and quarantine but did not record consumption.
                row.Status = "COMPLETED"; row.TransactionState = "COMPLETED"; row.Retryable = false; row.JournalPath = rollbackJournalPath; row.QuarantinePath = quarantinePayload; SetDetail(row, [EngineText.RollbackAlreadyCompleted()]);
                history.MarkRollbackConsumed(record);
                return;
            }
            // An earlier attempt may have moved the restored copy into the source before it could record
            // SourceReplaced. The source then holds a directory and no staging copy remains. Verify that the
            // source matches the destination before continuing forward; anything else is refused.
            if ((journal.State is "RestoreStaged" or "RollbackIncomplete") && !junctions.Inspect(record.Source).IsJunction
                && Directory.Exists(record.Source) && !Directory.Exists(stagePayload))
            {
                var restored = trees.Compare(trees.CaptureSnapshot(record.Destination, cancellationToken), trees.CaptureSnapshot(record.Source, cancellationToken), allowDestinationOnly: false);
                if (!restored.Success)
                    throw EngineException.Io(null, EngineText.SourceDirectoryMismatch());
                journals.Transition(rollbackJournalPath, journal, "SourceReplaced");
            }
            // A journal in RestoreStaged whose staged copy is gone must copy again before it can cut over.
            if (journal.State == "RestoreStaged" && !Directory.Exists(stagePayload))
                journals.Transition(rollbackJournalPath, journal, "RollbackIncomplete");
            if (journal.State is "PreflightPassed" or "RestoreStaging" or "RollbackIncomplete")
            {
                // Before cutover the destination is the source of truth. A retry discards any earlier partial
                // restore copy and copies the destination as it is now.
                if (journal.State is not "RestoreStaging") journals.Transition(rollbackJournalPath, journal, "RestoreStaging");
                progress?.Report(new OperationProgress { OperationId = request.OperationId, TaskId = record.TaskId, Stage = "RestoreStaging", StageText = EngineText.Stage("RestoreStaging"), Message = EngineText.RestoreStagingProgress().English, MessageText = EngineText.RestoreStagingProgress() });
                if (Directory.Exists(stage)) { ClearReadOnlyAttributes(stage); Directory.Delete(stage, true); }
                trees.CopyPreserving(record.Destination, stagePayload, progress, request.OperationId, record.TaskId, cancellationToken);
                journals.Transition(rollbackJournalPath, journal, "RestoreStaged");
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (journal.State == "RestoreStaged")
            {
                // Checked on every attempt, including retries: the restore copy must match the destination now.
                // A write made after the copy would be missing from the restored source, so nothing is replaced.
                var stagedNow = trees.CaptureSnapshot(stagePayload, cancellationToken);
                var destinationNow = trees.CaptureSnapshot(record.Destination, cancellationToken);
                var matches = trees.Compare(destinationNow, stagedNow, allowDestinationOnly: false);
                if (!matches.Success)
                    throw EngineException.Io(null, EngineText.DestinationChangedForRestore(), LocalizedText.Plain(string.Join("; ", matches.Details.Take(5))));
            }
            progress?.Report(new OperationProgress { OperationId = request.OperationId, TaskId = record.TaskId, Stage = "Cutover", StageText = EngineText.Stage("Cutover"), Message = EngineText.RollbackCutoverProgress().English, MessageText = EngineText.RollbackCutoverProgress(), CriticalSection = true });
            if (journal.State == "RestoreStaged")
            {
                if (junctions.Inspect(record.Source).IsJunction) junctions.Delete(record.Source);
                // Both copies present means something other than the restore replaced the source.
                // Refuse rather than choose between them. An earlier attempt that already moved the
                // staged copy leaves no staging copy behind, so a retry still completes.
                if (Directory.Exists(record.Source) && Directory.Exists(stagePayload))
                    throw EngineException.Io(null, EngineText.SourceAndStagingBoth(record.Source, stagePayload));
                if (!Directory.Exists(record.Source)) Directory.Move(stagePayload, record.Source);
                journals.Transition(rollbackJournalPath, journal, "SourceReplaced");
            }
            if (journal.State == "SourceReplaced")
            {
                Directory.CreateDirectory(quarantineRoot);
                // The former destination may only be moved once the restored copy is in place at the source.
                if (!Directory.Exists(record.Source))
                    throw EngineException.Io(null, EngineText.RestoredSourceMissing(record.Source, record.Destination));
                var destinationPresent = Directory.Exists(record.Destination);
                var quarantinePresent = Directory.Exists(quarantinePayload);
                // Exactly one of the two must exist. Both means an earlier attempt is ambiguous; neither means the
                // former destination is gone and cannot be retained, so both cases stop for inspection.
                if (destinationPresent == quarantinePresent)
                    throw EngineException.Io(null, EngineText.QuarantineAmbiguous(destinationPresent.ToString(), quarantinePresent.ToString(), record.Destination, quarantinePayload));
                if (destinationPresent) Directory.Move(record.Destination, quarantinePayload);
                journals.Transition(rollbackJournalPath, journal, "DestinationQuarantined");
            }
            AtomicFiles.WriteJson(Path.Combine(quarantineRoot, "inventory.json"), new
            {
                QuarantineId = id, Kind = "RollbackDestination", OriginalPath = record.Destination, StoredPath = quarantinePayload,
                Source = record.Source, Manifest = record.ManifestPath, Journal = rollbackJournalPath, OperationId = id,
                CreatedUtc = DateTimeOffset.UtcNow, VerificationTier = "StructuralMetadata", ActiveReferenceCount = 1,
                Eligible = false, CleanupState = "Retained", PayloadExists = true, Status = "RollbackDestinationQuarantined"
            });
            journals.Transition(rollbackJournalPath, journal, "COMPLETED", retryable: false);
            // The restored copy has left the staging folder, so the operation's folder and the .csaver-rollback-stage folder are empty.
            RemoveEmptyStageFolders(stage);
            row.Status = "COMPLETED"; row.TransactionState = "COMPLETED"; row.Retryable = false; row.JournalPath = rollbackJournalPath; row.QuarantinePath = quarantinePayload; SetDetail(row, [EngineText.RollbackSourceRestored()]);
            AppendManifest(journal.ManifestPath, row, id, "StructuralMetadata");
            SaveHistory(history, request, row, DateTimeOffset.UtcNow, id);
            history.MarkRollbackConsumed(record);
        }
        catch (Exception ex)
        {
            // Until the source is replaced, the Junction is the authoritative path. Restore it if the cutover removed it.
            if (!Directory.Exists(record.Source) && Directory.Exists(record.Destination)) { try { junctions.Create(record.Source, record.Destination); } catch { } }
            var cutoverStarted = journal.State is "SourceReplaced" or "DestinationQuarantined";
            if (cutoverStarted)
            {
                // Keep the cutover state so a retry finishes forward instead of restarting the copy.
                journal.LastError = ex.Message;
                try { AtomicFiles.WriteJson(rollbackJournalPath, journal); } catch { }
            }
            else TryTransition(rollbackJournalPath, journal, "RollbackIncomplete", ex.Message);
            row.Status = "FAILED_INCOMPLETE"; row.TransactionState = cutoverStarted ? journal.State : "RollbackIncomplete"; row.Retryable = true; SetFailureDetail(row, ex);
        }
    }

    private MergeResult Merge(string source, string destination, string conflictRoot, string backupRoot, RepairPolicy policy, bool abortOnConflict, CancellationToken cancellationToken)
    {
        var result = new MergeResult();
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)) throw EngineException.Io(null, EngineText.UnsafeReparseInRepairSource());
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
            CopyDirectoryMetadata(directory, Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw EngineException.Io(null, EngineText.UnsafeReparseInRepairSource());
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target)) { CopyFilePreserving(file, target, false); result.Copied++; continue; }
            if (FilesEquivalent(file, target)) continue;
            result.Conflicts++;
            if (abortOnConflict) { result.Aborted = true; return result; }
            var overwrite = policy == RepairPolicy.SourceWins || (policy == RepairPolicy.Newer && File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(target));
            if (overwrite)
            {
                CopyConflict(target, Path.Combine(backupRoot, relative));
                CopyFilePreserving(file, target, true); result.Overwritten++;
            }
            else
            {
                CopyConflict(file, Path.Combine(conflictRoot, relative)); result.Archived++;
            }
        }
        return result;
    }

    private static void CopyDirectoryMetadata(string source, string destination)
    {
        var info = new DirectoryInfo(source);
        Directory.SetCreationTimeUtc(destination, info.CreationTimeUtc);
        Directory.SetLastWriteTimeUtc(destination, info.LastWriteTimeUtc);
        Directory.SetLastAccessTimeUtc(destination, info.LastAccessTimeUtc);
        File.SetAttributes(destination, info.Attributes);
        try { FileSystemAclExtensions.SetAccessControl(new DirectoryInfo(destination), FileSystemAclExtensions.GetAccessControl(info)); } catch (PlatformNotSupportedException) { }
    }
    private static bool FilesEquivalent(string left, string right)
    {
        var a = new FileInfo(left); var b = new FileInfo(right);
        if (a.Length != b.Length) return false;
        using var one = File.OpenRead(left); using var two = File.OpenRead(right);
        return SHA256.HashData(one).AsSpan().SequenceEqual(SHA256.HashData(two));
    }

    private static void CopyFilePreserving(string source, string destination, bool overwrite)
    {
        File.Copy(source, destination, overwrite);
        var sourceInfo = new FileInfo(source);
        File.SetCreationTimeUtc(destination, sourceInfo.CreationTimeUtc);
        File.SetLastWriteTimeUtc(destination, sourceInfo.LastWriteTimeUtc);
        File.SetLastAccessTimeUtc(destination, sourceInfo.LastAccessTimeUtc);
        File.SetAttributes(destination, sourceInfo.Attributes);
        try { FileSystemAclExtensions.SetAccessControl(new FileInfo(destination), FileSystemAclExtensions.GetAccessControl(sourceInfo)); } catch (PlatformNotSupportedException) { }
    }
    private static void CopyConflict(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination, true);
        File.SetCreationTimeUtc(destination, File.GetCreationTimeUtc(source));
        File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));
    }

    private void RecoverRepair(string source, string? originalTarget, string stagePayload)
    {
        try
        {
            var current = junctions.Inspect(source);
            if (current.IsJunction) junctions.Delete(source);
            if (!string.IsNullOrWhiteSpace(originalTarget))
            {
                if (!Directory.Exists(source)) junctions.Create(source, originalTarget);
            }
            else if (!Directory.Exists(source) && Directory.Exists(stagePayload)) Directory.Move(stagePayload, source);
        }
        catch { }
    }
    private void RecoverSource(string source, string stagePayload)
    {
        try
        {
            var current = junctions.Inspect(source);
            if (current.IsJunction) junctions.Delete(source);
            if (!Directory.Exists(source) && Directory.Exists(stagePayload)) Directory.Move(stagePayload, source);
        }
        catch { }
    }

    // Runs only after LinkValidated. The validated Junction is never rolled back here. A failure
    // leaves the staged copy in place and returns the reason, so the operator can remove it.
    private static LocalizedText? RemoveStagedCopy(string stageParent, string stagePayload)
    {
        try
        {
            if (Directory.Exists(stagePayload))
            {
                // Read-only files would make the recursive cleanup fail with only a file name in the exception.
                ClearReadOnlyAttributes(stagePayload);
                Directory.Delete(stagePayload, true);
            }
            if (Directory.Exists(stageParent)) Directory.Delete(stageParent, true);
            RemoveEmptyStageFolders(stageParent);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return EngineText.StagedCopyNotRemoved(ex.Message, stageParent);
        }
    }

    // Removes the per-operation staging folder and the '.csaver-<kind>-stage' folder that holds it, when each is empty.
    // Both deletes are non-recursive, so a folder that still holds anything is left in place.
    private static void RemoveEmptyStageFolders(string operationStage)
    {
        TryRemoveEmptyDirectory(operationStage);
        var stageRoot = Path.GetDirectoryName(operationStage);
        if (stageRoot is not null && IsStageRoot(stageRoot)) TryRemoveEmptyDirectory(stageRoot);
    }

    private static bool IsStageRoot(string path)
    {
        var name = Path.GetFileName(path);
        return name.StartsWith(".csaver-", StringComparison.OrdinalIgnoreCase) && name.EndsWith("-stage", StringComparison.OrdinalIgnoreCase);
    }

    private static void TryRemoveEmptyDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An empty folder that cannot be removed is clutter only. The committed state does not depend on it.
        }
    }

    private static OperationTaskResult NotAttemptedRow(ResolvedMigrationTask task)
    {
        var row = NewTaskResult(task);
        row.Status = "NOT_ATTEMPTED";
        row.TransactionState = "NotAttempted";
        row.Retryable = true;
        SetDetail(row, [EngineText.NotAttemptedBatchStopped()]);
        return row;
    }

    private void TryTransition(string path, NativeJournal journal, string state, string error)
    {
        try { journals.Transition(path, journal, state, error, true); }
        catch
        {
            journal.State = state; journal.LastError = error; journal.Retryable = true;
            try { AtomicFiles.WriteJson(path, journal); } catch { }
        }
    }

    private static void AppendManifest(string path, OperationTaskResult row, string operationId, string verificationTier)
    {
        row.ManifestPath = path; row.VerificationTier = verificationTier;
        var header = "Time,Group,TaskId,Source,Dest,Status,Detail,OperationId,CanonicalSource,CanonicalDest,DestRootSource,VerificationTier,HashAlgorithm,ConflictCount,TransactionState,QuarantinePath,Retryable,BroadRootAcknowledged,JournalPath";
        var line = string.Join(',', Csv(DateTimeOffset.UtcNow.ToString("O")), Csv(row.Group), Csv(row.TaskId), Csv(row.Source), Csv(row.Destination), Csv(row.Status), Csv(row.Detail), Csv(operationId), Csv(Path.GetFullPath(row.Source)), Csv(Path.GetFullPath(row.Destination)), Csv(row.DestinationSource), Csv(verificationTier), Csv("SHA256"), Csv(row.ConflictCount.ToString()), Csv(row.TransactionState), Csv(row.QuarantinePath), Csv(row.Retryable.ToString()), Csv(row.BroadRootAcknowledged.ToString()), Csv(row.JournalPath));
        var existing = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : header + Environment.NewLine;
        AtomicFiles.WriteText(path, existing + line + Environment.NewLine);
    }

    private static string Csv(string value) => '"' + value.Replace("\"", "\"\"") + '"';
    private List<DiscoveredJournal> FindIncompleteForwardJournals(OperationRequest request, ResolvedMigrationTask task)
    {
        var workspace = new PortableWorkspace(request.BaseDirectory);
        return workspace.FindIncompleteForwardJournals(task.Source, task.Destination, FindDestinationRoot(task.Destination)).ToList();
    }

    private static OperationTaskResult RecoveryBlockedTask(ResolvedMigrationTask task, IReadOnlyList<DiscoveredJournal> journals) => new()
    {
        TaskId = task.TaskId,
        Group = task.Group,
        Source = task.Source,
        Destination = task.Destination,
        DestinationSource = task.DestinationSource,
        IsBroadRoot = task.IsBroadRoot,
        Status = "PREFLIGHT_FAILED",
        TransactionState = "RecoveryRequired",
        Retryable = true,
        JournalPath = journals[0].Path,
        VerificationTier = "StructuralMetadata",
        Detail = BlockedDetail(journals).English, DetailParts = [BlockedDetail(journals)]
    };

    private static string FindDestinationRoot(string destination) => DestinationRootRegistry.RootOf(destination);
    private static bool PathsEqual(string? left, string right) => !string.IsNullOrWhiteSpace(left) && string.Equals(Path.GetFullPath(left).TrimEnd('\\'), Path.GetFullPath(right).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    private static OperationTaskResult NewTaskResult(ResolvedMigrationTask task) => new()
    {
        TaskId = task.TaskId, Group = task.Group, Source = task.Source, Destination = task.Destination,
        DestinationSource = task.DestinationSource, IsBroadRoot = task.IsBroadRoot, BroadRootAcknowledged = false,
        VerificationTier = "StructuralMetadata"
    };
    private static OperationProgress Progress(OperationRequest request, ResolvedMigrationTask task, string stage, LocalizedText message, bool critical = false) => new()
    {
        OperationId = request.OperationId, TaskId = task.TaskId, Stage = stage, StageText = EngineText.Stage(stage),
        Message = message.English, MessageText = message, CriticalSection = critical,
    };

    // The blocked-by-journal detail lists each journal and its state. Paths and state names stay as the engine reports them.
    private static LocalizedText BlockedDetail(IReadOnlyList<DiscoveredJournal> journals) =>
        EngineText.BlockedByJournals(string.Join("; ", journals.Select(x => $"{x.Path} (state={x.Journal.State})")));

    // The Explain row as parts. They follow the English Detail's order and separators, so the English is the parts joined.
    private static IReadOnlyList<LocalizedText> ExplainParts(OperationRequest request, ResolvedMigrationTask task, string pathState)
    {
        var separator = EngineText.ClauseSeparator();
        return
        [
            EngineText.Field("Engine.Field.TaskId", "TaskId", task.TaskId), separator,
            EngineText.Field("Engine.Field.Group", "Group", task.Group), separator,
            EngineText.Field("Engine.Field.Source", "Source", task.Source), separator,
            EngineText.Field("Engine.Field.Destination", "Destination", task.Destination), separator,
            EngineText.Field("Engine.Field.DestinationSource", "DestinationSource", task.DestinationSource), separator,
            EngineText.ExplainState(task.Disabled), separator,
            EngineText.Flag("Dynamic", task.IsDynamic), separator,
            EngineText.Flag("BroadRootWarning", task.IsBroadRoot), separator,
            EngineText.Flag("BroadRootAcknowledged", task.IsBroadRoot && request.BroadRootAcknowledged), separator,
            EngineText.PathStateLabel(), EngineText.PathStateValue(pathState),
        ];
    }
    // Sets Detail from its translatable parts. The English Detail is the parts joined with no separator.
    private static void SetDetail(OperationTaskResult row, IReadOnlyList<LocalizedText> parts)
    {
        row.DetailParts = parts;
        row.Detail = EngineException.Join(parts);
    }

    // A failure's Detail is the exception's message. The parts the engine attached to that exception go with it.
    private static void SetFailureDetail(OperationTaskResult row, Exception ex)
    {
        row.Detail = ex.Message;
        row.DetailParts = EngineException.PartsOf(ex);
    }

    private static OperationResult Complete(OperationResult result) { result.CompletedUtc = DateTimeOffset.UtcNow; return result; }
    private static OperationTaskResult FromHistory(HistoryRecord item, string status) => new() { TaskId = item.HistoryId, Group = item.Group, Source = item.Source, Destination = item.Destination, DestinationSource = item.DestinationSource, IsBroadRoot = item.BroadRootAcknowledged, BroadRootAcknowledged = item.BroadRootAcknowledged, Status = status, TransactionState = item.TransactionState, Detail = item.Detail, Retryable = item.Retryable, FileCount = item.FileCount, SizeBytes = item.SizeBytes, JournalPath = item.JournalPath, ManifestPath = item.ManifestPath, QuarantinePath = item.QuarantinePath, ConflictCount = item.ConflictCount, VerificationTier = item.VerificationTier };
    private static void SaveHistory(HistoryService history, OperationRequest request, OperationTaskResult row, DateTimeOffset started, string? operationId = null) => history.Save(new HistoryRecord
    {
        OperationId = operationId ?? request.OperationId, Kind = request.Kind, TaskId = row.TaskId, Group = row.Group, Source = row.Source, Destination = row.Destination,
        CanonicalSource = Path.GetFullPath(row.Source), CanonicalDestination = Path.GetFullPath(row.Destination), DestinationSource = row.DestinationSource, BroadRootAcknowledged = row.BroadRootAcknowledged,
        StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow, FileCount = row.FileCount, SizeBytes = row.SizeBytes, Status = row.Status,
        TransactionState = row.TransactionState, VerificationTier = row.VerificationTier, VerificationResult = row.Detail, Detail = row.Detail, DetailParts = row.DetailParts, Retryable = row.Retryable,
        ConflictCount = row.ConflictCount, ResolvedTaskSetHash = request.ResolvedTaskSetHash,
        RollbackEligible = request.Kind == OperationKind.Migrate && row.Status == "OK" && row.TransactionState == "Committed", JournalPath = row.JournalPath, ManifestPath = row.ManifestPath, QuarantinePath = row.QuarantinePath
    });

    private sealed class MergeResult { public int Copied { get; set; } public int Conflicts { get; set; } public int Archived { get; set; } public int Overwritten { get; set; } public bool Aborted { get; set; } }
}
