using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class RedirectUnwrapperTests
{
    private const string SafeLink =
        "https://eur01.safelinks.protection.outlook.com/?url=https%3A%2F%2Fgithub.com%2Fmircato%2FSwivurl&data=05%7C02&sdata=abc&reserved=0";

    [Theory]
    [InlineData("https://www.google.com/url?q=https://github.com/x&sa=D&ust=1", "https://github.com/x", "Google")]
    [InlineData("https://www.google.com.eg/url?sa=t&url=https%3A%2F%2Fexample.org%2Fa%3Fb%3D1", "https://example.org/a?b=1", "Google")]
    [InlineData("https://google.co.uk/url?q=http://example.org/", "http://example.org/", "Google")]
    [InlineData("https://l.facebook.com/l.php?u=https%3A%2F%2Fexample.org%2F&h=AT0", "https://example.org/", "Facebook")]
    [InlineData("https://lm.facebook.com/l.php?u=https%3A%2F%2Fexample.org%2F", "https://example.org/", "Facebook")]
    [InlineData("https://l.instagram.com/?u=https%3A%2F%2Fexample.org%2F&e=x", "https://example.org/", "Instagram")]
    [InlineData("https://www.youtube.com/redirect?event=video_description&q=https%3A%2F%2Fexample.org", "https://example.org", "YouTube")]
    [InlineData("https://www.linkedin.com/safety/go?url=https%3A%2F%2Fexample.org&trk=x", "https://example.org", "LinkedIn")]
    [InlineData("https://slack-redir.net/link?url=https%3A%2F%2Fexample.org", "https://example.org", "Slack")]
    [InlineData("https://steamcommunity.com/linkfilter/?url=https://example.org", "https://example.org", "Steam")]
    [InlineData("https://vk.com/away.php?to=https%3A%2F%2Fexample.org&cc_key=", "https://example.org", "VK")]
    public void Redirects_give_the_link_inside(string wrapped, string expected, string service)
    {
        var inner = RedirectUnwrapper.Unwrap(wrapped);
        Assert.NotNull(inner);
        Assert.Equal(expected, inner.Url);
        Assert.Equal(service, inner.Service);
        Assert.False(inner.KeepWrapper);
    }

    [Fact]
    public void Safe_links_give_the_link_inside_but_are_kept_for_the_check()
    {
        var inner = RedirectUnwrapper.Unwrap(SafeLink);
        Assert.NotNull(inner);
        Assert.Equal("https://github.com/mircato/Swivurl", inner.Url);
        Assert.True(inner.KeepWrapper);
    }

    [Fact]
    public void A_redirect_inside_safe_links_is_followed_and_the_check_still_kept()
    {
        string google = "https://www.google.com/url?q=https%3A%2F%2Fexample.org%2Fdoc";
        string wrapped = "https://nam02.safelinks.protection.outlook.com/?url=" + Uri.EscapeDataString(google) + "&data=1";
        var inner = RedirectUnwrapper.Unwrap(wrapped);
        Assert.NotNull(inner);
        Assert.Equal("https://example.org/doc", inner.Url);
        Assert.Equal("Microsoft Safe Links", inner.Service);
        Assert.True(inner.KeepWrapper);
    }

    [Theory]
    [InlineData("https://www.google.com/search?q=https://example.org")]  // a search, not a redirect
    [InlineData("https://google.evil.com/url?q=https://example.org")]    // not Google
    [InlineData("https://notgoogle.com/url?q=https://example.org")]
    [InlineData("https://www.google.com/url?q=javascript:alert(1)")]     // never anything but a web link
    [InlineData("https://www.google.com/url?q=file:///C:/Windows/win.ini")]
    [InlineData("https://l.facebook.com/l.php?u=")]
    [InlineData("https://github.com/?url=https://example.org")]
    [InlineData("not a link")]
    public void Other_links_are_left_alone(string url)
    {
        Assert.Null(RedirectUnwrapper.Unwrap(url));
        Assert.Equal(url, RedirectUnwrapper.Target(url));
    }

    private static readonly BrowserEntry Chrome = new() { Id = "chrome", Name = "Chrome", ExecutablePath = @"C:\x\chrome.exe" };
    private static readonly BrowserEntry Edge = new() { Id = "edge", Name = "Edge", ExecutablePath = @"C:\x\msedge.exe" };
    private static readonly RouteContext Now = new(null, new DateTime(2026, 12, 7, 10, 0, 0), Weekend.Default);

    private static Settings WithGitHubRule() => new()
    {
        Browsers = [Chrome, Edge],
        Rules = [new Rule { Name = "GitHub", UrlPattern = "github.com", TargetBrowserId = "chrome" }],
    };

    [Fact]
    public void Rules_see_the_real_site_and_a_plain_redirect_opens_it_directly()
    {
        var plan = RoutePlanner.Plan("https://www.google.com/url?q=https%3A%2F%2Fgithub.com%2Fx%3Futm_source%3Dmail", Now, WithGitHubRule());
        Assert.Equal(RouteAction.OpenInBrowser, plan.Action);
        Assert.Equal(Chrome, plan.Browser);
        Assert.Equal("https://github.com/x", plan.Url);
        Assert.Equal(LinkChanges.Unwrapped | LinkChanges.TrackingRemoved, plan.Changes);
    }

    [Fact]
    public void Rules_see_the_real_site_inside_safe_links_but_the_safe_link_opens()
    {
        var plan = RoutePlanner.Plan(SafeLink, Now, WithGitHubRule());
        Assert.Equal(RouteAction.OpenInBrowser, plan.Action);
        Assert.Equal(Chrome, plan.Browser);
        Assert.Equal(SafeLink, plan.Url);
        Assert.Equal(LinkChanges.Scanned, plan.Changes);
    }

    [Fact]
    public void A_rewrite_of_the_real_link_inside_safe_links_opens_the_rewritten_link()
    {
        var s = WithGitHubRule();
        s.RewriteRules = [new RewriteRule { Name = "gh", Pattern = "^https://github\\.com/(.*)$", Replacement = "https://gitlab.com/$1" }];
        var plan = RoutePlanner.Plan(SafeLink, Now, s);
        Assert.Equal("https://gitlab.com/mircato/Swivurl", plan.Url);
    }

    [Fact]
    public void Turned_off_redirects_are_routed_as_they_came()
    {
        var s = WithGitHubRule();
        s.General.UnwrapRedirects = false;
        var plan = RoutePlanner.Plan(SafeLink, Now, s);
        Assert.Equal(RouteAction.ShowPicker, plan.Action);
        Assert.Equal(LinkChanges.None, plan.Changes);
    }
}
