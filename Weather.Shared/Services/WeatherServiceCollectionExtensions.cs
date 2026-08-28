using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Weather.Shared.Services;

public static class WeatherServiceCollectionExtensions
{
    /// <summary>
    /// Registers everything the shared UI needs. The host supplies the two storage
    /// directories and, if it has one, its own <see cref="IDeviceLocation"/>.
    /// </summary>
    /// <param name="stateLifetime">
    /// Singleton for the desktop app (the tray icon shares the state with the window);
    /// scoped for the web app so one browser session cannot steer another.
    /// </param>
    public static IServiceCollection AddWeatherCore(
        this IServiceCollection services,
        WeatherPaths paths,
        ServiceLifetime stateLifetime = ServiceLifetime.Singleton)
    {
        services.TryAddSingleton<IDeviceLocation, NullDeviceLocation>();
        services.AddSingleton(paths);

        services.AddKeyedSingleton<IAppStorage>(StorageKeys.UserData, (sp, _) =>
            new FileAppStorage(paths.UserDataDirectory, sp.GetRequiredService<ILogger<FileAppStorage>>()));

        services.AddKeyedSingleton<IAppStorage>(StorageKeys.UserCache, (sp, _) =>
            new FileAppStorage(paths.UserCacheDirectory, sp.GetRequiredService<ILogger<FileAppStorage>>()));

        services.AddSingleton(_ =>
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };

            var http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };

            http.DefaultRequestHeaders.UserAgent.ParseAdd("Weather/1.1 (+https://github.com/muhammetozeski/Weather)");
            return http;
        });

        services.AddSingleton<OpenMeteoClient>();
        services.AddSingleton<ForecastCache>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<WeatherService>();
        services.AddSingleton<LocationResolver>();

        services.Add(new ServiceDescriptor(typeof(WeatherState), typeof(WeatherState), stateLifetime));

        return services;
    }
}
