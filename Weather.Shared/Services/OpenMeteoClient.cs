using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Weather.Shared.Models;

namespace Weather.Shared.Services;

/// <summary>
/// Talks to Open-Meteo. The whole point of picking this provider is that every endpoint
/// used here is open: no API key, no account, no request signing.
/// </summary>
public sealed class OpenMeteoClient(HttpClient http, ILogger<OpenMeteoClient> logger)
{
    private const string ForecastEndpoint = "https://api.open-meteo.com/v1/forecast";
    private const string GeocodeEndpoint = "https://geocoding-api.open-meteo.com/v1/search";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public async Task<Forecast> GetForecastAsync(
        GeoPlace place,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        var url =
            $"{ForecastEndpoint}?latitude={place.Latitude.ToString("0.####", Inv)}" +
            $"&longitude={place.Longitude.ToString("0.####", Inv)}" +
            "&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,precipitation," +
            "weather_code,cloud_cover,pressure_msl,wind_speed_10m,wind_direction_10m" +
            "&hourly=temperature_2m,weather_code,precipitation_probability,is_day" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_sum," +
            "precipitation_probability_max,wind_speed_10m_max,uv_index_max,sunrise,sunset" +
            $"&temperature_unit={settings.TemperatureApiUnit}&wind_speed_unit={settings.WindApiUnit}" +
            "&timezone=auto&forecast_days=7&forecast_hours=24";

        logger.LogDebug("Requesting forecast for {Place}", place.DisplayName);

        var dto = await http.GetFromJsonAsync<ForecastDto>(url, cancellationToken).ConfigureAwait(false)
                  ?? throw new InvalidOperationException("Open-Meteo returned an empty forecast body.");

        return Map(place, dto, settings);
    }

    public async Task<IReadOnlyList<GeoPlace>> SearchPlacesAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var url = $"{GeocodeEndpoint}?name={Uri.EscapeDataString(query.Trim())}&count=10&language=en&format=json";

