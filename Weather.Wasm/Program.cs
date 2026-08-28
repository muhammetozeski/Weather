using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using Weather.Shared.Services;
using Weather.Wasm.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<Weather.Shared.Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddSingleton<IFormFactor, FormFactor>();

// Singleton state: a browser tab is one user, so there is nobody else to steer. The paths
// are labels only — this host has no file system, and the two registrations below replace
// the file-backed storage the shared code sets up. Settings shows them where the desktop
// app shows a folder, so they read as a sentence rather than as a path.
builder.Services.AddWeatherCore(
    new WeatherPaths("this browser's local storage", "this browser's local storage"),
    ServiceLifetime.Singleton);

// Registered after AddWeatherCore on purpose: the container resolves the last registration
// for a given key, so these win without Weather.Shared having to know a browser exists.
builder.Services.AddKeyedSingleton<IAppStorage>(StorageKeys.UserData, (sp, _) =>
    new LocalStorageAppStorage(
        sp.GetRequiredService<IJSRuntime>(),
        "weather:user-data:",
        sp.GetRequiredService<ILogger<LocalStorageAppStorage>>()));

builder.Services.AddKeyedSingleton<IAppStorage>(StorageKeys.UserCache, (sp, _) =>
    new LocalStorageAppStorage(
        sp.GetRequiredService<IJSRuntime>(),
        "weather:user-cache:",
        sp.GetRequiredService<ILogger<LocalStorageAppStorage>>()));

// Same reason. The shared client builds an HttpClientHandler and sets a User-Agent; on
// WebAssembly the request goes through fetch, where the browser owns both decompression
// and the User-Agent header and refuses to let script set it.
builder.Services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(15) });

await builder.Build().RunAsync();
