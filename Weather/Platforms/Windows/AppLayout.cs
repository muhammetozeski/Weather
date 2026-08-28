using Microsoft.Extensions.Logging;

namespace Weather.Platforms.Windows;

/// <summary>
/// The folders the app writes to, laid out next to the launcher:
///
/// <code>
/// Weather\
///   Weather.exe      launcher
///   AppData\         the published app — never written to
///   UserData\        settings and pinned places
///   UserCache\       downloaded forecasts, safe to delete
///   AppCache\        WebView2 profile and other throwaway state
/// </code>
///
/// Deleting <c>UserData</c> and <c>UserCache</c> leaves the app exactly as it was before
/// its first run. If the install folder turns out to be read-only, everything moves under
/// the per-user local app data folder instead so the app still works.
/// </summary>
internal static class AppLayout
{
    private const string ProbeName = ".write-probe";

    private static readonly Lazy<string> RootLazy = new(ResolveRoot);

    public static string Root => RootLazy.Value;

    public static string UserData => Path.Combine(Root, "UserData");

    public static string UserCache => Path.Combine(Root, "UserCache");

    public static string AppCache => Path.Combine(Root, "AppCache");

    /// <summary>True when the app is running from a read-only install and had to relocate.</summary>
    public static bool UsingFallbackRoot { get; private set; }

    /// <summary>
    /// Points WebView2 at <c>AppCache</c>. Must run before the first BlazorWebView is
    /// created, because the loader reads this once when it builds its environment.
    /// </summary>
    public static void RedirectWebViewProfile(ILogger? logger = null)
    {
        try
        {
            var folder = Path.Combine(AppCache, "WebView2");
            Directory.CreateDirectory(folder);
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", folder);
        }
        catch (Exception ex)
        {
            // Without the redirect WebView2 falls back to its own default next to the
            // executable, which still works — it just clutters the install folder.
            logger?.LogWarning(ex, "Could not redirect the WebView2 profile into AppCache.");
            System.Diagnostics.Debug.WriteLine($"WebView2 profile redirect failed: {ex}");
        }
    }

    private static string ResolveRoot()
    {
        var portable = PortableRoot();

        if (portable is not null && IsWritable(portable))
        {
            return portable;
        }

        UsingFallbackRoot = true;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Weather");
    }

    private static string? PortableRoot()
    {
        try
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar));

            // Deployed layout puts the app in <Root>\AppData, so the app owns <Root>.
            // Running straight out of the build output, the exe folder is the root.
            return dir.Name.Equals("AppData", StringComparison.OrdinalIgnoreCase) && dir.Parent is { } parent
                ? parent.FullName
                : dir.FullName;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not work out the portable root: {ex}");
            return null;
        }
    }

    private static bool IsWritable(string path)
    {
        var probe = Path.Combine(path, ProbeName);

        try
        {
            Directory.CreateDirectory(path);
            File.WriteAllText(probe, string.Empty);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"{path} is not writable: {ex.Message}");
            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                {
                    File.Delete(probe);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Could not remove the write probe: {ex.Message}");
            }
        }
    }
}
