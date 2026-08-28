using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Weather.Shared.Models;

namespace Weather.Shared.Services;

/// <summary>
/// Works out which place to show on first run. Order: the device's own location provider,
/// then keyless IP lookup services, then the last place remembered on disk, then a
/// hard-coded default so the app always has something to draw.
/// </summary>
public sealed class LocationResolver(
    HttpClient http,
    IDeviceLocation deviceLocation,
    OpenMeteoClient openMeteo,
    [FromKeyedServices(StorageKeys.UserData)] IAppStorage storage,
    ILogger<LocationResolver> logger)
{
    private const string LastKnownKey = "last-known-place";

    /// <summary>Keyless IP geolocation endpoints, tried in order.</summary>
    private static readonly string[] IpEndpoints =
    [
        "https://ipwho.is/",
        "https://get.geojs.io/v1/ip/geo.json"
    ];

    public static readonly GeoPlace Fallback = new()
    {
        Name = "Istanbul",
        Region = "Istanbul",
        Country = "Türkiye",
        CountryCode = "TR",
        Latitude = 41.0138,
        Longitude = 28.9497,
        TimeZone = "Europe/Istanbul"
    };

    public async Task<GeoPlace> ResolveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        if (settings.UseDeviceLocation && deviceLocation.IsSupported)
        {
            try
            {
                var point = await deviceLocation.TryGetAsync(cancellationToken).ConfigureAwait(false);
                if (point is { } p)
                {
                    var named = await openMeteo
                        .DescribeCoordinateAsync(p.Latitude, p.Longitude, cancellationToken)
                        .ConfigureAwait(false);

                    var place = named ?? new GeoPlace
                    {
                        Name = "My location",
                        Latitude = p.Latitude,
                        Longitude = p.Longitude
                    };

                    await RememberAsync(place, cancellationToken).ConfigureAwait(false);
                    return place;
                }

                logger.LogInformation("Device location returned no fix; falling back to IP lookup.");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Device location failed; falling back to IP lookup.");
            }
        }

        var byIp = await TryResolveByIpAsync(cancellationToken).ConfigureAwait(false);
        if (byIp is not null)
        {
            await RememberAsync(byIp, cancellationToken).ConfigureAwait(false);
            return byIp;
        }

        var remembered = await ReadRememberedAsync(cancellationToken).ConfigureAwait(false);
        if (remembered is not null)
        {
            logger.LogInformation("Using the last known place: {Place}", remembered.DisplayName);
            return remembered;
        }

        logger.LogInformation("No location could be determined; using the built-in default.");
        return Fallback;
    }

    private async Task<GeoPlace?> TryResolveByIpAsync(CancellationToken cancellationToken)
    {
        foreach (var endpoint in IpEndpoints)
        {
            try
            {
                using var response = await http.GetAsync(endpoint, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var dto = JsonSerializer.Deserialize<IpLookupDto>(json, JsonDefaults.Read);

                if (dto?.Latitude is null || dto.Longitude is null)
                {
                    logger.LogDebug("IP endpoint {Endpoint} returned no coordinates.", endpoint);
                    continue;
                }

                if (!TryParseCoordinate(dto.Latitude.Value, out var lat) ||
                    !TryParseCoordinate(dto.Longitude.Value, out var lon))
                {
                    logger.LogDebug("IP endpoint {Endpoint} returned unparsable coordinates.", endpoint);
                    continue;
                }

                return new GeoPlace
                {
                    Name = dto.City ?? dto.Region ?? "My location",
                    Region = dto.Region,
                    Country = dto.Country,
                    CountryCode = dto.CountryCode,
                    Latitude = lat,
                    Longitude = lon
                };
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "IP endpoint {Endpoint} failed.", endpoint);
            }
        }

        return null;
    }

    private static bool TryParseCoordinate(JsonElement element, out double value)
    {
        // ipwho.is sends numbers, geojs sends the same values as strings.
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
                return element.TryGetDouble(out value);
            case JsonValueKind.String:
                return double.TryParse(
                    element.GetString(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value);
            default:
                value = 0;
                return false;
        }
    }

    public async Task RememberAsync(GeoPlace place, CancellationToken cancellationToken = default)
    {
        try
        {
            var json = JsonSerializer.Serialize(place, JsonDefaults.Write);
            await storage.WriteAsync(LastKnownKey, json, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not remember the last known place.");
        }
    }

    private async Task<GeoPlace?> ReadRememberedAsync(CancellationToken cancellationToken)
    {
        try
        {
            var json = await storage.ReadAsync(LastKnownKey, cancellationToken).ConfigureAwait(false);
            return json is null ? null : JsonSerializer.Deserialize<GeoPlace>(json, JsonDefaults.Read);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the last known place.");
            return null;
        }
    }

    private sealed class IpLookupDto
    {
        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("region")]
        public string? Region { get; set; }

        [JsonPropertyName("country")]
        public string? Country { get; set; }

        [JsonPropertyName("country_code")]
        public string? CountryCode { get; set; }

        [JsonPropertyName("latitude")]
        public JsonElement? Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public JsonElement? Longitude { get; set; }
    }
}
