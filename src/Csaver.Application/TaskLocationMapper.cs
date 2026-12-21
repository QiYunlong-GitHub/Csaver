namespace Csaver.Application;

// Where a task's source folder is stored. Exactly one form is set: Root with Rel, or an absolute Source.
public sealed record TaskLocation(string? Root, string? Rel, string? Source);

// Maps a folder picked by the user to the fields the configuration already uses. A folder strictly inside one of the
// known roots is stored as Root plus Rel. The longest matching root wins, so a folder under AppData\Roaming maps to
// Roaming rather than Home. Any other folder, including a root itself, is stored as an absolute Source.
public static class TaskLocationMapper
{
    public static TaskLocation Map(string folder, IReadOnlyDictionary<string, string> roots)
    {
        var full = TaskResolver.ExpandPath(folder);
        string? bestRoot = null;
        string? bestBase = null;
        foreach (var (name, basePath) in roots)
        {
            if (string.IsNullOrWhiteSpace(basePath)) continue;
            var normalizedBase = TaskResolver.ExpandPath(basePath);
            if (!IsStrictlyInside(full, normalizedBase)) continue;
            if (bestBase is null || normalizedBase.Length > bestBase.Length)
            {
                bestRoot = name;
                bestBase = normalizedBase;
            }
        }

        return bestRoot is null || bestBase is null
            ? new TaskLocation(null, null, full)
            : new TaskLocation(bestRoot, Path.GetRelativePath(bestBase, full), null);
    }

    private static bool IsStrictlyInside(string folder, string basePath)
    {
        var prefix = basePath.EndsWith('\\') ? basePath : basePath + "\\";
        return folder.Length > prefix.Length && folder.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
