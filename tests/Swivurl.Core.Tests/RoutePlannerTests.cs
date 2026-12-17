using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class RoutePlannerTests
{
    private static readonly BrowserEntry Chrome = new() { Id = "chrome", Name = "Chrome", ExecutablePath = @"C:\x\chrome.exe" };
    private static readonly BrowserEntry Edge = new() { Id = "edge", Name = "Edge", ExecutablePath = @"C:\x\msedge.exe" };
    private static readonly RouteContext FromSlack = new("slack", new DateTime(2026, 12, 7, 10, 0, 0), Weekend.Default);

    private static Settings With(params Rule[] rules) => new() { Browsers = [Chrome, Edge], Rules = [.. rules] };

    [Theory]
    [InlineData(@"C:\Users\me\Desktop\report.html", "file:///C:/Users/me/Desktop/report.html")]
    [InlineData(@"C:\a b\page.HTM", "file:///C:/a%20b/page.HTM")]
    [InlineData("file:///C:/x/page.html", "file:///C:/x/page.html")]
    public void Local_web_pages_go_to_the_picker_as_file_links(string input, string expected)
    {
        var s = With(new Rule { Name = "all", UrlPattern = "*", TargetBrowserId = "edge" });
        var plan = RoutePlanner.Plan(input, FromSlack, s);
        Assert.Equal(RouteAction.ShowPicker, plan.Action);
        Assert.Equal(expected, plan.Url);
        Assert.True(plan.IsBrowsable);
        Assert.NotNull(Launching.LaunchCommandBuilder.ForBrowser(Chrome, plan.Url, false));
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData("file:///C:/x/script.js")]
    public void Other_local_files_are_not_browsable(string input)
    {
        var plan = RoutePlanner.Plan(input, FromSlack, With());
        Assert.False(plan.IsBrowsable);
        Assert.Throws<ArgumentException>(() => Launching.LaunchCommandBuilder.ForBrowser(Chrome, plan.Url, false));
    }

    [Fact]
    public void Planning_without_rewrites_keeps_the_web_link()
    {
        var s = With(new Rule { Name = "zoom", UrlPattern = "zoom.us", TargetBrowserId = "edge" });
        s.RewriteRules = UrlRewriter.Templates();
        s.RewriteRules.ForEach(r => r.Enabled = true);

        Assert.Equal(RouteAction.OpenExternal, RoutePlanner.Plan("https://zoom.us/j/1?pwd=a", FromSlack, s).Action);
        var plan = RoutePlanner.Plan("https://zoom.us/j/1?pwd=a", FromSlack, s, applyRewrites: false);
        Assert.Equal(RouteAction.OpenInBrowser, plan.Action);
        Assert.Equal("https://zoom.us/j/1?pwd=a", plan.Url);
    }

    [Fact]
    public void First_matching_rule_opens_its_browser()
    {
        var s = With(
            new Rule { Name = "work", UrlPattern = "jira.com", TargetBrowserId = "edge", OpenPrivate = true },
            new Rule { Name = "all slack", SourceApps = ["slack"], TargetBrowserId = "chrome" });

        var plan = RoutePlanner.Plan("https://jira.com/x", FromSlack, s);
        Assert.Equal(RouteAction.OpenInBrowser, plan.Action);
        Assert.Equal("edge", plan.Browser?.Id);
        Assert.True(plan.OpenPrivate);

        Assert.Equal("chrome", RoutePlanner.Plan("https://other.com", FromSlack, s).Browser?.Id);
    }

    [Fact]
    public void No_match_shows_picker() =>
        Assert.Equal(RouteAction.ShowPicker, RoutePlanner.Plan("https://a.com", FromSlack, With()).Action);

    [Fact]
    public void Rule_pointing_at_uninstalled_browser_falls_through_to_next_rule()
    {
        var gone = new BrowserEntry { Id = "gone", Name = "Gone", ExecutablePath = @"C:\x\gone.exe", IsInstalled = false };
        var s = With(new Rule { UrlPattern = "a.com", TargetBrowserId = "gone" }, new Rule { UrlPattern = "a.com", TargetBrowserId = "chrome" });
        s.Browsers.Add(gone);
        Assert.Equal("chrome", RoutePlanner.Plan("https://a.com", FromSlack, s).Browser?.Id);
    }

    [Fact]
    public void Direct_open_off_turns_match_into_suggestion()
    {
        var s = With(new Rule { UrlPattern = "a.com", TargetBrowserId = "edge" });
        s.General.OpenDirectlyOnRuleMatch = false;
        var plan = RoutePlanner.Plan("https://a.com", FromSlack, s);
        Assert.Equal(RouteAction.ShowPicker, plan.Action);
        Assert.Equal("edge", plan.Browser?.Id);
    }

    [Fact]
    public void Pipeline_rewrites_then_cleans_then_routes()
    {
        var s = With(new Rule { UrlPattern = "old.reddit.com", TargetBrowserId = "chrome" });
        s.RewriteRules.Add(new RewriteRule { Name = "old", Pattern = @"^https://www\.reddit\.com/(.*)$", Replacement = "https://old.reddit.com/$1" });

        var plan = RoutePlanner.Plan("https://www.reddit.com/r/x?utm_source=share", FromSlack, s);
        Assert.Equal("https://old.reddit.com/r/x", plan.Url);
        Assert.Equal(RouteAction.OpenInBrowser, plan.Action);
        Assert.Equal(3, plan.Trace!.Count);
    }

    [Fact]
    public void Rewrite_to_app_protocol_opens_externally()
    {
        var s = With();
        s.RewriteRules.AddRange(UrlRewriter.Templates());
        s.RewriteRules.ForEach(r => r.Enabled = true);
        Assert.Equal(RouteAction.OpenExternal, RoutePlanner.Plan("https://zoom.us/j/1", FromSlack, s).Action);
    }

    [Fact]
    public void File_rule_beats_browser_rules()
    {
        var s = With(new Rule { UrlPattern = "a.com", TargetBrowserId = "chrome" });
        s.FileRules.Add(new FileRule { Name = "pdf", Extensions = ".pdf, .epub", AppPath = @"C:\reader.exe" });
        Assert.Equal(RouteAction.OpenWithApp, RoutePlanner.Plan("https://a.com/doc.PDF?dl=1", FromSlack, s).Action);
        Assert.Equal(RouteAction.OpenInBrowser, RoutePlanner.Plan("https://a.com/doc.pdf.html", FromSlack, s).Action);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("--utility-cmd-prefix=calc")]
    [InlineData("C:\\x.exe")]
    public void Non_web_input_never_routes_directly(string? input)
    {
        var s = With(new Rule { Name = "catch-all", TargetBrowserId = "chrome" });
        Assert.Equal(RouteAction.ShowPicker, RoutePlanner.Plan(input, FromSlack, s).Action);
    }

    [Theory]
    [InlineData("*.pdf", "https://a.com/doc.PDF", true)]
    [InlineData("pdf", "https://a.com/doc.pdf", true)]
    [InlineData(".pdf; .docx", "https://a.com/x/report.docx?dl=1", true)]
    [InlineData("pdf", "https://a.com/doc%2Epdf", true)]
    [InlineData(".", "https://a.com/odd.", false)]
    [InlineData("*", "https://a.com/anything", false)]
    [InlineData("*.*", "https://a.com/anything.txt", false)]
    [InlineData("pdf", "https://a.com/pdf", false)]
    public void File_rule_extensions_are_read_the_way_people_write_them(string extensions, string url, bool matches)
    {
        var rule = new FileRule { Name = "f", Extensions = extensions, AppPath = @"C:\reader.exe" };
        Assert.Equal(matches, FileRuleMatcher.Find(url, [rule]) is not null);
    }

    [Theory]
    [InlineData(@"\\server\share\page.html")]
    [InlineData("file://server/share/page.html")]
    public void Pages_on_a_network_share_are_not_opened(string link)
    {
        Assert.Null(RoutePlanner.LocalPage(link));
        Assert.False(RoutePlanner.IsBrowsable(link));
    }

    [Fact]
    public void Pages_on_this_pc_still_open() =>
        Assert.Equal("file:///C:/docs/page.html", RoutePlanner.LocalPage(@"C:\docs\page.html"));
}
