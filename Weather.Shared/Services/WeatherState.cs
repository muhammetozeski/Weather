using Microsoft.Extensions.Logging;
using Weather.Shared.Models;

namespace Weather.Shared.Services;

/// <summary>
/// The app's live state: which place is selected, the latest forecast for it, and whether a
/// refresh is running. Both the Blazor UI and the Windows tray icon read from this one object,
/// so what the tooltip says always matches what the window shows.
/// </summary>
public sealed class WeatherState(
    WeatherService weather,
    SettingsService settingsService,
    LocationResolver locationResolver,
    ForecastCache cache,
    ILogger<WeatherState> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private PeriodicTimer? _timer;
    private CancellationTokenSource? _timerCts;
    private Task? _timerLoop;

    public AppSettings Settings { get; private set; } = new();

    public GeoPlace? Place { get; private set; }

    public ForecastResult Result { get; private set; } = new() { Source = ForecastSource.Unavailable };

    public bool IsLoading { get; private set; }

    public bool IsReady { get; private set; }

    /// <summary>Raised on the thread that changed the state; subscribers must marshal themselves.</summary>
    public event Action? Changed;

    public Forecast? Forecast => Result.Forecast;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (IsReady)
        {
            return;
        }

        Settings = await settingsService.GetAsync(cancellationToken).ConfigureAwait(false);

        // Expired entries go before anything else touches the cache directory.
        _ = await cache.SweepAsync(Settings.OfflineDays, cancellationToken).ConfigureAwait(false);

        Place = Settings.SelectedPlace;
        if (Place is null)
        {
            SetLoading(true);
            try
            {
                Place = await locationResolver.ResolveAsync(Settings, cancellationToken).ConfigureAwait(false);
                Settings.SelectedPlace = Place;
                await settingsService.SaveAsync(Settings, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Location resolution failed; using the built-in default.");
                Place = LocationResolver.Fallback;
            }
            finally
            {
                SetLoading(false);
            }
        }

        IsReady = true;
        await RefreshAsync(force: false, cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (Place is null)
        {
            return;
        }

        if (!await _refreshGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            logger.LogDebug("A refresh is already running; skipping this one.");
            return;
        }

        SetLoading(true);
        try
        {
            Result = await weather.GetAsync(Place, Settings, force, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Refresh failed outright.");

            // Last resort: whatever is on disk beats an empty screen.
            try
            {
                Result = await weather.PeekCacheAsync(Place, Settings, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception inner)
            {
                logger.LogError(inner, "Reading the cache after a failed refresh also failed.");
                Result = ForecastResult.Failed("Something went wrong while loading the forecast.");
            }
        }
        finally
        {
            _refreshGate.Release();
            SetLoading(false);
        }
    }

    public Task<IReadOnlyList<GeoPlace>> SearchAsync(string query, CancellationToken cancellationToken = default) =>
        weather.SearchAsync(query, cancellationToken);

    public Task<int> ClearCacheAsync(CancellationToken cancellationToken = default) =>
        cache.ClearAsync(cancellationToken);

    public Task<int> CachedPlaceCountAsync(CancellationToken cancellationToken = default) =>
        cache.CountAsync(cancellationToken);

    public Task<long> CachedBytesAsync(CancellationToken cancellationToken = default) =>
        cache.TotalBytesAsync(cancellationToken);

    public async Task SelectPlaceAsync(GeoPlace place, CancellationToken cancellationToken = default)
    {
        Place = place;
        Settings.SelectedPlace = place;
        await settingsService.SaveAsync(Settings, cancellationToken).ConfigureAwait(false);
        await locationResolver.RememberAsync(place, cancellationToken).ConfigureAwait(false);
        await RefreshAsync(force: false, cancellationToken).ConfigureAwait(false);
    }

    public async Task SavePlaceAsync(GeoPlace place, CancellationToken cancellationToken = default)
    {
        if (Settings.SavedPlaces.Any(p => p.Key == place.Key))
        {
            return;
        }

        Settings.SavedPlaces.Add(place);
        await settingsService.SaveAsync(Settings, cancellationToken).ConfigureAwait(false);
        NotifyChanged();

        // Warming the cache now is what makes a pinned place readable offline later.
        try
        {
            _ = await weather.GetAsync(place, Settings, forceRefresh: false, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not pre-cache {Place}.", place.DisplayName);
        }
    }

    public async Task RemovePlaceAsync(GeoPlace place, CancellationToken cancellationToken = default)
    {
        Settings.SavedPlaces.RemoveAll(p => p.Key == place.Key);
        await settingsService.SaveAsync(Settings, cancellationToken).ConfigureAwait(false);
        NotifyChanged();
    }

    public async Task ApplySettingsAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        var unitsChanged = settings.TemperatureSymbol != Settings.TemperatureSymbol
                           || settings.WindSymbol != Settings.WindSymbol;

        Settings = settings;
        await settingsService.SaveAsync(settings, cancellationToken).ConfigureAwait(false);
        RestartAutoRefresh();
        await RefreshAsync(force: unitsChanged, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Kept out of the constructor so the web host does not start a timer per circuit.</summary>
    public void StartAutoRefresh()
    {
        RestartAutoRefresh();
    }

    private void RestartAutoRefresh()
    {
        StopAutoRefresh();

        var interval = TimeSpan.FromMinutes(Math.Clamp(Settings.RefreshIntervalMinutes, 5, 360));
        _timerCts = new CancellationTokenSource();
        _timer = new PeriodicTimer(interval);

        var timer = _timer;
        var token = _timerCts.Token;

        _timerLoop = Task.Run(async () =>
        {
            try
            {
                while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    try
                    {
                        await RefreshAsync(force: true, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Scheduled refresh failed; will try again next tick.");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The auto-refresh loop stopped unexpectedly.");
            }
        }, token);

        logger.LogDebug("Auto-refresh every {Minutes} minutes.", interval.TotalMinutes);
    }

    private void StopAutoRefresh()
    {
        try
        {
            _timerCts?.Cancel();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Cancelling the auto-refresh timer threw.");
        }

        _timer?.Dispose();
        _timer = null;
        _timerCts?.Dispose();
        _timerCts = null;
        _timerLoop = null;
    }

    private void SetLoading(bool value)
    {
        IsLoading = value;
        NotifyChanged();
    }

    public void NotifyChanged()
    {
        try
        {
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "A state listener threw.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        var loop = _timerLoop;
        StopAutoRefresh();

        if (loop is not null)
        {
            try
            {
                await loop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "The auto-refresh loop did not stop cleanly.");
            }
        }

        _refreshGate.Dispose();
    }
}
