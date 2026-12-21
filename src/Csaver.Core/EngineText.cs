using System.Globalization;

namespace Csaver.Core;

// Summary messages written by the engine. Each English template is the text the engine has always written, so
// logs, the journal, and history do not change. Csaver.Application holds the same keys in its engine catalogs,
// and the presentation layer uses them to show other languages.
public static class EngineText
{
    public static LocalizedText Healthy() => Make("Engine.Healthy", "Elevated worker is healthy.");

    public static LocalizedText QuarantineCount(int entries) =>
        Make("Engine.QuarantineCount", "{0} quarantine entries found.", Number(entries));

    public static LocalizedText Cancelled() =>
        Make("Engine.Cancelled", "Operation cancelled before the critical cutover section.");

    public static LocalizedText ExplainSummary(int tasks) =>
        Make("Engine.Explain.Summary", "Explained configuration for {0} task(s); no paths, files, or audit artifacts were changed.", Number(tasks));

    public static LocalizedText PreviewSummary(int tasks, int blocked, int alreadyLinked) =>
        Make("Engine.Preview.Summary", "Previewed {0} task(s); blocked={1}; alreadyLinked={2}; no migration paths or audit artifacts were changed.",
            Number(tasks), Number(blocked), Number(alreadyLinked));

    public static LocalizedText RepairPreviewSummary(int tasks) =>
        Make("Engine.RepairPreview.Summary", "Repair previewed {0} task(s); no paths or audit artifacts were changed.", Number(tasks));

    public static LocalizedText RecoverySummary(int transactions) =>
        Make("Engine.Recovery.Summary", "Recovered {0} incomplete transaction(s); no source, destination, staging data, manifest, or journal was deleted.", Number(transactions));

    public static LocalizedText RecoveryRefused(int transactions) =>
        Make("Engine.Recovery.Refused", "Recovery refused for {0} transaction(s); no data was deleted.", Number(transactions));

    public static LocalizedText MigrationSummary(int committed, int committedWithStaging, int skipped, int failed, int notAttempted) =>
        Make("Engine.Migration.Summary", "Migration finished: {0} committed, {1} committed with staging left behind, {2} skipped, {3} failed, {4} not attempted.",
            Number(committed), Number(committedWithStaging), Number(skipped), Number(failed), Number(notAttempted));

    public static LocalizedText RepairSummary(int tasks) =>
        Make("Engine.Repair.Summary", "Repair finished for {0} task(s).", Number(tasks));

    public static LocalizedText RollbackCandidates(int records) =>
        Make("Engine.Rollback.Candidates", "{0} rollback candidate(s) listed; blocked records are shown with reasons.", Number(records));

    public static LocalizedText RollbackPreviewComplete() =>
        Make("Engine.Rollback.PreviewComplete", "Rollback preview complete; no changes made.");

    public static LocalizedText RollbackComplete() =>
        Make("Engine.Rollback.Complete", "Rollback execution complete.");

    public static LocalizedText RollbackConsumed() =>
        Make("Engine.Rollback.Consumed", "rollback consumed");

    public static LocalizedText ClauseSeparator() => Make("Engine.Separator", "; ");

    public static LocalizedText MigrationVerified(long destinationOnly) =>
        Make("Engine.Migration.Verified", "StructuralMetadata verified; destination-only entries={0}; LinkValidated", Count(destinationOnly));

    public static LocalizedText InstabilityNotStable(string differences) =>
        Make("Engine.Instability.NotStable", "Source is not stable before copying: {0}", differences);

    public static LocalizedText InstabilityCopyVerification(string differences) =>
        Make("Engine.Instability.Verification", "Copy verification failed: {0}", differences);

    public static LocalizedText InstabilityMigrationSource(string differences) =>
        Make("Engine.Instability.Migration", "Source changed during migration: {0}", differences);

    public static LocalizedText MoreDifferences(int count) => Make("Engine.Instability.More", " (+{0} more differences)", Number(count));

    public static LocalizedText InstabilityStats(int mismatch, int missing, string changedEntries) =>
        Make("Engine.Instability.Stats", " | MismatchCount={0}; MissingCount={1}; changedEntries={2}. ", Number(mismatch), Number(missing), changedEntries);

