namespace Weather.Shared.Models;

/// <summary>
/// The visual families the UI draws. Many WMO codes collapse into one of these.
/// </summary>
public enum Sky
{
    Clear,
    FewClouds,
    Cloudy,
    Overcast,
    Fog,
    Drizzle,
    Rain,
    Sleet,
    Snow,
    Thunder
}

/// <summary>
/// Maps WMO 4677 weather codes (what Open-Meteo returns) to a sky family,
/// a short label and a matching emoji.
/// </summary>
public static class SkyMap
{
    public static Sky ToSky(int wmoCode) => wmoCode switch
    {
        0 => Sky.Clear,
        1 => Sky.FewClouds,
        2 => Sky.Cloudy,
        3 => Sky.Overcast,
        45 or 48 => Sky.Fog,
        51 or 53 or 55 => Sky.Drizzle,
        56 or 57 or 66 or 67 => Sky.Sleet,
        61 or 63 or 65 or 80 or 81 or 82 => Sky.Rain,
        71 or 73 or 75 or 77 or 85 or 86 => Sky.Snow,
        95 or 96 or 99 => Sky.Thunder,
        _ => Sky.Cloudy
    };

    public static string Describe(int wmoCode) => wmoCode switch
    {
        0 => "Clear sky",
        1 => "Mainly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 => "Foggy",
        48 => "Rime fog",
        51 => "Light drizzle",
        53 => "Drizzle",
        55 => "Heavy drizzle",
        56 => "Freezing drizzle",
        57 => "Heavy freezing drizzle",
        61 => "Light rain",
        63 => "Rain",
        65 => "Heavy rain",
        66 => "Freezing rain",
        67 => "Heavy freezing rain",
        71 => "Light snow",
        73 => "Snow",
        75 => "Heavy snow",
        77 => "Snow grains",
        80 => "Light showers",
        81 => "Showers",
        82 => "Violent showers",
        85 => "Snow showers",
        86 => "Heavy snow showers",
        95 => "Thunderstorm",
        96 => "Thunderstorm with hail",
        99 => "Thunderstorm with heavy hail",
        _ => "Unknown"
    };

    /// <summary>A one-line, friendly take on the current sky. Purely cosmetic.</summary>
    public static string Mood(int wmoCode, bool isDay) => ToSky(wmoCode) switch
    {
        Sky.Clear => isDay ? "Not a cloud in sight!" : "Clear and starry tonight",
        Sky.FewClouds => "A few fluffy ones drifting by",
        Sky.Cloudy => "Clouds having a little meeting",
        Sky.Overcast => "The sky pulled a blanket over",
        Sky.Fog => "Everything is a bit dreamy",
        Sky.Drizzle => "Tiny drops, barely there",
        Sky.Rain => "Umbrella weather, cosy indoors",
        Sky.Sleet => "Slushy out there, watch your step",
        Sky.Snow => "Snowflakes are falling",
        Sky.Thunder => "The sky is grumbling",
        _ => "Weather is doing weather things"
    };

    public static string Emoji(int wmoCode, bool isDay) => ToSky(wmoCode) switch
    {
        Sky.Clear => isDay ? "☀️" : "\U0001F319",
        Sky.FewClouds => isDay ? "\U0001F324️" : "\U0001F319",
        Sky.Cloudy => "⛅",
        Sky.Overcast => "☁️",
        Sky.Fog => "\U0001F32B️",
        Sky.Drizzle => "\U0001F327️",
        Sky.Rain => "\U0001F327️",
        Sky.Sleet => "\U0001F328️",
        Sky.Snow => "❄️",
        Sky.Thunder => "⛈️",
        _ => "☁️"
    };
}
