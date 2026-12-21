using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// The detail text of an operation result, a history record, a migration outcome, or a notice, in the current language. The
// parts are used only while they say what the English text says. A later change to the text, such as a rollback reason,
// leaves the old parts behind, and then the English text is shown. The English join that equals the text decides how the
// translated parts are joined: "; " for an issue list, a new line for a list of problems, and nothing for one engine message.
public static class ResultDetail
{
    public static string For(Localizer localizer, IReadOnlyList<LocalizedText>? parts, string detail)
    {
        if (parts is null || parts.Count == 0) return detail;
        if (string.Equals(localizer.CultureName, LocalizationCatalog.English, StringComparison.OrdinalIgnoreCase)) return detail;
        if (Matches(parts, ValidationDetails.Separator, detail))
            return string.Join(localizer["Detail.Separator"], parts.Select(part => Translate(localizer, part)));
        if (Matches(parts, Environment.NewLine, detail))
            return string.Join(Environment.NewLine, parts.Select(part => Translate(localizer, part)));
        if (Matches(parts, string.Empty, detail))
            return string.Concat(parts.Select(part => Translate(localizer, part)));
        return detail;
    }

    private static bool Matches(IReadOnlyList<LocalizedText> parts, string separator, string detail) =>
        string.Equals(string.Join(separator, parts.Select(x => x.English)), detail, StringComparison.Ordinal);

    private static string Translate(Localizer localizer, LocalizedText part) =>
        part.Key.StartsWith("Issue.", StringComparison.Ordinal)
            ? IssueText.Format(localizer, part.Key, part.Args, part.English)
            : localizer.Text(part);
}