    public static LocalizedText CauseStillChanging() =>
        Make("Engine.Instability.CauseStillChanging", "The source directory is still being modified; a second source snapshot changed again. ");

    public static LocalizedText CauseStable() =>
        Make("Engine.Instability.CauseStable", "The source directory changed during the copying window and is now stable again, so the destination no longer matches it. ");

    public static LocalizedText GuardAppearedHead() => Make("Engine.CopyTime.GuardAppeared", "Guard process appeared during copying: ");

    public static LocalizedText SourceChangedHead() => Make("Engine.CopyTime.SourceChanged", "Source changed during copying: ");

    public static LocalizedText CauseGuardRunning(string guard) =>
        Make("Engine.CopyTime.CauseGuard", "Guard '{0}' is running while Csaver is copying. ", guard);

    public static LocalizedText CauseStatisticsChanged(long filesBefore, long filesAfter, long bytesBefore, long bytesAfter) =>
        Make("Engine.CopyTime.CauseStats", "Source statistics changed during copying (files {0} -> {1}, bytes {2} -> {3}). ",
            Count(filesBefore), Count(filesAfter), Count(bytesBefore), Count(bytesAfter));

    public static LocalizedText CopyStopped() =>
        Make("Engine.CopyTime.Stopped", "Copying stopped before the cutover; no files were recopied and no difference was ignored. ");

    public static LocalizedText GuidanceEvidence() => Make("Engine.Guidance.Evidence",
        "This journal already contains snapshot evidence, so automatic recovery will be refused. Keep the source, destination, and journal intact and follow the user guide to resolve the transaction manually.");

    public static LocalizedText GuidanceGuardNamed(string guard) =>
        Make("Engine.Guidance.GuardNamed", "Close the application matching Guard '{0}', including its tray and background helpers. ", guard);

    public static LocalizedText GuidanceNoGuard() =>
        Make("Engine.Guidance.NoGuard", "Close every application writing to the source directory, including tray and background helpers. ");

    public static LocalizedText GuidanceSafeMode() => Make("Engine.Guidance.SafeMode",
        "If this keeps recurring, migrate in Windows Safe Mode, where third-party startup apps and background services are not loaded; the user guide gives detailed steps to enter and exit Safe Mode. This transaction has no snapshot evidence yet. Run Recover Incomplete Transaction, then Preview Migration and Run Migration again. Do not use Repair for a copy verification failure; Repair is for a broken Junction. The source was left intact and no Junction was created.");

    public static LocalizedText SourceLocked(string path, string detail) => Make("Engine.Error.SourceLocked",
        "Source file '{0}' is locked or unreadable: {1}. Close the application using this directory (for example Trae CN) before migrating.", path, detail);

    public static LocalizedText UnsafeReparseInSource(string path) => Make("Engine.Error.UnsafeReparseInSource",
        "Unsafe reparse point in source tree '{0}'. Migration refuses links even when TrustedReparsePoints lists them, because that setting only affects read-only preview. Remove the link, or set Disabled to true for this task.",
        path);

    public static LocalizedText StageFailed(string source, string stagePayload, string detail) =>
        Make("Engine.Error.StageFailed", "Cannot stage source '{0}' to '{1}': {2}. Close applications using the source directory before retrying.", source, stagePayload, detail);

    public static LocalizedText FinalJunctionInvalid() => Make("Engine.Error.FinalJunctionInvalid", "Final Junction validation failed.");

    public static LocalizedText FinalRepairJunctionInvalid() => Make("Engine.Error.FinalRepairJunctionInvalid", "Final repair Junction validation failed.");

    public static LocalizedText UnsafeReparseInRepairSource() => Make("Engine.Error.UnsafeReparseInRepairSource", "Unsafe reparse point in repair source.");

    public static LocalizedText CommitNotRecorded(string detail, string journalPath) => Make("Engine.Error.CommitNotRecorded",
        "The Junction is valid and was kept, but the commit could not be recorded: {0}. Inspect the journal at {1} before retrying.", detail, journalPath);

