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
    public void Links_without_a_host_are_ignored() =>
        Assert.Null(RememberedSites.Remember(new Settings(), "mailto:x@y.com", Edge, false));
}