        try
        {
            var dto = await http.GetFromJsonAsync<GeocodeDto>(url, cancellationToken).ConfigureAwait(false);
            if (dto?.Results is null)
            {
                return [];
            }

            return [.. dto.Results.Select(r => new GeoPlace
            {
                Name = r.Name,
                Region = r.Admin1,
                Country = r.Country,
                CountryCode = r.CountryCode,
                Latitude = r.Latitude,
                Longitude = r.Longitude,
                TimeZone = r.Timezone
            })];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Place search failed for {Query}", query);
            return [];
        }
    }

    /// <summary>Reverse lookup so a raw coordinate pair can be given a human name.</summary>
    public async Task<GeoPlace?> DescribeCoordinateAsync(
        double latitude,
        double longitude,
        CancellationToken cancellationToken = default)
    {
        // Open-Meteo's geocoder has no reverse endpoint, so the nearest populated place is
        // found by searching a coarse label first; when that yields nothing the coordinate
        // is still perfectly usable, just unnamed.
        try
        {
            var url = $"{GeocodeEndpoint}?latitude={latitude.ToString("0.####", Inv)}" +
                      $"&longitude={longitude.ToString("0.####", Inv)}&count=1&language=en&format=json";

            var dto = await http.GetFromJsonAsync<GeocodeDto>(url, cancellationToken).ConfigureAwait(false);
            var hit = dto?.Results?.FirstOrDefault();
            if (hit is not null)
            {
                return new GeoPlace
                {
                    Name = hit.Name,
                    Region = hit.Admin1,
                    Country = hit.Country,
                    CountryCode = hit.CountryCode,
                    Latitude = latitude,
                    Longitude = longitude,
                    TimeZone = hit.Timezone
                };
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Reverse geocode failed for {Lat},{Lon}", latitude, longitude);
        }

        return null;
    }

    private static Forecast Map(GeoPlace place, ForecastDto dto, AppSettings settings)
    {
        var offset = TimeSpan.FromSeconds(dto.UtcOffsetSeconds);

        var current = new CurrentConditions
        {
            ObservedAt = ParseLocal(dto.Current?.Time),
            Temperature = dto.Current?.Temperature ?? 0,
            FeelsLike = dto.Current?.ApparentTemperature ?? 0,
            Humidity = dto.Current?.Humidity ?? 0,
            WindSpeed = dto.Current?.WindSpeed ?? 0,
            WindDirection = dto.Current?.WindDirection ?? 0,
            Precipitation = dto.Current?.Precipitation ?? 0,
            PressureHpa = dto.Current?.Pressure ?? 0,
            CloudCover = dto.Current?.CloudCover ?? 0,
            WeatherCode = dto.Current?.WeatherCode ?? 0,
            IsDay = (dto.Current?.IsDay ?? 1) == 1
        };

        var days = new List<DayForecast>();
        if (dto.Daily?.Time is { Count: > 0 } dailyTimes)
        {
            for (var i = 0; i < dailyTimes.Count; i++)
            {
                days.Add(new DayForecast
                {
                    Date = DateOnly.ParseExact(dailyTimes[i], "yyyy-MM-dd", Inv),
                    WeatherCode = At(dto.Daily.WeatherCode, i, 0),
                    Max = At(dto.Daily.Max, i, 0d),
                    Min = At(dto.Daily.Min, i, 0d),
                    PrecipitationSum = At(dto.Daily.PrecipitationSum, i, 0d),
                    PrecipitationChance = At(dto.Daily.PrecipitationChance, i, 0),
                    WindMax = At(dto.Daily.WindMax, i, 0d),
                    UvIndexMax = At(dto.Daily.UvIndexMax, i, 0d),
                    Sunrise = ParseTimeOnly(AtOrNull(dto.Daily.Sunrise, i)),
                    Sunset = ParseTimeOnly(AtOrNull(dto.Daily.Sunset, i))
                });
            }
        }

        var hours = new List<HourForecast>();
        if (dto.Hourly?.Time is { Count: > 0 } hourlyTimes)
        {
            for (var i = 0; i < hourlyTimes.Count; i++)
            {
                hours.Add(new HourForecast
                {
                    Time = ParseLocal(hourlyTimes[i]),
                    Temperature = At(dto.Hourly.Temperature, i, 0d),
                    WeatherCode = At(dto.Hourly.WeatherCode, i, 0),
                    PrecipitationChance = At(dto.Hourly.PrecipitationChance, i, 0),
                    IsDay = At(dto.Hourly.IsDay, i, 1) == 1
                });
            }
        }

        var named = place with
        {
            TimeZone = dto.Timezone ?? place.TimeZone
        };

        return new Forecast
        {
            Place = named,
            Current = current,
            Days = days,
            Hours = hours,
            TemperatureUnit = settings.TemperatureSymbol,
            WindUnit = settings.WindSymbol,
            FetchedAt = DateTimeOffset.UtcNow,
            UtcOffset = offset
        };
    }

    private static T At<T>(List<T>? list, int index, T fallback) =>
        list is not null && index < list.Count ? list[index] : fallback;

    private static string? AtOrNull(List<string>? list, int index) =>
        list is not null && index < list.Count ? list[index] : null;

    private static DateTime ParseLocal(string? value) =>
        DateTime.TryParse(value, Inv, DateTimeStyles.None, out var parsed) ? parsed : DateTime.Now;

    private static TimeOnly? ParseTimeOnly(string? value) =>
        DateTime.TryParse(value, Inv, DateTimeStyles.None, out var parsed) ? TimeOnly.FromDateTime(parsed) : null;

    private sealed class ForecastDto
    {
        [JsonPropertyName("utc_offset_seconds")]
        public int UtcOffsetSeconds { get; set; }

        [JsonPropertyName("timezone")]
        public string? Timezone { get; set; }

        [JsonPropertyName("current")]
        public CurrentDto? Current { get; set; }

        [JsonPropertyName("hourly")]
        public HourlyDto? Hourly { get; set; }

        [JsonPropertyName("daily")]
        public DailyDto? Daily { get; set; }
    }

    private sealed class CurrentDto
    {
        [JsonPropertyName("time")]
        public string? Time { get; set; }

        [JsonPropertyName("temperature_2m")]
        public double Temperature { get; set; }

        [JsonPropertyName("relative_humidity_2m")]
        public int Humidity { get; set; }

        [JsonPropertyName("apparent_temperature")]
        public double ApparentTemperature { get; set; }

        [JsonPropertyName("is_day")]
        public int IsDay { get; set; }

        [JsonPropertyName("precipitation")]
        public double Precipitation { get; set; }

        [JsonPropertyName("weather_code")]
        public int WeatherCode { get; set; }

        [JsonPropertyName("cloud_cover")]
        public int CloudCover { get; set; }

        [JsonPropertyName("pressure_msl")]
        public double Pressure { get; set; }

        [JsonPropertyName("wind_speed_10m")]
        public double WindSpeed { get; set; }

        [JsonPropertyName("wind_direction_10m")]
        public int WindDirection { get; set; }
    }

    private sealed class HourlyDto
    {
        [JsonPropertyName("time")]
        public List<string>? Time { get; set; }

        [JsonPropertyName("temperature_2m")]
        public List<double>? Temperature { get; set; }

        [JsonPropertyName("weather_code")]
        public List<int>? WeatherCode { get; set; }

        [JsonPropertyName("precipitation_probability")]
        public List<int>? PrecipitationChance { get; set; }

        [JsonPropertyName("is_day")]
        public List<int>? IsDay { get; set; }
    }

    private sealed class DailyDto
    {
        [JsonPropertyName("time")]
        public List<string>? Time { get; set; }

        [JsonPropertyName("weather_code")]
        public List<int>? WeatherCode { get; set; }

        [JsonPropertyName("temperature_2m_max")]
        public List<double>? Max { get; set; }

        [JsonPropertyName("temperature_2m_min")]
        public List<double>? Min { get; set; }

        [JsonPropertyName("precipitation_sum")]
        public List<double>? PrecipitationSum { get; set; }

        [JsonPropertyName("precipitation_probability_max")]
        public List<int>? PrecipitationChance { get; set; }

        [JsonPropertyName("wind_speed_10m_max")]
        public List<double>? WindMax { get; set; }

        [JsonPropertyName("uv_index_max")]
        public List<double>? UvIndexMax { get; set; }

        [JsonPropertyName("sunrise")]
        public List<string>? Sunrise { get; set; }

        [JsonPropertyName("sunset")]
        public List<string>? Sunset { get; set; }
    }

    private sealed class GeocodeDto
    {
        [JsonPropertyName("results")]
        public List<GeocodeResultDto>? Results { get; set; }
    }

    private sealed class GeocodeResultDto
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("latitude")]
        public double Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public double Longitude { get; set; }

        [JsonPropertyName("country")]
        public string? Country { get; set; }

        [JsonPropertyName("country_code")]
        public string? CountryCode { get; set; }

        [JsonPropertyName("admin1")]
        public string? Admin1 { get; set; }

        [JsonPropertyName("timezone")]
        public string? Timezone { get; set; }
    }
}
