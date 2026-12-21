using Csaver.Core;

namespace Csaver.Application;

// The state of a task's source path, using the same labels the engine reports. Each label has a "PathState.<label>"
// entry in the catalogs.
public static class PathStates
{
    public static string Describe(JunctionInfo info, string destination)
    {
        if (!info.Exists) return "Absent";
        if (!info.IsDirectory) return "File";
        if (!info.IsReparsePoint) return "Directory";
        if (!info.IsJunction) return "UnsafeReparse";
        return SamePath(info.Target, destination) ? "HealthyJunction" : "WrongJunction";
    }

    private static bool SamePath(string? left, string right)
    {
        if (string.IsNullOrWhiteSpace(left)) return false;
        try
        {
            return Path.GetFullPath(left).TrimEnd('\\', '/').Equals(Path.GetFullPath(right).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
