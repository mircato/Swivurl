using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Swivurl.Core.Models;

namespace Swivurl.Core.Routing;

public static class PatternMatcher
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);
    private static readonly ConcurrentDictionary<string, Regex?> Cache = new();

    /// <summary>
    /// Auto mode, the default:
    ///   "github.com"            the host github.com or any subdomain (gist.github.com), nothing else.
    ///   "github.com/myorg"      that host, and the path /myorg or below it (/myorg/repo, not /myorganization).
    ///   "github.com/a?tab=x"    that host and path, and a query starting with tab=x.
    ///   "localhost:3000"        that host on that port only.
    ///   "*.google.com"          wildcard against the host.
    ///   "*github.com/org/*"     wildcard against the host, then against the path; "*" never crosses from one
    ///                           to the other, so "*.example.com/*" cannot match "other.org/x/a.example.com/".
    /// In Auto mode "?" is the start of a query, not a wildcard. "github.com" never matches "evil.com/?q=github.com".
    /// </summary>
    public static bool IsMatch(string url, string? pattern, PatternKind kind)
    {
        if (string.IsNullOrWhiteSpace(pattern) || string.IsNullOrEmpty(url))
            return false;

        pattern = pattern.Trim();

        return kind switch
        {
            PatternKind.Regex => RegexMatch(url, pattern),
            PatternKind.Wildcard => WildcardMatch(url, pattern, questionIsWildcard: true),
            _ => pattern.Contains('*') ? WildcardMatch(url, pattern, questionIsWildcard: false) : AutoMatch(url, pattern),
        };
    }

    /// <summary>For the rule editor: null when valid, otherwise a short reason.</summary>
    public static string? Validate(string? pattern, PatternKind kind)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return null;
        if (kind != PatternKind.Regex)
            return null;
        try
        {
            _ = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>A pattern split like a link: optional scheme, host, optional port, and the rest (path and query).</summary>
    private readonly record struct Parts(string? Scheme, string Host, int? Port, string Rest);

    private static Parts Split(string pattern)
    {
        string? scheme = null;
        int idx = pattern.IndexOf("://", StringComparison.Ordinal);
        if (idx > 0)
        {
            scheme = pattern[..idx];
            pattern = pattern[(idx + 3)..];
        }

        int end = pattern.IndexOfAny(['/', '?', '#']);
        string authority = end < 0 ? pattern : pattern[..end];
        string rest = end < 0 ? "" : pattern[end..];
        int hash = rest.IndexOf('#');
        if (hash >= 0)
            rest = rest[..hash];

        int? port = null;
        int colon = authority.LastIndexOf(':');
        if (colon > 0 && int.TryParse(authority[(colon + 1)..], out int p))
        {
            port = p;
            authority = authority[..colon];
        }
        return new Parts(scheme, authority, port, rest);
    }

    private static bool AutoMatch(string url, string pattern)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        // Users paste full URLs into the box too: "https://www.github.com/org" works like "github.com/org".
        var parts = Split(pattern);
        string host = WithoutWww(parts.Host);

        if (!HostMatches(uri.IdnHost, host) && !HostMatches(uri.Host, host) &&
            !(AsciiHost(host) is { } ascii && HostMatches(uri.IdnHost, ascii)))
            return false;
        if (parts.Port is { } port && uri.Port != port)
            return false;
        if (parts.Scheme is { } scheme && !scheme.Equals(uri.Scheme, StringComparison.OrdinalIgnoreCase))
            return false;

        string rest = parts.Rest;
        int q = rest.IndexOf('?');
        string path = Unescape(q < 0 ? rest : rest[..q]).TrimEnd('/');
        string query = q < 0 ? "" : rest[(q + 1)..];

        if (path.Length > 0)
        {
            string actual = Unescape(uri.AbsolutePath);
            bool under = actual.Equals(path, StringComparison.OrdinalIgnoreCase) ||
                         actual.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase);
            if (!under)
                return false;
        }

        if (query.Length > 0)
        {
            string actualQuery = uri.Query.TrimStart('?');
            if (!actualQuery.StartsWith(query, StringComparison.OrdinalIgnoreCase) &&
                !Unescape(actualQuery).StartsWith(Unescape(query), StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    /// <summary>
    /// "مثال.مصر" as its xn-- form, so a rule written in letters also matches a link written in xn-- form.
    /// Null when the host is plain ASCII already or not a valid name. Keeps a leading "*.".
    /// </summary>
    private static string? AsciiHost(string host)
    {
        if (host.All(char.IsAscii))
            return null;
        string prefix = host.StartsWith("*.", StringComparison.Ordinal) ? "*." : "";
        return Uri.TryCreate("http://" + host[prefix.Length..] + "/", UriKind.Absolute, out var u) ? prefix + u.IdnHost : null;
    }

    private static string Unescape(string s)
    {
        try { return Uri.UnescapeDataString(s); }
        catch (UriFormatException) { return s; }
    }

    /// <summary>
    /// "www.github.com" → "github.com", so a rule or a remembered site covers the bare domain too. Only when
    /// a name is left with a dot in it: "www.com" stays as it is, or it would become "com" and match every .com site.
    /// </summary>
    public static string WithoutWww(string host) =>
        host.Length > 4 && host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && host.IndexOf('.', 4) > 4 ? host[4..] : host;

    private static bool HostMatches(string host, string domain) =>
        domain.Length > 0 &&
        (host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
         host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Without "/" the pattern is matched against the host. With one, the part before the first "/" is matched
    /// against the host (and port, if it has one) and the rest against the path and query, each on its own.
    /// </summary>
    private static bool WildcardMatch(string url, string pattern, bool questionIsWildcard)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return RegexMatch(url, Glob(pattern, questionIsWildcard)); // not a URL (mailto:...): match it whole

        string p = pattern;
        int schemeEnd = p.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd > 0)
        {
            if (!RegexMatch(uri.Scheme, Glob(p[..schemeEnd], questionIsWildcard)))
                return false;
            p = p[(schemeEnd + 3)..];
        }

        int slash = p.IndexOf('/');
        string hostGlob = slash < 0 ? p : p[..slash];
        string pathGlob = slash < 0 ? "" : p[slash..];

        string hostGlobNoPort = hostGlob;
        bool hasPort = false;
        int colon = hostGlob.LastIndexOf(':');
        if (colon > 0 && colon < hostGlob.Length - 1 && hostGlob[(colon + 1)..].All(c => char.IsAsciiDigit(c) || c == '*'))
        {
            hasPort = true;
            hostGlobNoPort = hostGlob[..colon];
        }

        string hostRegex = Glob(hasPort ? hostGlob : hostGlobNoPort, questionIsWildcard);
        bool hostOk = RegexMatch(hasPort ? $"{uri.Host}:{uri.Port}" : uri.Host, hostRegex) ||
                      RegexMatch(hasPort ? $"{uri.IdnHost}:{uri.Port}" : uri.IdnHost, hostRegex);
        // "*.مثال.مصر" against a link written in xn-- form.
        if (!hostOk && AsciiHost(hostGlobNoPort) is { } asciiGlob)
            hostOk = RegexMatch(hasPort ? $"{uri.IdnHost}:{uri.Port}" : uri.IdnHost,
                                Glob(hasPort ? asciiGlob + hostGlob[colon..] : asciiGlob, questionIsWildcard));
        if (!hostOk)
            return false;
        if (pathGlob.Length == 0)
            return true;

        string pathRegex = Glob(pathGlob, questionIsWildcard);
        return RegexMatch(uri.PathAndQuery, pathRegex) || RegexMatch(Unescape(uri.PathAndQuery), pathRegex);
    }

    private static string Glob(string pattern, bool questionIsWildcard)
    {
        string escaped = Regex.Escape(pattern).Replace(@"\*", ".*");
        if (questionIsWildcard)
            escaped = escaped.Replace(@"\?", ".");
        return "^" + escaped + "$";
    }

    private static bool RegexMatch(string input, string pattern)
    {
        if (Cache.Count > 512)
            Cache.Clear(); // edited and deleted rules leave entries behind in the resident app
        var regex = Cache.GetOrAdd(pattern, static p =>
        {
            try { return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout); }
            catch (ArgumentException) { return null; }
        });

        if (regex is null)
            return false;

        try { return regex.IsMatch(input); }
        catch (RegexMatchTimeoutException) { return false; }
    }
}
