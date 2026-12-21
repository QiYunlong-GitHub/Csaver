namespace Csaver.Presentation;

// Every status code the engine writes to OperationTaskResult.Status. Each code needs a "Status.<code>" label in
// both catalogs. StatusCatalogTests also requires every status literal in the Windows engine source to appear here.
public static class StatusCodes
{
    public static readonly IReadOnlyList<string> All =
    [
        "PLAN", "SKIP_ALREADY_LINK", "PREFLIGHT_FAILED", "SKIP_ABSENT", "OK", "COMMITTED_WITH_STAGING",
        "FAIL_MANIFEST", "FAIL_TRANSACTION", "FAIL_POST_CUTOVER", "NOT_ATTEMPTED", "CONFIGURED", "DISABLED",
        "REPAIR_PLAN", "REPAIR_PLAN_HEALTHY", "REPAIR_SKIP_ABSENT", "REPAIR_OK_HEALTHY", "REPAIR_NEEDS_REVIEW",
        "REPAIR_ABORTED", "REPAIR_MERGED", "REPAIR_COMMITTED_WITH_STAGING", "RECOVERED", "RECOVERY_REFUSED",
        "ROLLBACK_CANDIDATE", "ROLLBACK_BLOCKED", "FAILED_AMBIGUOUS", "FAILED_INCOMPLETE", "COMPLETED", "STATE_UNKNOWN",
        "FAIL_ACCESS_DENIED", "FAIL_UNSAFE_REPARSE", "FAIL_INCOMPLETE", "FAIL_AUDIT_COMMIT", "SKIP_BUSY",
        "REPAIR_PLAN_REPOINT", "REPAIR_REPOINTED", "FAIL_REPOINT", "FAIL_TARGET_MISSING", "REPAIR_SKIP_NOT_DIR",
        "REPAIR_PLAN_MIGRATE", "REPAIR_MIGRATED", "FAIL_REPAIR_MIGRATE", "REPAIR_PLAN_RELINK", "REPAIR_RELINK_EMPTY",
        "FAIL_RELINK", "REPAIR_PLAN_MERGE", "FAIL_MERGE", "FAIL_AFTER_MERGE"
    ];
}