    public static LocalizedText ManifestWriteFailedMigration(string detail) => Make("Engine.Error.ManifestWriteFailedMigration",
        "the migration committed and the Junction is valid, but the manifest row could not be written: {0}. Rollback stays unavailable for this record.", detail);

    public static LocalizedText ManifestWriteFailedRepair(string detail) => Make("Engine.Error.ManifestWriteFailedRepair",
        "the repair committed and the Junction is valid, but the manifest row could not be written: {0}.", detail);

    public static LocalizedText StagedCopyNotRemoved(string detail, string stageParent) => Make("Engine.Error.StagedCopyNotRemoved",
        "The staged copy could not be removed: {0}. Close the application locking it, then delete '{1}' manually. The Junction is valid and was kept.", detail, stageParent);

    public static LocalizedText CopyFailed(string source, string destination, string detail, string retryDetail) => Make("Engine.Error.CopyFailed",
        "Cannot copy '{0}' to '{1}': {2}. A previous failed migration may have left read-only or restricted files in the destination; close applications using the destination and retry. Retry failed: {3}",
        source, destination, detail, retryDetail);

    public static LocalizedText DaclFailed(string destination, string detail) =>
        Make("Engine.Error.DaclFailed", "Cannot apply the source DACL to '{0}': {1}", destination, detail);

    public static LocalizedText DirectoryNotAccessible(string label, string detail) => label == "Destination"
        ? Make("Engine.Error.DestinationNotAccessible", "Destination directory is not accessible: {0}", detail)
        : Make("Engine.Error.SourceNotAccessible", "Source directory is not accessible: {0}", detail);

    public static LocalizedText SourceNotOrdinary() => Make("Engine.Error.SourceNotOrdinary",
        "Source must remain an accessible ordinary directory; Junctions and reparse points are refused.");

    public static LocalizedText DestinationNotOrdinary() => Make("Engine.Error.DestinationNotOrdinary",
        "Destination must be an accessible ordinary directory or safely absent; files and reparse points are refused.");

    public static LocalizedText DestinationIsFile() => Make("Engine.Error.DestinationIsFile", "Destination is an existing file; recovery is refused.");

    public static LocalizedText CStageExists(string path) => Make("Engine.Error.CStageExists", "C-stage payload exists at {0}; post-copy recovery is refused.", path);

    public static LocalizedText RecoveryContext(string journal, string source, string destination) =>
        Make("Engine.Error.RecoveryContext", "Journal={0}; Source={1}; Destination={2}; ", journal, source, destination);

    public static LocalizedText NoDataDeleted() => Make("Engine.Error.NoDataDeleted", " No data was deleted.");

    public static LocalizedText RecoveryStateInvalid(string state) =>
        Make("Engine.Error.RecoveryStateInvalid", "Only a RecoveryRequired journal can be recovered; current state is {0}.", state);

    public static LocalizedText RecoveryKindInvalid() => Make("Engine.Error.RecoveryKindInvalid", "Only a ForwardMigration journal can be recovered.");

    public static LocalizedText JournalMismatch() =>
        Make("Engine.Error.JournalMismatch", "Journal source or destination does not match the selected task.");

    public static LocalizedText JournalEvidence() => Make("Engine.Error.JournalEvidence",
        "Journal snapshot evidence indicates copying or cutover progressed; ambiguous/post-cutover recovery is refused.");

    public static LocalizedText SourceEqualsDestination() => Make("Engine.Error.SourceEqualsDestination", "Source and destination must be different.");

    public static LocalizedText UnsupportedOperation() => Make("Engine.Error.UnsupportedOperation", "Unsupported operation.");

    public static LocalizedText TaskSetChanged() => Make("Engine.Error.TaskSetChanged",
        "Resolved task set changed after the operation was prepared; refusing to continue.");

    public static LocalizedText NoTasksResolved() =>
        Make("Engine.Error.NoTasksResolved", "No selected tasks were resolved from the current configuration.");

    public static LocalizedText UnsupportedSchema() => Make("Engine.Error.UnsupportedSchema", "Unsupported request schema.");

    public static LocalizedText RequestIdentity() => Make("Engine.Error.RequestIdentity", "Request identity is incomplete.");

