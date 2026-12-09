using System.Globalization;
using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

public static class RuleConditions
{
    public static bool Matches(Rule rule, string url, RouteContext context)
    {
        if (!rule.Enabled)
            return false;

        if (!string.IsNullOrWhiteSpace(rule.UrlPattern) && !PatternMatcher.IsMatch(url, rule.UrlPattern, rule.PatternKind))
            return false;

        if (rule.SourceApps.Count > 0 && !SourceMatches(rule.SourceApps, context.SourceApp))
            return false;

        if (!DayMatches(rule.Days, context.Now.DayOfWeek, context.WeekendDays))
            return false;

        return TimeMatches(rule.StartTime, rule.EndTime, TimeOnly.FromDateTime(context.Now));
    }

    /// <summary>A rule with no URL pattern and no source apps would swallow every link; the UI warns about it.</summary>
    public static bool MatchesEverything(Rule rule) =>
        string.IsNullOrWhiteSpace(rule.UrlPattern) && rule.SourceApps.Count == 0 &&
        rule.Days == DayFilter.Any && rule.StartTime is null && rule.EndTime is null;

    private static bool SourceMatches(List<string> apps, string? source)
    {
        if (string.IsNullOrEmpty(source))
            return false;
        foreach (var app in apps)
        {
            string name = app.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name[..^4];
            if (name == "*" || name.Equals(source, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool DayMatches(DayFilter filter, DayOfWeek day, IReadOnlyCollection<DayOfWeek> weekend) => filter switch
    {
        DayFilter.Workdays => !weekend.Contains(day),
        DayFilter.Weekends => weekend.Contains(day),
        _ => true,
    };

    internal static bool TimeMatches(string? start, string? end, TimeOnly now)
    {
        bool hasStart = TryParse(start, out var s);
        bool hasEnd = TryParse(end, out var e);

        if (!hasStart && !hasEnd)
            return true;
        if (hasStart && !hasEnd)
            return now >= s;
        if (!hasStart && hasEnd)
            return now < e;

        // 22:00 to 06:00 wraps past midnight.
        return s <= e ? now >= s && now < e : now >= s || now < e;
    }

    private static bool TryParse(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value?.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
