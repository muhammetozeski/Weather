using System.Globalization;

namespace Weather.Shared.Models;

public static class Formatting
{
    private static readonly string[] Compass =
        ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];

    /// <summary>
    /// Numbers destined for a CSS declaration. Always invariant: a Turkish decimal comma in
    /// <c>width:12,5%</c> is not a valid length and the rule is dropped.
    /// </summary>
    public static string Css(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Numbers the user reads, in their own number format.</summary>
    public static string Number(double value, int decimals = 0) =>
        value.ToString("0." + new string('#', decimals), CultureInfo.CurrentCulture);

    public static string Temp(double value) =>
        Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.CurrentCulture);

    public static string Direction(int degrees)
    {
        var index = (int)Math.Round(((degrees % 360) + 360) % 360 / 22.5, MidpointRounding.AwayFromZero) % 16;
        return Compass[index];
    }

    /// <summary>Weekday label, in the operating system's language.</summary>
    public static string DayName(DateOnly date, DateOnly today)
    {
        if (date == today)
        {
            return "Today";
        }

        return date == today.AddDays(1)
            ? "Tomorrow"
            : Capitalise(date.ToString("ddd", CultureInfo.CurrentCulture));
    }

    public static string ShortDate(DateOnly date) =>
        date.ToString("d MMM", CultureInfo.CurrentCulture);

    public static string Hour(DateTime time) =>
        time.ToString("HH:mm", CultureInfo.CurrentCulture);

    /// <summary>Days of offline coverage still left for a cached forecast.</summary>
    public static int OfflineDaysLeft(TimeSpan age, int windowDays) =>
        Math.Max(0, (int)Math.Ceiling(windowDays - age.TotalDays));

    public static string UvLabel(double uv) => uv switch
    {
        < 3 => "Low",
        < 6 => "Moderate",
        < 8 => "High",
        < 11 => "Very high",
        _ => "Extreme"
    };

    /// <summary>Several languages give lowercase abbreviations; the list reads better capitalised.</summary>
    private static string Capitalise(string value) =>
        value.Length == 0
            ? value
            : string.Concat(value[..1].ToUpper(CultureInfo.CurrentCulture), value[1..]);
}
