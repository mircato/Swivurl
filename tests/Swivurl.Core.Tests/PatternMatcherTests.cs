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
}