    public static LocalizedText ConfigPathOutside() =>
        Make("Engine.Error.ConfigPathOutside", "Configuration path is outside the portable workspace.");

    public static LocalizedText ConfigMissing() => Make("Engine.Error.ConfigMissing", "Configuration does not exist.");

    public static LocalizedText ConfigChanged() =>
        Make("Engine.Error.ConfigChanged", "Configuration changed after the operation was prepared.");

    public static LocalizedText NotAllowlisted() => Make("Engine.Error.NotAllowlisted", "Operation is not allowlisted.");

    public static LocalizedText NoRollbackSelected() =>
        Make("Engine.Error.NoRollbackSelected", "No eligible rollback records were selected.");

    public static LocalizedText GuardExpressionInvalid(string detail) =>
        Make("Engine.Error.GuardExpressionInvalid", "The recorded Guard expression is invalid: {0} Nothing was changed.", detail);

    public static LocalizedText RollbackJournalIdentity() => Make("Engine.Error.RollbackJournalIdentity",
        "Existing rollback journal identity does not match the authorized migration.");

    public static LocalizedText SourceDirectoryMismatch() => Make("Engine.Error.SourceDirectoryMismatch",
        "The source path holds a directory that does not match the destination, and no restore copy is staged. Nothing was replaced; inspect the source and destination folders.");

    public static LocalizedText DestinationChangedForRestore() => Make("Engine.Error.DestinationChangedForRestore",
        "The destination changed after it was copied for restore. Nothing was replaced; close the application and run the rollback again. ");

    public static LocalizedText SourceAndStagingBoth(string source, string staging) => Make("Engine.Error.SourceAndStagingBoth",
        "Both the source path and the rollback staging copy exist. Refusing to choose between them. Inspect '{0}' and '{1}'.", source, staging);

    public static LocalizedText RestoredSourceMissing(string source, string destination) => Make("Engine.Error.RestoredSourceMissing",
        "The restored source '{0}' is missing, so the former destination was not moved. Inspect '{1}' before retrying.", source, destination);

    public static LocalizedText QuarantineAmbiguous(string destinationPresent, string quarantinePresent, string destination, string quarantine) =>
        Make("Engine.Error.QuarantineAmbiguous", "The former destination cannot be quarantined safely (destination present: {0}; quarantine present: {1}). Inspect '{2}' and '{3}'.",
            destinationPresent, quarantinePresent, destination, quarantine);

    public static LocalizedText JunctionTargetMissing(string destination) =>
        Make("Engine.Error.JunctionTargetMissing", "Junction target does not exist: {0}", destination);

    public static LocalizedText JunctionPathIsFile() => Make("Engine.Error.JunctionPathIsFile", "Junction path is an existing file.");

    public static LocalizedText JunctionPathNotEmpty() =>
        Make("Engine.Error.JunctionPathNotEmpty", "Junction path must not exist or must be an empty ordinary directory.");

    public static LocalizedText JunctionCreateFailed() => Make("Engine.Error.JunctionCreateFailed", "Unable to create Junction reparse point.");

    public static LocalizedText JunctionNotProduced() =>
        Make("Engine.Error.JunctionNotProduced", "Junction creation did not produce the expected mount-point target.");

    public static LocalizedText JunctionDeleteRefused() =>
        Make("Engine.Error.JunctionDeleteRefused", "Refusing to delete a path that is not a Junction.");

    public static LocalizedText ReparseDataInvalid() => Make("Engine.Error.ReparseDataInvalid", "Invalid reparse data.");

    public static LocalizedText ReparseInspectFailed() => Make("Engine.Error.ReparseInspectFailed", "Unable to inspect reparse point.");

    public static LocalizedText PathOpenFailed(string path) => Make("Engine.Error.PathOpenFailed", "Unable to open path: {0}", path);

    public static LocalizedText UnsafeReparseEncountered(string relative) =>
        Make("Engine.Error.UnsafeReparseEncountered", "Unsafe reparse point encountered: {0}", relative);

    public static LocalizedText SelectedTasksMissing() => Make("Engine.Error.SelectedTasksMissing",
        "Some selected tasks are no longer in the configuration. Refresh the task list and try again.");

