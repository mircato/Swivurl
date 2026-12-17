using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class UrlRewriterTests
{
    [Fact]
    public void Zoom_template_rewrites_to_desktop_link()
    {
        var rules = UrlRewriter.Templates();
        rules.ForEach(r => r.Enabled = true);
        var result = UrlRewriter.Rewrite("https://us02web.zoom.us/j/123456?pwd=abc", rules);
        Assert.Equal("zoommtg://zoom.us/join?confno=123456&pwd=abc", result.Url);
    }

    [Theory]
    [InlineData("https://zoom.us/j/123?utm_source=slack&pwd=abc", "zoommtg://zoom.us/join?confno=123&pwd=abc")]
    [InlineData("https://zoom.us/j/123?pwd=abc&from=x", "zoommtg://zoom.us/join?confno=123&pwd=abc")]
    [InlineData("https://zoom.us/j/123", "zoommtg://zoom.us/join?confno=123&pwd=")]
    [InlineData("https://zoom.us/j/123#pwd=nope", "zoommtg://zoom.us/join?confno=123&pwd=")]
    public void Zoom_template_finds_the_password_anywhere_in_the_query(string link, string expected)
    {
        var rules = UrlRewriter.Templates();
        rules.ForEach(r => r.Enabled = true);
        Assert.Equal(expected, UrlRewriter.Rewrite(link, rules).Url);
    }

    [Theory]
    [InlineData("https://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0?context=y", "msteams://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0?context=y")]
    [InlineData("https://teams.microsoft.com/meet/2345678901?p=AbCdEf", "msteams://teams.microsoft.com/meet/2345678901?p=AbCdEf")]
    public void Teams_template_handles_old_and_new_meeting_links(string link, string expected)
    {
        var rules = UrlRewriter.Templates();
        rules.ForEach(r => r.Enabled = true);
        Assert.Equal(expected, UrlRewriter.Rewrite(link, rules).Url);
    }

    [Fact]
    public void Only_the_first_match_is_replaced_and_the_text_around_it_kept()
    {
        var rules = new List<RewriteRule> { new() { Name = "r", Pattern = "^https://old\\.com/(\\w+)", Replacement = "https://new.com/$1" } };
        Assert.Equal("https://new.com/p?q=old.com/z", UrlRewriter.Rewrite("https://old.com/p?q=old.com/z", rules).Url);
        var unanchored = new List<RewriteRule> { new() { Name = "r", Pattern = "http://", Replacement = "https://" } };
        Assert.Equal("https://a.com/?next=http://b.com", UrlRewriter.Rewrite("http://a.com/?next=http://b.com", unanchored).Url);
    }

    [Fact]
    public void First_enabled_match_wins_and_disabled_rules_are_skipped()
    {
        var rules = new List<RewriteRule>
        {
            new() { Name = "off", Enabled = false, Pattern = "a.com", Replacement = "https://off.com/" },
            new() { Name = "one", Pattern = "^https://a.com/(.*)$", Replacement = "https://one.com/$1" },
            new() { Name = "two", Pattern = "^https://a.com/(.*)$", Replacement = "https://two.com/$1" },
        };
        var result = UrlRewriter.Rewrite("https://a.com/x", rules);
        Assert.Equal("one", result.Rule?.Name);
        Assert.Equal("https://one.com/x", result.Url);
    }

    [Theory]
    [InlineData("https://x.com/$1", true)]
    [InlineData("zoommtg://join?$1", true)]
    public void Literal_scheme_results_are_allowed(string replacement, bool ok) =>
        Assert.Equal(ok, UrlRewriter.Rewrite("https://a.com/q", [new() { Pattern = "^https://a.com/(.*)$", Replacement = replacement }]).IsRewritten);

    [Fact]
    public void Scheme_taken_from_the_incoming_link_must_be_web()
    {
        // A loose rule that copies the whole incoming value cannot be abused to produce file: or other schemes.
        var rule = new RewriteRule { Pattern = "^(.*)!go$", Replacement = "$1" };
        Assert.False(UrlRewriter.Rewrite("file:///C:/Windows/System32/calc.exe!go", [rule]).IsRewritten);
        Assert.False(UrlRewriter.Rewrite("ms-settings:privacy!go", [rule]).IsRewritten);
        Assert.True(UrlRewriter.Rewrite("https://ok.com/!go", [rule]).IsRewritten);
    }

    [Fact]
    public void File_scheme_is_refused_even_when_literal() =>
        Assert.False(UrlRewriter.Rewrite("https://a.com/x", [new() { Pattern = "^https://a.com/(.*)$", Replacement = "file:///C:/$1" }]).IsRewritten);

    [Fact]
    public void Invalid_regex_is_skipped() =>
        Assert.False(UrlRewriter.Rewrite("https://a.com", [new() { Pattern = "([", Replacement = "https://b.com" }]).IsRewritten);

    [Fact]
    public void A_rule_that_changes_a_port_inside_the_link_works()
    {
        var rules = new List<RewriteRule> { new() { Enabled = true, Pattern = "localhost:3000", Replacement = "localhost:8080" } };
        Assert.Equal("https://localhost:8080/app", UrlRewriter.Rewrite("https://localhost:3000/app", rules).Url);
    }

    [Fact]
    public void A_rule_that_rewrites_part_of_the_scheme_still_cannot_make_a_file_link()
    {
        var rules = new List<RewriteRule> { new() { Enabled = true, Pattern = "ttps://", Replacement = "ile://" } };
        Assert.False(UrlRewriter.Rewrite("https://server/share/x.html", rules).IsRewritten);
    }
}
