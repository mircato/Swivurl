using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class RuleConditionsTests
{
    private static RouteContext At(string? source, DateTime now, DayOfWeek[]? weekend = null) =>
        new(source, now, weekend ?? Weekend.Default);

    // 2026-12-07 is a Monday, 2026-12-11 a Friday, 2026-12-13 a Sunday.
    private static readonly DateTime Monday10 = new(2026, 12, 7, 10, 0, 0);
    private static readonly DateTime Friday10 = new(2026, 12, 11, 10, 0, 0);
    private static readonly DateTime Sunday10 = new(2026, 12, 13, 10, 0, 0);

    [Fact]
    public void All_set_conditions_must_match()
    {
        var rule = new Rule { UrlPattern = "jira.com", SourceApps = ["slack"], Days = DayFilter.Workdays, StartTime = "09:00", EndTime = "17:00" };
        Assert.True(RuleConditions.Matches(rule, "https://jira.com/x", At("slack", Monday10)));
        Assert.False(RuleConditions.Matches(rule, "https://jira.com/x", At("teams", Monday10)));
        Assert.False(RuleConditions.Matches(rule, "https://other.com/x", At("slack", Monday10)));
        Assert.False(RuleConditions.Matches(rule, "https://jira.com/x", At("slack", Monday10.AddHours(9))));
        Assert.False(RuleConditions.Matches(rule, "https://jira.com/x", At("slack", Sunday10)));
    }

    [Theory]
    [InlineData("Slack.exe")]
    [InlineData("slack")]
    [InlineData(@"C:\Users\me\AppData\Local\slack\slack.exe")]
    public void App_names_match_with_or_without_exe_and_path(string source)
    {
        var rule = new Rule { SourceApps = ["slack.exe"] };
        Assert.True(RuleConditions.Matches(rule, "https://a.com", At(source, Monday10)));
    }

    [Fact]
    public void After_midnight_part_of_a_night_window_counts_for_the_day_it_started()
    {
        var rule = new Rule { Days = DayFilter.Workdays, StartTime = "22:00", EndTime = "06:00" };
        var saturday3am = new DateTime(2026, 12, 12, 3, 0, 0); // Friday night's window, Friday-Saturday weekend
        var monday3am = new DateTime(2026, 12, 7, 3, 0, 0);    // Sunday night's window
        var weekend = new[] { DayOfWeek.Friday, DayOfWeek.Saturday };
        Assert.False(RuleConditions.Matches(rule, "https://a.com", At(null, saturday3am, weekend)));
        Assert.True(RuleConditions.Matches(rule, "https://a.com", At(null, monday3am, weekend)));
        Assert.True(RuleConditions.Matches(rule, "https://a.com", At(null, monday3am.AddHours(20), weekend))); // Monday 23:00
    }

    [Fact]
    public void Same_start_and_end_means_all_day() =>
        Assert.True(RuleConditions.Matches(new Rule { StartTime = "09:00", EndTime = "09:00" }, "https://a.com", At(null, Monday10.AddHours(5))));

    [Fact]
    public void Matches_everything_ignores_unreadable_times() =>
        Assert.True(RuleConditions.MatchesEverything(new Rule { StartTime = "nonsense" }));

    [Fact]
    public void Disabled_rule_never_matches() =>
        Assert.False(RuleConditions.Matches(new Rule { Enabled = false }, "https://a.com", At(null, Monday10)));

    [Theory]
    [InlineData("Slack")]
    [InlineData("slack.exe")]
    [InlineData("*")]
    public void Source_app_names_are_normalised(string configured) =>
        Assert.True(RuleConditions.Matches(new Rule { SourceApps = [configured] }, "https://a.com", At("slack", Monday10)));

    [Fact]
    public void Source_rule_does_not_match_unknown_source() =>
        Assert.False(RuleConditions.Matches(new Rule { SourceApps = ["*"] }, "https://a.com", At(null, Monday10)));

    [Fact]
    public void Weekend_days_are_configurable()
    {
        var rule = new Rule { Days = DayFilter.Workdays };
        // Friday is a workday with a Sat/Sun weekend but not with a Fri/Sat one (Egypt, Gulf).
        Assert.True(RuleConditions.Matches(rule, "https://a.com", At(null, Friday10, Weekend.Default)));
        Assert.False(RuleConditions.Matches(rule, "https://a.com", At(null, Friday10, Weekend.FridaySaturday)));
        Assert.True(RuleConditions.Matches(rule, "https://a.com", At(null, Sunday10, Weekend.FridaySaturday)));
    }

    [Theory]
    [InlineData("EG", DayOfWeek.Friday)]
    [InlineData("SA", DayOfWeek.Friday)]
    [InlineData("US", DayOfWeek.Sunday)]
    [InlineData(null, DayOfWeek.Sunday)]
    public void Region_default_weekend(string? region, DayOfWeek expectedWeekendDay) =>
        Assert.Contains(expectedWeekendDay, Weekend.ForRegion(region));

    [Theory]
    [InlineData("09:00", "17:00", "08:59", false)]
    [InlineData("09:00", "17:00", "09:00", true)]
    [InlineData("09:00", "17:00", "17:00", false)]
    [InlineData("22:00", "06:00", "23:30", true)]  // wraps past midnight
    [InlineData("22:00", "06:00", "05:59", true)]
    [InlineData("22:00", "06:00", "12:00", false)]
    [InlineData("18:00", null, "19:00", true)]
    [InlineData(null, "08:00", "07:00", true)]
    [InlineData(null, null, "03:00", true)]
    [InlineData("bad", null, "03:00", true)] // unparseable bound is ignored
    public void Time_windows(string? start, string? end, string now, bool expected) =>
        Assert.Equal(expected, RuleConditions.TimeMatches(start, end, TimeOnly.Parse(now)));

    [Fact]
    public void Detects_catch_all_rules()
    {
        Assert.True(RuleConditions.MatchesEverything(new Rule()));
        Assert.False(RuleConditions.MatchesEverything(new Rule { UrlPattern = "a.com" }));
    }

    [Fact]
    public void The_same_start_and_end_time_is_the_whole_day_so_the_rule_catches_everything()
    {
        Assert.True(RuleConditions.MatchesEverything(new Rule { StartTime = "09:00", EndTime = "09:00" }));
        Assert.False(RuleConditions.MatchesEverything(new Rule { StartTime = "09:00", EndTime = "17:00" }));
        Assert.False(RuleConditions.MatchesEverything(new Rule { StartTime = "18:00" }));
    }
}
