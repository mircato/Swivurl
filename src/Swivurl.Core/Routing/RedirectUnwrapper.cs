namespace Swivurl.Core.Routing;

/// <summary>A link found inside a redirect link, and whether the redirect is a security check to keep.</summary>
/// <param name="Service">Who wrapped it ("Google", "Microsoft Safe Links"), for the rule tester.</param>
/// <param name="KeepWrapper">
/// True for a security scanner (Safe Links): rules look at the real site, but the link still opens
/// through the scanner, so the check an organization set up keeps working.
/// </param>
public sealed record UnwrappedLink(string Url, string Service, bool KeepWrapper);

/// <summary>
/// Finds the real link inside redirect links that carry it in their query (Google's /url?q=, Facebook's
/// l.php?u=, Microsoft Safe Links' ?url=, …). Nothing is fetched: the target is read from the link
/// itself, so it works offline and contacts nobody.
/// </summary>
public static class RedirectUnwrapper
{
    private sealed record Wrapper(string Service, Func<string, bool> Host, Func<string, bool> Path, string[] Parameters, bool KeepWrapper = false);

    private static bool Is(string host, string name) =>
        host.Equals(name, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + name, StringComparison.OrdinalIgnoreCase);

    private static bool PathIs(string path, string expected) =>
        path.TrimEnd('/').Equals(expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>google.com, google.co.uk, google.com.eg, … but not google.evil.com.</summary>
    private static bool IsGoogle(string host)
    {
        string h = host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
        if (!h.StartsWith("google.", StringComparison.OrdinalIgnoreCase))
            return false;
        string tld = h[7..];
        // "com", "de", "co.uk", "com.eg": one or two short labels.
        var labels = tld.Split('.');
        return labels.Length is 1 or 2 && labels.All(l => l.Length is >= 2 and <= 3 && l.All(char.IsAsciiLetter));
    }

    private static readonly Wrapper[] Wrappers =
    [
        new("Microsoft Safe Links", h => Is(h, "safelinks.protection.outlook.com"), _ => true, ["url"], KeepWrapper: true),
        new("Microsoft Safe Links", h => h.Equals("statics.teams.cdn.office.net", StringComparison.OrdinalIgnoreCase),
            p => p.EndsWith("/atp-safelinks.html", StringComparison.OrdinalIgnoreCase), ["url"], KeepWrapper: true),
        new("Google", IsGoogle, p => PathIs(p, "/url"), ["q", "url"]),
        new("Facebook", h => Is(h, "l.facebook.com") || Is(h, "lm.facebook.com") || Is(h, "l.messenger.com"),
            p => PathIs(p, "/l.php"), ["u"]),
        new("Instagram", h => Is(h, "l.instagram.com"), _ => true, ["u"]),
        new("YouTube", h => Is(h, "youtube.com"), p => PathIs(p, "/redirect"), ["q"]),
        new("LinkedIn", h => Is(h, "linkedin.com"), p => PathIs(p, "/safety/go") || PathIs(p, "/redir/redirect"), ["url"]),
        new("Slack", h => Is(h, "slack-redir.net"), p => PathIs(p, "/link"), ["url"]),
        new("Steam", h => Is(h, "steamcommunity.com"), p => PathIs(p, "/linkfilter"), ["url", "u"]),
        new("Reddit", h => Is(h, "out.reddit.com"), _ => true, ["url"]),
        new("VK", h => Is(h, "vk.com"), p => PathIs(p, "/away.php"), ["to"]),
    ];

    /// <summary>Redirects inside redirects (Safe Links around a Google link) are followed this far.</summary>
    private const int MaxDepth = 4;

    /// <summary>The innermost real link, or null when <paramref name="url"/> is not a known redirect.</summary>
    public static UnwrappedLink? Unwrap(string? url)
    {
        UnwrappedLink? result = null;
        string current = url ?? "";
        bool keep = false;
        string? service = null;
        for (int depth = 0; depth < MaxDepth; depth++)
        {
            if (Once(current) is not { } inner)
                break;
            // The outermost scanner decides: Safe Links around a Google redirect still opens through Safe Links.
            keep |= inner.KeepWrapper;
            service ??= inner.Service;
            current = inner.Url;
            result = new UnwrappedLink(current, service, keep);
        }
        return result;
    }

    /// <summary>The link rules should look at: the real one inside a redirect, else the link itself.</summary>
    public static string Target(string url) => Unwrap(url)?.Url ?? url;

    private static UnwrappedLink? Once(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.Query.Length < 2)
            return null;

        foreach (var w in Wrappers)
        {
            if (!w.Host(uri.Host) || !w.Path(uri.AbsolutePath))
                continue;
            foreach (var name in w.Parameters)
            {
                if (QueryValue(uri.Query, name) is { } value && IsWebLink(value))
                    return new UnwrappedLink(value, w.Service, w.KeepWrapper);
            }
        }
        return null;
    }

    /// <summary>
    /// Only a web link counts: a redirect can carry anything, and "javascript:" or "file:" must never come out
    /// of one.
    /// </summary>
    private static bool IsWebLink(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var target) &&
        (target.Scheme == Uri.UriSchemeHttp || target.Scheme == Uri.UriSchemeHttps) &&
        target.Host.Length > 0;

    private static string? QueryValue(string query, string name)
    {
        foreach (var part in query.TrimStart('?').Split('&'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            if (!Decode(part[..eq]).Equals(name, StringComparison.OrdinalIgnoreCase))
                continue;
            string value = Decode(part[(eq + 1)..]).Trim();
            return value.Length == 0 ? null : value;
        }
        return null;
    }

    // Query values use "+" for spaces; a real link inside has none, but its own "+" arrives as %2B.
    private static string Decode(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch (UriFormatException) { return s; }
    }
}
