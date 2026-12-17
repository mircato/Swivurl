namespace Swivurl.Core.Models;

/// <summary>
/// One routing rule. Every condition that is set must match (AND). Unset conditions match anything.
/// This single type replaces the four separate rule kinds of the old BrowserPicker.
/// </summary>
public sealed class Rule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;

    // ---- Conditions ----

    /// <summary>Empty = any URL.</summary>
    public string? UrlPattern { get; set; }
    public PatternKind PatternKind { get; set; } = PatternKind.Auto;

    /// <summary>Process names without ".exe" (e.g. "slack"). Empty = any source.</summary>
    public List<string> SourceApps { get; set; } = [];

    public DayFilter Days { get; set; } = DayFilter.Any;

    /// <summary>Local time window "HH:mm". If End &lt; Start the window wraps past midnight.</summary>
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }

    // ---- Action ----

    public string TargetBrowserId { get; set; } = "";
    public bool OpenPrivate { get; set; }

    /// <summary>Added by "Always open ... in the chosen browser" in the picker, not written by hand.</summary>
    public bool Remembered { get; set; }
}

public enum PatternKind
{
    /// <summary>Plain text = domain (and its subdomains) or substring; contains * or ? = wildcard.</summary>
    Auto,
    Wildcard,
    Regex,
}

public enum DayFilter { Any, Workdays, Weekends }

public sealed class RewriteRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>.NET regular expression matched against the full URL.</summary>
    public string Pattern { get; set; } = "";

    /// <summary>Replacement, may use $1, $2 ... The result may use a non-http scheme (e.g. zoommtg://).</summary>
    public string Replacement { get; set; } = "";
}

public sealed class FileRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>e.g. ".pdf, .mp4". Matched against the URL path, ignoring query and fragment.</summary>
    public string Extensions { get; set; } = "";

    public string AppPath { get; set; } = "";
    public string? ExtraArguments { get; set; }
}
