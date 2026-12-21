using System.Globalization;
using System.Windows.Data;

namespace Csaver.App;

// History keeps UTC DateTimeOffset values for stable filenames, sorting, rollback
// authorization, and CSV exchange. Only the History grid renders them as local time.
public sealed class LocalTimeConverter : IValueConverter
{
    private const string DisplayFormat = "yyyy-MM-dd HH:mm:ss";

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        try
        {
            return value switch
            {
                DateTimeOffset offset => offset.ToLocalTime().ToString(DisplayFormat, CultureInfo.InvariantCulture),
                DateTime dateTime => dateTime.ToLocalTime().ToString(DisplayFormat, CultureInfo.InvariantCulture),
                _ => value?.ToString() ?? string.Empty
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            // Imported manifests may carry DateTimeOffset.MinValue, which cannot be
            // shifted into every local time zone. Show the stored value instead.
            return value is DateTimeOffset offset
                ? offset.ToString(DisplayFormat, CultureInfo.InvariantCulture)
                : value?.ToString() ?? string.Empty;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("History timestamps are read-only.");
}
