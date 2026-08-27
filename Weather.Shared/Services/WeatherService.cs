using Microsoft.Extensions.Logging;
using Weather.Shared.Models;

namespace Weather.Shared.Services;

/// <summary>
/// The single entry point the UI uses to get weather. Tries the network, falls back to the
/// cache, and is explicit about which of the two it ended up serving.
/// </summary>
public sealed class WeatherService(
    OpenMeteoClient client,
    ForecastCache cache,
    ILogger<WeatherService> logger)
{
    /// <summary>Re-using a cached forecast younger than this avoids hammering the API.</summary>
    private static readonly TimeSpan FreshWindow = TimeSpan.FromMinutes(15);

    public async Task<ForecastResult> GetAsync(
        GeoPlace place,
        AppSettings settings,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        var cached = await cache.ReadAsync(place, cancellationToken).ConfigureAwait(false);

        if (!forceRefresh && cached is not null && IsFresh(cached, settings))
        {
            logger.LogDebug("Serving {Place} from a fresh cache entry.", place.DisplayName);
            return ForecastResult.FromCache(cached, offline: false);
        }

        try
        {
            var live = await client.GetForecastAsync(place, settings, cancellationToken).ConfigureAwait(false);
            await cache.WriteAsync(live, cancellationToken).ConfigureAwait(false);
            return ForecastResult.Live(live);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Live forecast for {Place} failed; checking the cache.", place.DisplayName);

            if (cached is null)
            {
                return ForecastResult.Failed(
                    "No connection, and nothing saved for this place yet. " +
                    "Once it loads online, it stays available offline.");
            }

            var age = DateTimeOffset.UtcNow - cached.FetchedAt;
            var window = TimeSpan.FromDays(Math.Clamp(settings.OfflineDays, 1, AppSettings.MaxOfflineDays));

            if (age <= window)
            {
                logger.LogInformation(
                    "Serving {Place} from cache in offline mode ({Days:0.#} days old).",
                    place.DisplayName,
                    age.TotalDays);

                return ForecastResult.FromCache(cached, offline: true);
            }

            logger.LogInformation(
                "Cached forecast for {Place} is {Days:0.#} days old and past the {Window}-day window.",
                place.DisplayName,
                age.TotalDays,
                window.TotalDays);

            return ForecastResult.Failed(
                $"Saved data for this place is more than {window.TotalDays:0} days old. " +
                "Reconnect once to refresh it.");
        }
    }

    /// <summary>Reads only what is on disk. Used by the tray so it never triggers a request.</summary>
    public async Task<ForecastResult> PeekCacheAsync(
        GeoPlace place,
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        var cached = await cache.ReadAsync(place, cancellationToken).ConfigureAwait(false);
        if (cached is null)
        {
            return ForecastResult.Failed("Nothing saved for this place yet.");
        }

        var age = DateTimeOffset.UtcNow - cached.FetchedAt;
        var window = TimeSpan.FromDays(Math.Clamp(settings.OfflineDays, 1, AppSettings.MaxOfflineDays));

        return age <= window
            ? ForecastResult.FromCache(cached, offline: age > FreshWindow)
            : ForecastResult.Failed("Saved data has expired.");
    }

    public Task<IReadOnlyList<GeoPlace>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        client.SearchPlacesAsync(query, cancellationToken);

    private static bool IsFresh(Forecast forecast, AppSettings settings)
    {
        if (DateTimeOffset.UtcNow - forecast.FetchedAt > FreshWindow)
        {
            return false;
        }

        // A unit switch has to go back to the API; the cached numbers are in the old unit.
        return forecast.TemperatureUnit == settings.TemperatureSymbol
               && forecast.WindUnit == settings.WindSymbol;
    }
}
