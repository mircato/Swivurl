namespace Swivurl.Core.Models;

public sealed class HistoryEntry
{
    public DateTimeOffset Time { get; set; }
    public string Url { get; set; } = "";
    public string? SourceApp { get; set; }

    /// <summary>Browser or app display name that handled the link.</summary>
    public string? Target { get; set; }

    /// <summary>Name of the rule that decided, or null when the user picked manually.</summary>
    public string? RuleName { get; set; }
}
