using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Weather.Shared.Models;
using Weather.Shared.Services;
using Windows.Graphics;
using WinUIWindow = Microsoft.UI.Xaml.Window;

namespace Weather.Platforms.Windows;

/// <summary>
/// Ties the notification-area icon to the app: keeps the tooltip in step with the current
/// forecast, hides the window instead of quitting when asked, and honours the start-in-tray
/// switch on the command line.
/// </summary>
internal sealed class TrayHost(WeatherState state, ILogger<TrayHost> logger) : IDisposable
{
    private TrayIcon? _tray;
    private WinUIWindow? _window;
    private AppWindow? _appWindow;
    private DispatcherQueue? _dispatcher;
    private IntPtr _hwnd;

    private bool _pendingTrayStart;
    private bool _toldUserAboutTray;
    private bool _exiting;
    private bool _disposed;

    public void Attach(WinUIWindow window)
    {
        try
        {
            _window = window;
            _dispatcher = window.DispatcherQueue;
            _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);

            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd);
            _appWindow = AppWindow.GetFromWindowId(windowId);

            ShapeWindow();

            if (_appWindow is not null)
            {
                _appWindow.Closing += OnClosing;
            }

            _tray = new TrayIcon(logger);
            _tray.Activated += OnTrayActivated;
            _tray.SetMenu(BuildMenu());
            _tray.SetTooltip("Weather\nWaiting for the first update…");

            state.Changed += OnStateChanged;
            SingleInstance.SecondInstanceStarted += OnSecondInstance;
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

            if (StartupArguments.StartInTray)
            {
                // WinUI shows the window on its own after creation, and how many times it
                // does so varies with build configuration and timing. Rather than guessing,
                // every visibility change is watched and undone until the user actually
                // asks for the window.
                _pendingTrayStart = true;

                if (_appWindow is not null)
                {
                    _appWindow.Changed += OnAppWindowChanged;
                }

                HideWindow(announce: false);
                logger.LogInformation("Started in the notification area (--tray).");
            }

