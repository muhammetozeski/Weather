using Weather.Shared.Services;

namespace Weather.Wasm.Services;

public class FormFactor : IFormFactor
{
    public string GetFormFactor() => "Web";

    // Everything runs inside the browser here, so the only platform the app can name is
    // the runtime it was compiled for; the host OS is not visible to WebAssembly.
    public string GetPlatform() => "WebAssembly";

    public bool HasSystemTray => false;
}
