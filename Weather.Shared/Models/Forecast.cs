using System.Text.Json.Serialization;

namespace Weather.Shared.Models;

/// <summary>Conditions right now.</summary>
public sealed record CurrentConditions
{
    public DateTime ObservedAt { get; init; }

    public double Temperature { get; init; }

    public double FeelsLike { get; init; }

    public int Humidity { get; init; }

    public double WindSpeed { get; init; }

    public int WindDirection { get; init; }

    public double Precipitation { get; init; }

    public double PressureHpa { get; init; }

    public int WeatherCode { get; init; }

    public bool IsDay { get; init; }

    [JsonIgnore]
    public Sky Sky => SkyMap.ToSky(WeatherCode);

    [JsonIgnore]
    public string Description => SkyMap.Describe(WeatherCode);

    [JsonIgnore]
    public string Mood => SkyMap.Mood(WeatherCode, IsDay);
}

/// <summary>One day in the multi-day outlook.</summary>
public sealed record DayForecast
{
    public DateOnly Date { get; init; }

    public double Max { get; init; }

    public double Min { get; init; }

    public int WeatherCode { get; init; }

    public int PrecipitationChance { get; init; }

    public double UvIndexMax { get; init; }

    public TimeOnly? Sunrise { get; init; }

    public TimeOnly? Sunset { get; init; }

    [JsonIgnore]
    public Sky Sky => SkyMap.ToSky(WeatherCode);

    [JsonIgnore]
    public string Description => SkyMap.Describe(WeatherCode);
}

/// <summary>One hour in the short-term outlook.</summary>
public sealed record HourForecast
{
    public DateTime Time { get; init; }

    public double Temperature { get; init; }

    public int WeatherCode { get; init; }

    public int PrecipitationChance { get; init; }

    public bool IsDay { get; init; }

    [JsonIgnore]
    public Sky Sky => SkyMap.ToSky(WeatherCode);
}

/// <summary>Everything the UI needs for one place, in one serialisable blob.</summary>
public sealed record Forecast
{
    public required GeoPlace Place { get; init; }

    public required CurrentConditions Current { get; init; }

    public IReadOnlyList<DayForecast> Days { get; init; } = [];

    public IReadOnlyList<HourForecast> Hours { get; init; } = [];

    public string TemperatureUnit { get; init; } = "°C";

    public string WindUnit { get; init; } = "km/h";

    /// <summary>UTC instant the data actually came off the network.</summary>
    public DateTimeOffset FetchedAt { get; init; }

    /// <summary>Local-time offset of the place, so "now" can be rendered correctly.</summary>
    public TimeSpan UtcOffset { get; init; }

    /// <summary>The current moment in the place's own time zone.</summary>
    [JsonIgnore]
    public DateTimeOffset LocalNow => DateTimeOffset.UtcNow.ToOffset(UtcOffset);

    /// <summary>
    /// The days that have not happened yet. A forecast served from cache still covers the
    /// days between the fetch and now, and those must not be drawn as an outlook: three days
    /// offline turns a seven-day forecast into a four-day one, not a seven-day one with three
    /// stale rows at the top.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<DayForecast> UpcomingDays
    {
        get
        {
            var today = DateOnly.FromDateTime(LocalNow.Date);
            return [.. Days.Where(d => d.Date >= today)];
        }
    }

    /// <summary>The hours still ahead, including the one in progress.</summary>
    [JsonIgnore]
    public IReadOnlyList<HourForecast> UpcomingHours
    {
        get
        {
            var currentHour = LocalNow.DateTime.Date.AddHours(LocalNow.Hour);
            return [.. Hours.Where(h => h.Time >= currentHour)];
        }
    }

    /// <summary>The entry for the place's today, or null once the saved outlook has run out.</summary>
    [JsonIgnore]
    public DayForecast? TodayEntry
    {
        get
        {
            var today = DateOnly.FromDateTime(LocalNow.Date);
            return Days.FirstOrDefault(d => d.Date == today);
        }
    }

    /// <summary>True once every saved day is in the past — the reading is all that is left.</summary>
    [JsonIgnore]
    public bool OutlookExhausted => UpcomingDays.Count == 0;

    /// <summary>
    /// Daylight at the place right now, rather than at the moment the reading was taken.
    /// A three-day-old <c>is_day</c> flag would paint a night sky in broad daylight.
    /// </summary>
    [JsonIgnore]
    public bool IsDayNow
    {
        get
        {
            var now = LocalNow;

            if (TodayEntry is { Sunrise: { } sunrise, Sunset: { } sunset })
            {
                var time = TimeOnly.FromDateTime(now.DateTime);
                return time >= sunrise && time < sunset;
            }

            return now.Hour is >= 6 and < 20;
        }
    }
}
