namespace Csaver.Core;

// The exceptions the engine throws keep their types and their English messages. Each one also carries the translatable
// parts of its message in Exception.Data. Joined in order with no separator, the parts are the English message.
public static class EngineException
{
    private const string PartsKey = "Csaver.LocalizedParts";

    public static IOException Io(Exception? inner, params LocalizedText[] parts) =>
        Attach(new IOException(Join(parts), inner), parts);

    public static InvalidOperationException Invalid(params LocalizedText[] parts) =>
        Attach(new InvalidOperationException(Join(parts)), parts);

    public static InvalidDataException BadData(Exception? inner, params LocalizedText[] parts) =>
        Attach(new InvalidDataException(Join(parts), inner), parts);

    public static UnauthorizedAccessException Denied(params LocalizedText[] parts) =>
        Attach(new UnauthorizedAccessException(Join(parts)), parts);

    // Stores the parts on an exception the caller has already created, for example one whose type has another constructor.
    public static T Attach<T>(T exception, params LocalizedText[] parts) where T : Exception
    {
        exception.Data[PartsKey] = parts;
        return exception;
    }

    // The translatable parts of an exception's message. Null when the engine did not write that message, such as an operating
    // system message that came through a catch block.
    public static IReadOnlyList<LocalizedText>? PartsOf(Exception exception) => exception.Data[PartsKey] as IReadOnlyList<LocalizedText>;

    // The text for a result message. An exception without a single translatable text shows its own message.
    public static LocalizedText MessageOf(Exception exception) =>
        PartsOf(exception) is { Count: 1 } parts ? parts[0] : LocalizedText.Plain(exception.Message);

    public static string Join(IEnumerable<LocalizedText> parts) => string.Concat(parts.Select(part => part.English));
}
