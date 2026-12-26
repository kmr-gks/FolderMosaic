using System.Globalization;

namespace FolderMosaic.Core;

public static class ValueFormatter
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

    /// <summary>Formats a size like Explorer does, with 1 KB = 1024 bytes.</summary>
    public static string FormatSize(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // 1023.96 KB would round to "1,024.0 KB".
        if (unit > 0 && unit < Units.Length - 1 && Math.Round(value, 1) >= 1024)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString(unit == 0 ? "N0" : "N1", CultureInfo.CurrentCulture) + " " + Units[unit];
    }

    public static string FormatCount(long count) => count.ToString("N0", CultureInfo.CurrentCulture);

    public static string Format(long value, FolderMetric metric) =>
        metric is FolderMetric.Size or FolderMetric.PhysicalSize ? FormatSize(value) : FormatCount(value);
}
