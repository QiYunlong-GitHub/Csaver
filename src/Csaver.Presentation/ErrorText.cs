using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// Error and problem text in the current language. The English text is the same text the engine and the configuration code
// have always written.
public static class ErrorText
{
    // The configuration problems, one after another, joined the way the English text joins them.
    public static string Problems(Localizer localizer, IReadOnlyList<LocalizedText> problems) =>
        ResultDetail.For(localizer, problems, string.Join(ValidationDetails.Separator, problems.Select(x => x.English)));

    // The message of an exception. An exception that carries its translatable parts is shown in the current language.
    public static string For(Localizer localizer, Exception ex) =>
        ResultDetail.For(localizer, EngineException.PartsOf(ex), ex.Message);
}
