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
    ///   "github.com"          the host github.com or any subdomain (gist.github.com), nothing else.
    ///   "github.com/myorg"    that host, and a path starting with /myorg.
    ///   "*.google.com"        wildcard against the host when the pattern has no "/".
    ///   "*github.com/org/*"   wildcard against the whole URL when the pattern has a "/".
    /// Unlike the old substring fallback, "github.com" no longer matches "evil.com/?q=github.com".
    /// </summary>
    public static bool IsMatch(string url, string? pattern, PatternKind kind)
    {
        if (string.IsNullOrWhiteSpace(pattern) || string.IsNullOrEmpty(url))
            return false;

        pattern = pattern.Trim();

        return kind switch
        {
            PatternKind.Regex => RegexMatch(url, pattern),
            PatternKind.Wildcard => WildcardMatch(url, pattern),
            _ => AutoMatch(url, pattern),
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

    private static bool AutoMatch(string url, string pattern)
    {
        if (pattern.Contains('*') || pattern.Contains('?'))
            return WildcardMatch(url, pattern);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        // Users paste full URLs into the box too: "https://www.github.com/org" works like "github.com/org".
        string p = StripScheme(pattern);
        int slash = p.IndexOf('/');
        string hostPart = slash < 0 ? p : p[..slash];
        string pathPart = slash < 0 ? "" : p[slash..];

        if (hostPart.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            hostPart = hostPart[4..];

        if (!HostMatches(uri.IdnHost, hostPart) && !HostMatches(uri.Host, hostPart))
            return false;

        if (pathPart.Length == 0 || pathPart == "/")
            return true;

        return uri.PathAndQuery.StartsWith(pathPart, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HostMatches(string host, string domain) =>
        domain.Length > 0 &&
        (host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
         host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));

    private static bool WildcardMatch(string url, string pattern)
    {
        string target = url;
        if (!pattern.Contains('/') && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            target = uri.Host;

        string regex = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
        return RegexMatch(target, regex);
    }

    private static bool RegexMatch(string input, string pattern)
    {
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

    private static string StripScheme(string pattern)
    {
        int idx = pattern.IndexOf("://", StringComparison.Ordinal);
        return idx >= 0 ? pattern[(idx + 3)..] : pattern;
    }
}
