using System.Globalization;

namespace Earshot.Core;

public static class Durations
{
    /// <summary>
    /// A meeting's length as people read it: "05:07" under an hour, "1:02:03" from an hour on (the hours keep counting
    /// past a day). A negative length (a clock that moved back) reads as its size.
    /// </summary>
    public static string Short(TimeSpan time)
    {
        time = time.Duration();
        return time.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{time.Minutes:00}:{time.Seconds:00}");
    }
}