    public static LocalizedText DuplicateSources() =>
        Make("Engine.Error.DuplicateSources", "Resolved task set contains duplicate canonical sources.");

    public static LocalizedText DuplicateDestinations() =>
        Make("Engine.Error.DuplicateDestinations", "Resolved task set contains duplicate canonical destinations.");

    public static LocalizedText OverlappingPaths(string first, string second) =>
        Make("Engine.Error.OverlappingPaths", "Resolved task set contains overlapping paths: {0} and {1}.", first, second);

    public static LocalizedText UnresolvedVariable(string path) =>
        Make("Engine.Error.UnresolvedVariable", "Unresolved environment variable in path: {0}", path);

    public static LocalizedText PathNotAbsolute(string path) => Make("Engine.Error.PathNotAbsolute", "Path must be absolute: {0}", path);

    public static LocalizedText RootUnresolved(string taskId) => Make("Engine.Error.RootUnresolved", "Root cannot be resolved for {0}.", taskId);

    public static LocalizedText WildcardParentUnavailable() =>
        Make("Engine.Error.WildcardParentUnavailable", "Wildcard parent is unavailable.");

    public static LocalizedText WildcardNotFinal() => Make("Engine.Error.WildcardNotFinal", "Wildcards are final-component only.");

    public static LocalizedText WildcardNoMatches(string source) =>
        Make("Engine.Error.WildcardNoMatches", "Wildcard task has no matches: {0}", source);

    public static LocalizedText JournalExists(string path) => Make("Engine.Error.JournalExists", "Journal already exists: {0}", path);

    public static LocalizedText InvalidTransition(string from, string to) =>
        Make("Engine.Error.InvalidTransition", "Invalid journal transition: {0} -> {1}", from, to);

    public static LocalizedText JournalNotLoaded(string path) =>
        Make("Engine.Error.JournalNotLoaded", "Journal could not be loaded: {0}", path);

    public static LocalizedText JournalIdentityChanged() =>
        Make("Engine.Error.JournalIdentityChanged", "The selected journal identity changed; recovery is refused.");

    public static LocalizedText JournalNotReloaded(string path) =>
        Make("Engine.Error.JournalNotReloaded", "Recovered journal could not be reloaded: {0}", path);

    public static LocalizedText FileParentUnavailable() => Make("Engine.Error.FileParentUnavailable", "File parent is unavailable.");

    public static LocalizedText SavedConfigurationNotReloaded() =>
        Make("Engine.Error.SavedConfigurationNotReloaded", "The saved configuration could not be reloaded: ");

    // Progress. A stage is a catalog key, so the window shows it in the current language. Its English is the stage name.
    public static LocalizedText Stage(string stage) => new("Progress.Stage." + stage, stage, []);

    public static LocalizedText ExplainingProgress() =>
        Make("Engine.Progress.Explaining", "Resolving configuration without inspecting files or changing paths.");

    public static LocalizedText InspectingProgress() => Make("Engine.Progress.Inspecting", "Inspecting task safety and size.");

    public static LocalizedText RepairPlanProgress() => Make("Engine.Progress.RepairPlan", "Building a read-only repair plan.");

    public static LocalizedText RecoveringProgress() =>
        Make("Engine.Progress.Recovering", "Validating the pre-cutover journal without deleting data.");

    public static LocalizedText StabilizingProgress() =>
        Make("Engine.Progress.Stabilizing", "Waiting for the source to stop changing before copying.");

    public static LocalizedText CopyingProgress() => Make("Engine.Progress.Copying", "Copying without deleting destination-only data.");

    public static LocalizedText JunctionCutoverProgress() => Make("Engine.Progress.JunctionCutover", "Entering non-cancellable Junction cutover.");

    public static LocalizedText RepairCutoverProgress() => Make("Engine.Progress.RepairCutover", "Entering non-cancellable repair cutover.");

    public static LocalizedText RestoreStagingProgress() =>
        Make("Engine.Progress.RestoreStaging", "Copying the current destination to source-side staging.");

    public static LocalizedText RollbackCutoverProgress() => Make("Engine.Progress.RollbackCutover", "Entering non-cancellable rollback cutover.");

