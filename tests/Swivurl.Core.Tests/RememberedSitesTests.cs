using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class RememberedSitesTests
{
    private static readonly BrowserEntry Edge = new() { Id = "edge", Name = "Edge", ExecutablePath = @"C:\x\msedge.exe" };
    private static readonly BrowserEntry Chrome = new() { Id = "chrome", Name = "Chrome", ExecutablePath = @"C:\x\chrome.exe" };

    [Fact]
    public void Remembered_site_routes_there_next_time_including_www_and_subdomains()
    {
        var s = new Settings { Browsers = [Edge, Chrome], Rules = [new Rule { Name = "everything else", UrlPattern = "*", TargetBrowserId = "chrome" }] };
        RememberedSites.Remember(s, "https://www.github.com/a", Edge, openPrivate: false);

        var ctx = RouteContext.Create(null);
        Assert.Equal("edge", RoutePlanner.Plan("https://github.com/b", ctx, s).Browser?.Id);
        Assert.Equal("edge", RoutePlanner.Plan("https://gist.github.com/b", ctx, s).Browser?.Id);
        Assert.Equal("chrome", RoutePlanner.Plan("https://gitlab.com/", ctx, s).Browser?.Id);
    }

    [Fact]
    public void Remembering_again_replaces_instead_of_duplicating()
    {
        var s = new Settings();
        RememberedSites.Remember(s, "https://a.com/", Edge, false);
        RememberedSites.Remember(s, "https://a.com/x", Chrome, true);
        var rule = Assert.Single(s.Rules);
        Assert.Equal("chrome", rule.TargetBrowserId);
        Assert.True(rule.OpenPrivate);
    }

    [Fact]
    public void Hand_written_rules_for_the_same_site_are_kept()
    {
        var s = new Settings { Rules = [new Rule { UrlPattern = "a.com", SourceApps = ["slack"], TargetBrowserId = "edge" }] };
        RememberedSites.Remember(s, "https://a.com/", Chrome, false);
        Assert.Equal(2, s.Rules.Count);
    }

    [Fact]
    public void A_hand_written_rule_for_the_same_site_is_not_deleted()
    {
        var s = new Settings { Browsers = [Edge, Chrome], Rules = [new Rule { Name = "Work stuff", UrlPattern = "a.com", TargetBrowserId = "edge" }] };
        var added = RememberedSites.Remember(s, "https://a.com/", Chrome, false);
        Assert.Equal(2, s.Rules.Count);
        Assert.Same(added, s.Rules[0]); // the newer choice wins, the hand rule is kept
        Assert.True(added!.Remembered);
    }

    [Fact]
    public void Narrower_rules_still_win_after_remembering()
    {
        var fromSlack = new Rule { Name = "Slack links", UrlPattern = "a.com", SourceApps = ["slack"], TargetBrowserId = "edge" };
        var mail = new Rule { Name = "Mail", UrlPattern = "mail.a.com", TargetBrowserId = "edge" };
        var path = new Rule { Name = "Docs", UrlPattern = "a.com/docs", TargetBrowserId = "edge" };
        var broad = new Rule { Name = "Everything", UrlPattern = "*", TargetBrowserId = "edge" };
        var s = new Settings { Browsers = [Edge, Chrome], Rules = [fromSlack, mail, path, broad] };

        RememberedSites.Remember(s, "https://a.com/x", Chrome, false);

        Assert.Equal("a.com", s.Rules[3].UrlPattern); // after the three narrower rules, before the broad one
        Assert.Same(broad, s.Rules[4]);
        var slack = RouteContext.Create("slack");
        var anywhere = RouteContext.Create(null);
        Assert.Equal("edge", RoutePlanner.Plan("https://a.com/x", slack, s).Browser?.Id);
        Assert.Equal("edge", RoutePlanner.Plan("https://mail.a.com/", anywhere, s).Browser?.Id);
        Assert.Equal("edge", RoutePlanner.Plan("https://a.com/docs/1", anywhere, s).Browser?.Id);
        Assert.Equal("chrome", RoutePlanner.Plan("https://a.com/x", anywhere, s).Browser?.Id);
    }

    [Fact]
    public void Remembering_again_keeps_the_rule_where_the_user_moved_it()
    {
        var s = new Settings { Rules = [new Rule { Name = "first", UrlPattern = "*", TargetBrowserId = "edge" }] };
        RememberedSites.Remember(s, "https://a.com/", Edge, false);
        s.Rules.Reverse(); // the user moved it below "first"
        RememberedSites.Remember(s, "https://a.com/", Chrome, false);
        Assert.Equal("first", s.Rules[0].Name);
        Assert.Equal("chrome", s.Rules[1].TargetBrowserId);
    }

    [Fact]
    public void Links_without_a_host_are_ignored() =>
        Assert.Null(RememberedSites.Remember(new Settings(), "mailto:x@y.com", Edge, false));

    [Theory]
    [InlineData("*.github.com", "https://gist.github.com/x")]
    [InlineData("github.com?tab=repositories", "https://github.com/?tab=repositories")]
    [InlineData("github.com/org/*", "https://github.com/org/repo")]
    public void Remembering_a_site_keeps_narrower_rules_for_it_working(string narrower, string link)
    {
        var s = new Settings { Browsers = [Edge, Chrome], Rules = [new Rule { Name = "narrow", UrlPattern = narrower, TargetBrowserId = "chrome" }] };
        RememberedSites.Remember(s, "https://github.com/", Edge, openPrivate: false);

        Assert.Equal("chrome", RoutePlanner.Plan(link, RouteContext.Create(null), s).Browser?.Id);
        Assert.Equal("edge", RoutePlanner.Plan("https://github.com/other", RouteContext.Create(null), s).Browser?.Id);
    }

    [Fact]
    public void Remembering_localhost_keeps_a_rule_for_one_port_working()
    {
        var s = new Settings { Browsers = [Edge, Chrome], Rules = [new Rule { Name = "dev", UrlPattern = "localhost:3000", TargetBrowserId = "chrome" }] };
        RememberedSites.Remember(s, "http://localhost:5000/", Edge, openPrivate: false);

        Assert.Equal("chrome", RoutePlanner.Plan("http://localhost:3000/app", RouteContext.Create(null), s).Browser?.Id);
        Assert.Equal("edge", RoutePlanner.Plan("http://localhost:5000/", RouteContext.Create(null), s).Browser?.Id);
    }
}
