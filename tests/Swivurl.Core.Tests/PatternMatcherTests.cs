using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class PatternMatcherTests
{
    [Theory]
    [InlineData("https://github.com/x", "github.com", true)]
    [InlineData("https://gist.github.com/x", "github.com", true)]
    [InlineData("https://www.github.com/", "www.github.com", true)]
    [InlineData("https://notgithub.com/", "github.com", false)]
    [InlineData("https://evil.com/?q=github.com", "github.com", false)] // the old substring fallback matched this
    [InlineData("https://github.com/myorg/repo", "github.com/myorg", true)]
    [InlineData("https://github.com/other/repo", "github.com/myorg", false)]
    [InlineData("https://github.com/myorg/repo", "https://www.github.com/myorg", true)]
    [InlineData("https://GITHUB.com/", "github.COM", true)]
    public void Auto_matches_domains_and_paths(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Theory]
    [InlineData("https://mail.google.com/x", "*.google.com", true)]
    [InlineData("https://google.com/x", "*.google.com", false)]
    [InlineData("https://evil.com/mail.google.com", "*.google.com", false)] // host-only when no "/"
    [InlineData("https://github.com/org/repo", "*github.com/org/*", true)]
    [InlineData("https://github.com/x/repo", "*github.com/org/*", false)]
    public void Wildcard_targets_host_without_slash_and_url_with_slash(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Theory]
    [InlineData("https://example.com/work", "example.com/work", true)]
    [InlineData("https://example.com/work/", "example.com/work", true)]
    [InlineData("https://example.com/work/a?b=1", "example.com/work", true)]
    [InlineData("https://example.com/workshop", "example.com/work", false)]
    [InlineData("https://example.com/work-old", "example.com/work", false)]
    [InlineData("https://example.com/work", "example.com/work/", true)]
    [InlineData("https://example.com/caf%C3%A9/menu", "example.com/café", true)] // written as people read it
    public void Auto_paths_match_whole_segments(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Theory]
    [InlineData("http://localhost:3000/app", "localhost:3000", true)]
    [InlineData("http://localhost:4000/app", "localhost:3000", false)]
    [InlineData("https://example.org:444/path/x", "https://example.org:444/path", true)]
    [InlineData("https://example.org/path", "example.org:443", true)]   // the default port counts
    [InlineData("http://example.org/path", "https://example.org/path", false)] // a written scheme counts too
    public void Auto_respects_ports_and_schemes(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Theory]
    [InlineData("https://example.com/page?id=1", "example.com/page?id=1", true)]
    [InlineData("https://example.com/page?id=1&x=2", "example.com/page?id=1", true)]
    [InlineData("https://example.com/page?id=2", "example.com/page?id=1", false)]
    [InlineData("https://example.com/pagex?id=1", "example.com/page?id=1", false)]
    public void Auto_question_mark_is_a_query_not_a_wildcard(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Theory]
    [InlineData("https://a.example.com/doc", "*.example.com/*", true)]
    [InlineData("https://unrelated.org/dir/a.example.com/doc", "*.example.com/*", false)]
    [InlineData("https://example.org/a?q=x.example.com/doc", "*.example.com/*", false)]
    [InlineData("https://sub.github.com/repo", "https://*.github.com/*", true)]
    [InlineData("http://sub.github.com/repo", "https://*.github.com/*", false)]
    [InlineData("http://localhost:3000/x", "localhost:*/*", true)]
    public void Wildcards_match_host_and_path_separately(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Fact]
    public void Regex_matches_whole_url_case_insensitively() =>
        Assert.True(PatternMatcher.IsMatch("https://JIRA.corp.com/browse/X-1", @"jira\..*/browse/", PatternKind.Regex));

    [Fact]
    public void Invalid_regex_never_matches_and_is_reported()
    {
        Assert.False(PatternMatcher.IsMatch("https://a.com", "([", PatternKind.Regex));
        Assert.NotNull(PatternMatcher.Validate("([", PatternKind.Regex));
        Assert.Null(PatternMatcher.Validate("a+", PatternKind.Regex));
    }

    [Fact]
    public void Catastrophic_regex_times_out_instead_of_hanging()
    {
        string url = "https://a.com/" + new string('a', 40) + "!";
        Assert.False(PatternMatcher.IsMatch(url, "^(a+)+$", PatternKind.Regex));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_pattern_never_matches(string? pattern) =>
        Assert.False(PatternMatcher.IsMatch("https://a.com", pattern, PatternKind.Auto));

    [Theory]
    [InlineData("https://مثال.مصر/صفحة", "مثال.مصر", true)]
    [InlineData("https://xn--mgbh0fb.xn--wgbh1c/", "مثال.مصر", true)]
    [InlineData("https://مثال.مصر/", "xn--mgbh0fb.xn--wgbh1c", true)]
    [InlineData("https://sub.xn--mgbh0fb.xn--wgbh1c/", "*.مثال.مصر", true)]
    [InlineData("https://bücher.de/", "مثال.مصر", false)]
    public void Non_latin_domains_match_in_either_form(string url, string pattern, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(url, pattern, PatternKind.Auto));

    [Theory]
    [InlineData("www.github.com", "github.com")]
    [InlineData("WWW.example.co.uk", "example.co.uk")]
    [InlineData("www.com", "www.com")]
    [InlineData("www.local", "www.local")]
    [InlineData("github.com", "github.com")]
    public void Www_is_dropped_only_when_a_real_name_is_left(string host, string expected) =>
        Assert.Equal(expected, PatternMatcher.WithoutWww(host));

    [Fact]
    public void A_rule_for_www_com_does_not_match_every_com_site()
    {
        Assert.False(PatternMatcher.IsMatch("https://example.com/", "www.com", PatternKind.Auto));
        Assert.True(PatternMatcher.IsMatch("https://www.com/", "www.com", PatternKind.Auto));
    }

    [Theory]
    [InlineData("https://example.com/?tab=1", true)]
    [InlineData("https://example.com/page?tab=2", true)]
    [InlineData("https://sub.example.com/?tab=1", false)]
    [InlineData("https://example.com/?other=1", false)]
    public void A_star_in_the_query_of_a_site_pattern_matches_the_query(string link, bool expected) =>
        Assert.Equal(expected, PatternMatcher.IsMatch(link, "example.com?tab=*", PatternKind.Auto));

    [Theory]
    [InlineData("github.com")]
    [InlineData("*.github.com")]
    public void A_fully_qualified_host_with_a_final_dot_is_the_same_site(string pattern)
    {
        Assert.True(PatternMatcher.IsMatch("https://gist.github.com./x", pattern, PatternKind.Auto));
        Assert.True(PatternMatcher.IsMatch("https://gist.github.com/x", pattern + ".", PatternKind.Auto));
    }

    [Fact]
    public void An_arabic_pattern_with_a_wildcard_label_matches_a_link_written_in_xn_form()
    {
        string ascii = new Uri("http://مثال.مصر/").IdnHost; // xn--mgbh0fb.xn--wgbh1c
        Assert.True(PatternMatcher.IsMatch($"https://sub.{ascii}/", "*.مثال.مصر", PatternKind.Auto));
        Assert.True(PatternMatcher.IsMatch($"https://{ascii.Split('.')[0]}.shop.{ascii.Split('.')[1]}/", "مثال.*.مصر", PatternKind.Auto));
    }
}