    // The count uses the current culture, as the engine's own "{copied:N0}" text always did.
    public static LocalizedText CopiedFiles(long count) => Make("Engine.Progress.CopiedFiles", "Copied {0} files", count.ToString("N0"));

    // Row details. Each English text is the sentence the engine has always written.
    public static LocalizedText AlreadyLinkedNoChanges() =>
        Make("Engine.Preview.AlreadyLinked", "Healthy Junction is already present; no changes required.");

    public static LocalizedText NoWarnings() => Make("Engine.Preview.NoWarnings", "; warnings=none");

    public static LocalizedText SourceDoesNotExist() => Make("Engine.Skip.SourceAbsent", "Source does not exist.");

    public static LocalizedText AlreadyLinkedSkipped() => Make("Engine.Skip.AlreadyLinked", "Healthy Junction is already present.");

    public static LocalizedText RepairSourceAbsent() => Make("Engine.Repair.SourceAbsent", "Source absent.");

    public static LocalizedText RepairHealthyJunction() => Make("Engine.Repair.HealthyJunction", "Healthy Junction.");

    public static LocalizedText UnsafeNonJunctionReparsePoint() =>
        Make("Engine.Repair.UnsafeReparsePoint", "Unsafe non-Junction reparse point.");

    public static LocalizedText RepairSourceUnavailable() => Make("Engine.Repair.SourceUnavailable", "Repair source is unavailable.");

    public static LocalizedText RepairConflictAborted() => Make("Engine.Repair.ConflictAborted", "Conflict encountered; no cutover performed.");

    public static LocalizedText NotAttemptedBatchStopped() => Make("Engine.Batch.NotAttempted",
        "Not attempted: an earlier task in this run stopped the batch. Resolve that task, then run again.");

    // One key=value field, such as "TaskId=alpha". The catalog translates the label and keeps the value.
    public static LocalizedText Field(string key, string label, string value) => new LocalizedText(key, label + "=" + value, [value]);

    public static LocalizedText ExplainState(bool disabled) => disabled
        ? new LocalizedText("Engine.Explain.State.Disabled", "State=Disabled", [])
        : new LocalizedText("Engine.Explain.State.Enabled", "State=Enabled", []);

    // Each flag names its catalog keys in full, so the catalog check sees every one of them.
    public static LocalizedText Flag(string name, bool value) => name switch
    {
        "Dynamic" => value ? new LocalizedText("Engine.Flag.Dynamic.Yes", "Dynamic=Yes", []) : new LocalizedText("Engine.Flag.Dynamic.No", "Dynamic=No", []),
        "BroadRootWarning" => value
            ? new LocalizedText("Engine.Flag.BroadRootWarning.Yes", "BroadRootWarning=Yes", [])
            : new LocalizedText("Engine.Flag.BroadRootWarning.No", "BroadRootWarning=No", []),
        "BroadRootAcknowledged" => value
            ? new LocalizedText("Engine.Flag.BroadRootAcknowledged.Yes", "BroadRootAcknowledged=Yes", [])
            : new LocalizedText("Engine.Flag.BroadRootAcknowledged.No", "BroadRootAcknowledged=No", []),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown flag."),
    };

    public static LocalizedText PathStateLabel() => new("Engine.Field.PathStateLabel", "PathState=", []);

    // A path state label such as Absent. The catalogs hold each label under "PathState.<label>".
    public static LocalizedText PathStateValue(string state) => new("PathState." + state, state, []);

    // Recovery.
    public static LocalizedText RecoveryNoMatch() => Make("Engine.Recovery.NoMatch",
        "Exactly one matching incomplete ForwardMigration journal is required; none was found.");

    public static LocalizedText RecoveryManyMatches(int count) => Make("Engine.Recovery.MultipleMatches",
        "Exactly one matching incomplete ForwardMigration journal is required; found {0}. Recovery was refused without changing data.", Number(count));

    public static LocalizedText RecoveredDetail(string journal, string source, string destination) => Make("Engine.Recovery.Recovered",
        "Journal={0}; Source={1}; Destination={2}; State=Recovered; LastError preserved; no source, destination, staging data, manifest, or journal was deleted. A fresh migration may now be prepared.",
        journal, source, destination);

