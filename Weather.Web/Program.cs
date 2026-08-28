using Weather.Shared.Services;
using Weather.Web.Components;
using Weather.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Add device-specific services used by the Weather.Shared project
builder.Services.AddSingleton<IFormFactor, FormFactor>();

// Settings and the offline cache live next to the site content, split the same way as on
// the desktop: UserData is the user's choices, UserCache is only re-downloadable data.
var appData = Path.Combine(builder.Environment.ContentRootPath, "App_Data");

// Scoped state: each browser session gets its own selection instead of steering the others.
builder.Services.AddWeatherCore(
    new WeatherPaths(Path.Combine(appData, "UserData"), Path.Combine(appData, "UserCache")),
    ServiceLifetime.Scoped);

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(
        typeof(Weather.Shared._Imports).Assembly);

app.Run();
