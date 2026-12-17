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
}