    // Repair preview details.
    public static LocalizedText SourceStateLabel() => new("Engine.Field.SourceStateLabel", "SourceState=", []);

    public static LocalizedText Conflicts(int count) => Field("Engine.Field.Conflicts", "conflicts", Number(count));

    public static LocalizedText PolicyLabel() => new("Engine.Field.PolicyLabel", "policy=", []);

    // A repair policy name such as DestWins. The catalogs hold each name under "RepairPolicy.<name>".
    public static LocalizedText PolicyValue(RepairPolicy policy) => new("RepairPolicy." + policy, policy.ToString(), []);

    public static LocalizedText Archive(string path) => Field("Engine.Field.Archive", "archive", path);

    public static LocalizedText Backup(string path) => Field("Engine.Field.Backup", "backup", path);

    public static LocalizedText AbortOnConflict(bool abort) => abort
        ? new LocalizedText("Engine.Flag.AbortOnConflict.True", "abortOnConflict=True", [])
        : new LocalizedText("Engine.Flag.AbortOnConflict.False", "abortOnConflict=False", []);

    public static LocalizedText ConflictPathsNone() => new("Engine.Field.ConflictPathsNone", "conflictPaths=none", []);

    public static LocalizedText ConflictPaths(string paths) => Field("Engine.Field.ConflictPaths", "conflictPaths", paths);

    // Rollback.
    public static LocalizedText RollbackJournalRequired() =>
        Make("Engine.Rollback.JournalRequired", "A committed, non-retryable migration journal with a snapshot is required.");

    public static LocalizedText RollbackIdentityMismatch() =>
        Make("Engine.Rollback.IdentityMismatch", "History and journal identity does not match; rollback is blocked.");

    public static LocalizedText RollbackManifestMissing() => Make("Engine.Rollback.ManifestMissing", "The committed migration manifest is missing.");

    public static LocalizedText RollbackManifestRowMismatch() => Make("Engine.Rollback.ManifestRowMismatch",
        "The migration manifest does not contain exactly one committed row for this operation, task, source, and destination.");

    public static LocalizedText RollbackJunctionTargetChanged() =>
        Make("Engine.Rollback.JunctionTargetChanged", "Current Junction target does not match the authorized destination.");

    public static LocalizedText RollbackBroadRootAcknowledgement() =>
        Make("Engine.Rollback.BroadRootAcknowledgement", "Broad root requires explicit acknowledgement before rollback.");

    public static LocalizedText RollbackAuthorizedJunctionMismatch() =>
        Make("Engine.Rollback.AuthorizedJunctionMismatch", "Authorized Junction target mismatch.");

    public static LocalizedText RollbackDestinationMissing() =>
        Make("Engine.Rollback.DestinationMissing", "The migrated destination folder is missing. Nothing was changed.");

    public static LocalizedText RollbackEligible() => Make("Engine.Rollback.Eligible",
        "Rollback eligible. Run Rollback restores what the destination holds now to the source and keeps the former destination in quarantine. No changes made.");

    public static LocalizedText RollbackGuardRunning(string guard) => Make("Engine.Rollback.GuardRunning",
        "A guarded application ('{0}') is running. Close it, then run the rollback again. Nothing was changed.", guard);

    public static LocalizedText RollbackAlreadyCompleted() =>
        Make("Engine.Rollback.AlreadyCompleted", "Rollback already completed; former destination retained in quarantine.");

    public static LocalizedText RollbackSourceRestored() =>
        Make("Engine.Rollback.SourceRestored", "Source restored; former destination retained in quarantine.");

    // Operation lock and worker messages. The worker's request context stays in English: it lists identifiers and paths.
    public static LocalizedText OperationBusy() => Make("Engine.Lock.Busy",
        "Csaver could not start because another operation is running for this installation, or the operation lock is unavailable. Nothing was changed. Wait for the other operation to finish, then try again.");

    public static LocalizedText UacCancelled() => Make("Engine.Worker.UacCancelled", "UAC elevation was cancelled.");

    public static LocalizedText WorkerNotStarted(string detail) => Make("Engine.Worker.NotStarted", "Elevated worker could not be started: {0}", detail);

