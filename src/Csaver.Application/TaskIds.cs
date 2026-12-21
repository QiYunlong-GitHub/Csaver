using System.Text;

namespace Csaver.Application;

// Task IDs and default groups for tasks that the user adds from a folder.
public static class TaskIds
{
    // Letters and digits of the name, in lower case. Any other run of characters becomes one dash. The result is never
    // empty: a name with no usable characters becomes "task".
    public static string FromFolderName(string? name)
    {
        var builder = new StringBuilder();
        foreach (var c in (name ?? string.Empty).Trim())
        {
            if (char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }
        var slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "task" : slug;
    }

    // The preferred ID when no task uses it. Otherwise the first free suffix "-2", "-3", and so on. Case is ignored.
    public static string Unique(string preferred, IEnumerable<string> taken)
    {
        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(preferred)) return preferred;
        for (var index = 2; ; index++)
        {
            var candidate = $"{preferred}-{index}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    // A task's group is the name of its folder. A drive root has no name, so it becomes "Custom".
    public static string GroupFor(string folder)
    {
        var trimmed = folder.TrimEnd('\\', '/');
        if (trimmed.Length == 0 || trimmed.EndsWith(':')) return "Custom";
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrWhiteSpace(name) ? "Custom" : name;
    }
}
