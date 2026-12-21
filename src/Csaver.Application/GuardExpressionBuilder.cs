using System.Text.RegularExpressions;

namespace Csaver.Application;

// The result of building a Guard pattern. Error is a stable code (GuardExpressionBuilder.InvalidExpression or Empty)
// that the presentation layer translates.
public sealed record GuardBuild(bool IsValid, string Expression, string? Error);

// Builds a Guard pattern from running program names. A Guard is a regular expression matched without regard to case
// against process names (see TaskInspectionService.IsBusy). Program names are escaped, so "." matches a literal dot.
// Alternatives that are already present, ignoring case, are not repeated. Empty alternatives are dropped, because an
// empty alternative matches every process and would block every task.
public static class GuardExpressionBuilder
{
    public const string InvalidExpression = "InvalidExpression";
    public const string Empty = "Empty";

    public static string Escape(string programName) => Regex.Escape(programName.Trim());

    public static bool IsValid(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // The existing pattern keeps its own text. Each program name is escaped and appended when it is not already there.
    public static GuardBuild Build(string? existing, IEnumerable<string> programNames)
    {
        var current = (existing ?? string.Empty).Trim();
        if (current.Length > 0 && !IsValid(current)) return new GuardBuild(false, current, InvalidExpression);

        var alternatives = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var alternative in SplitAlternatives(current))
            if (!string.IsNullOrWhiteSpace(alternative) && seen.Add(alternative)) alternatives.Add(alternative);
        foreach (var name in programNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var escaped = Escape(name);
            if (seen.Add(escaped)) alternatives.Add(escaped);
        }

        if (alternatives.Count == 0) return new GuardBuild(false, string.Empty, Empty);
        var expression = string.Join('|', alternatives);
        return IsValid(expression)
            ? new GuardBuild(true, expression, null)
            : new GuardBuild(false, expression, InvalidExpression);
    }

    // Splits on the "|" that are not escaped and not inside parentheses or a character class.
    private static List<string> SplitAlternatives(string pattern)
    {
        var parts = new List<string>();
        var depth = 0;
        var inClass = false;
        var start = 0;
        for (var index = 0; index < pattern.Length; index++)
        {
            var c = pattern[index];
            if (c == '\\')
            {
                index++;
                continue;
            }
            if (inClass)
            {
                if (c == ']') inClass = false;
                continue;
            }
            switch (c)
            {
                case '[': inClass = true; break;
                case '(': depth++; break;
                case ')': depth--; break;
                case '|' when depth == 0:
                    parts.Add(pattern[start..index]);
                    start = index + 1;
                    break;
            }
        }
        parts.Add(pattern[start..]);
        return parts;
    }
}
