using Csaver.Core;

namespace Csaver.Application;

// The text the engine builds from validation issues. Detail joins the English messages with Separator. The parts keep
// each message with its key and arguments, so another language can format the same issues.
public static class ValidationDetails
{
    public const string Separator = "; ";

    public static string English(IEnumerable<ValidationIssue> issues) =>
        string.Join(Separator, issues.Select(x => x.Message));

    public static IReadOnlyList<LocalizedText> Parts(IEnumerable<ValidationIssue> issues) =>
        issues.Select(x => new LocalizedText("Issue." + x.Code, x.Message, x.Args ?? Array.Empty<string>())).ToList();
}
