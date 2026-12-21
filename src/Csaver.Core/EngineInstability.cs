namespace Csaver.Core;

// The stage at which a source snapshot stopped matching. The stage chooses the first words of the message.
public enum InstabilityStage { NotStable, CopyVerification, MigrationSource }

// Messages the engine writes when the source changes during a migration. Each message is a list of parts. The English
// message is the parts joined without a separator, and another language translates each part in turn.
public static class EngineInstability
{
    public static IReadOnlyList<LocalizedText> SourceInstability(InstabilityStage stage, ResolvedMigrationTask task, SnapshotComparison comparison,
        bool sourceStillChanging, bool snapshotEvidence)
    {
        var differences = string.Join("; ", comparison.Details.Take(5));
        var changedEntries = string.Join(", ", comparison.Details
            .Select(x => x.Contains(':') ? x[(x.LastIndexOf(':') + 1)..].Trim() : x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5));
        var parts = new List<LocalizedText>
        {
            stage switch
            {
                InstabilityStage.NotStable => EngineText.InstabilityNotStable(differences),
                InstabilityStage.CopyVerification => EngineText.InstabilityCopyVerification(differences),
                _ => EngineText.InstabilityMigrationSource(differences),
            },
        };
        if (comparison.Details.Count > 5) parts.Add(EngineText.MoreDifferences(comparison.Details.Count - 5));
        parts.Add(EngineText.InstabilityStats(comparison.MismatchCount, comparison.MissingCount, changedEntries));
        parts.Add(sourceStillChanging ? EngineText.CauseStillChanging() : EngineText.CauseStable());
        if (snapshotEvidence) parts.Add(EngineText.GuidanceEvidence());
        else parts.AddRange(Guidance(task.Guard));
        return parts;
    }

    // Copy-time messages. The check runs while the source is copied, and the copy stops before the cutover.
    public static IReadOnlyList<LocalizedText> GuardAppearedDuringCopy(string guard) =>
        CopyTime(EngineText.GuardAppearedHead(), EngineText.CauseGuardRunning(guard), guard);

    public static IReadOnlyList<LocalizedText> SourceChangedDuringCopy(string guard, long filesBefore, long filesAfter, long bytesBefore, long bytesAfter) =>
        CopyTime(EngineText.SourceChangedHead(), EngineText.CauseStatisticsChanged(filesBefore, filesAfter, bytesBefore, bytesAfter), guard);

    private static IReadOnlyList<LocalizedText> CopyTime(LocalizedText head, LocalizedText cause, string guard)
    {
        var parts = new List<LocalizedText> { head, cause, EngineText.CopyStopped() };
        parts.AddRange(Guidance(guard));
        return parts;
    }

    private static List<LocalizedText> Guidance(string guard)
    {
        var guidance = new List<LocalizedText>();
        guidance.Add(string.IsNullOrWhiteSpace(guard) ? EngineText.GuidanceNoGuard() : EngineText.GuidanceGuardNamed(guard));
        guidance.Add(EngineText.GuidanceSafeMode());
        return guidance;
    }
}
