using Swivurl.Core.Models;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class CopiedLinkTests
{
    [Theory]
    [InlineData("https://github.com/mircato/Swivurl", "https://github.com/mircato/Swivurl")]
    [InlineData("  http://example.org/a?b=1#c \r\n", "http://example.org/a?b=1#c")]
    [InlineData("www.example.org/docs", "https://www.example.org/docs")]
    [InlineData("http://localhost:3000/app", "http://localhost:3000/app")]
    [InlineData("https://مثال.مصر/", "https://مثال.مصر/")]
    public void One_web_link_is_offered(string text, string expected) =>
        Assert.Equal(expected, CopiedLink.Find(text));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("see https://example.org for more")]       // a sentence with a link in it
    [InlineData("https://example.org https://example.com")] // two links
    [InlineData("example.org")]                             // could be anything: a file name, a word
    [InlineData("ftp://example.org/file")]
    [InlineData("mailto:someone@example.org")]
    [InlineData("C:\\Users\\me\\file.html")]
    [InlineData("file:///C:/x/page.html")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://intranet")]                        // no dot: usually a placeholder
    [InlineData("https://user:secret@example.org/")]        // a password in the link
    [InlineData("correct horse battery staple")]
    public void Anything_else_is_not(string text) =>
        Assert.Null(CopiedLink.Find(text));

    [Fact]
    public void Very_long_text_is_not_a_link() =>
        Assert.Null(CopiedLink.Find("https://example.org/" + new string('a', 5000)));

    [Theory]
    [InlineData("chrome")]
    [InlineData("MSEDGE")]
    [InlineData("firefox")]
    [InlineData("mybrowser")] // added by hand
    public void Copies_in_a_browser_are_recognised(string source)
    {
        BrowserEntry[] browsers = [new() { Name = "Mine", ExecutablePath = @"C:\Tools\mybrowser.exe" }];
        Assert.True(CopiedLink.IsFromBrowser(source, browsers));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("notepad")]
    [InlineData("OUTLOOK")]
    public void Copies_in_other_apps_are_not_from_a_browser(string? source) =>
        Assert.False(CopiedLink.IsFromBrowser(source, []));

    [Fact]
    public void Copied_links_are_offered_by_default_but_not_from_browsers()
    {
        var general = new Settings().General;
        Assert.True(general.OfferCopiedLinks);
        Assert.False(general.OfferCopiedLinksFromBrowsers);
    }
}
