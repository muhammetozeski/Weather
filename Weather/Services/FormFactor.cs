using Weather.Shared.Services;

namespace Weather.Services;

public class FormFactor : IFormFactor
{
    public string GetFormFactor() => DeviceInfo.Idiom.ToString();

    public string GetPlatform() => $"{DeviceInfo.Platform} {DeviceInfo.VersionString}";

    public bool HasSystemTray => OperatingSystem.IsWindows();
}
