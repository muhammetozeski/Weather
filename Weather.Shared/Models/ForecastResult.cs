namespace Weather.Shared.Models;

/// <summary>Where a forecast came from.</summary>
public enum ForecastSource
{
    /// <summary>Straight off the network, just now.</summary>
    Live,

    /// <summary>Served from cache because it was still fresh enough to reuse.</summary>
    Cache,

    /// <summary>Network failed, so cached data is shown instead.</summary>
    OfflineCache,

    /// <summary>Network failed and there is nothing usable in the cache.</summary>
    Unavailable
}

/// <summary>
/// A forecast plus the story of how it was obtained. The UI needs both:
/// showing three-day-old numbers without saying so would be a lie.
/// </summary>
public sealed record ForecastResult
{
    public Forecast? Forecast { get; init; }

    public ForecastSource Source { get; init; }

    public string? Error { get; init; }

    public bool HasData => Forecast is not null;

    public bool IsOffline => Source is ForecastSource.OfflineCache;

    /// <summary>How old the underlying data is right now.</summary>
    public TimeSpan Age => Forecast is null
        ? TimeSpan.Zero
        : DateTimeOffset.UtcNow - Forecast.FetchedAt;

    public static ForecastResult Live(Forecast forecast) =>
        new() { Forecast = forecast, Source = ForecastSource.Live };

    public static ForecastResult FromCache(Forecast forecast, bool offline) =>
        new() { Forecast = forecast, Source = offline ? ForecastSource.OfflineCache : ForecastSource.Cache };

    public static ForecastResult Failed(string error) =>
        new() { Source = ForecastSource.Unavailable, Error = error };

    /// <summary>"3 minutes ago", "2 days ago" — for the freshness badge.</summary>
    public string AgeText
    {
        get
        {
            var age = Age;
            if (age < TimeSpan.FromMinutes(1))
            {
                return "just now";
            }

            if (age < TimeSpan.FromHours(1))
            {
                var m = (int)age.TotalMinutes;
                return $"{m} minute{(m == 1 ? "" : "s")} ago";
            }

            if (age < TimeSpan.FromDays(1))
            {
                var h = (int)age.TotalHours;
                return $"{h} hour{(h == 1 ? "" : "s")} ago";
            }

            var d = (int)age.TotalDays;
            return $"{d} day{(d == 1 ? "" : "s")} ago";
        }
    }
}
