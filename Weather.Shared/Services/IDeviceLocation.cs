namespace Weather.Shared.Services;

/// <summary>
/// The host's own positioning, when it has one. The desktop app asks Windows Location
/// Services; the web app has nothing to offer and returns null so the IP fallback runs.
/// </summary>
public interface IDeviceLocation
{
    bool IsSupported { get; }

    Task<(double Latitude, double Longitude)?> TryGetAsync(CancellationToken cancellationToken = default);
}

/// <summary>Used where the platform cannot resolve a position on its own.</summary>
public sealed class NullDeviceLocation : IDeviceLocation
{
    public bool IsSupported => false;

    public Task<(double Latitude, double Longitude)?> TryGetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<(double, double)?>(null);
}
