using System.Net;
using Swivurl.Core.Diagnostics;

namespace Swivurl.Core.Routing;

/// <summary>
/// Resolves links from URL shorteners (bit.ly, t.co …) so rules can match the real site.
/// Only hosts in <see cref="KnownHosts"/> are ever contacted — the same request the browser would
/// make when opening the link — with no cookies, and only redirect headers are read. Any failure or
/// timeout returns the original link, so expansion can never lose a click.
/// </summary>
public sealed class ShortLinkExpander : IDisposable
{
    public static readonly IReadOnlySet<string> KnownHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "bit.ly", "bitly.com", "t.co", "tinyurl.com", "goo.gl", "ow.ly", "buff.ly", "is.gd", "v.gd",
        "lnkd.in", "rebrand.ly", "cutt.ly", "t.ly", "shorturl.at", "tiny.cc", "rb.gy", "bit.do",
        "s.id", "fb.me", "trib.al", "dlvr.it", "shorturl.com", "surl.li", "qrco.de", "amzn.to",
        "youtu.be", "aka.ms",
    };

    public const int MaxHops = 6;

    private readonly HttpClient _http;

    public ShortLinkExpander(HttpMessageHandler? handler = null)
    {
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(2),
        };
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Swivurl");
    }

    public static bool IsShortLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
        KnownHosts.Contains(uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host);

    /// <summary>Follows redirects while they stay on shorteners. Never throws.</summary>
    public async Task<string> ExpandAsync(string url, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (!IsShortLink(url))
            return url;
        if (YouTubeShort(url) is { } local)
            return local; // known shape: no need to ask the network

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        string current = url;
        try
        {
            for (int hop = 0; hop < MaxHops && IsShortLink(current); hop++)
            {
                string? next = await NextAsync(current, cts.Token).ConfigureAwait(false);
                if (next is null)
                    break;
                current = next;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UriFormatException)
        {
            Log.Warn($"Could not expand short link ({(cts.IsCancellationRequested ? "timed out" : ex.GetType().Name)}); using it as far as it got");
        }
        return KeepFragment(url, current);
    }

    /// <summary>Like a browser, a redirect target without its own "#part" keeps the one the link had.</summary>
    internal static string KeepFragment(string original, string expanded)
    {
        int hash = original.IndexOf('#');
        if (hash < 0 || expanded == original || expanded.Contains('#'))
            return expanded;
        return expanded + original[hash..];
    }

    /// <summary>youtu.be/ID?t=10 → www.youtube.com/watch?v=ID&amp;t=10, without a request.</summary>
    internal static string? YouTubeShort(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !(uri.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("www.youtu.be", StringComparison.OrdinalIgnoreCase)))
            return null;
        string id = uri.AbsolutePath.Trim('/');
        if (id.Length == 0 || id.Contains('/') || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return null;
        string query = uri.Query.TrimStart('?');
        return $"https://www.youtube.com/watch?v={id}{(query.Length > 0 ? "&" + query : "")}{uri.Fragment}";
    }

    private async Task<string?> NextAsync(string url, CancellationToken token)
    {
        // HEAD first; some shorteners only answer GET. Only headers are read either way.
        using var head = await SendAsync(HttpMethod.Head, url, token).ConfigureAwait(false);
        if (RedirectTarget(head, url) is { } target)
            return target;
        if (head.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented or HttpStatusCode.Forbidden)
        {
            using var get = await SendAsync(HttpMethod.Get, url, token).ConfigureAwait(false);
            return RedirectTarget(get, url);
        }
        return null;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, url);
        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
    }

    /// <summary>Only http(s) targets are accepted: a shortener must not turn a click into file: or an app link.</summary>
    internal static string? RedirectTarget(HttpResponseMessage response, string requestUrl)
    {
        int code = (int)response.StatusCode;
        if (code is < 300 or > 399 || response.Headers.Location is not { } location)
            return null;
        Uri? absolute = location;
        if (!location.IsAbsoluteUri && !Uri.TryCreate(new Uri(requestUrl), location, out absolute))
            return null;
        return absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps ? absolute.AbsoluteUri : null;
    }

    public void Dispose() => _http.Dispose();
}
