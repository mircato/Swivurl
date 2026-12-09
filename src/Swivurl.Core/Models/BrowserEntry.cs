namespace Swivurl.Core.Models;

public sealed class BrowserEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string ExecutablePath { get; set; } = "";

    /// <summary>Chromium profile directory ("Default", "Profile 1") or Firefox profile name.</summary>
    public string? Profile { get; set; }

    /// <summary>Extra arguments written by the user, passed through verbatim before the URL.</summary>
    public string? ExtraArguments { get; set; }

    /// <summary>Overrides the private-window switch guessed from the executable name.</summary>
    public string? PrivateArgument { get; set; }

    public bool Hidden { get; set; }

    /// <summary>True when the user added it by hand; detection never removes these.</summary>
    public bool IsCustom { get; set; }

    /// <summary>True when detection last saw this executable on disk.</summary>
    public bool IsInstalled { get; set; } = true;
}
