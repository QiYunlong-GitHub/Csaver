using Csaver.Core;

namespace Csaver.Application;

// Whether a configured task is migrated now: one of its resolved sources is a Junction to its destination. Only entries
// of this task count. The resolver also adds discovered tasks that are not in the file, and they must not affect it.
public static class TaskMigrationStatus
{
    public static bool IsMigrated(MigrationTaskDefinition task, string? destinationRoot, TaskResolver resolver, IJunctionService junctions)
    {
        var single = new MigrationConfiguration { DestRoot = destinationRoot, Tasks = [task] };
        List<ResolvedMigrationTask> resolved;
        try
        {
            resolved = resolver.Resolve(single);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or IOException or NotSupportedException)
        {
            return false;
        }

        foreach (var entry in resolved.Where(x => string.Equals(x.TaskId, task.TaskId, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (PathStates.Describe(junctions.Inspect(entry.Source), entry.Destination) == "HealthyJunction") return true;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // An unreadable source is not treated as migrated.
            }
        }
        return false;
    }
}
