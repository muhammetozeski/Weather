using Microsoft.Extensions.Logging;
using Weather.Shared.Services;

namespace Weather.Services;

/// <summary>
/// Asks the platform where it is. On Windows this is the system location service, which the
/// user can have switched off entirely — every failure path here just returns null so the
/// caller drops to the IP lookup.
/// </summary>
public sealed class MauiDeviceLocation(ILogger<MauiDeviceLocation> logger) : IDeviceLocation
{
    public bool IsSupported => true;

    public async Task<(double Latitude, double Longitude)?> TryGetAsync(
        CancellationToken cancellationToken = default)
    {
        // A cached fix is instant and plenty accurate for city-level weather.
        try
        {
            var last = await Geolocation.Default.GetLastKnownLocationAsync().ConfigureAwait(false);
            if (last is not null)
            {
                return (last.Latitude, last.Longitude);
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "No cached device location available.");
        }

        try
        {
            var request = new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10));
            var location = await Geolocation.Default
                .GetLocationAsync(request, cancellationToken)
                .ConfigureAwait(false);

            return location is null ? null : (location.Latitude, location.Longitude);
        }
        catch (FeatureNotSupportedException ex)
        {
            logger.LogInformation(ex, "This device has no location provider.");
        }
        catch (FeatureNotEnabledException ex)
        {
            logger.LogInformation(ex, "Location services are switched off.");
        }
        catch (PermissionException ex)
        {
            logger.LogInformation(ex, "Location permission was not granted.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Reading the device location failed.");
        }

        return null;
    }
}
