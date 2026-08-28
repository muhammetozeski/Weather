using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Weather.Shared.Models;

namespace Weather.Shared.Services;

/// <summary>
/// Keeps the last successful forecast for every place on disk so the app still shows
/// something useful with no connection. Entries stay usable for
/// <see cref="AppSettings.OfflineDays"/> days and are swept once they pass that age.
/// </summary>
public sealed class ForecastCache(
    [FromKeyedServices(StorageKeys.UserCache)] IAppStorage storage,
    ILogger<ForecastCache> logger)
{
    private const string KeyPrefix = "forecast-";

    private static string KeyFor(GeoPlace place) => KeyPrefix + place.Key;

    public async Task<Forecast?> ReadAsync(GeoPlace place, CancellationToken cancellationToken = default)
    {
        var key = KeyFor(place);

        try
        {
            var json = await storage.ReadAsync(key, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var forecast = JsonSerializer.Deserialize<Forecast>(json, JsonDefaults.Read);
            if (forecast is null)
            {
                logger.LogWarning("Cache entry {Key} deserialized to null; dropping it.", key);
                await TryDeleteAsync(key, cancellationToken).ConfigureAwait(false);
                return null;
            }

            return forecast;
        }
        catch (JsonException ex)
        {
            // A truncated or half-written file must not wedge the app forever.
            logger.LogWarning(ex, "Cache entry {Key} is corrupt; dropping it.", key);
            await TryDeleteAsync(key, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not read cache entry {Key}.", key);
            return null;
        }
    }

    public async Task WriteAsync(Forecast forecast, CancellationToken cancellationToken = default)
    {
        var key = KeyFor(forecast.Place);

        try
        {
            var json = JsonSerializer.Serialize(forecast, JsonDefaults.Write);
            await storage.WriteAsync(key, json, cancellationToken).ConfigureAwait(false);
            logger.LogDebug("Cached forecast for {Place}.", forecast.Place.DisplayName);
        }
        catch (Exception ex)
        {
            // Losing a cache write only costs offline coverage, never the current screen.
            logger.LogError(ex, "Could not cache the forecast for {Place}.", forecast.Place.DisplayName);
        }
    }

    /// <summary>Drops entries older than the retention window. Safe to call on every start.</summary>
    public async Task<int> SweepAsync(int retentionDays, CancellationToken cancellationToken = default)
    {
        var removed = 0;
        var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromDays(Math.Max(1, retentionDays));

        try
        {
            var keys = await storage.ListKeysAsync(KeyPrefix, cancellationToken).ConfigureAwait(false);

            foreach (var key in keys)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var written = await storage.GetWriteTimeAsync(key, cancellationToken).ConfigureAwait(false);
                    if (written is null || written > cutoff)
                    {
                        continue;
                    }

                    await storage.DeleteAsync(key, cancellationToken).ConfigureAwait(false);
                    removed++;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Could not sweep cache entry {Key}.", key);
                }
            }

            if (removed > 0)
            {
                logger.LogInformation("Swept {Count} expired cache entries.", removed);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Cache sweep failed.");
        }

        return removed;
    }

    public async Task<int> ClearAsync(CancellationToken cancellationToken = default)
    {
        var removed = 0;

        try
        {
            var keys = await storage.ListKeysAsync(KeyPrefix, cancellationToken).ConfigureAwait(false);
            foreach (var key in keys)
            {
                if (await TryDeleteAsync(key, cancellationToken).ConfigureAwait(false))
                {
                    removed++;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not clear the cache.");
        }

        return removed;
    }

    /// <summary>
    /// Total bytes the cache occupies. One file per place, overwritten on every refresh —
    /// so this tracks the number of places, not how long the app has been running.
    /// </summary>
    public async Task<long> TotalBytesAsync(CancellationToken cancellationToken = default)
    {
        var total = 0L;

        try
        {
            var keys = await storage.ListKeysAsync(KeyPrefix, cancellationToken).ConfigureAwait(false);
            foreach (var key in keys)
            {
                total += await storage.GetSizeAsync(key, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not measure the cache.");
        }

        return total;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var keys = await storage.ListKeysAsync(KeyPrefix, cancellationToken).ConfigureAwait(false);
            return keys.Count;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not count cache entries.");
            return 0;
        }
    }

    private async Task<bool> TryDeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await storage.DeleteAsync(key, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not delete cache entry {Key}.", key);
            return false;
        }
    }
}
