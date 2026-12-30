using System.Globalization;
using System.Text.RegularExpressions;

namespace BatteryInspector.Core.Insight;

/// <summary>Writes numbers the way people say them.</summary>
public static partial class Words
{
    /// <summary>Watts without decimals, except for the tiny ones that would otherwise all read "0 W" or "1 W".</summary>
    public static string Watts(double watts) => $"{WattNumber(watts)} W";

    public static string Watts(WattRange range) => $"{WattNumber(range.Low)} to {Watts(range.High)}";

    public static string WattHours(double wattHours) => string.Create(CultureInfo.CurrentCulture, $"{wattHours:0.0} Wh");

    public static string Percent(double percent) => string.Create(CultureInfo.CurrentCulture, $"{percent:0}%");

    /// <summary>Exactly how long something took.</summary>
    public static string Duration(TimeSpan time)
    {
        var minutes = (long)Math.Round(time.TotalMinutes);
        return minutes switch
        {
            < 1 => "less than a minute",
            < 60 => $"{minutes} min",
            < 24 * 60 => Join(minutes / 60, "h", minutes % 60, "min"),
            _ => Join(minutes / 1440, minutes < 2880 ? "day" : "days", minutes % 1440 / 60, "h"),
        };

        static string Join(long big, string bigUnit, long small, string smallUnit) =>
            small == 0 ? $"{big} {bigUnit}" : $"{big} {bigUnit} {small} {smallUnit}";
    }

    /// <summary>How long something will take. It is a guess, so it is rounded to look like one.</summary>
    public static string About(TimeSpan time)
    {
        double step = time.TotalMinutes switch { < 10 => 1, < 180 => 5, _ => 15 };
        return time.TotalHours >= 48 ? "more than 2 days"
            : time.TotalMinutes < 2 ? "a minute"
            : $"about {Duration(TimeSpan.FromMinutes(Math.Round(time.TotalMinutes / step) * step))}";
    }

    /// <summary>Keeps a number and its unit on the same line, and the two parts of "USB-C" too.</summary>
    public static string KeepTogether(string text) => BeforeUnit().Replace(text, "\u00A0").Replace("USB-C", "USB\u2011C");

    [GeneratedRegex(@"(?<=\d) (?=(W|Wh|V|h|min|days?)\b)")]
    private static partial Regex BeforeUnit();

    private static string WattNumber(double watts)
    {
        double size = Math.Abs(watts);
        string number = size.ToString(size is >= 0.05 and < 1.95 ? "0.#" : "0", CultureInfo.CurrentCulture);
        return watts < 0 && number != "0" ? $"\u2212{number}" : number;
    }
}
