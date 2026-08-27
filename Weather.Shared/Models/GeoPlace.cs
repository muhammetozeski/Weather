using System.Text.Json.Serialization;

namespace Weather.Shared.Models;

/// <summary>
/// A named point on the map the app can show weather for.
/// </summary>
public sealed record GeoPlace
{
    public required string Name { get; init; }

    public string? Region { get; init; }

    public string? Country { get; init; }

    public string? CountryCode { get; init; }

    public required double Latitude { get; init; }

    public required double Longitude { get; init; }

    public string? TimeZone { get; init; }

    /// <summary>
    /// Stable key used for cache file names and for de-duplicating saved places.
    /// Rounded to ~1 km so the same city never produces two cache entries.
    /// </summary>
    [JsonIgnore]
    public string Key => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"{Latitude:0.00}_{Longitude:0.00}");

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            var tail = Region is { Length: > 0 } && !string.Equals(Region, Name, StringComparison.OrdinalIgnoreCase)
                ? Region
                : Country;

            return tail is { Length: > 0 } ? $"{Name}, {tail}" : Name;
        }
    }

    [JsonIgnore]
    public string FlagEmoji
    {
        get
        {
            if (CountryCode is not { Length: 2 })
            {
                return "\U0001F310";
            }

            var upper = CountryCode.ToUpperInvariant();
            return char.ConvertFromUtf32(0x1F1E6 + (upper[0] - 'A')) +
                   char.ConvertFromUtf32(0x1F1E6 + (upper[1] - 'A'));
        }
    }
}
