using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class UrlCleanerTests
{
    private static readonly CleanerSettings On = new();

    [Theory]
    [InlineData("https://a.com/p?utm_source=x&id=5", "https://a.com/p?id=5")]
    [InlineData("https://a.com/p?id=5&fbclid=abc", "https://a.com/p?id=5")]
    [InlineData("https://a.com/p?utm_source=x", "https://a.com/p")]
    [InlineData("https://a.com/p?utm_source=x#frag", "https://a.com/p#frag")]
    [InlineData("https://a.com/p?a=1&utm_medium=x&b=2#f", "https://a.com/p?a=1&b=2#f")]
    [InlineData("https://a.com/p?UTM_SOURCE=x&a=1", "https://a.com/p?a=1")]
    public void Removes_tracking_parameters(string input, string expected) =>
        Assert.Equal(expected, UrlCleaner.Clean(input, On));

    [Theory]
    [InlineData("https://a.com/p?q=%20hello%2Bworld&utm_source=x", "https://a.com/p?q=%20hello%2Bworld")]
    [InlineData("https://a.com/p?b=2&a=1&gclid=z", "https://a.com/p?b=2&a=1")]
    public void Keeps_other_parameters_exactly_as_they_were(string input, string expected) =>
        Assert.Equal(expected, UrlCleaner.Clean(input, On));

    [Theory]
    [InlineData("https://a.com/p?id=5")]
    [InlineData("https://a.com/p")]
    [InlineData("mailto:x@y.com?utm_source=x")]
    [InlineData("not a url")]
    public void Leaves_other_links_untouched(string input) =>
        Assert.Equal(input, UrlCleaner.Clean(input, On));

    [Theory]
    [InlineData("https://example.org/#/view?si=42&utm_source=x")]     // a single-page app's own route
    [InlineData("https://example.org/p#section?utm_source=x")]
    public void Never_touches_the_fragment(string input) =>
        Assert.Equal(input, UrlCleaner.Clean(input, On));

    [Theory]
    [InlineData("https://shop.example/item?si=42", "https://shop.example/item?si=42")]   // si is someone's item id here
    [InlineData("https://www.youtube.com/watch?v=1&si=abc", "https://www.youtube.com/watch?v=1")]
    [InlineData("https://open.spotify.com/track/1?si=abc", "https://open.spotify.com/track/1")]
    public void Site_specific_parameters_are_removed_only_on_their_sites(string input, string expected) =>
        Assert.Equal(expected, UrlCleaner.Clean(input, On));

    [Fact]
    public void Every_utm_parameter_is_removed_unless_disabled()
    {
        Assert.Equal("https://a.com/?id=1", UrlCleaner.Clean("https://a.com/?utm_other=1&id=1", On));
        Assert.Equal("https://a.com/?utm_other=1", UrlCleaner.Clean("https://a.com/?utm_other=1", new CleanerSettings { DisabledParameters = ["utm_other"] }));
    }

    [Fact]
    public void A_parameter_the_user_added_applies_everywhere() =>
        Assert.Equal("https://shop.example/item", UrlCleaner.Clean("https://shop.example/item?si=1", new CleanerSettings { ExtraParameters = ["si"] }));

    [Fact]
    public void Broken_percent_escapes_do_not_throw() =>
        Assert.Equal("https://a.com/?100%=x", UrlCleaner.Clean("https://a.com/?100%=x&utm_source=y", On));

    [Fact]
    public void Respects_disabled_custom_and_off()
    {
        var s = new CleanerSettings { DisabledParameters = ["si"], ExtraParameters = ["ref"] };
        Assert.Equal("https://a.com/?si=1", UrlCleaner.Clean("https://a.com/?si=1&ref=me", s));
        Assert.Equal("https://a.com/?utm_source=x", UrlCleaner.Clean("https://a.com/?utm_source=x", new CleanerSettings { Enabled = false }));
    }

    [Fact]
    public void A_disabled_utm_name_written_with_spaces_is_kept()
    {
        var settings = new CleanerSettings { DisabledParameters = [" utm_campaign "] };
        Assert.Equal("https://a.com/?utm_campaign=x", UrlCleaner.Clean("https://a.com/?utm_campaign=x&utm_source=y", settings));
    }
}
