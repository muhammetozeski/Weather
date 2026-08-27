using System.Text.Json.Serialization;

namespace Weather.Shared.Models;

public enum TemperatureUnit
{
    Celsius,
    Fahrenheit
}

public enum WindUnit
{
    Kmh,
    Ms,
    Mph
}

/// <summary>User preferences, persisted as JSON through <see cref="Services.IAppStorage"/>.</summary>
public sealed class AppSettings
{
    public const int MaxOfflineDays = 30;

    public TemperatureUnit Temperature { get; set; } = TemperatureUnit.Celsius;

    public WindUnit Wind { get; set; } = WindUnit.Kmh;

    /// <summary>The place shown on the home screen.</summary>
    public GeoPlace? SelectedPlace { get; set; }

    /// <summary>Pinned places, in the order the user arranged them.</summary>
    public List<GeoPlace> SavedPlaces { get; set; } = [];

    /// <summary>Minutes between automatic background refreshes.</summary>
    public int RefreshIntervalMinutes { get; set; } = 30;

    /// <summary>Closing the window hides the app to the notification area instead of exiting.</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>How long cached forecasts stay usable while offline.</summary>
    public int OfflineDays { get; set; } = MaxOfflineDays;

    /// <summary>Try the device's own location provider before falling back to IP lookup.</summary>
    public bool UseDeviceLocation { get; set; } = true;

    [JsonIgnore]
    public string TemperatureSymbol => Temperature is TemperatureUnit.Fahrenheit ? "°F" : "°C";

    [JsonIgnore]
    public string WindSymbol => Wind switch
    {
        WindUnit.Ms => "m/s",
        WindUnit.Mph => "mph",
        _ => "km/h"
    };

    /// <summary>Open-Meteo query value for the temperature unit.</summary>
    [JsonIgnore]
    public string TemperatureApiUnit => Temperature is TemperatureUnit.Fahrenheit ? "fahrenheit" : "celsius";

    [JsonIgnore]
    public string WindApiUnit => Wind switch
    {
        WindUnit.Ms => "ms",
        WindUnit.Mph => "mph",
        _ => "kmh"
    };

    public AppSettings Clone() => new()
    {
        Temperature = Temperature,
        Wind = Wind,
        SelectedPlace = SelectedPlace,
        SavedPlaces = [.. SavedPlaces],
        RefreshIntervalMinutes = RefreshIntervalMinutes,
        CloseToTray = CloseToTray,
        OfflineDays = OfflineDays,
        UseDeviceLocation = UseDeviceLocation
    };
}
