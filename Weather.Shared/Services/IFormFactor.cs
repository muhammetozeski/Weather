namespace Weather.Shared.Services;

/// <summary>Lets the shared UI ask what kind of shell it is running inside.</summary>
public interface IFormFactor
{
    string GetFormFactor();

    string GetPlatform();

    /// <summary>
    /// True in the desktop shell, which owns the notification-area icon and therefore
    /// the settings that only make sense there.
    /// </summary>
    bool HasSystemTray { get; }
}
