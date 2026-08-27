namespace Weather.Platforms.Windows;

/// <summary>
/// Command line the app was started with. The one flag that matters is the start-in-tray
/// switch, which is what a Windows startup shortcut uses.
/// </summary>
internal static class StartupArguments
{
    private static readonly string[] TrayFlags =
    [
        "--tray", "-tray", "/tray",
        "--minimized", "-minimized", "/minimized",
        "--background", "-background", "/background"
    ];

    /// <summary>True when the app should come up hidden, with only the tray icon showing.</summary>
    public static bool StartInTray { get; } = DetectTrayFlag();

    public static string Raw { get; } = string.Join(' ', SafeArgs().Skip(1));

    private static bool DetectTrayFlag()
    {
        try
        {
            return SafeArgs()
                .Skip(1)
                .Any(arg => TrayFlags.Contains(arg, StringComparer.OrdinalIgnoreCase));
        }
        catch
        {
            // Without a readable command line the sane default is a normal, visible start.
            return false;
        }
    }

    private static string[] SafeArgs()
    {
        try
        {
            return Environment.GetCommandLineArgs();
        }
        catch
        {
            return [];
        }
    }
}
