using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Weather.Shared.Services;

public static class WeatherServiceCollectionExtensions
{
    /// <summary>
    /// Registers everything the shared UI needs. The host must already have registered its own
    /// <see cref="IAppStorage"/> and, if it has one, its <see cref="IDeviceLocation"/>.
    /// </summary>
    /// <param name="stateLifetime">
    /// Singleton for the desktop app (the tray icon shares the state with the window);
    /// scoped for the web app so one browser session cannot steer another.
    /// </param>
    public static IServiceCollection AddWeatherCore(
        this IServiceCollection services,
        ServiceLifetime stateLifetime = ServiceLifetime.Singleton)
    {
        services.TryAddSingleton<IDeviceLocation, NullDeviceLocation>();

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

            http.DefaultRequestHeaders.UserAgent.ParseAdd("Weather/1.0 (+https://github.com/muhammetozeski/Weather)");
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
