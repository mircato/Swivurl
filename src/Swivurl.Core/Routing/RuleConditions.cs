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

        var now = TimeOnly.FromDateTime(context.Now);
        if (!TimeMatches(rule.StartTime, rule.EndTime, now))
            return false;

        // The after-midnight part of a 22:00–06:00 window belongs to the day it started: Friday night's
        // window on workdays still runs until Saturday 06:00, and Sunday night's does not start on Monday.
        var day = IsAfterMidnightPart(rule.StartTime, rule.EndTime, now) ? context.Now.AddDays(-1).DayOfWeek : context.Now.DayOfWeek;
        return DayMatches(rule.Days, day, context.WeekendDays);
    }

    private static bool IsAfterMidnightPart(string? start, string? end, TimeOnly now) =>
        TryParseTime(start, out var s) && TryParseTime(end, out var e) && s > e && now < e;

    /// <summary>A rule with no URL pattern and no source apps would swallow every link; the UI warns about it.</summary>
    public static bool MatchesEverything(Rule rule) =>
        string.IsNullOrWhiteSpace(rule.UrlPattern) && rule.SourceApps.Count == 0 &&
        rule.Days == DayFilter.Any && !LimitsTime(rule.StartTime, rule.EndTime);

    /// <summary>False with no hours, and with the same start and end, which <see cref="TimeMatches"/> reads as the whole day.</summary>
    public static bool LimitsTime(string? start, string? end)
    {
        bool hasStart = TryParseTime(start, out var s);
        bool hasEnd = TryParseTime(end, out var e);
        return (hasStart || hasEnd) && !(hasStart && hasEnd && s == e);
    }

    private static bool SourceMatches(List<string> apps, string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return false;
        source = AppName(source);
        foreach (var app in apps)
        {
            if (string.IsNullOrWhiteSpace(app))
                continue;
            string name = AppName(app);
            if (name == "*" || name.Equals(source, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>"Slack.exe", "C:\...\slack.exe" and "slack" are the same app.</summary>
    public static string AppName(string app)
    {
        string name = app.Trim().Trim('"');
        if (name.Contains('\\') || name.Contains('/'))
            name = Path.GetFileName(name);
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    private static bool DayMatches(DayFilter filter, DayOfWeek day, IReadOnlyCollection<DayOfWeek> weekend) => filter switch
    {
        DayFilter.Workdays => !weekend.Contains(day),
        DayFilter.Weekends => weekend.Contains(day),
        _ => true,
    };

    internal static bool TimeMatches(string? start, string? end, TimeOnly now)
    {
        bool hasStart = TryParseTime(start, out var s);
        bool hasEnd = TryParseTime(end, out var e);

        if (!hasStart && !hasEnd)
            return true;
        if (hasStart && !hasEnd)
            return now >= s;
        if (!hasStart && hasEnd)
            return now < e;

        // The same start and end mean the whole day, not never.
        if (s == e)
            return true;
        // 22:00 to 06:00 wraps past midnight.
        return s < e ? now >= s && now < e : now >= s || now < e;
    }

    /// <summary>"HH:mm" or "H:mm", as rules are written by hand or by older versions.</summary>
    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value?.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
