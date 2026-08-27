using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using static Weather.Platforms.Windows.NativeMethods;

namespace Weather.Platforms.Windows;

/// <summary>One entry in the tray icon's right-click menu.</summary>
internal sealed record TrayMenuItem(string Text, Action Invoke, bool IsDefault = false)
{
    public static TrayMenuItem Separator { get; } = new("-", static () => { });

    public bool IsSeparator => ReferenceEquals(this, Separator);
}

/// <summary>
/// A notification-area icon built straight on Shell_NotifyIcon. It owns a hidden top-level
/// window purely to receive the callbacks — top-level rather than message-only, because the
/// "TaskbarCreated" broadcast that Explorer sends after a restart only reaches top-level
/// windows, and without it the icon would silently vanish for the rest of the session.
///
/// Must be constructed on a thread that pumps messages, which for this app is the UI thread.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const string WindowClassName = "WeatherTrayHostWindow";

    private readonly ILogger _logger;
    private readonly WndProc _wndProc;
    private readonly uint _taskbarCreatedMessage;
    private readonly List<TrayMenuItem> _menu = [];

    private IntPtr _hwnd;
    private IntPtr _icon;
    private bool _iconIsShared;
    private bool _added;
    private bool _disposed;
    private string _tooltip = "Weather";

    public TrayIcon(ILogger logger)
    {
        _logger = logger;

        // The delegate is stored in a field: if it were collected while Windows still
        // held the pointer, the next tray click would take the process down.
        _wndProc = HandleMessage;
        _taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");

        _hwnd = CreateHostWindow();
        _icon = LoadAppIcon();

        if (_hwnd != IntPtr.Zero)
        {
            _added = AddIcon();
        }
    }

    public event Action? Activated;

    public bool IsVisible => _added;

    public void SetMenu(IEnumerable<TrayMenuItem> items)
    {
        _menu.Clear();
        _menu.AddRange(items);
    }

    /// <summary>Windows truncates the tooltip at 127 characters, so it is clipped here.</summary>
    public void SetTooltip(string text)
    {
        _tooltip = string.IsNullOrWhiteSpace(text)
            ? "Weather"
            : text.Length > 120 ? text[..120] : text;

        if (!_added)
        {
            return;
        }

        try
        {
            var data = CreateData(NIF_TIP | NIF_SHOWTIP);
            if (!Shell_NotifyIconW(NIM_MODIFY, ref data))
            {
                _logger.LogDebug(
                    "Updating the tray tooltip failed (0x{Error:X}); re-adding the icon.",
                    Marshal.GetLastWin32Error());

                _added = false;
                _added = AddIcon();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not update the tray tooltip.");
        }
    }

    public void ShowBalloon(string title, string message)
    {
        if (!_added)
        {
            return;
        }

        try
        {
            var data = CreateData(NIF_INFO);
            data.szInfoTitle = Clip(title, 60);
            data.szInfo = Clip(message, 250);
            data.dwInfoFlags = NIIF_INFO;

            if (!Shell_NotifyIconW(NIM_MODIFY, ref data))
            {
                _logger.LogDebug("Balloon tip failed (0x{Error:X}).", Marshal.GetLastWin32Error());
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not show the balloon tip.");
        }
    }

    private static string Clip(string value, int max) =>
        value.Length > max ? value[..max] : value;

    private IntPtr CreateHostWindow()
    {
        try
        {
            var instance = GetModuleHandleW(null);

            var wndClass = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = instance,
                lpszClassName = WindowClassName
            };

            if (RegisterClassExW(ref wndClass) == 0)
            {
                var error = Marshal.GetLastWin32Error();
                if (error != ERROR_CLASS_ALREADY_EXISTS)
                {
                    _logger.LogError("RegisterClassEx failed with 0x{Error:X}.", error);
                    return IntPtr.Zero;
                }
            }

            // Created but never shown: it exists only to receive the icon's callbacks.
            var hwnd = CreateWindowExW(
                0, WindowClassName, "Weather tray host", 0,
                0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);

            if (hwnd == IntPtr.Zero)
            {
                _logger.LogError("CreateWindowEx failed with 0x{Error:X}.", Marshal.GetLastWin32Error());
            }

            return hwnd;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not create the tray host window.");
            return IntPtr.Zero;
        }
    }

    private IntPtr LoadAppIcon()
    {
        // First choice: the icon compiled into this executable, so the tray matches the taskbar.
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                if (ExtractIconExW(exe, 0, out var large, out var small, 1) > 0)
                {
                    if (small != IntPtr.Zero)
                    {
                        if (large != IntPtr.Zero)
                        {
                            DestroyIcon(large);
                        }

                        return small;
                    }

                    if (large != IntPtr.Zero)
                    {
                        return large;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not extract the executable icon; using the system default.");
        }

        try
        {
            var fallback = LoadIconW(IntPtr.Zero, IDI_APPLICATION);
            _iconIsShared = true;
            return fallback;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not load any icon for the tray.");
            return IntPtr.Zero;
        }
    }

    private NOTIFYICONDATAW CreateData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = WM_TRAYCALLBACK,
        hIcon = _icon,
        szTip = _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty
    };

    private bool AddIcon()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var data = CreateData(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);

            if (!Shell_NotifyIconW(NIM_ADD, ref data))
            {
                var error = Marshal.GetLastWin32Error();

                // A stale entry from a previous run blocks NIM_ADD; clear it and retry once.
                _logger.LogWarning("Shell_NotifyIcon(NIM_ADD) failed with 0x{Error:X}; retrying.", error);

                var stale = CreateData(0);
                Shell_NotifyIconW(NIM_DELETE, ref stale);

                data = CreateData(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
                if (!Shell_NotifyIconW(NIM_ADD, ref data))
                {
                    _logger.LogError(
                        "Shell_NotifyIcon(NIM_ADD) failed again with 0x{Error:X}; no tray icon this session.",
                        Marshal.GetLastWin32Error());
                    return false;
                }
            }

            var version = CreateData(0);
            version.uVersion = NOTIFYICON_VERSION_4;
            Shell_NotifyIconW(NIM_SETVERSION, ref version);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Adding the tray icon threw.");
            return false;
        }
    }

    private IntPtr HandleMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
            {
                // Explorer restarted and dropped every icon; put ours back.
                _logger.LogInformation("Explorer restarted; re-adding the tray icon.");
                _added = false;
                _added = AddIcon();
                return IntPtr.Zero;
            }

            if (msg == WM_TRAYCALLBACK)
            {
                // With NOTIFYICON_VERSION_4 the mouse message is the low word of lParam.
                var mouseMessage = (uint)(lParam.ToInt64() & 0xFFFF);

                switch (mouseMessage)
                {
                    case WM_LBUTTONUP:
                    case WM_LBUTTONDBLCLK:
                        Activated?.Invoke();
                        return IntPtr.Zero;

                    case WM_RBUTTONUP:
                    case WM_CONTEXTMENU:
                        ShowMenu();
                        return IntPtr.Zero;
                }

                return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            // A throw here would unwind into Windows' own dispatch; swallow and carry on.
            _logger.LogError(ex, "The tray window procedure threw on message 0x{Message:X}.", msg);
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        if (_menu.Count == 0)
        {
            return;
        }

        var menu = IntPtr.Zero;

        try
        {
            menu = CreatePopupMenu();
            if (menu == IntPtr.Zero)
            {
                _logger.LogWarning("CreatePopupMenu failed with 0x{Error:X}.", Marshal.GetLastWin32Error());
                return;
            }

            for (var i = 0; i < _menu.Count; i++)
            {
                var item = _menu[i];

                if (item.IsSeparator)
                {
                    AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, null);
                    continue;
                }

                var flags = MF_STRING | (item.IsDefault ? MF_DEFAULT : 0u);
                AppendMenuW(menu, flags, (UIntPtr)(i + 1), item.Text);
            }

            if (!GetCursorPos(out var point))
            {
                point = default;
            }

            // Required so the menu closes when the user clicks elsewhere.
            SetForegroundWindow(_hwnd);

            var selected = TrackPopupMenuEx(
                menu,
                TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_NONOTIFY,
                point.X,
                point.Y,
                _hwnd,
                IntPtr.Zero);

            PostMessageW(_hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (selected > 0 && selected <= _menu.Count)
            {
                var chosen = _menu[selected - 1];
                try
                {
                    chosen.Invoke();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "The tray menu action '{Item}' threw.", chosen.Text);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Showing the tray menu failed.");
        }
        finally
        {
            if (menu != IntPtr.Zero)
            {
                try
                {
                    DestroyMenu(menu);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "DestroyMenu threw.");
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            if (_added)
            {
                var data = CreateData(0);
                Shell_NotifyIconW(NIM_DELETE, ref data);
                _added = false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Removing the tray icon failed.");
        }

        try
        {
            if (_icon != IntPtr.Zero && !_iconIsShared)
            {
                DestroyIcon(_icon);
            }

            _icon = IntPtr.Zero;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DestroyIcon threw.");
        }

        try
        {
            if (_hwnd != IntPtr.Zero)
            {
                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DestroyWindow threw.");
        }
    }
}
