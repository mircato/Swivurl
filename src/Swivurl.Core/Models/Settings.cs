namespace Swivurl.Core.Models;

/// <summary>
/// Everything the user configures. Persisted as JSON in %APPDATA%\Swivurl\settings.json.
/// History is intentionally NOT stored here (see <see cref="Storage.HistoryStore"/>), so that
/// opening a link never rewrites the user's settings file.
/// </summary>
public sealed class Settings
{
    /// <summary>Bumped whenever the on-disk shape changes; see <see cref="Storage.SettingsMigrator"/>.</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public List<BrowserEntry> Browsers { get; set; } = [];

    /// <summary>Evaluated top to bottom; the first enabled rule that matches wins.</summary>
    public List<Rule> Rules { get; set; } = [];

    public List<RewriteRule> RewriteRules { get; set; } = [];
    public List<FileRule> FileRules { get; set; } = [];

    /// <summary>Browser used when nothing matches and the picker cannot be shown.</summary>
    public string? FallbackBrowserId { get; set; }

    public CleanerSettings Cleaner { get; set; } = new();
    public HistorySettings History { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public GeneralSettings General { get; set; } = new();
}

public sealed class GeneralSettings
{
    public bool LaunchAtStartup { get; set; }
    public bool KeepRunningInTray { get; set; } = true;

    /// <summary>When off, matching rules only pre-select a browser in the picker instead of opening directly.</summary>
    public bool OpenDirectlyOnRuleMatch { get; set; } = true;

    /// <summary>Resolve bit.ly-style links before routing. Off by default because it contacts the network.</summary>
    public bool ExpandShortLinks { get; set; }

    /// <summary>
    /// Read the real link inside Google, Facebook and similar redirects (no network). On by default: it only
    /// skips a hop. Safe Links keeps its check; only rules see the real link.
    /// </summary>
    public bool UnwrapRedirects { get; set; } = true;

    /// <summary>
    /// After a link is copied, offer to open it in a browser. The clipboard is read only while Swivurl runs,
    /// and never copies marked as secret.
    /// </summary>
    public bool OfferCopiedLinks { get; set; } = true;

    /// <summary>
    /// Also offer links copied inside a browser. Off by default: copying from the address bar is common
    /// and the link is usually already open where the user wants it.
    /// </summary>
    public bool OfferCopiedLinksFromBrowsers { get; set; }

    /// <summary>Look for a newer version once a day (only the release feed is contacted).</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Days that count as the weekend for rules. Null until first run picks a default for the region.</summary>
    public List<DayOfWeek>? WeekendDays { get; set; }
}

public sealed class CleanerSettings
{
    public bool Enabled { get; set; } = true;
    public List<string> ExtraParameters { get; set; } = [];
    public List<string> DisabledParameters { get; set; } = [];
}

public sealed class HistorySettings
{
    public bool Enabled { get; set; } = true;
    public int MaxEntries { get; set; } = 200;
}

public sealed class AppearanceSettings
{
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public BackdropKind Backdrop { get; set; } = BackdropKind.Mica;

    /// <summary>"system" or a code from <see cref="Localization.UiLanguages"/> ("en", "ar", "pt-BR").</summary>
    public string Language { get; set; } = "system";
}

public enum ThemeMode { System, Light, Dark }
public enum BackdropKind { Mica, MicaAlt, Acrylic, None }
