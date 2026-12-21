namespace Csaver.Core;

// A message the engine writes in English, with the key and arguments a translation needs. The English text
// is what logs, the journal, and history keep. Other languages format the template stored under Key with Args.
public sealed record LocalizedText(string Key, string English, IReadOnlyList<string> Args)
{
    public static LocalizedText Plain(string english) => new(string.Empty, english, []);

    public override string ToString() => English;
}