    public static LocalizedText WorkerMalformedFrame() => Make("Engine.Worker.MalformedFrame", "Elevated worker returned malformed IPC JSON.");

    public static LocalizedText WorkerEmptyFrame() => Make("Engine.Worker.EmptyFrame", "Elevated worker returned an empty IPC message.");

    public static LocalizedText WorkerPipeReadFailed(string detail) => Make("Engine.Worker.PipeReadFailed", "IPC pipe read failed: {0}", detail);

    public static LocalizedText WorkerPipeDisposed(string detail) =>
        Make("Engine.Worker.PipeDisposed", "IPC pipe was disposed while waiting for the terminal frame: {0}", detail);

    public static LocalizedText WorkerConnectTimedOut() =>
        Make("Engine.Worker.ConnectTimedOut", "Timed out waiting for the elevated worker to connect.");

    public static LocalizedText WorkerClosedBeforeTerminal() =>
        Make("Engine.Worker.ClosedBeforeTerminal", "The elevated worker closed the pipe before a terminal frame was read.");

    public static LocalizedText WorkerPipeNotOwned() =>
        Make("Engine.Worker.PipeNotOwned", "Could not connect to the pipe because it was not owned by the current user.");

    public static LocalizedText WorkerPipeUnavailable() => Make("Engine.Worker.PipeUnavailable", "The worker IPC pipe is unavailable.");

    public static LocalizedText WorkerDisconnected() => Make("Engine.Worker.DisconnectedDefault",
        "Elevated worker disconnected before a terminal result; filesystem state is unknown.");

    public static LocalizedText TerminalFrameNotDelivered() =>
        Make("Engine.Worker.TerminalFrameNotDelivered", "the terminal IPC frame was not delivered");

    public static LocalizedText RestoredPrefix() => Make("Engine.Worker.RestoredPrefix", " (restored from durable worker result; ");

    public static LocalizedText RestoredSuffix() => Make("Engine.Worker.RestoredSuffix", ".)");

    public static LocalizedText WorkerReturnedError() => Make("Engine.Worker.ReturnedError", "Elevated worker returned an error.");

    public static LocalizedText WorkerFailed(string detail) => Make("Engine.Worker.Failed", "Elevated worker failed: {0}", detail);

    public static LocalizedText NoTerminalResult() =>
        Make("Engine.Worker.NoTerminalResult", "No terminal worker result was delivered; filesystem state is unknown.");

    public static LocalizedText WorkerRequestEmpty() => Make("Engine.Worker.RequestEmpty", "Worker request JSON is empty.");

    public static LocalizedText WorkerRequestMalformed() => Make("Engine.Worker.RequestMalformed", "Worker request JSON is malformed.");

    public static LocalizedText WorkerNonceMissing() => Make("Engine.Worker.NonceMissing", "Worker request nonce is missing.");

    public static LocalizedText WorkerNonceMismatch() => Make("Engine.Worker.NonceMismatch", "Worker nonce mismatch.");

    public static LocalizedText WorkerArgumentMissing(string name) => Make("Engine.Worker.ArgumentMissing", "Missing worker argument: {0}", name);

    // Quarantine.
    public static LocalizedText StoredPathMismatch() =>
        Make("Engine.Quarantine.StoredPathMismatch", "StoredPath does not match the indexed payload path.");

    public static LocalizedText QuarantinePayloadMissing() => Make("Engine.Quarantine.PayloadMissing", "Quarantine payload is missing.");

    public static LocalizedText StabilitySample(int sample, int maxSamples) => Make("Engine.Progress.StabilitySample",
        "Waiting for the source to stop changing (sample {0}/{1}).", Number(sample), Number(maxSamples));

    public static LocalizedText LinkValidatedRepair() => Make("Engine.Repair.LinkValidated", "LinkValidated");

    public static LocalizedText BlockedByJournals(string journals) => Make("Engine.Migration.BlockedByJournals",
        "Blocked by incomplete forward migration journal(s): {0}. Resolve or recover the journal before retrying; no new migration transaction was started.", journals);

    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static LocalizedText Make(string key, string template, params string[] args) =>
        new(key, string.Format(CultureInfo.InvariantCulture, template, args), args);
}
