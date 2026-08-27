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

    public int CloudCover { get; init; }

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

    public double PrecipitationSum { get; init; }

    public int PrecipitationChance { get; init; }

    public double WindMax { get; init; }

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
}
