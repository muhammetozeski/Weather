using Weather.Shared.Services;

namespace Weather.Web.Services;

public class FormFactor : IFormFactor
{
    public string GetFormFactor() => "Web";

    public string GetPlatform() => Environment.OSVersion.ToString();

    public bool HasSystemTray => false;
}
