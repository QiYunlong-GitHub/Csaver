using Csaver.Core;

namespace Csaver.Presentation;

public enum StatusTone { Neutral, Success, Attention, Failure }

// Turns status codes and operation summaries into text for the current language. The code stays in brackets
// after the name, because the documentation and the logs refer to codes.
public sealed class StatusPresenter(Localizer localizer)
{
    private static readonly HashSet<string> SuccessCodes = new(StringComparer.Ordinal)
    {
        "OK", "COMPLETED", "RECOVERED", "SKIP_ALREADY_LINK", "REPAIR_MERGED", "REPAIR_MIGRATED",
        "REPAIR_OK_HEALTHY", "REPAIR_PLAN_HEALTHY", "REPAIR_REPOINTED", "REPAIR_RELINK_EMPTY"
    };

    private static readonly HashSet<string> AttentionCodes = new(StringComparer.Ordinal)
    {
        "COMMITTED_WITH_STAGING", "REPAIR_COMMITTED_WITH_STAGING", "FAIL_MANIFEST", "SKIP_ABSENT",
        "REPAIR_SKIP_ABSENT", "REPAIR_SKIP_NOT_DIR", "SKIP_BUSY", "NOT_ATTEMPTED", "ROLLBACK_BLOCKED"
    };

    private static readonly HashSet<string> FailureCodes = new(StringComparer.Ordinal)
    {
        "PREFLIGHT_FAILED", "RECOVERY_REFUSED", "REPAIR_NEEDS_REVIEW", "REPAIR_ABORTED",
        "FAILED_AMBIGUOUS", "FAILED_INCOMPLETE", "STATE_UNKNOWN"
    };

    // The name in the current language, then the code in brackets, e.g. "Migrated (OK)" or "已迁移 (OK)".
    // A code without a label is shown as it is.
    public string Label(string? code)
    {
        var value = (code ?? string.Empty).Trim();
        if (value.Length == 0) return string.Empty;
        var name = localizer.DisplayCode(value, "Status");
        return string.Equals(name, value, StringComparison.Ordinal) ? value : $"{name} ({value})";
    }

    public StatusTone Tone(string? code)
    {
        var value = (code ?? string.Empty).Trim();
        if (SuccessCodes.Contains(value)) return StatusTone.Success;
        if (AttentionCodes.Contains(value)) return StatusTone.Attention;
        if (value.StartsWith("FAIL", StringComparison.Ordinal) || FailureCodes.Contains(value)) return StatusTone.Failure;
        return StatusTone.Neutral;
    }

    // The operation summary in the current language. A result without a translatable summary shows its Message.
    public string Message(OperationResult result) =>
        result.MessageParts is { } parts ? ResultDetail.For(localizer, parts, result.Message)
        : result.MessageText is { } text ? localizer.Text(text)
        : result.Message;

    // One line for the output log: status label, source, destination, and detail.
    public string Line(OperationTaskResult row) => $"{Label(row.Status)}: {row.Source} → {row.Destination} | {row.Detail}";
}