            UpdateTooltip();
            StartBackgroundUpdates();
        }
        catch (Exception ex)
        {
            // Losing the tray must not take the window with it.
            logger.LogError(ex, "Could not attach the tray icon; the app runs as a plain window.");
        }
    }

    /// <summary>
    /// Started here rather than from the UI, because with --tray there may be no rendered
    /// page for a long while and the tooltip still has to say something true.
    /// </summary>
    private void StartBackgroundUpdates()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await state.InitializeAsync().ConfigureAwait(false);
                state.StartAutoRefresh();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Background start-up failed; the window can still retry.");
            }
        });
    }

    private void ShapeWindow()
    {
        try
        {
            if (_appWindow is null)
            {
                return;
            }

            _appWindow.Title = "Weather";

            var size = new SizeInt32(520, 900);
            var work = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.Primary)?.WorkArea;

            if (work is { } area)
            {
                size.Height = Math.Min(size.Height, area.Height - 60);
                _appWindow.MoveAndResize(new RectInt32(
                    area.X + ((area.Width - size.Width) / 2),
                    area.Y + Math.Max(0, (area.Height - size.Height) / 2),
                    size.Width,
                    size.Height));
            }
            else
            {
                _appWindow.Resize(size);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not size the window; using the default placement.");
        }
    }

    private IEnumerable<TrayMenuItem> BuildMenu() =>
    [
        new("Open Weather", ShowWindow, IsDefault: true),
        TrayMenuItem.Separator,
        new("Refresh now", RefreshNow),
        TrayMenuItem.Separator,
        new("Exit", ExitApp)
    ];

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!_pendingTrayStart || !args.DidVisibilityChange)
        {
            return;
        }

        try
        {
            if (sender.IsVisible)
            {
                HideWindow(announce: false);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not keep the window hidden during a tray start.");
        }
    }

    /// <summary>Stops fighting WinUI over visibility once the user has asked for the window.</summary>
    private void EndTrayStart()
    {
        if (!_pendingTrayStart)
        {
            return;
        }

        _pendingTrayStart = false;

        try
        {
            if (_appWindow is not null)
            {
                _appWindow.Changed -= OnAppWindowChanged;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Detaching the visibility watcher threw.");
        }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_exiting)
        {
            return;
        }

        try
        {
            if (!state.Settings.CloseToTray || _tray is not { IsVisible: true })
            {
                return;
            }

            args.Cancel = true;
            HideWindow(announce: true);
        }
        catch (Exception ex)
        {
            // If anything here fails, let the close proceed rather than trapping the user.
            logger.LogError(ex, "Close-to-tray failed; letting the window close.");
        }
    }

    private void OnTrayActivated() => RunOnUi(ShowWindow);

    private void OnSecondInstance() => RunOnUi(ShowWindow);

    private void OnStateChanged() => RunOnUi(UpdateTooltip);

    private void ShowWindow()
    {
        try
        {
            EndTrayStart();

            if (_appWindow is not null)
            {
                _appWindow.Show(true);
            }

            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_RESTORE);
                NativeMethods.SetForegroundWindow(_hwnd);
            }

            _window?.Activate();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not bring the window up.");

            // Fall back to the raw Win32 route in case the AppWindow call was the problem.
            try
            {
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOW);
                    NativeMethods.SetForegroundWindow(_hwnd);
                }
            }
            catch (Exception inner)
            {
                logger.LogError(inner, "The Win32 fallback for showing the window also failed.");
            }
        }
    }

    private void HideWindow(bool announce)
    {
        try
        {
            _appWindow?.Hide();

            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
            }

            if (announce && !_toldUserAboutTray)
            {
                _toldUserAboutTray = true;
                _tray?.ShowBalloon("Weather is still here", "Click the tray icon to bring it back.");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not hide the window.");
        }
    }

    private void RefreshNow()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await state.RefreshAsync(force: true).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "The tray refresh failed.");
            }
        });
    }

    private void UpdateTooltip()
    {
        try
        {
            if (_tray is null)
            {
                return;
            }

            var forecast = state.Forecast;

            if (forecast is null)
            {
                _tray.SetTooltip(state.IsLoading ? "Weather\nLooking outside…" : "Weather\nNo data yet");
                return;
            }

            var current = forecast.Current;
            var line = $"{forecast.Place.Name}\n" +
                       $"{Formatting.Temp(current.Temperature)}{forecast.TemperatureUnit} · {current.Description}\n" +
                       (state.Result.IsOffline
                           ? $"Offline · saved {state.Result.AgeText}"
                           : $"Updated {state.Result.AgeText}");

            _tray.SetTooltip(line);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not refresh the tray tooltip.");
        }
    }

    private void ExitApp()
    {
        RunOnUi(() =>
        {
            _exiting = true;

            try
            {
                Dispose();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Cleanup before exit threw.");
            }

            try
            {
                Microsoft.UI.Xaml.Application.Current.Exit();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Application.Exit failed; forcing the process down.");
                Environment.Exit(0);
            }
        });
    }

    private void RunOnUi(Action action)
    {
        try
        {
            if (_dispatcher is null || _dispatcher.HasThreadAccess)
            {
                action();
                return;
            }

            if (!_dispatcher.TryEnqueue(() =>
                {
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "A queued UI action threw.");
                    }
                }))
            {
                logger.LogWarning("The dispatcher refused the work item.");
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not dispatch to the UI thread.");
        }
    }

    private void OnProcessExit(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            state.Changed -= OnStateChanged;
            SingleInstance.SecondInstanceStarted -= OnSecondInstance;
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

            if (_appWindow is not null)
            {
                _appWindow.Closing -= OnClosing;
                _appWindow.Changed -= OnAppWindowChanged;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Unsubscribing during shutdown threw.");
        }

        try
        {
            _tray?.Dispose();
            _tray = null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Disposing the tray icon threw.");
        }

        try
        {
            SingleInstance.Release();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Releasing the single-instance guard threw.");
        }
    }
}
