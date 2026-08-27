using System.Globalization;

namespace Weather.Shared.Models;

public static class Formatting
{
    private static readonly string[] Compass =
        ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];

    public static string Temp(double value) =>
        Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    public static string Number(double value, int decimals = 0) =>
        value.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);

    public static string Direction(int degrees)
    {
        var index = (int)Math.Round(((degrees % 360) + 360) % 360 / 22.5, MidpointRounding.AwayFromZero) % 16;
        return Compass[index];
    }

    public static string DayName(DateOnly date, DateOnly today)
    {
        if (date == today)
        {
            return "Today";
        }

        return date == today.AddDays(1)
            ? "Tomorrow"
            : date.ToString("ddd", CultureInfo.InvariantCulture);
    }

    public static string ShortDate(DateOnly date) => date.ToString("d MMM", CultureInfo.InvariantCulture);

    public static string Hour(DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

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
}
