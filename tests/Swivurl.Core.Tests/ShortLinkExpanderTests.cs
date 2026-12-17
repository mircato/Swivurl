using System.Net;
using Swivurl.Core.Routing;

namespace Swivurl.Core.Tests;

public class ShortLinkExpanderTests
{
    /// <summary>Answers from a fixed table and records every request, so no test touches the network.</summary>
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Redirect(string to) => new(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } };
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("https://bit.ly/abc", true)]
    [InlineData("http://www.t.co/x", true)]
    [InlineData("https://github.com/x", false)]
    [InlineData("https://notbit.ly/x", false)]
    [InlineData("mailto:a@bit.ly", false)]
    public void Recognizes_shorteners_only(string url, bool expected) => Assert.Equal(expected, ShortLinkExpander.IsShortLink(url));

    [Fact]
    public async Task Follows_a_chain_of_shorteners_and_stops_at_the_real_site()
    {
        var handler = new FakeHandler(r => r.RequestUri!.Host switch
        {
            "t.co" => Redirect("https://bit.ly/next"),
            "bit.ly" => Redirect("https://github.com/dotnet/runtime?x=1"),
            _ => throw new InvalidOperationException("the real site must not be contacted"),
        });
        using var expander = new ShortLinkExpander(handler);

        string result = await expander.ExpandAsync("https://t.co/abc", Timeout, TestContext.Current.CancellationToken);

        Assert.Equal("https://github.com/dotnet/runtime?x=1", result);
        Assert.Equal(["HEAD https://t.co/abc", "HEAD https://bit.ly/next"], handler.Requests);
    }

    [Fact]
    public async Task Falls_back_to_GET_when_HEAD_is_refused()
    {
        var handler = new FakeHandler(r => r.Method == HttpMethod.Head ? new HttpResponseMessage(HttpStatusCode.MethodNotAllowed) : Redirect("https://example.com/"));
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal("https://example.com/", await expander.ExpandAsync("https://bit.ly/a", Timeout, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("ms-settings:privacy")]
    public async Task Refuses_non_web_targets(string target)
    {
        using var expander = new ShortLinkExpander(new FakeHandler(_ => Redirect(target)));
        Assert.Equal("https://bit.ly/a", await expander.ExpandAsync("https://bit.ly/a", Timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Relative_redirects_resolve_against_the_shortener()
    {
        var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/a" ? Redirect("/b") : Redirect("https://example.com/final"));
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal("https://example.com/final", await expander.ExpandAsync("https://bit.ly/a", Timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Errors_loops_and_slowness_return_the_link_unchanged()
    {
        using var failing = new ShortLinkExpander(new FakeHandler(_ => throw new HttpRequestException("offline")));
        Assert.Equal("https://bit.ly/a", await failing.ExpandAsync("https://bit.ly/a", Timeout, TestContext.Current.CancellationToken));

        var loop = new FakeHandler(_ => Redirect("https://bit.ly/a"));
        using var looping = new ShortLinkExpander(loop);
        Assert.Equal("https://bit.ly/a", await looping.ExpandAsync("https://bit.ly/a", Timeout, TestContext.Current.CancellationToken));
        Assert.Equal(ShortLinkExpander.MaxHops, loop.Requests.Count);

        using var slow = new ShortLinkExpander(new SlowHandler());
        var started = DateTime.UtcNow;
        Assert.Equal("https://bit.ly/a", await slow.ExpandAsync("https://bit.ly/a", TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task Other_links_are_not_contacted()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException());
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal("https://github.com/", await expander.ExpandAsync("https://github.com/", Timeout, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Theory]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?si=abc&t=42", "https://www.youtube.com/watch?v=dQw4w9WgXcQ&si=abc&t=42")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    public async Task YouTube_short_links_are_expanded_without_the_network(string link, string expected)
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("no network expected"));
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal(expected, await expander.ExpandAsync(link, Timeout, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task The_fragment_of_the_short_link_is_kept()
    {
        var handler = new FakeHandler(_ => Redirect("https://example.org/doc"));
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal("https://example.org/doc#part2", await expander.ExpandAsync("https://bit.ly/doc#part2", Timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_target_with_its_own_fragment_keeps_that_one()
    {
        var handler = new FakeHandler(_ => Redirect("https://example.org/doc#theirs"));
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal("https://example.org/doc#theirs", await expander.ExpandAsync("https://bit.ly/doc#mine", Timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_shortener_that_rejects_HEAD_with_400_is_asked_with_GET()
    {
        var handler = new FakeHandler(r => r.Method == HttpMethod.Head ? new HttpResponseMessage(HttpStatusCode.BadRequest) : Redirect("https://example.com/real"));
        using var expander = new ShortLinkExpander(handler);
        Assert.Equal("https://example.com/real", await expander.ExpandAsync("https://bit.ly/x", Timeout, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_page_that_redirects_itself_is_followed_but_only_to_a_web_link()
    {
        static HttpResponseMessage Page(string html) => new(HttpStatusCode.OK) { Content = new StringContent(html, System.Text.Encoding.UTF8, "text/html") };
        using var expander = new ShortLinkExpander(new FakeHandler(r => r.Method == HttpMethod.Head
            ? new HttpResponseMessage(HttpStatusCode.OK)
            : Page("<html><head><META HTTP-EQUIV=\"Refresh\" CONTENT=\"0; URL=https://example.com/a?x=1&amp;y=2\"></head></html>")));
        Assert.Equal("https://example.com/a?x=1&y=2", await expander.ExpandAsync("https://t.co/x", Timeout, TestContext.Current.CancellationToken));

        Assert.Null(ShortLinkExpander.MetaRefreshTarget("<meta http-equiv='refresh' content='0;url=file:///C:/x'>", "https://t.co/x"));
        Assert.Equal("https://t.co/next", ShortLinkExpander.MetaRefreshTarget("<meta http-equiv=refresh content='1; url=/next'>", "https://t.co/x"));
        Assert.Null(ShortLinkExpander.MetaRefreshTarget("<p>no redirect here</p>", "https://t.co/x"));
    }

    [Theory]
    [InlineData("<meta content=\"0; url=https://example.com/a\" http-equiv=\"refresh\">")]
    [InlineData("<meta http-equiv=refresh content=0;url=https://example.com/a>")]
    [InlineData("<META HTTP-EQUIV='Refresh' CONTENT='5,URL=https://example.com/a'>")]
    [InlineData("<meta charset=utf-8><meta name=x content=y><meta http-equiv=\"refresh\" content=\"0;URL='https://example.com/a'\">")]
    public void A_meta_refresh_is_found_in_any_attribute_order_and_quoting(string html) =>
        Assert.Equal("https://example.com/a", ShortLinkExpander.MetaRefreshTarget(html, "https://t.co/x"));
}
