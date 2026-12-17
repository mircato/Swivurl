namespace Swivurl.Core.Ipc;

/// <summary>Sent from the launcher to the running app.</summary>
public sealed class LaunchRequest
{
    /// <summary>Null means "just open Swivurl" (e.g. launched from the Start menu).</summary>
    public string? Url { get; set; }
    public string? OriginalUrl { get; set; }

    /// <summary>What was done to the link before it came here, so the picker can say it.</summary>
    public Swivurl.Core.Routing.LinkChanges Changes { get; set; }
    public string? SourceApp { get; set; }

    /// <summary>Browser suggested by a rule when direct opening is turned off.</summary>
    public string? SuggestedBrowserId { get; set; }
    public bool SuggestedPrivate { get; set; }

    /// <summary>Instead of a link: "settings" opens the settings window, "tray" starts quietly, "exit" quits.</summary>
    public string? Command { get; set; }

    /// <summary>With the settings command: the page to show ("about" after an update).</summary>
    public string? Page { get; set; }

    public const string SettingsCommand = "settings";
    public const string TrayCommand = "tray";

    /// <summary>Sent by setup and uninstall so the app closes itself and releases its files.</summary>
    public const string ExitCommand = "exit";
}
