<div align="center">

<img src="docs/icon.png" width="128" alt="Weather icon" />

# Weather

A small desktop weather app that needs no API key, lives in the notification area,
and keeps working for 30 days without a connection.

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![MAUI Blazor Hybrid](https://img.shields.io/badge/.NET%20MAUI-Blazor%20Hybrid-blueviolet)](https://learn.microsoft.com/dotnet/maui/user-interface/controls/blazorwebview)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6?logo=windows&logoColor=white)](#requirements)
[![Data](https://img.shields.io/badge/data-Open--Meteo-4CAF50)](https://open-meteo.com/)
[![No API key](https://img.shields.io/badge/API%20key-not%20required-success)](#no-api-key-anywhere)
[![License](https://img.shields.io/badge/license-MIT-lightgrey)](LICENSE)

<img src="docs/today-night.png" width="270" alt="Today, night theme" />
<img src="docs/today-day.png" width="270" alt="Today, day theme" />
<img src="docs/week-ahead.png" width="270" alt="Daily outlook" />

</div>

---

## What it is

Weather shows the current conditions, the next 24 hours and a 16-day outlook for one place
at a time. It runs as a Windows desktop app built with .NET MAUI Blazor Hybrid, and the same
UI also runs as an ASP.NET Core Blazor Server app in a browser. Both hosts share one Razor
class library, so there is a single copy of the screens, the models and the service layer.

The drawing at the top of the screen is inline SVG with CSS keyframes — no icon font, no
image files, no web fonts. That is deliberate: the whole interface renders identically with
the network switched off.

## Features

| | |
|---|---|
| **No API key** | Forecasts, place search and the location guess all use open endpoints. Nothing to register for, nothing to configure. |
| **Notification area** | A tray icon with a live tooltip, a right-click menu (open / refresh / exit), and a window that hides instead of quitting. |
| **Start hidden** | `Weather.exe --tray` comes up with only the tray icon, which is what a startup shortcut wants. |
| **16-day horizon, 30 days offline** | Every refresh saves the longest outlook the API offers, so days without a connection eat into the outlook instead of ending it. |
| **Single instance** | Launching it again while it sits in the tray brings the existing window up instead of starting a second copy. |
| **Day and night themes** | The background, the ink and the artwork follow the sky and the time of day at the selected place. |
| **Pinned places** | Pin the cities you check often; pinning also warms their cache so they are readable offline later. |
| **Units** | °C/°F and km/h · m/s · mph, applied by refetching so the displayed numbers are never converted twice. |
| **Local dates** | Weekday names, month names and number formats follow the operating system's language. |

<div align="center">
<img src="docs/offline.png" width="270" alt="Offline banner" />
<img src="docs/places.png" width="270" alt="Places" />
<img src="docs/settings.png" width="270" alt="Settings" />
</div>

## No API key, anywhere

| Purpose | Endpoint | Key required |
|---|---|---|
| Forecast | `api.open-meteo.com/v1/forecast` | no |
| City search | `geocoding-api.open-meteo.com/v1/search` | no |
| Location guess (primary) | Windows Location Services, via `Microsoft.Maui.Devices.Sensors.Geolocation` | no |
| Location guess (fallback) | `ipwho.is`, then `get.geojs.io` | no |

If the device has no location fix — the service is off, or permission was refused — the app
falls back to a keyless IP lookup, then to the last place it remembered, then to a built-in
default. It never ends up with a blank screen because of location.

## How the offline window works

Every successful response is written to a JSON file under `UserCache`, stamped with the
moment it came off the network. Each request asks for **16 days**, which is the most
Open-Meteo will return (asking for 17 is rejected with *"Allowed range 0 to 16"*), along with
the matching 384 hourly entries. Only the fields the screens actually draw are requested.

1. A cached entry younger than **15 minutes** is reused as-is, so the API is not hammered.
2. Otherwise the network is tried. On success the cache is replaced.
3. If the request fails and the cached entry is within the retention window (**30 days** by
   default, adjustable to 14 or 7), it is shown with an "Offline — showing saved weather"
   banner stating its age and how many days of cover are left.
4. If the request fails and the entry is older than the window, the app says so plainly
   rather than showing month-old numbers as if they were current.

**A cached outlook shrinks, it does not go stale.** Days and hours that have already happened
are dropped before anything is drawn, so a 16-day forecast taken three days ago renders as a
13-day outlook headed by today — not as sixteen rows with three expired ones at the top. The
hourly strip likewise starts at the current hour, which is why the full 384 hours are kept
rather than just the first day. Once every saved day is in the past, the app keeps showing the
last reading and says the outlook has run out instead of inventing one.

### How much it stores

One file per place, overwritten on every refresh — the cache tracks how many places you
follow, not how long the app has been running. Nothing accumulates.

| | Measured |
|---|---|
| One place, 16 days + 384 hours | ~42 KB |
| Settings and pinned places | ~0.4 KB total |
| Five pinned places | ~210 KB |

Settings shows the live figure and has a *Clear* button. Entries past the retention window are
swept at start-up.

## Architecture

```
Weather.sln
├── Weather.Shared/          Razor class library — everything both hosts share
│   ├── Models/              GeoPlace, Forecast, ForecastResult, AppSettings, WMO code mapping
│   ├── Services/            OpenMeteoClient, ForecastCache, WeatherService, WeatherState,
│   │                        LocationResolver, SettingsService, FileAppStorage
│   ├── Components/          SkyScene — the animated inline-SVG weather drawing
│   ├── Layout/ Pages/       MainLayout, Home, Places, Settings, NotFound
│   └── wwwroot/             app.css, app.js
│
├── Weather/                 .NET MAUI Blazor Hybrid host (Windows)
│   ├── Services/            MauiDeviceLocation, FormFactor
│   └── Platforms/Windows/   TrayIcon (Shell_NotifyIcon), TrayHost, SingleInstance,
│                            StartupArguments, AppLayout, NativeMethods
│
└── Weather.Web/             ASP.NET Core Blazor Server host
    └── Services/            FormFactor
```

`WeatherState` is the single source of truth: the selected place, the latest `ForecastResult`
and the loading flag. The Blazor pages and the tray icon both subscribe to it, so the tooltip
can never disagree with the window.

### The tray icon

The notification-area icon is built directly on `Shell_NotifyIcon` rather than a wrapper
library. It owns a hidden **top-level** window to receive the callbacks — top-level rather
than message-only, because the `TaskbarCreated` broadcast Explorer sends after a restart only
reaches top-level windows, and without it the icon would quietly disappear for the rest of the
session. The icon shown in the tray is extracted from the executable's own resources, so it
always matches the taskbar.

## Requirements

- Windows 10 version 1809 (build 17763) or newer
- WebView2 runtime — preinstalled on Windows 11 and on current Windows 10
- .NET 10 desktop runtime — **only** for the framework-dependent build

## Install

Download a build from the [releases page](https://github.com/muhammetozeski/Weather/releases),
unzip it anywhere and run `Weather.exe` from the top of the folder.

| Build | Needs .NET installed | Unzipped size |
|---|---|---|
| `Weather-win-x64-portable` | no | ~239 MB |
| `Weather-win-x64-RequiresNET10` | yes, .NET 10 desktop runtime | ~133 MB |

### Folder layout

A MAUI Blazor Hybrid app cannot ship as one loose `.exe`: the .NET single-file bundler only
bundles files sitting at the root of the publish directory, while the Blazor host needs its
`wwwroot` subtree on disk. Rather than leaving six hundred files in the open, the published app
is tucked away and a small launcher fronts it.

```
Weather\
├── Weather.exe     launcher — starts AppData\Weather.exe and forwards every argument
├── AppData\        the published app; nothing here is ever written to
├── UserData\       settings and pinned places        (created on first save)
├── UserCache\      saved forecasts, safe to delete   (created on first refresh)
└── AppCache\       WebView2 profile and throwaway state
```

Deleting `UserData` and `UserCache` puts the app back to a first run. Deleting `UserCache`
alone only costs a round trip to the network. If the install folder turns out to be read-only,
all four move under `%LOCALAPPDATA%\Weather` instead.

### Start with Windows, hidden

Point a shortcut in `shell:startup` at:

```
"C:\Path\To\Weather\Weather.exe" --tray
```

`--tray` (also accepted: `--minimized`, `--background`) starts the app with only the tray icon.
Click the icon to open the window; the right-click menu has *Open Weather*, *Refresh now* and
*Exit*.

## Build from source

```bash
git clone https://github.com/muhammetozeski/Weather.git
cd Weather
dotnet build
```

Run the desktop app:

```bash
dotnet run --project Weather/Weather.csproj -f net10.0-windows10.0.19041.0
```

Run the same UI in a browser:

```bash
dotnet run --project Weather.Web/Weather.Web.csproj
```

Publish the desktop app:

```bash
dotnet publish Weather/Weather.csproj -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -p:WindowsPackageType=None -o publish/portable
```

Building the MAUI head needs the `maui-windows` workload:

```bash
dotnet workload install maui-windows
```

> **Note** — both projects set `CompressionEnabled=false`. Publishing otherwise emits `.gz`
> and `.br` copies of every static web asset, and the embedded WebView serves a compressed
> copy for the plain route without a `Content-Encoding` header, so the stylesheet never loads
> and the published app renders unstyled. Compressing files read off the local disk buys
> nothing here.

## Language

Dates, weekday and month names and number formats come from the operating system's culture, so
they read correctly without any configuration. The interface text itself is English: the
strings live as literals in the Razor markup and are not routed through resource files, so
there is nothing for a translation pass to plug into yet. Note that the ~115 language folders
in the published output are WinUI's and MAUI Controls' own resources for their built-in XAML
controls; this app draws its entire interface in a WebView, so they never come into play.

## Credits

Weather data by [Open-Meteo](https://open-meteo.com/), used under their free non-commercial
terms. IP geolocation fallbacks by [ipwho.is](https://ipwhois.io/) and
[geojs.io](https://www.geojs.io/).

## License

MIT — see [LICENSE](LICENSE).
