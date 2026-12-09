namespace Swivurl.Core.Routing;

/// <param name="SourceApp">Process name of the app the link came from, without ".exe" (e.g. "slack").</param>
/// <param name="Now">Local time, injectable for tests and for the rule tester.</param>
/// <param name="WeekendDays">Which days count as the weekend for "Workdays"/"Weekends" rules.</param>
public sealed record RouteContext(string? SourceApp, DateTime Now, IReadOnlyCollection<DayOfWeek> WeekendDays)
{
    public static RouteContext Create(string? sourceApp, IReadOnlyCollection<DayOfWeek>? weekendDays = null) =>
        new(sourceApp, DateTime.Now, weekendDays ?? Weekend.Default);
}

public static class Weekend
{
    public static readonly DayOfWeek[] Default = [DayOfWeek.Saturday, DayOfWeek.Sunday];
    public static readonly DayOfWeek[] FridaySaturday = [DayOfWeek.Friday, DayOfWeek.Saturday];

    // Countries whose weekend is Friday and Saturday.
    private static readonly HashSet<string> FriSatRegions = new(StringComparer.OrdinalIgnoreCase)
    {
        "EG", "SA", "KW", "QA", "BH", "OM", "JO", "IQ", "SY", "LY", "DZ", "SD", "YE", "BD", "MV", "IL",
    };

    /// <summary>Used once on first run to pick a sensible default; the user can change it afterwards.</summary>
    public static DayOfWeek[] ForRegion(string? twoLetterRegion) =>
        twoLetterRegion is not null && FriSatRegions.Contains(twoLetterRegion) ? FridaySaturday : Default;
}
