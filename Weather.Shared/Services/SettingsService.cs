using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Weather.Shared.Models;

namespace Weather.Shared.Services;

/// <summary>Loads and persists <see cref="AppSettings"/>. Never throws at the caller.</summary>
public sealed class SettingsService(
    [FromKeyedServices(StorageKeys.UserData)] IAppStorage storage,
    ILogger<SettingsService> logger)
{
    private const string Key = "settings";

    private readonly SemaphoreSlim _gate = new(1, 1);

    private AppSettings? _cached;

    public event Action<AppSettings>? Changed;

    public async Task<AppSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cached is not null)
            {
                return _cached;
            }

            try
            {
                var json = await storage.ReadAsync(Key, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    _cached = JsonSerializer.Deserialize<AppSettings>(json, JsonDefaults.Read);
                }
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Settings file is corrupt; starting from defaults.");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not read settings; starting from defaults.");
            }

            _cached ??= new AppSettings();

            // Guard against a hand-edited file pushing the retention window out of range.
            _cached.OfflineDays = Math.Clamp(_cached.OfflineDays, 1, AppSettings.MaxOfflineDays);
            _cached.RefreshIntervalMinutes = Math.Clamp(_cached.RefreshIntervalMinutes, 5, 360);

            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        settings.OfflineDays = Math.Clamp(settings.OfflineDays, 1, AppSettings.MaxOfflineDays);
        settings.RefreshIntervalMinutes = Math.Clamp(settings.RefreshIntervalMinutes, 5, 360);
        _cached = settings;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonDefaults.Write);
            await storage.WriteAsync(Key, json, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not save settings.");
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            Changed?.Invoke(settings);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "A settings listener threw.");
        }
    }
}
