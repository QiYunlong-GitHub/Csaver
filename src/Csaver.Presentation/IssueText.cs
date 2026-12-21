using Csaver.Core;

namespace Csaver.Presentation;

// Text for a validation issue. The Issue.<Code> entry formats the issue's arguments. An argument that names an
// Issue.Token.<word> entry is replaced by that entry, so words such as "Source" are translated too. An issue without an
// entry, or whose arguments do not fit its entry, shows the English message the engine wrote.
public static class IssueText
{
    public static string For(Localizer localizer, ValidationIssue issue) =>
        Format(localizer, "Issue." + issue.Code, issue.Args, issue.Message);

    // The same rule for an issue that was stored as parts: key is its Issue.<Code> entry, args its arguments, and english its message.
    public static string Format(Localizer localizer, string key, IReadOnlyList<string>? args, string english)
    {
        if (!localizer.TryGet(key, out _)) return english;
        var arguments = (args ?? Array.Empty<string>())
            .Select(arg => localizer.TryGet("Issue.Token." + arg, out var word) ? word : arg)
            .Cast<object?>()
            .ToArray();
        try { return localizer.Format(key, arguments); }
        catch (FormatException) { return english; }
    }
}
