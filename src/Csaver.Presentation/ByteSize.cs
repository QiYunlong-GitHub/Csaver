using System.Globalization;

namespace Csaver.Presentation;

public static class ByteSize
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    // Binary units, as Windows Explorer shows them. The unit names are the same in English and Chinese.
    public static string Format(long bytes)
    {
        double size = Math.Max(0, bytes);
        var index = 0;
        while (size >= 1024 && index < Units.Length - 1)
        {
            size /= 1024;
            index++;
        }
        return size.ToString(index == 0 ? "0" : "0.##", CultureInfo.InvariantCulture) + " " + Units[index];
    }
}
