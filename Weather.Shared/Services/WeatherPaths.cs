namespace Weather.Shared.Services;

/// <summary>
/// Where the app keeps what it remembers. The two are separate on purpose: deleting the
/// cache only costs a round trip to the network, while deleting the settings resets the app.
/// </summary>
/// <param name="UserDataDirectory">
/// Choices the user made — the selected place, pinned places, units. Losing this is losing work.
/// </param>
/// <param name="UserCacheDirectory">
/// Downloaded forecasts. Safe to delete at any time to reclaim space; they come back on the
/// next successful request.
/// </param>
public sealed record WeatherPaths(string UserDataDirectory, string UserCacheDirectory);

/// <summary>Keys the two <see cref="IAppStorage"/> registrations are resolved by.</summary>
public static class StorageKeys
{
    public const string UserData = "user-data";

    public const string UserCache = "user-cache";
}
