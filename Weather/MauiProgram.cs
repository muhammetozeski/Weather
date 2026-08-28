using Microsoft.Extensions.Logging;
using Weather.Services;
using Weather.Shared.Services;

#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
using Weather.Platforms.Windows;
#endif

namespace Weather;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddSingleton<IFormFactor, FormFactor>();
        builder.Services.AddSingleton<IDeviceLocation, MauiDeviceLocation>();

        // Settings and forecasts sit next to the launcher rather than in a hidden profile
        // folder, so the app stays portable and the user can clear either one by hand.
        builder.Services.AddWeatherCore(
            new WeatherPaths(AppLayout.UserData, AppLayout.UserCache),
            ServiceLifetime.Singleton);

        builder.Services.AddMauiBlazorWebView();

#if WINDOWS
        builder.Services.AddSingleton<TrayHost>();

        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows =>
            windows.OnWindowCreated(window =>
            {
                try
                {
                    var host = IPlatformApplication.Current?.Services.GetService<TrayHost>();
                    host?.Attach(window);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Attaching the tray host failed: {ex}");
                }
            })));
#endif

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
