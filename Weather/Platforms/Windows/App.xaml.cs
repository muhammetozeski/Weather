using Microsoft.UI.Xaml;
using Weather.Platforms.Windows;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Weather.WinUI;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : MauiWinUIApplication
{
    public App()
    {
        // Before anything can touch a WebView: the loader reads the profile location once,
        // when it builds its environment, so this has to happen first.
        AppLayout.RedirectWebViewProfile();

        this.InitializeComponent();
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        // A second launch (a shortcut click while the app sits in the tray) hands the
        // request to the copy that is already running and gets out of the way.
        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExistingInstance();
            Exit();
            return;
        }

        base.OnLaunched(args);
    }
}
